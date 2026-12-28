using System.Text.Json;
using BepInEx.Logging;
using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Services;
using NivalisSaveManager.Core.Storage;
using NivalisSaveManager.Plugin.Config;
using NivalisSaveManager.Plugin.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NivalisSaveManager.Plugin.UI;

public sealed class SaveManagerUiState
{
    public int ActiveTab { get; set; }
    public string? SelectedProfileId { get; set; }
    public string ThemeName { get; set; } = "Obsidian";
    public float WindowX { get; set; }
    public float WindowY { get; set; }
}

public sealed class SaveManagerPanelController
{
    public static SaveManagerPanelController? Instance { get; private set; }

    private readonly ManualLogSource _log;
    private readonly SaveManagerConfig _config;
    private readonly SaveManagerRuntime _runtime;
    private readonly Transform _driverTransform;
    private readonly string _uiStatePath;

    private SaveManagerTheme _theme;
    private SaveManagerPanelWidgets? _ui;
    private SaveManagerUiState _state = new();

    private bool _isOpen;
    private int _saveFilter; // 0=All, 1=Manual, 2=Auto
    private bool _dirty;
    private float _prevTimeScale = 1f;
    private bool _pausedByUs;
    private float _toastTimer;
    private bool _dragging;
    private Vector2 _dragStartMouse;
    private Vector2 _dragStartWinPos;

    private readonly Dictionary<string, Sprite> _thumbCache = new(StringComparer.OrdinalIgnoreCase);

    public bool IsOpen => _isOpen;

    public SaveManagerPanelController(
        ManualLogSource log,
        SaveManagerConfig config,
        SaveManagerRuntime runtime,
        Transform driverTransform,
        string uiStatePath)
    {
        _log = log;
        _config = config;
        _runtime = runtime;
        _driverTransform = driverTransform;
        _uiStatePath = uiStatePath;
        Instance = this;

        LoadUiState();
        _theme = SaveManagerTheme.ByName(!string.IsNullOrWhiteSpace(_state.ThemeName) ? _state.ThemeName : _config.ThemeName.Value);

        _runtime.OnToast += ShowToast;
        _runtime.OnStateChanged += () => _dirty = true;
        _runtime.OnProfileSwitchedInGame += ShowInGameSwitchPrompt;
    }

    public void Open()
    {
        EnsureBuilt();
        if (_ui == null) return;

        _runtime.NasBridge.Refresh();
        Manifest m = _runtime.GetManifest();
        if (string.IsNullOrWhiteSpace(_state.SelectedProfileId) || _runtime.Repository.GetProfile(_state.SelectedProfileId!) == null)
            _state.SelectedProfileId = m.ActiveProfileId;

        _runtime.HydrateMissingHeadersForProfile(m.ActiveProfileId);

        _ui.Backdrop.SetActive(true);
        _isOpen = true;
        _dirty = true;

        if (_config.PauseWhileOpen.Value && !_pausedByUs)
        {
            _prevTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            _pausedByUs = true;
        }

        RefreshAll();
    }

    public void Close()
    {
        if (_ui != null)
        {
            _ui.ModalOverlay.SetActive(false);
            _ui.Backdrop.SetActive(false);
        }

        _isOpen = false;
        _dragging = false;

        if (_pausedByUs)
        {
            Time.timeScale = _prevTimeScale > 0f ? _prevTimeScale : 1f;
            _pausedByUs = false;
        }

        SaveUiState();
    }

    public void Toggle()
    {
        if (_isOpen) Close();
        else Open();
    }

    public void Tick()
    {
        // Toast timer
        if (_ui != null && _ui.ToastPanel.activeSelf)
        {
            _toastTimer -= Time.unscaledDeltaTime;
            if (_toastTimer <= 0f)
                _ui.ToastPanel.SetActive(false);
        }

        // Toggle hotkey (F8 by default)
        if (WasKeyPressedThisFrame(_config.ToggleKey.Value))
        {
            Toggle();
            return;
        }

        if (!_isOpen || _ui == null)
            return;

        if (WasKeyPressedThisFrame(KeyCode.Escape))
        {
            if (_ui.ModalOverlay.activeSelf)
                _ui.ModalOverlay.SetActive(false);
            else
                Close();
            return;
        }

        HandleWindowDrag();
        HandleMouseWheelScroll();

        if (_dirty)
        {
            _dirty = false;
            RefreshAll();
        }
    }

    public void SetTab(int tab)
    {
        _state.ActiveTab = tab;
        _dirty = true;
        SaveUiState();
    }

    public void SetSaveFilter(int filter)
    {
        _saveFilter = filter;
        _dirty = true;
    }

    public void CycleTheme()
    {
        _theme = SaveManagerTheme.NextTheme(_theme);
        _state.ThemeName = _theme.Name;
        _config.ThemeName.Value = _theme.Name;
        SaveUiState();

        // Rebuild cleanly with new palette
        if (_ui != null)
        {
            bool wasOpen = _isOpen;
            Vector2 pos = _ui.Window.anchoredPosition;
            UnityEngine.Object.Destroy(_ui.RootCanvas);
            _ui = null;
            _state.WindowX = pos.x;
            _state.WindowY = pos.y;
            if (wasOpen) Open();
        }
    }

    public void ShowToast(string message)
    {
        try
        {
            EnsureBuilt();
            if (_ui == null) return;
            _ui.ToastText.text = message;
            _ui.ToastPanel.SetActive(true);
            _toastTimer = 4.2f;
        }
        catch { }
    }

    public void ActivateSelectedProfile()
    {
        if (string.IsNullOrWhiteSpace(_state.SelectedProfileId))
            return;

        _runtime.SwitchProfile(_state.SelectedProfileId!, promptIfInGame: true);
        _dirty = true;
    }

    public void SaveNowInActiveProfile()
    {
        if (!_runtime.CanSaveNow())
        {
            ShowToast("Save Manager: Jogo bloqueou salvamento neste momento.");
            return;
        }

        string name = $"save_{DateTime.UtcNow:yyyy_MM_dd_HH_mm_ss}";
        bool ok = _runtime.TriggerSaveNow(name, isAutoSave: false);
        ShowToast(ok ? $"Save criado: {name}" : "Falha ao salvar.");
        _dirty = true;
    }

