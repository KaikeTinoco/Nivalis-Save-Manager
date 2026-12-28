using BepInEx;
using BepInEx.Logging;
using Nivalis;
using Nivalis.GhostSystem.CustomerLoop;
using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Services;
using NivalisSaveManager.Core.Storage;
using NivalisSaveManager.Plugin.Config;
using NivalisSaveManager.Plugin.Integrations;
using UnityEngine;

namespace NivalisSaveManager.Plugin.Runtime;

public sealed class SaveManagerRuntime
{
    public static SaveManagerRuntime? Instance { get; private set; }

    private readonly ManualLogSource _log;
    private readonly SaveManagerConfig _config;
    private readonly NivalisAutoSaveBridge _nasBridge;
    private readonly ManifestStore _manifestStore = new();

    private StoragePaths _paths = null!;
    private ProfileRepository _repository = null!;
    private AtomicDeltaSyncEngine _syncEngine = null!;
    private SimultaneousSyncCoordinator _syncCoordinator = null!;
    private AutoSaveRouter _router = null!;
    private TriggerPolicy _triggerPolicy = null!;
    private TriggerCoordinator _triggerCoordinator = null!;

    private bool _internalTriggerSaveInFlight;
    private TriggerKind? _activeTriggerKind;
    private string? _activeTriggerContext;

    public ManualLogSource Log => _log;
    public SaveManagerConfig Config => _config;
    public NivalisAutoSaveBridge NasBridge => _nasBridge;
    public StoragePaths Paths => _paths;
    public ProfileRepository Repository => _repository;
    public AtomicDeltaSyncEngine SyncEngine => _syncEngine;
    public SimultaneousSyncCoordinator SyncCoordinator => _syncCoordinator;
    public AutoSaveRouter Router => _router;
    public TriggerPolicy TriggerPolicy => _triggerPolicy;
    public TriggerCoordinator TriggerCoordinator => _triggerCoordinator;

    public bool IsInternalTriggerSaveInFlight => _internalTriggerSaveInFlight;
    public TriggerKind? ActiveTriggerKind => _activeTriggerKind;
    public string? ActiveTriggerContext => _activeTriggerContext;

    public event Action<string>? OnToast;
    public event Action? OnStateChanged;
    public event Action<SyncSwitchResult>? OnProfileSwitchedInGame;

    public SaveManagerRuntime(ManualLogSource log, SaveManagerConfig config, NivalisAutoSaveBridge nasBridge)
    {
        _log = log;
        _config = config;
        _nasBridge = nasBridge;
        Instance = this;

        InitializeStorageAndServices();
    }

    public void InitializeStorageAndServices()
    {
        string gameSaveRoot = Application.persistentDataPath;
        bool cloudMirror = _config.SteamCloudCompatibleMirror.Value;
        string customRepo = _config.CustomRepositoryPath.Value?.Trim() ?? string.Empty;

        string repoRoot = !string.IsNullOrWhiteSpace(customRepo)
            ? customRepo
            : cloudMirror
                ? Path.Combine(gameSaveRoot, "NivalisSaveManager")
                : Path.Combine(BepInEx.Paths.BepInExRootPath, "NivalisSaveManagerData");

        string? customAutoDir = string.IsNullOrWhiteSpace(_config.AutoSaveCustomDirectory.Value)
            ? null
            : _config.AutoSaveCustomDirectory.Value.Trim();

        bool mirrorAuto = string.IsNullOrWhiteSpace(customAutoDir) || _config.MirrorAutoSavesToGameRoot.Value;

        _paths = new StoragePaths(gameSaveRoot, repoRoot, customAutoDir, cloudMirror, mirrorAuto);
        _repository = new ProfileRepository(_paths, _manifestStore);
        Manifest manifest = _repository.EnsureInitialized();

        // Sync custom autosave dir from manifest if user edited via UI previously
        if (string.IsNullOrWhiteSpace(customAutoDir) && !string.IsNullOrWhiteSpace(manifest.AutoSaveCustomDirectory))
        {
            customAutoDir = manifest.AutoSaveCustomDirectory;
            _paths = new StoragePaths(gameSaveRoot, repoRoot, customAutoDir, cloudMirror, _config.MirrorAutoSavesToGameRoot.Value);
            _repository = new ProfileRepository(_paths, _manifestStore);
        }

        _syncEngine = new AtomicDeltaSyncEngine(_paths, _manifestStore, _repository, _config.MaxPreSwitchBackups.Value);
        _syncCoordinator = new SimultaneousSyncCoordinator(_paths, _manifestStore, _repository);
        _router = new AutoSaveRouter(_paths, _manifestStore, _repository, _syncCoordinator, _config.BuildRoutingSettings());
        _triggerPolicy = new TriggerPolicy(_config.BuildTriggerSettings());
        _triggerCoordinator = new TriggerCoordinator(_log, this, _triggerPolicy, _nasBridge);

        _log.LogInfo($"SaveManager initialized. Mode={(cloudMirror ? "SteamCloudMirror" : "OfflineIsolated")}, Repo='{repoRoot}', AutoSaveDir='{customAutoDir ?? "<profile>/autosaves"}'.");
        OnStateChanged?.Invoke();
    }