    public void OpenNewProfileModal()
    {
        EnsureBuilt();
        if (_ui == null) return;

        UiKit.ClearChildren(_ui.ModalBox);
        var layout = EnsureModalLayout();

        UiKit.CreateText("MT", _ui.ModalBox, "Criar Novo Perfil Vazio", 17f, _theme.Accent, FontStyles.Bold);
        UiKit.CreateText("MD", _ui.ModalBox, "Ideal para começar um New Game limpo sem misturar saves.", 12f, _theme.TextMuted, wrap: true);
        var nameInput = UiKit.CreateInputField("NameInput", _ui.ModalBox, "", "Nome do perfil (ex.: Run Casino)", _theme);
        UiKit.SetLayoutSize(nameInput.gameObject, minH: 36f, prefH: 36f);

        var row = CreateModalButtonRow();
        UiKit.CreateButton("Cancel", row.transform, "Cancelar", _theme.BgButton, _theme.TextSecondary, 13f, () => _ui.ModalOverlay.SetActive(false));
        UiKit.CreateButton("Create", row.transform, "Criar", _theme.AccentDim, _theme.TextPrimary, 13f, () =>
        {
            string display = nameInput.text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(display)) return;
            ProfileMetadata created = _runtime.Repository.CreateEmptyProfile(display);
            _state.SelectedProfileId = created.Id;
            _ui.ModalOverlay.SetActive(false);
            ShowToast($"Perfil '{created.DisplayName}' criado!");
            _dirty = true;
        });

        _ui.ModalOverlay.SetActive(true);
    }

    public void OpenForkCurrentModal()
    {
        EnsureBuilt();
        if (_ui == null) return;

        UiKit.ClearChildren(_ui.ModalBox);
        EnsureModalLayout();

        UiKit.CreateText("MT", _ui.ModalBox, "Criar Fork do Ponto Atual", 17f, _theme.Accent, FontStyles.Bold);
        UiKit.CreateText("MD", _ui.ModalBox, "Salva o momento atual e cria um novo perfil a partir dele.", 12f, _theme.TextMuted, wrap: true);
        var nameInput = UiKit.CreateInputField("NameInput", _ui.ModalBox, "", "Nome do novo branch (ex.: Escolha Kiyo)", _theme);
        UiKit.SetLayoutSize(nameInput.gameObject, minH: 36f, prefH: 36f);

        var row = CreateModalButtonRow();
        UiKit.CreateButton("Cancel", row.transform, "Cancelar", _theme.BgButton, _theme.TextSecondary, 13f, () => _ui.ModalOverlay.SetActive(false));
        UiKit.CreateButton("ForkStay", row.transform, "Criar (manter ativo)", _theme.BgButton, _theme.TextPrimary, 12f, () =>
        {
            string display = nameInput.text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(display)) return;
            var f = _runtime.CreateForkFromCurrentMoment(display, activateImmediately: false);
            if (f != null) _state.SelectedProfileId = f.Id;
            _ui.ModalOverlay.SetActive(false);
            _dirty = true;
        });
        UiKit.CreateButton("ForkSwitch", row.transform, "Criar e Ativar", _theme.AccentDim, _theme.TextPrimary, 12f, () =>
        {
            string display = nameInput.text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(display)) return;
            var f = _runtime.CreateForkFromCurrentMoment(display, activateImmediately: true);
            if (f != null) _state.SelectedProfileId = f.Id;
            _ui.ModalOverlay.SetActive(false);
            _dirty = true;
        });

        _ui.ModalOverlay.SetActive(true);
    }

    public void OpenRenameProfileModal()
    {
        EnsureBuilt();
        if (_ui == null || string.IsNullOrWhiteSpace(_state.SelectedProfileId)) return;

        ProfileMetadata? selected = _runtime.Repository.GetProfile(_state.SelectedProfileId!);
        if (selected == null) return;

        UiKit.ClearChildren(_ui.ModalBox);
        EnsureModalLayout();

        UiKit.CreateText("MT", _ui.ModalBox, "Renomear Perfil", 17f, _theme.Accent, FontStyles.Bold);
        UiKit.CreateText("MD", _ui.ModalBox, $"ID interno (preservado): {selected.Id}", 12f, _theme.TextMuted, wrap: true);
        var nameInput = UiKit.CreateInputField("NameInput", _ui.ModalBox, selected.DisplayName, "Novo nome do perfil", _theme);
        UiKit.SetLayoutSize(nameInput.gameObject, minH: 36f, prefH: 36f);

        var row = CreateModalButtonRow();
        UiKit.CreateButton("Cancel", row.transform, "Cancelar", _theme.BgButton, _theme.TextSecondary, 13f, () => _ui.ModalOverlay.SetActive(false));
        UiKit.CreateButton("Save", row.transform, "Salvar Nome", _theme.AccentDim, _theme.TextPrimary, 13f, () =>
        {
            string display = nameInput.text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(display)) return;
            ProfileMetadata renamed = _runtime.Repository.RenameProfile(selected.Id, display);
            _ui.ModalOverlay.SetActive(false);
            ShowToast($"Perfil renomeado para '{renamed.DisplayName}'.");
            _dirty = true;
        });

        _ui.ModalOverlay.SetActive(true);
    }

    public void OpenDeleteProfileModal()
    {
        EnsureBuilt();
        if (_ui == null || string.IsNullOrWhiteSpace(_state.SelectedProfileId)) return;

        Manifest manifest = _runtime.GetManifest();
        ProfileMetadata? selected = _runtime.Repository.GetProfile(_state.SelectedProfileId!);
        if (selected == null) return;

        bool isActive = string.Equals(selected.Id, manifest.ActiveProfileId, StringComparison.OrdinalIgnoreCase);
        if (isActive || _runtime.Repository.ListProfiles().Count <= 1)
        {
            ShowToast("Não é possível excluir o perfil ativo ou o único perfil restante.");
            return;
        }

        UiKit.ClearChildren(_ui.ModalBox);
        EnsureModalLayout();

        UiKit.CreateText("MT", _ui.ModalBox, "Excluir Perfil?", 17f, _theme.Critical, FontStyles.Bold);
        UiKit.CreateText("MD", _ui.ModalBox,
            $"Tem certeza que deseja excluir '{selected.DisplayName}' e seus {selected.Saves.Count} save(s)?\nEsta ação não afeta outros perfis nem forks filhos.",
            13f, _theme.TextSecondary, wrap: true);

        var row = CreateModalButtonRow();
        UiKit.CreateButton("Cancel", row.transform, "Cancelar", _theme.BgButton, _theme.TextSecondary, 13f, () => _ui.ModalOverlay.SetActive(false));
        UiKit.CreateButton("ConfirmDel", row.transform, "Excluir Perfil", _theme.BgButtonClose, Color.white, 13f, () =>
        {
            try
            {
                string deletedName = selected.DisplayName;
                _runtime.Repository.DeleteProfile(selected.Id);
                _state.SelectedProfileId = _runtime.GetManifest().ActiveProfileId;
                _ui.ModalOverlay.SetActive(false);
                ShowToast($"Perfil '{deletedName}' excluído.");
                _dirty = true;
            }
            catch (Exception ex)
            {
                ShowToast($"Erro ao excluir perfil: {ex.Message}");
            }
        });

        _ui.ModalOverlay.SetActive(true);
    }

    private void DeleteSaveFromProfile(string profileId, string saveName)
    {
        Manifest manifest = _runtime.GetManifest();
        bool isActive = string.Equals(profileId, manifest.ActiveProfileId, StringComparison.OrdinalIgnoreCase);

        if (isActive)
        {
            // Also remove active copy in GameSaveRoot so LoadUI reflects deletion immediately
            SlotRotator.DeleteSavePair(_runtime.Paths.GameSaveRoot, saveName);
            _runtime.Router.HandleDeleteSave(saveName);
        }
        else
        {
            ProfileMetadata? profile = _runtime.Repository.GetProfile(profileId);
            if (profile != null)
            {
                if (profile.Saves.TryGetValue(saveName, out SaveEntryMetadata? entry) && !string.IsNullOrWhiteSpace(entry.StoredInDirectory))
                    SlotRotator.DeleteSavePair(entry.StoredInDirectory!, saveName);

                SlotRotator.DeleteSavePair(_runtime.Paths.GetProfileSavesDir(profileId), saveName);
                SlotRotator.DeleteSavePair(_runtime.Paths.GetProfileAutoSavesDir(profileId), saveName);
                SlotRotator.DeleteSavePair(_runtime.Paths.GetEffectiveAutoSaveDir(profileId), saveName);

                profile.Saves.Remove(saveName);
                _runtime.Repository.SaveProfileMetadata(profile);
            }
        }

        ShowToast($"Save '{saveName}' removido deste perfil.");
        _dirty = true;
    }

    private void OpenForkFromSaveModal(string sourceProfileId, string saveName)
    {
        if (_ui == null) return;
        UiKit.ClearChildren(_ui.ModalBox);
        EnsureModalLayout();

        UiKit.CreateText("MT", _ui.ModalBox, "Fork a partir de Save", 17f, _theme.Accent, FontStyles.Bold);
        UiKit.CreateText("MD", _ui.ModalBox, $"Origem: {saveName}", 12f, _theme.TextMuted, wrap: true);
        var nameInput = UiKit.CreateInputField("NameInput", _ui.ModalBox, "", "Nome do novo perfil", _theme);
        UiKit.SetLayoutSize(nameInput.gameObject, minH: 36f, prefH: 36f);

        var row = CreateModalButtonRow();
        UiKit.CreateButton("Cancel", row.transform, "Cancelar", _theme.BgButton, _theme.TextSecondary, 13f, () => _ui.ModalOverlay.SetActive(false));
        UiKit.CreateButton("Create", row.transform, "Criar Fork", _theme.AccentDim, _theme.TextPrimary, 13f, () =>
        {
            string display = nameInput.text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(display)) return;
            ProfileMetadata forked = _runtime.Repository.ForkFromSave(sourceProfileId, saveName, display);
            _state.SelectedProfileId = forked.Id;
            _ui.ModalOverlay.SetActive(false);
            ShowToast($"Fork '{forked.DisplayName}' criado a partir de {saveName}!");
            _dirty = true;
        });

        _ui.ModalOverlay.SetActive(true);
    }

    private void OpenSendSaveModal(string sourceProfileId, string saveName)
    {
        if (_ui == null) return;
        UiKit.ClearChildren(_ui.ModalBox);
        EnsureModalLayout();

        var targets = _runtime.Repository.ListProfiles()
            .Where(p => !string.Equals(p.Id, sourceProfileId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        UiKit.CreateText("MT", _ui.ModalBox, $"Enviar '{saveName}' para...", 16f, _theme.Accent, FontStyles.Bold);
        if (targets.Count == 0)
        {
            UiKit.CreateText("MD", _ui.ModalBox, "Crie outro perfil primeiro para enviar saves.", 13f, _theme.TextMuted);
            var closeRow = CreateModalButtonRow();
            UiKit.CreateButton("Close", closeRow.transform, "OK", _theme.BgButton, _theme.TextPrimary, 13f, () => _ui.ModalOverlay.SetActive(false));
        }
        else
        {
            foreach (ProfileMetadata target in targets.Take(5))
            {
                string tId = target.Id;
                string tName = target.DisplayName;
                var b = UiKit.CreateButton($"Send_{tId}", _ui.ModalBox, $"Copiar para: {tName}", _theme.BgButton, _theme.TextPrimary, 13f, () =>
                {
                    int sent = _runtime.SyncCoordinator.SendSaveToProfiles(sourceProfileId, saveName, new[] { tId });
                    _ui.ModalOverlay.SetActive(false);
                    ShowToast(sent > 0 ? $"Save copiado para '{tName}'." : "Falha ao copiar save.");
                    _dirty = true;
                });
                UiKit.SetLayoutSize(b.gameObject, minH: 30f, prefH: 30f);
            }

            var row = CreateModalButtonRow();
            UiKit.CreateButton("Cancel", row.transform, "Cancelar", _theme.BgButton, _theme.TextSecondary, 12f, () => _ui.ModalOverlay.SetActive(false));
            UiKit.CreateButton("All", row.transform, "Enviar p/ TODOS", _theme.AccentDim, _theme.TextPrimary, 12f, () =>
            {
                int sent = _runtime.SyncCoordinator.SendSaveToProfiles(sourceProfileId, saveName, targets.Select(t => t.Id));
                _ui.ModalOverlay.SetActive(false);
                ShowToast($"Save copiado para {sent} perfil(is).");
                _dirty = true;
            });
        }

        _ui.ModalOverlay.SetActive(true);
    }

    private void ShowInGameSwitchPrompt(SyncSwitchResult result)
    {
        EnsureBuilt();
        if (_ui == null) return;
        if (!_isOpen) Open();

        ProfileMetadata? target = _runtime.Repository.GetProfile(result.NewProfileId);
        string targetName = target?.DisplayName ?? result.NewProfileId;

        UiKit.ClearChildren(_ui.ModalBox);
        EnsureModalLayout();

        UiKit.CreateText("MT", _ui.ModalBox, $"Perfil '{targetName}' ativado!", 17f, _theme.Accent, FontStyles.Bold);
        UiKit.CreateText("MD", _ui.ModalBox,
            string.IsNullOrWhiteSpace(result.LatestTargetSaveName)
                ? "Este perfil ainda não possui saves. Você pode continuar aqui e salvar nele."
                : $"Último save encontrado: {result.LatestTargetSaveName}\nDeseja carregar esse save ou continuar na sessão atual?",
            13f, _theme.TextSecondary, wrap: true);

        var row = CreateModalButtonRow();
        UiKit.CreateButton("Continue", row.transform, "Continuar Aqui", _theme.BgButton, _theme.TextPrimary, 12f, () => _ui.ModalOverlay.SetActive(false));
        if (!string.IsNullOrWhiteSpace(result.LatestTargetSaveName))
        {
            UiKit.CreateButton("LoadLatest", row.transform, "Carregar Último Save", _theme.AccentDim, _theme.TextPrimary, 12f, () =>
            {
                _ui.ModalOverlay.SetActive(false);
                Close();
                _runtime.LoadProfileSave(result.NewProfileId, result.LatestTargetSaveName!);
            });
        }

        _ui.ModalOverlay.SetActive(true);
    }

    private void RefreshAll()
    {
        if (_ui == null) return;

        Manifest manifest = _runtime.GetManifest();
        ProfileMetadata? active = _runtime.Repository.GetProfile(manifest.ActiveProfileId);

        _ui.HeaderBadge.text = $"Ativo: {active?.DisplayName ?? manifest.ActiveProfileId}   |   Sync: {manifest.SyncGroupProfileIds.Count} perfil(is)";
        int triggersOn = (_config.QuestTriggerEnabled.Value ? 1 : 0) +
                         (_config.DialogueTriggerEnabled.Value ? 1 : 0) +
                         (_config.VenueCloseTriggerEnabled.Value ? 1 : 0) +
                         (_config.RegionTriggerEnabled.Value ? 1 : 0);
        var tabTrigLabel = _ui.TabTriggersBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (tabTrigLabel != null) tabTrigLabel.text = $"Triggers ({triggersOn}/4 ON)";

        SetButtonColors(_ui.TabProfilesBtn, _state.ActiveTab == 0 ? _theme.AccentDim : _theme.BgButton, _state.ActiveTab == 0);
        SetButtonColors(_ui.TabAutoSaveBtn, _state.ActiveTab == 1 ? _theme.AccentDim : _theme.BgButton, _state.ActiveTab == 1);
        SetButtonColors(_ui.TabTriggersBtn, _state.ActiveTab == 2 ? _theme.AccentDim : _theme.BgButton, _state.ActiveTab == 2);

        _ui.TabProfilesRoot.SetActive(_state.ActiveTab == 0);
        _ui.TabAutoSaveRoot.SetActive(_state.ActiveTab == 1);
        _ui.TabTriggersRoot.SetActive(_state.ActiveTab == 2);

        if (_state.ActiveTab == 0) RefreshProfilesTab(manifest);
        else if (_state.ActiveTab == 1) RefreshAutoSaveTab(manifest);
        else RefreshTriggersTab();

        string cloudLabel = _config.SteamCloudCompatibleMirror.Value ? "Steam Cloud Mirror" : "Offline/Isolado";
        string autoTarget = string.IsNullOrWhiteSpace(manifest.AutoSaveTargetProfileId)
            ? "Perfil Ativo"
            : (_runtime.Repository.GetProfile(manifest.AutoSaveTargetProfileId!)?.DisplayName ?? manifest.AutoSaveTargetProfileId!);
        _ui.FooterStatus.text = $"{_runtime.NasBridge.StatusSummary}   |   Destino AutoSave: {autoTarget}   |   Modo: {cloudLabel}";
    }

    private void RefreshProfilesTab(Manifest manifest)
    {
        if (_ui == null) return;

        IReadOnlyList<ProfileMetadata> profiles = _runtime.Repository.ListProfiles();
        UiKit.ClearChildren(_ui.ProfileListScroll.Content);

        foreach (ProfileMetadata prof in profiles)
        {
            bool isActive = string.Equals(prof.Id, manifest.ActiveProfileId, StringComparison.OrdinalIgnoreCase);
            bool isSelected = string.Equals(prof.Id, _state.SelectedProfileId, StringComparison.OrdinalIgnoreCase);
            bool inSync = manifest.SyncGroupProfileIds.Any(id => string.Equals(id, prof.Id, StringComparison.OrdinalIgnoreCase));

            Color cardBg = isSelected ? _theme.AccentDim : _theme.BgCard;
            var card = UiKit.CreateRoundedPanel($"Prof_{prof.Id}", _ui.ProfileListScroll.Content, cardBg, 6);
            var cLayout = card.AddComponent<HorizontalLayoutGroup>();
            cLayout.padding = new RectOffset(8, 8, 8, 8);
            cLayout.spacing = 6f;
            cLayout.childAlignment = TextAnchor.MiddleLeft;
            cLayout.childControlWidth = true;
            cLayout.childControlHeight = true;
            cLayout.childForceExpandWidth = false;
            UiKit.SetLayoutSize(card, minH: 58f, prefH: 58f);

            string pId = prof.Id;
            var selBtn = card.AddComponent<Button>();
            selBtn.targetGraphic = card.GetComponent<Image>();
            selBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() =>
            {
                _state.SelectedProfileId = pId;
                _dirty = true;
            }));

            var textCol = new GameObject("Info");
            textCol.transform.SetParent(card.transform, false);
            var tcLayout = textCol.AddComponent<VerticalLayoutGroup>();
            tcLayout.spacing = 2f;
            tcLayout.childControlWidth = true;
            tcLayout.childControlHeight = true;
            UiKit.SetLayoutSize(textCol, flexW: 1f);

            string prefix = isActive ? "[ATIVO] " : "";
            UiKit.CreateText("Name", textCol.transform, $"{prefix}{prof.DisplayName}", 13f, isActive ? _theme.Accent : _theme.TextPrimary, FontStyles.Bold);
            string sub = prof.ForkOrigin != null
                ? $"{prof.Saves.Count} saves · Fork de {prof.ForkOrigin.SourceProfileName}"
                : $"{prof.Saves.Count} saves";
            UiKit.CreateText("Sub", textCol.transform, sub, 11f, _theme.TextMuted);

            var syncToggle = UiKit.CreateButton($"Sync_{pId}", card.transform, inSync ? "Sync ON" : "Sync",
                inSync ? _theme.Good : _theme.BgButton,
                inSync ? new Color(0.05f, 0.09f, 0.06f, 1f) : _theme.TextMuted,
                10f, () =>
                {
                    Manifest m = _runtime.GetManifest();
                    if (m.SyncGroupProfileIds.Any(id => string.Equals(id, pId, StringComparison.OrdinalIgnoreCase)))
                        m.SyncGroupProfileIds.RemoveAll(id => string.Equals(id, pId, StringComparison.OrdinalIgnoreCase));
                    else
                        m.SyncGroupProfileIds.Add(pId);
                    _runtime.SaveManifest(m);
                });
            UiKit.SetLayoutSize(syncToggle.gameObject, minW: 58f, prefW: 58f, minH: 26f, prefH: 26f);
        }

        // Selected profile pane
        ProfileMetadata? selected = _runtime.Repository.GetProfile(_state.SelectedProfileId ?? manifest.ActiveProfileId);
        if (selected == null) return;

        bool selectedIsActive = string.Equals(selected.Id, manifest.ActiveProfileId, StringComparison.OrdinalIgnoreCase);
        _ui.SelectedProfileTitle.text = selectedIsActive ? $"{selected.DisplayName}  (Ativo)" : selected.DisplayName;
        _ui.SelectedProfileOrigin.text = selected.ForkOrigin != null
            ? $"Origem: Fork de '{selected.ForkOrigin.SourceProfileName}' ({selected.ForkOrigin.SourceSaveName})"
            : "Origem: Campanha principal / perfil independente";
        _ui.ActivateProfileBtn.interactable = !selectedIsActive;
        _ui.DeleteProfileBtn.interactable = !selectedIsActive && profiles.Count > 1;

        SetButtonColors(_ui.FilterAllBtn, _saveFilter == 0 ? _theme.AccentDim : _theme.BgButton, _saveFilter == 0);
        SetButtonColors(_ui.FilterManualBtn, _saveFilter == 1 ? _theme.AccentDim : _theme.BgButton, _saveFilter == 1);
        SetButtonColors(_ui.FilterAutoBtn, _saveFilter == 2 ? _theme.AccentDim : _theme.BgButton, _saveFilter == 2);

        UiKit.ClearChildren(_ui.SaveListScroll.Content);

        IEnumerable<SaveEntryMetadata> saves = selected.Saves.Values
            .OrderByDescending(s => s.LastWriteUtc)
            .ThenByDescending(s => s.CreatedAtUtc);

        if (_saveFilter == 1) saves = saves.Where(s => s.Kind == SaveKind.Manual);
        else if (_saveFilter == 2) saves = saves.Where(s => AutoSaveClassifier.IsAutoSave(s.Kind));

        var list = saves.ToList();
        if (list.Count == 0)
        {
            UiKit.CreateText("Empty", _ui.SaveListScroll.Content, "Nenhum save encontrado neste filtro.", 13f, _theme.TextMuted);
            return;
        }

        foreach (SaveEntryMetadata entry in list)
        {
            var card = UiKit.CreateRoundedPanel($"Save_{entry.SaveName}", _ui.SaveListScroll.Content, _theme.BgCard, 6);
            var row = card.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(8, 8, 8, 8);
            row.spacing = 10f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            UiKit.SetLayoutSize(card, minH: 76f, prefH: 76f);

            // Thumbnail
            var thumbGo = UiKit.CreateFlatPanel("Thumb", card.transform, _theme.BgHeader);
            UiKit.SetLayoutSize(thumbGo, minW: 96f, prefW: 96f, minH: 58f, prefH: 58f);
            string? saveDir = _runtime.Repository.ResolveSaveDirectory(selected.Id, entry.SaveName, selected);
            if (saveDir != null)
            {
                string pngPath = Path.Combine(saveDir, $"{entry.SaveName}.png");
                Sprite? sprite = GetCachedThumb(pngPath);
                if (sprite != null)
                {
                    var img = thumbGo.GetComponent<Image>();
                    img.sprite = sprite;
                    img.color = Color.white;
                    img.preserveAspect = true;
                }
            }

            // Metadata
            var info = new GameObject("Info");
            info.transform.SetParent(card.transform, false);
            var iLayout = info.AddComponent<VerticalLayoutGroup>();
            iLayout.spacing = 2f;
            iLayout.childControlWidth = true;
            iLayout.childControlHeight = true;
            UiKit.SetLayoutSize(info, flexW: 1f);

            string kindBadge = entry.Kind switch
            {
                SaveKind.Manual => "Manual",
                SaveKind.NivalisAutoSave => "Nivalis Auto Save",
                SaveKind.TriggerAutoSave => $"Trigger: {entry.TriggerContext ?? entry.TriggerReason}",
                SaveKind.NativeAutoSave => "AutoSave Nativo",
                _ => "Save"
            };
            UiKit.CreateText("Name", info.transform, entry.SaveName, 13f, _theme.TextPrimary, FontStyles.Bold);
            string headerLine = entry.Header != null
                ? $"Dia {entry.Header.GameDay} · {entry.Header.GameTimeText} · € {entry.Header.MoneyLimCents / 100f:0.00} · {entry.Header.ActiveQuestCount} quests"
                : entry.LastWriteUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss");
            UiKit.CreateText("Header", info.transform, headerLine, 11f, _theme.TextSecondary);
            UiKit.CreateText("Kind", info.transform, kindBadge, 11f, AutoSaveClassifier.IsAutoSave(entry.Kind) ? _theme.Accent : _theme.Good);

            // Buttons
            string sProfId = selected.Id;
            string sName = entry.SaveName;
            var loadBtn = UiKit.CreateButton("Load", card.transform, "Load", _theme.AccentDim, _theme.TextPrimary, 11f, () =>
            {
                Close();
                _runtime.LoadProfileSave(sProfId, sName);
            });
            UiKit.SetLayoutSize(loadBtn.gameObject, minW: 56f, prefW: 56f, minH: 28f, prefH: 28f);

            var forkBtn = UiKit.CreateButton("Fork", card.transform, "Fork", _theme.BgButton, _theme.TextPrimary, 11f, () => OpenForkFromSaveModal(sProfId, sName));
            UiKit.SetLayoutSize(forkBtn.gameObject, minW: 52f, prefW: 52f, minH: 28f, prefH: 28f);

            var sendBtn = UiKit.CreateButton("Send", card.transform, "Enviar", _theme.BgButton, _theme.TextPrimary, 11f, () => OpenSendSaveModal(sProfId, sName));
            UiKit.SetLayoutSize(sendBtn.gameObject, minW: 62f, prefW: 62f, minH: 28f, prefH: 28f);

            var delBtn = UiKit.CreateButton("Del", card.transform, "Del", _theme.BgButtonClose, Color.white, 11f, () => DeleteSaveFromProfile(sProfId, sName));
            UiKit.SetLayoutSize(delBtn.gameObject, minW: 44f, prefW: 44f, minH: 28f, prefH: 28f);
        }
    }

    private void RefreshAutoSaveTab(Manifest manifest)
    {
        if (_ui == null) return;
        Transform content = _ui.AutoSaveScroll.Content;
        UiKit.ClearChildren(content);

        // NAS Status Card
        var nasCard = CreateSectionCard(content, "Integração Nivalis Auto Save");
        UiKit.CreateText("NasStatus", nasCard.transform, _runtime.NasBridge.StatusSummary, 13f,
            _runtime.NasBridge.IsInstalled ? _theme.Good : _theme.TextSecondary, wrap: true);

        // Target Profile Card (chunked into rows of 4 buttons max)
        var targetCard = CreateSectionCard(content, "Perfil de Destino dos AutoSaves");
        var targetButtons = new List<(string Name, string Label, bool Active, Action OnClick)>();
        bool followActive = string.IsNullOrWhiteSpace(manifest.AutoSaveTargetProfileId);
        targetButtons.Add(("FollowActive", followActive ? "[x] Seguir Perfil Ativo" : "[ ] Seguir Perfil Ativo", followActive, () =>
        {
            Manifest m = _runtime.GetManifest();
            m.AutoSaveTargetProfileId = null;
            _runtime.SaveManifest(m);
        }));
        foreach (ProfileMetadata prof in _runtime.Repository.ListProfiles())
        {
            string pId = prof.Id;
            bool isTarget = string.Equals(manifest.AutoSaveTargetProfileId, pId, StringComparison.OrdinalIgnoreCase);
            targetButtons.Add(($"Target_{pId}", isTarget ? $"[x] {prof.DisplayName}" : prof.DisplayName, isTarget, () =>
            {
                Manifest m = _runtime.GetManifest();
                m.AutoSaveTargetProfileId = pId;
                _runtime.SaveManifest(m);
            }));
        }

        for (int i = 0; i < targetButtons.Count; i += 4)
        {
            var row = CreateHorizontalRow(targetCard.transform);
            for (int j = i; j < Math.Min(i + 4, targetButtons.Count); j++)
            {
                var item = targetButtons[j];
                UiKit.CreateButton(item.Name, row.transform, item.Label,
                    item.Active ? _theme.AccentDim : _theme.BgButton, _theme.TextPrimary, 12f, item.OnClick);
            }
        }

        // Custom Directory + Steam Cloud Toggle
        var dirCard = CreateSectionCard(content, "Armazenamento e Compatibilidade Steam Cloud (Opcional)");
        UiKit.CreateText("CloudNote", dirCard.transform,
            "Desative o Steam Cloud Mirror se usar versão offline/non-Steam ou quiser isolar os backups fora da pasta de saves do jogo. Reinicie o jogo após alterar este modo.",
            12f, _theme.TextMuted, wrap: true);
        var cloudRow = CreateHorizontalRow(dirCard.transform);
        bool cloudOn = _config.SteamCloudCompatibleMirror.Value;
        var cloudBtn = UiKit.CreateButton("CloudToggle", cloudRow.transform,
            cloudOn ? "Steam Cloud Mirror: ON (Saves na pasta do jogo)" : "Steam Cloud Mirror: OFF (Offline / Isolado)",
            cloudOn ? _theme.Warning : _theme.Good,
            new Color(0.06f, 0.08f, 0.09f, 1f), 12f, () =>
            {
                _config.SteamCloudCompatibleMirror.Value = !_config.SteamCloudCompatibleMirror.Value;
                ShowToast("Modo Steam Cloud alterado. Reinicie o jogo para aplicar novo diretório base.");
                _dirty = true;
            });
        UiKit.SetLayoutSize(cloudBtn.gameObject, minW: 390f, prefW: 390f, minH: 32f, prefH: 32f);

        var dirInput = UiKit.CreateInputField("CustomAutoDir", dirCard.transform, _config.AutoSaveCustomDirectory.Value,
            "Pasta custom de autosaves (vazio = pasta do perfil)", _theme);
        UiKit.SetLayoutSize(dirInput.gameObject, minH: 34f, prefH: 34f);
        var dirBtns = CreateHorizontalRow(dirCard.transform);
        UiKit.CreateButton("ApplyDir", dirBtns.transform, "Aplicar Pasta Custom", _theme.AccentDim, _theme.TextPrimary, 12f, () =>
        {
            string val = dirInput.text?.Trim() ?? "";
            try
            {
                if (!string.IsNullOrWhiteSpace(val))
                {
                    Directory.CreateDirectory(val);
                    string probe = Path.Combine(val, ".nsm_write_test");
                    File.WriteAllText(probe, "ok");
                    File.Delete(probe);
                }
                _config.AutoSaveCustomDirectory.Value = val;
                Manifest m = _runtime.GetManifest();
                m.AutoSaveCustomDirectory = val;
                _runtime.SaveManifest(m);
                _runtime.InitializeStorageAndServices();
                ShowToast(string.IsNullOrWhiteSpace(val) ? "Pasta de autosaves voltou ao padrão do perfil." : $"Pasta de autosaves salva: {val}");
            }
            catch (Exception ex)
            {
                ShowToast($"Pasta inválida/sem escrita: {ex.Message}");
            }
        });

        // Sync Scope & Slots
        var syncCard = CreateSectionCard(content, "Sincronização Simultânea e Retenção de Slots");
        var scopeRow = CreateHorizontalRow(syncCard.transform);
        foreach (SyncScope sc in new[] { SyncScope.ManualOnly, SyncScope.AutoSaveOnly, SyncScope.Both })
        {
            SyncScope cap = sc;
            bool selected = manifest.SyncScope == cap;
            string lbl = cap switch
            {
                SyncScope.ManualOnly => "Só Manuais",
                SyncScope.AutoSaveOnly => "Só AutoSaves",
                _ => "Ambos"
            };
            UiKit.CreateButton($"Scope_{cap}", scopeRow.transform, selected ? $"[x] {lbl}" : lbl,
                selected ? _theme.AccentDim : _theme.BgButton, _theme.TextPrimary, 12f, () =>
                {
                    Manifest m = _runtime.GetManifest();
                    m.SyncScope = cap;
                    _runtime.SaveManifest(m);
                });
        }

        var optRow = CreateHorizontalRow(syncCard.transform);
        UiKit.CreateButton("SlotDec", optRow.transform, "- Slot", _theme.BgButton, _theme.TextPrimary, 12f, () =>
        {
            _config.MaxAutoSaveSlotsPerProfile.Value = Math.Max(1, _config.MaxAutoSaveSlotsPerProfile.Value - 1);
            _runtime.RefreshSettingsFromConfig();
        });
        var slotVal = UiKit.CreateText("SlotVal", optRow.transform, $"Máx autosaves/perfil: {_config.MaxAutoSaveSlotsPerProfile.Value}", 13f, _theme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
        UiKit.SetLayoutSize(slotVal.gameObject, minW: 205f, prefW: 205f);
        UiKit.CreateButton("SlotInc", optRow.transform, "+ Slot", _theme.BgButton, _theme.TextPrimary, 12f, () =>
        {
            _config.MaxAutoSaveSlotsPerProfile.Value = Math.Min(20, _config.MaxAutoSaveSlotsPerProfile.Value + 1);
            _runtime.RefreshSettingsFromConfig();
        });

        UiKit.CreateButton("MirrorToggle", optRow.transform,
            $"Espelhar na LoadUI: {(_config.MirrorAutoSavesToGameRoot.Value ? "ON" : "OFF")}",
            _config.MirrorAutoSavesToGameRoot.Value ? _theme.AccentDim : _theme.BgButton, _theme.TextPrimary, 12f, () =>
            {
                _config.MirrorAutoSavesToGameRoot.Value = !_config.MirrorAutoSavesToGameRoot.Value;
                _runtime.RefreshSettingsFromConfig();
            });

        var autoContentRt = content.TryCast<RectTransform>();
        if (autoContentRt != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(autoContentRt);
    }

    private void RefreshTriggersTab()
    {
        if (_ui == null) return;
        Transform content = _ui.TriggersScroll.Content;
        UiKit.ClearChildren(content);

        // 1. Quests
        var qCard = CreateSectionCard(content, "1. Completar Quests");
        var qRow = CreateHorizontalRow(qCard.transform);
        CreateToggleButton(qRow.transform, _config.QuestTriggerEnabled.Value, () =>
        {
            _config.QuestTriggerEnabled.Value = !_config.QuestTriggerEnabled.Value;
            _runtime.RefreshSettingsFromConfig();
        });
        CreateStepper(qRow.transform, $"Cooldown: {_config.QuestCooldownSeconds.Value}s",
            () => { _config.QuestCooldownSeconds.Value = Math.Max(5, _config.QuestCooldownSeconds.Value - 5); _runtime.RefreshSettingsFromConfig(); },
            () => { _config.QuestCooldownSeconds.Value = Math.Min(600, _config.QuestCooldownSeconds.Value + 5); _runtime.RefreshSettingsFromConfig(); });

        // 2. Dialogues
        var dCard = CreateSectionCard(content, "2. Completar Conversas");
        var dRow = CreateHorizontalRow(dCard.transform);
        CreateToggleButton(dRow.transform, _config.DialogueTriggerEnabled.Value, () =>
        {
            _config.DialogueTriggerEnabled.Value = !_config.DialogueTriggerEnabled.Value;
            _runtime.RefreshSettingsFromConfig();
        });
        CreateStepper(dRow.transform, $"Cooldown: {_config.DialogueCooldownSeconds.Value}s",
            () => { _config.DialogueCooldownSeconds.Value = Math.Max(5, _config.DialogueCooldownSeconds.Value - 5); _runtime.RefreshSettingsFromConfig(); },
            () => { _config.DialogueCooldownSeconds.Value = Math.Min(600, _config.DialogueCooldownSeconds.Value + 5); _runtime.RefreshSettingsFromConfig(); });
        CreateStepper(dRow.transform, $"Duração mín: {_config.MinDialogueDurationSeconds.Value:0}s",
            () => { _config.MinDialogueDurationSeconds.Value = Math.Max(0, _config.MinDialogueDurationSeconds.Value - 5); _runtime.RefreshSettingsFromConfig(); },
            () => { _config.MinDialogueDurationSeconds.Value = Math.Min(120, _config.MinDialogueDurationSeconds.Value + 5); _runtime.RefreshSettingsFromConfig(); });

        // 3. Venue closing hours
        var vCard = CreateSectionCard(content, "3. Fim do Horário de Funcionamento de Venue");
        var vRow = CreateHorizontalRow(vCard.transform);
        CreateToggleButton(vRow.transform, _config.VenueCloseTriggerEnabled.Value, () =>
        {
            _config.VenueCloseTriggerEnabled.Value = !_config.VenueCloseTriggerEnabled.Value;
            _runtime.RefreshSettingsFromConfig();
        });
        UiKit.CreateButton("AllVenues", vRow.transform,
            _config.WatchAllPlayerVenues.Value ? "[x] Todas as minhas venues" : "[ ] Todas as minhas venues",
            _config.WatchAllPlayerVenues.Value ? _theme.AccentDim : _theme.BgButton, _theme.TextPrimary, 12f, () =>
            {
                _config.WatchAllPlayerVenues.Value = !_config.WatchAllPlayerVenues.Value;
                _runtime.RefreshSettingsFromConfig();
            });

        var currentWatched = _config.BuildTriggerSettings().WatchedVenues;
        var playerVenues = _runtime.TriggerCoordinator.GetPlayerVenues();
        if (playerVenues.Count == 0)
        {
            var venueHintRow = CreateHorizontalRow(vCard.transform);
            UiKit.CreateText("VenuesHint", venueHintRow.transform,
                $"Venues salvas na config: {_config.WatchedVenuesCsv.Value} (carregue um save para ver a lista dinâmica).",
                11f, _theme.TextMuted, wrap: true);
        }
        else
        {
            for (int i = 0; i < playerVenues.Count; i += 4)
            {
                var venueListRow = CreateHorizontalRow(vCard.transform);
                for (int j = i; j < Math.Min(i + 4, playerVenues.Count); j++)
                {
                    var v = playerVenues[j];
                    string vName = v.Name;
                    bool active = currentWatched.Contains(vName) || (v.IsStartingVenue && currentWatched.Contains("Ramen Noir"));
                    UiKit.CreateButton($"V_{v.Id}", venueListRow.transform, active ? $"[x] {vName}" : vName,
                        active ? _theme.AccentDim : _theme.BgButton, _theme.TextPrimary, 12f, () =>
                        {
                            var set = _config.BuildTriggerSettings().WatchedVenues;
                            if (set.Contains(vName)) set.Remove(vName);
                            else set.Add(vName);
                            _config.SetWatchedVenues(set);
                            _runtime.RefreshSettingsFromConfig();
                        });
                }
            }
        }

        // 4. Region changed
        var rCard = CreateSectionCard(content, "4. Mudar de Região");
        var rRow = CreateHorizontalRow(rCard.transform);
        CreateToggleButton(rRow.transform, _config.RegionTriggerEnabled.Value, () =>
        {
            _config.RegionTriggerEnabled.Value = !_config.RegionTriggerEnabled.Value;
            _runtime.RefreshSettingsFromConfig();
        });
        foreach (RegionTriggerTiming mode in new[] { RegionTriggerTiming.Auto, RegionTriggerTiming.BeforeTravel, RegionTriggerTiming.AfterArrival, RegionTriggerTiming.Both })
        {
            RegionTriggerTiming cap = mode;
            bool sel = _config.RegionTriggerMode.Value == cap;
            string label = cap switch
            {
                RegionTriggerTiming.Auto => "Auto",
                RegionTriggerTiming.BeforeTravel => "Antes",
                RegionTriggerTiming.AfterArrival => "Depois",
                _ => "Ambos"
            };
            UiKit.CreateButton($"Reg_{cap}", rRow.transform, sel ? $"[x] {label}" : label,
                sel ? _theme.AccentDim : _theme.BgButton, _theme.TextPrimary, 12f, () =>
                {
                    _config.RegionTriggerMode.Value = cap;
                    _runtime.RefreshSettingsFromConfig();
                });
        }
        RegionTriggerTiming effective = TriggerPolicy.ResolveEffectiveRegionTiming(_config.BuildTriggerSettings(), _runtime.NasBridge.SaveBeforeTravel);
        UiKit.CreateText("RegHint", rCard.transform,
            $"Modo efetivo: {effective} (NivalisAutoSave.SaveBeforeTravel = {(_runtime.NasBridge.SaveBeforeTravel ? "ON" : "OFF")})",
            11f, _theme.TextMuted);

        var trigContentRt = content.TryCast<RectTransform>();
        if (trigContentRt != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(trigContentRt);
    }

    private GameObject CreateSectionCard(Transform parent, string title)
    {
        var card = UiKit.CreateRoundedPanel($"Card_{title}", parent, _theme.BgCard, 7);
        var layout = card.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 10, 10);
        layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        UiKit.CreateText("Title", card.transform, title, 14f, _theme.Accent, FontStyles.Bold);
        return card;
    }

    private static GameObject CreateHorizontalRow(Transform parent)
    {
        var row = new GameObject("Row");
        row.transform.SetParent(parent, false);
        var h = row.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 8f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        UiKit.SetLayoutSize(row, minH: 30f, prefH: 30f);
        return row;
    }

    private void CreateToggleButton(Transform parent, bool enabled, Action onClick)
    {
        var btn = UiKit.CreateButton("Toggle", parent, enabled ? "ON" : "OFF",
            enabled ? _theme.Good : _theme.BgButton,
            enabled ? new Color(0.05f, 0.08f, 0.06f, 1f) : _theme.TextMuted,
            12f, onClick);
        UiKit.SetLayoutSize(btn.gameObject, minW: 58f, prefW: 58f);
    }

    private void CreateStepper(Transform parent, string label, Action onMinus, Action onPlus)
    {
        var minus = UiKit.CreateButton("Minus", parent, "-", _theme.BgButton, _theme.TextPrimary, 12f, onMinus);
        UiKit.SetLayoutSize(minus.gameObject, minW: 28f, prefW: 28f);
        var txt = UiKit.CreateText("Val", parent, label, 12f, _theme.TextSecondary, FontStyles.Normal, TextAlignmentOptions.Center);
        UiKit.SetLayoutSize(txt.gameObject, minW: 112f, prefW: 112f);
        var plus = UiKit.CreateButton("Plus", parent, "+", _theme.BgButton, _theme.TextPrimary, 12f, onPlus);
        UiKit.SetLayoutSize(plus.gameObject, minW: 28f, prefW: 28f);
    }

    private VerticalLayoutGroup EnsureModalLayout()
    {
        var v = _ui!.ModalBox.GetComponent<VerticalLayoutGroup>() ?? _ui.ModalBox.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(20, 20, 18, 18);
        v.spacing = 10f;
        v.childAlignment = TextAnchor.UpperLeft;
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        return v;
    }

    private GameObject CreateModalButtonRow()
    {
        var row = new GameObject("ModalButtons");
        row.transform.SetParent(_ui!.ModalBox, false);
        var h = row.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 8f;
        h.childAlignment = TextAnchor.MiddleRight;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        UiKit.SetLayoutSize(row, minH: 34f, prefH: 34f);
        return row;
    }

    private void SetButtonColors(Button btn, Color bg, bool isActive = true)
    {
        var img = btn.GetComponent<Image>();
        if (img != null) img.color = bg;
        var lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
        if (lbl != null) lbl.color = isActive ? _theme.TextPrimary : _theme.TextSecondary;
    }

    private Sprite? GetCachedThumb(string pngPath)
    {
        if (_thumbCache.TryGetValue(pngPath, out Sprite? cached) && cached != null)
            return cached;

        Sprite? loaded = UiKit.LoadPngThumbnail(pngPath);
        if (loaded != null) _thumbCache[pngPath] = loaded;
        return loaded;
    }

    private void EnsureBuilt()
    {
        if (_ui != null) return;
        _ui = SaveManagerPanelBuilder.Build(_driverTransform, _theme, this);
        _ui.Window.anchoredPosition = new Vector2(_state.WindowX, _state.WindowY);
    }

    private void HandleWindowDrag()
    {
        if (_ui == null || Mouse.current == null) return;
        Vector2 mouse = Mouse.current.position.ReadValue();

        if (Mouse.current.leftButton.wasPressedThisFrame &&
            RectTransformUtility.RectangleContainsScreenPoint(_ui.Header, mouse, null))
        {
            _dragging = true;
            _dragStartMouse = mouse;
            _dragStartWinPos = _ui.Window.anchoredPosition;
        }
        else if (_dragging && Mouse.current.leftButton.isPressed)
        {
            Vector2 delta = mouse - _dragStartMouse;
            _ui.Window.anchoredPosition = _dragStartWinPos + delta;
        }
        else if (_dragging)
        {
            _dragging = false;
            _state.WindowX = _ui.Window.anchoredPosition.x;
            _state.WindowY = _ui.Window.anchoredPosition.y;
            SaveUiState();
        }
    }

    private void HandleMouseWheelScroll()
    {
        if (_ui == null || Mouse.current == null) return;
        float scrollY = Mouse.current.scroll.ReadValue().y;
        if (Mathf.Abs(scrollY) < 0.01f) return;

        Vector2 mouse = Mouse.current.position.ReadValue();
        ScrollViewWidgets? target = null;
        if (_state.ActiveTab == 0)
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(_ui.ProfileListScroll.Viewport, mouse, null))
                target = _ui.ProfileListScroll;
            else if (RectTransformUtility.RectangleContainsScreenPoint(_ui.SaveListScroll.Viewport, mouse, null))
                target = _ui.SaveListScroll;
        }
        else if (_state.ActiveTab == 1 && RectTransformUtility.RectangleContainsScreenPoint(_ui.AutoSaveScroll.Viewport, mouse, null))
            target = _ui.AutoSaveScroll;
        else if (_state.ActiveTab == 2 && RectTransformUtility.RectangleContainsScreenPoint(_ui.TriggersScroll.Viewport, mouse, null))
            target = _ui.TriggersScroll;

        if (target == null) return;
        float delta = scrollY > 0 ? 0.08f : -0.08f;
        target.Scroll.verticalNormalizedPosition = Mathf.Clamp01(target.Scroll.verticalNormalizedPosition + delta);
    }

    private static bool WasKeyPressedThisFrame(KeyCode key)
    {
        try
        {
            var kb = Keyboard.current;
            if (kb == null) return false;
            return key switch
            {
                KeyCode.F1 => kb.f1Key.wasPressedThisFrame,
                KeyCode.F2 => kb.f2Key.wasPressedThisFrame,
                KeyCode.F3 => kb.f3Key.wasPressedThisFrame,
                KeyCode.F4 => kb.f4Key.wasPressedThisFrame,
                KeyCode.F5 => kb.f5Key.wasPressedThisFrame,
                KeyCode.F6 => kb.f6Key.wasPressedThisFrame,
                KeyCode.F7 => kb.f7Key.wasPressedThisFrame,
                KeyCode.F8 => kb.f8Key.wasPressedThisFrame,
                KeyCode.F9 => kb.f9Key.wasPressedThisFrame,
                KeyCode.F10 => kb.f10Key.wasPressedThisFrame,
                KeyCode.F11 => kb.f11Key.wasPressedThisFrame,
                KeyCode.F12 => kb.f12Key.wasPressedThisFrame,
                KeyCode.Escape => kb.escapeKey.wasPressedThisFrame,
                _ => false
            };
        }
        catch { return false; }
    }

    private void LoadUiState()
    {
        try
        {
            if (!File.Exists(_uiStatePath)) return;
            var loaded = JsonSerializer.Deserialize<SaveManagerUiState>(File.ReadAllText(_uiStatePath));
            if (loaded != null) _state = loaded;
        }
        catch { }
    }

    private void SaveUiState()
    {
        try
        {
            string json = JsonSerializer.Serialize(_state, ManifestStore.JsonOptions);
            AtomicFileOps.WriteAllTextAtomic(_uiStatePath, json);
        }
        catch { }
    }

    public void Dispose()
    {
        try
        {
            if (_pausedByUs) Time.timeScale = _prevTimeScale > 0f ? _prevTimeScale : 1f;
            if (_ui != null && _ui.RootCanvas != null)
                UnityEngine.Object.Destroy(_ui.RootCanvas);
        }
        catch { }
    }
}