    public Manifest GetManifest() => _manifestStore.LoadOrCreate(_paths.ManifestPath);

    public void SaveManifest(Manifest manifest)
    {
        _manifestStore.Save(_paths.ManifestPath, manifest);
        OnStateChanged?.Invoke();
    }

    public void RefreshSettingsFromConfig()
    {
        _router.UpdateRoutingSettings(_config.BuildRoutingSettings());
        _triggerPolicy.UpdateSettings(_config.BuildTriggerSettings());
        _nasBridge.Refresh();
        OnStateChanged?.Invoke();
    }

    public bool IsInGameplaySession()
    {
        try
        {
            if (!VenueManager.InstanceNotNull() || !PlayerInputManager.InstanceNotNull() || IsTitleMenuActive())
                return false;

            var vm = VenueManager._instance;
            return vm != null && vm.RuntimeVenueDataIsInitialized;
        }
        catch
        {
            return false;
        }
    }

    private static readonly List<MainMenuUI> _knownTitleMenus = new();

    public static void RegisterMainMenu(MainMenuUI? menu)
    {
        if (menu == null) return;
        _knownTitleMenus.RemoveAll(m => m == null);
        if (menu.title && !_knownTitleMenus.Contains(menu))
            _knownTitleMenus.Add(menu);
    }

    public static bool IsTitleMenuActive()
    {
        try
        {
            for (int i = _knownTitleMenus.Count - 1; i >= 0; i--)
            {
                var m = _knownTitleMenus[i];
                if (m == null)
                {
                    _knownTitleMenus.RemoveAt(i);
                    continue;
                }
                if (m.title && m.gameObject != null && m.gameObject.activeInHierarchy)
                    return true;
            }
        }
        catch { }
        return false;
    }

    public bool CanSaveNow()
    {
        try
        {
            if (!SerializationManager.InstanceNotNull())
                return false;

            var sm = SerializationManager._instance;
            if (sm == null || sm.IsInitializing)
                return false;

            if (!PlayerInputManager.InstanceNotNull())
                return false;

            var input = PlayerInputManager._instance;
            if (input == null)
                return false;

            if (input.PreventSaving != null && input.PreventSaving.Value)
                return false;

            if (input.IsOpeningPauseMenuDisabled)
                return false;

            if (TravelManager.InstanceNotNull())
            {
                var travel = TravelManager._instance;
                if (travel != null && travel.IsPlayerTravelling)
                    return false;
            }

            var loading = LoadingScreenUI.Instance;
            if (loading != null && loading.gameObject != null && loading.gameObject.activeInHierarchy)
                return false;

            if (IsTitleMenuActive())
                return false;

            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool TriggerSaveNow(string saveName, bool isAutoSave, TriggerKind? triggerKind = null, string? triggerContext = null)
    {
        try
        {
            if (!SerializationManager.InstanceNotNull())
                return false;

            var sm = SerializationManager._instance;
            if (sm == null)
                return false;

            bool prevFlag = _internalTriggerSaveInFlight;
            TriggerKind? prevKind = _activeTriggerKind;
            string? prevCtx = _activeTriggerContext;

            if (triggerKind.HasValue)
            {
                _internalTriggerSaveInFlight = true;
                _activeTriggerKind = triggerKind;
                _activeTriggerContext = triggerContext;
            }

            try
            {
                return sm.Save(saveName, isAutoSave);
            }
            finally
            {
                _internalTriggerSaveInFlight = prevFlag;
                _activeTriggerKind = prevKind;
                _activeTriggerContext = prevCtx;
            }
        }
        catch (Exception ex)
        {
            _log.LogError($"TriggerSaveNow('{saveName}') failed: {ex.Message}");
            return false;
        }
    }

    public ProfileMetadata? CreateForkFromCurrentMoment(string displayName, bool activateImmediately)
    {
        if (!CanSaveNow())
        {
            EmitToast("Save Manager: Não é possível salvar neste momento (lock ativo).");
            return null;
        }

        try
        {
            string forkSaveName = $"save_fork_{DateTime.UtcNow:yyyyMMdd_HHmmss}";
            bool saved = TriggerSaveNow(forkSaveName, isAutoSave: false);
            if (!saved)
            {
                EmitToast("Save Manager: Falha ao criar save para o fork.");
                return null;
            }

            Manifest manifest = GetManifest();
            ProfileMetadata forked = _repository.ForkFromSave(manifest.ActiveProfileId, forkSaveName, displayName, "Forked from live gameplay");

            if (activateImmediately)
            {
                // Flush current session safely and switch active pointer WITHOUT reloading scene
                _syncEngine.SwitchActiveProfile(forked.Id);
                EmitToast($"Fork '{forked.DisplayName}' criado e ativado!");
            }
            else
            {
                EmitToast($"Fork '{forked.DisplayName}' criado!");
            }

            OnStateChanged?.Invoke();
            return forked;
        }
        catch (Exception ex)
        {
            _log.LogError($"CreateForkFromCurrentMoment failed: {ex.Message}");
            EmitToast($"Save Manager: Erro no fork ({ex.Message})");
            return null;
        }
    }

    public SyncSwitchResult? SwitchProfile(string targetProfileId, bool promptIfInGame = true)
    {
        try
        {
            SyncSwitchResult result = _syncEngine.SwitchActiveProfile(targetProfileId);
            ProfileMetadata? target = _repository.GetProfile(targetProfileId);
            EmitToast($"Perfil ativo: {target?.DisplayName ?? targetProfileId}");
            OnStateChanged?.Invoke();

            if (promptIfInGame && IsInGameplaySession() && !string.Equals(result.PreviousProfileId, result.NewProfileId, StringComparison.OrdinalIgnoreCase))
            {
                OnProfileSwitchedInGame?.Invoke(result);
            }

            return result;
        }
        catch (Exception ex)
        {
            _log.LogError($"SwitchProfile('{targetProfileId}') failed: {ex.Message}");
            EmitToast($"Erro ao trocar perfil: {ex.Message}");
            return null;
        }
    }

    public bool LoadProfileSave(string profileId, string saveName)
    {
        try
        {
            if (!SerializationManager.InstanceNotNull())
                return false;

            var sm = SerializationManager._instance;
            if (sm == null)
                return false;

            Manifest manifest = GetManifest();
            if (!string.Equals(manifest.ActiveProfileId, profileId, StringComparison.OrdinalIgnoreCase))
            {
                _syncEngine.SwitchActiveProfile(profileId);
            }

            if (!_syncEngine.StageSaveToGameRoot(profileId, saveName))
            {
                EmitToast($"Save '{saveName}' não encontrado.");
                return false;
            }

            sm.Load(saveName);
            OnStateChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            _log.LogError($"LoadProfileSave('{profileId}', '{saveName}') failed: {ex.Message}");
            EmitToast($"Erro ao carregar save: {ex.Message}");
            return false;
        }
    }

    public void HydrateMissingHeadersForProfile(string profileId)
    {
        try
        {
            ProfileMetadata? meta = _repository.GetProfile(profileId);
            if (meta == null) return;

            bool changed = false;
            Manifest manifest = GetManifest();
            if (!string.Equals(manifest.ActiveProfileId, profileId, StringComparison.OrdinalIgnoreCase))
                return;

            foreach (var entry in meta.Saves.Values)
            {
                if (entry.Header != null) continue;
                var summary = SaveHeaderReader.TryRead(entry.SaveName, _log);
                if (summary != null)
                {
                    entry.Header = summary;
                    changed = true;
                }
            }

            if (changed)
            {
                _repository.SaveProfileMetadata(meta);
                OnStateChanged?.Invoke();
            }
        }
        catch { }
    }

    public void EmitToast(string message)
    {
        _log.LogInfo(message);
        if (_config.ShowToastNotifications.Value)
            OnToast?.Invoke(message);
    }

    public void NotifyStateChanged() => OnStateChanged?.Invoke();

    public void Tick()
    {
        _triggerCoordinator.Tick();
    }

    public void Dispose()
    {
        try
        {
            _syncEngine.FlushActiveProfileToRepository();
        }
        catch { }
    }
}
