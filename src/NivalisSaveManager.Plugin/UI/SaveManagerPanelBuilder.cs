using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NivalisSaveManager.Plugin.UI;

public sealed class SaveManagerPanelWidgets
{
    public GameObject RootCanvas { get; init; } = null!;
    public GameObject Backdrop { get; init; } = null!;
    public RectTransform Window { get; init; } = null!;
    public RectTransform Header { get; init; } = null!;
    public TextMeshProUGUI HeaderBadge { get; init; } = null!;
    public TextMeshProUGUI FooterStatus { get; init; } = null!;
    public Button ThemeButton { get; init; } = null!;

    public Button TabProfilesBtn { get; init; } = null!;
    public Button TabAutoSaveBtn { get; init; } = null!;
    public Button TabTriggersBtn { get; init; } = null!;

    public GameObject TabProfilesRoot { get; init; } = null!;
    public GameObject TabAutoSaveRoot { get; init; } = null!;
    public GameObject TabTriggersRoot { get; init; } = null!;

    // Profiles tab
    public ScrollViewWidgets ProfileListScroll { get; init; } = null!;
    public ScrollViewWidgets SaveListScroll { get; init; } = null!;
    public TextMeshProUGUI SelectedProfileTitle { get; init; } = null!;
    public TextMeshProUGUI SelectedProfileOrigin { get; init; } = null!;
    public Button ActivateProfileBtn { get; init; } = null!;
    public Button SaveNowBtn { get; init; } = null!;
    public Button ForkCurrentBtn { get; init; } = null!;
    public Button RenameProfileBtn { get; init; } = null!;
    public Button DeleteProfileBtn { get; init; } = null!;
    public Button FilterAllBtn { get; init; } = null!;
    public Button FilterManualBtn { get; init; } = null!;
    public Button FilterAutoBtn { get; init; } = null!;

    // AutoSave tab
    public ScrollViewWidgets AutoSaveScroll { get; init; } = null!;

    // Triggers tab
    public ScrollViewWidgets TriggersScroll { get; init; } = null!;

    // Modal overlay
    public GameObject ModalOverlay { get; init; } = null!;
    public RectTransform ModalBox { get; init; } = null!;

    // Toast overlay (outside backdrop so it shows while panel is closed)
    public GameObject ToastPanel { get; init; } = null!;
    public TextMeshProUGUI ToastText { get; init; } = null!;
}

public static class SaveManagerPanelBuilder
{
    public static SaveManagerPanelWidgets Build(Transform driverParent, SaveManagerTheme theme, SaveManagerPanelController controller)
    {
        var canvasGo = new GameObject("NivalisSaveManagerCanvas");
        canvasGo.transform.SetParent(driverParent, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32100;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        // Toast notification (always mounted, shown briefly on autosave/actions)
        var toastPanel = UiKit.CreateRoundedPanel("Toast", canvasGo.transform, new Color(0.08f, 0.11f, 0.14f, 0.94f), 6);
        var toastRt = toastPanel.GetComponent<RectTransform>();
        toastRt.anchorMin = new Vector2(1f, 1f);
        toastRt.anchorMax = new Vector2(1f, 1f);
        toastRt.pivot = new Vector2(1f, 1f);
        toastRt.anchoredPosition = new Vector2(-24f, -24f);
        toastRt.sizeDelta = new Vector2(440f, 44f);
        var toastText = UiKit.CreateText("ToastText", toastPanel.transform, "", 14f, theme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, wrap: true);
        UiKit.Stretch(toastText.rectTransform, 14f, 14f, 4f, 4f);
        toastPanel.SetActive(false);

        // Backdrop
        var backdrop = UiKit.CreateFlatPanel("Backdrop", canvasGo.transform, theme.BgBackdrop);
        UiKit.Stretch(backdrop.GetComponent<RectTransform>());
        backdrop.SetActive(false);

        // Main window
        var windowGo = UiKit.CreateRoundedPanel("Window", backdrop.transform, theme.BgWindow, 10);
        var winRt = windowGo.GetComponent<RectTransform>();
        winRt.anchorMin = new Vector2(0.5f, 0.5f);
        winRt.anchorMax = new Vector2(0.5f, 0.5f);
        winRt.pivot = new Vector2(0.5f, 0.5f);
        winRt.sizeDelta = new Vector2(1180f, 740f);
        winRt.anchoredPosition = Vector2.zero;

        var winOutline = windowGo.AddComponent<Outline>();
        winOutline.effectColor = theme.Border;
        winOutline.effectDistance = new Vector2(1.5f, -1.5f);

        // Header
        var headerGo = UiKit.CreateFlatPanel("Header", windowGo.transform, theme.BgHeader);
        var headerRt = headerGo.GetComponent<RectTransform>();
        headerRt.anchorMin = new Vector2(0f, 1f);
        headerRt.anchorMax = new Vector2(1f, 1f);
        headerRt.pivot = new Vector2(0.5f, 1f);
        headerRt.offsetMin = new Vector2(0f, -52f);
        headerRt.offsetMax = Vector2.zero;

        var hLayout = headerGo.AddComponent<HorizontalLayoutGroup>();
        hLayout.padding = new RectOffset(18, 12, 8, 8);
        hLayout.spacing = 10f;
        hLayout.childAlignment = TextAnchor.MiddleLeft;
        hLayout.childControlWidth = true;
        hLayout.childControlHeight = true;
        hLayout.childForceExpandWidth = false;
        hLayout.childForceExpandHeight = true;

        var title = UiKit.CreateText("Title", headerGo.transform, "NIVALIS SAVE MANAGER", 18f, theme.Accent, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        UiKit.SetLayoutSize(title.gameObject, minW: 260f, prefW: 260f);

        var badge = UiKit.CreateText("HeaderBadge", headerGo.transform, "", 13f, theme.TextSecondary, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        UiKit.SetLayoutSize(badge.gameObject, flexW: 1f);

        var themeBtn = UiKit.CreateButton("ThemeBtn", headerGo.transform, $"Tema: {theme.Name}", theme.BgButton, theme.TextPrimary, 12f, controller.CycleTheme);
        UiKit.SetLayoutSize(themeBtn.gameObject, minW: 120f, prefW: 120f);

        var closeBtn = UiKit.CreateButton("CloseBtn", headerGo.transform, "X", theme.BgButtonClose, Color.white, 14f, controller.Close);
        UiKit.SetLayoutSize(closeBtn.gameObject, minW: 36f, prefW: 36f);

        // Tabs bar
        var tabBar = UiKit.CreateFlatPanel("TabBar", windowGo.transform, theme.BgSurface);
        var tabBarRt = tabBar.GetComponent<RectTransform>();
        tabBarRt.anchorMin = new Vector2(0f, 1f);
        tabBarRt.anchorMax = new Vector2(1f, 1f);
        tabBarRt.pivot = new Vector2(0.5f, 1f);
        tabBarRt.offsetMin = new Vector2(0f, -94f);
        tabBarRt.offsetMax = new Vector2(0f, -52f);

        var tbLayout = tabBar.AddComponent<HorizontalLayoutGroup>();
        tbLayout.padding = new RectOffset(14, 14, 5, 5);
        tbLayout.spacing = 8f;
        tbLayout.childAlignment = TextAnchor.MiddleLeft;
        tbLayout.childControlWidth = true;
        tbLayout.childControlHeight = true;
        tbLayout.childForceExpandWidth = false;

        var tabProfilesBtn = UiKit.CreateButton("TabProfiles", tabBar.transform, "Perfis & Saves", theme.AccentDim, theme.TextPrimary, 13f, () => controller.SetTab(0));
        UiKit.SetLayoutSize(tabProfilesBtn.gameObject, minW: 150f, prefW: 150f);
        var tabAutoBtn = UiKit.CreateButton("TabAutoSave", tabBar.transform, "Auto Save & Roteamento", theme.BgButton, theme.TextSecondary, 13f, () => controller.SetTab(1));
        UiKit.SetLayoutSize(tabAutoBtn.gameObject, minW: 210f, prefW: 210f);
        var tabTriggersBtn = UiKit.CreateButton("TabTriggers", tabBar.transform, "Triggers", theme.BgButton, theme.TextSecondary, 13f, () => controller.SetTab(2));
        UiKit.SetLayoutSize(tabTriggersBtn.gameObject, minW: 160f, prefW: 160f);

        // Footer
        var footer = UiKit.CreateFlatPanel("Footer", windowGo.transform, theme.BgHeader);
        var footerRt = footer.GetComponent<RectTransform>();
        footerRt.anchorMin = new Vector2(0f, 0f);
        footerRt.anchorMax = new Vector2(1f, 0f);
        footerRt.pivot = new Vector2(0.5f, 0f);
        footerRt.offsetMin = Vector2.zero;
        footerRt.offsetMax = new Vector2(0f, 34f);
        var footerStatus = UiKit.CreateText("FooterStatus", footer.transform, "", 12f, theme.TextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        UiKit.Stretch(footerStatus.rectTransform, 14f, 14f, 2f, 2f);

        // Body container
        var body = new GameObject("Body");
        body.transform.SetParent(windowGo.transform, false);
        var bodyRt = body.AddComponent<RectTransform>();
        UiKit.Stretch(bodyRt, 12f, 12f, 102f, 40f);

        // TAB 1: Profiles & Saves
        var tabProfilesRoot = new GameObject("TabProfilesRoot");
        tabProfilesRoot.transform.SetParent(body.transform, false);
        UiKit.Stretch(tabProfilesRoot.AddComponent<RectTransform>());

        // Sidebar 32%
        var sidebar = UiKit.CreateRoundedPanel("Sidebar", tabProfilesRoot.transform, theme.BgSurface, 7);
        var sideRt = sidebar.GetComponent<RectTransform>();
        sideRt.anchorMin = new Vector2(0f, 0f);
        sideRt.anchorMax = new Vector2(0.32f, 1f);
        sideRt.offsetMin = Vector2.zero;
        sideRt.offsetMax = new Vector2(-6f, 0f);

        var sideTop = new GameObject("SidebarActions");
        sideTop.transform.SetParent(sidebar.transform, false);
        var stRt = sideTop.AddComponent<RectTransform>();
        stRt.anchorMin = new Vector2(0f, 1f);
        stRt.anchorMax = new Vector2(1f, 1f);
        stRt.pivot = new Vector2(0.5f, 1f);
        stRt.offsetMin = new Vector2(8f, -82f);
        stRt.offsetMax = new Vector2(-8f, -8f);
        var stLayout = sideTop.AddComponent<VerticalLayoutGroup>();
        stLayout.spacing = 6f;
        stLayout.childControlWidth = true;
        stLayout.childControlHeight = true;
        stLayout.childForceExpandWidth = true;
        stLayout.childForceExpandHeight = true;

        var newProfBtn = UiKit.CreateButton("NewProfileBtn", sideTop.transform, "+ Novo Perfil Vazio", theme.BgButton, theme.TextPrimary, 13f, controller.OpenNewProfileModal);
        UiKit.SetLayoutSize(newProfBtn.gameObject, minH: 32f, prefH: 32f);
        var forkLiveSideBtn = UiKit.CreateButton("ForkLiveSideBtn", sideTop.transform, "+ Fork do Ponto Atual", theme.AccentDim, theme.TextPrimary, 13f, controller.OpenForkCurrentModal);
        UiKit.SetLayoutSize(forkLiveSideBtn.gameObject, minH: 32f, prefH: 32f);

        var profScroll = UiKit.CreateScrollView("ProfileList", sidebar.transform, theme, spacing: 6f, pad: 8);
        UiKit.Stretch(profScroll.Root.GetComponent<RectTransform>(), 0f, 0f, 88f, 4f);

        // Main pane 68%
        var mainPane = UiKit.CreateRoundedPanel("MainPane", tabProfilesRoot.transform, theme.BgSurface, 7);
        var mainRt = mainPane.GetComponent<RectTransform>();
        mainRt.anchorMin = new Vector2(0.32f, 0f);
        mainRt.anchorMax = new Vector2(1f, 1f);
        mainRt.offsetMin = new Vector2(6f, 0f);
        mainRt.offsetMax = Vector2.zero;

        var mainHead = new GameObject("MainHeader");
        mainHead.transform.SetParent(mainPane.transform, false);
        var mhRt = mainHead.AddComponent<RectTransform>();
        mhRt.anchorMin = new Vector2(0f, 1f);
        mhRt.anchorMax = new Vector2(1f, 1f);
        mhRt.pivot = new Vector2(0.5f, 1f);
        mhRt.offsetMin = new Vector2(12f, -124f);
        mhRt.offsetMax = new Vector2(-12f, -10f);
        var mhLayout = mainHead.AddComponent<VerticalLayoutGroup>();
        mhLayout.spacing = 6f;
        mhLayout.childControlWidth = true;
        mhLayout.childControlHeight = true;
        mhLayout.childForceExpandWidth = true;
        mhLayout.childForceExpandHeight = false;

        var selTitle = UiKit.CreateText("SelectedTitle", mainHead.transform, "Perfil", 18f, theme.TextPrimary, FontStyles.Bold);
        UiKit.SetLayoutSize(selTitle.gameObject, minH: 24f, prefH: 24f);
        var selOrigin = UiKit.CreateText("SelectedOrigin", mainHead.transform, "", 12f, theme.TextMuted);
        UiKit.SetLayoutSize(selOrigin.gameObject, minH: 18f, prefH: 18f);

        var actionRow = new GameObject("ActionRow");
        actionRow.transform.SetParent(mainHead.transform, false);
        var arLayout = actionRow.AddComponent<HorizontalLayoutGroup>();
        arLayout.spacing = 6f;
        arLayout.childControlWidth = true;
        arLayout.childControlHeight = true;
        arLayout.childForceExpandWidth = false;
        UiKit.SetLayoutSize(actionRow, minH: 30f, prefH: 30f);

        var activateBtn = UiKit.CreateButton("ActivateBtn", actionRow.transform, "Ativar Perfil", theme.AccentDim, theme.TextPrimary, 12f, controller.ActivateSelectedProfile);
        UiKit.SetLayoutSize(activateBtn.gameObject, minW: 118f, prefW: 118f);
        var saveNowBtn = UiKit.CreateButton("SaveNowBtn", actionRow.transform, "Salvar Agora", theme.BgButton, theme.TextPrimary, 12f, controller.SaveNowInActiveProfile);
        UiKit.SetLayoutSize(saveNowBtn.gameObject, minW: 112f, prefW: 112f);
        var forkNowBtn = UiKit.CreateButton("ForkNowBtn", actionRow.transform, "Fork Aqui", theme.BgButton, theme.TextPrimary, 12f, controller.OpenForkCurrentModal);
        UiKit.SetLayoutSize(forkNowBtn.gameObject, minW: 96f, prefW: 96f);
        var renameBtn = UiKit.CreateButton("RenameProfileBtn", actionRow.transform, "Renomear", theme.BgButton, theme.TextPrimary, 12f, controller.OpenRenameProfileModal);
        UiKit.SetLayoutSize(renameBtn.gameObject, minW: 96f, prefW: 96f);
        var deleteProfBtn = UiKit.CreateButton("DeleteProfileBtn", actionRow.transform, "Excluir", theme.BgButtonClose, Color.white, 12f, controller.OpenDeleteProfileModal);
        UiKit.SetLayoutSize(deleteProfBtn.gameObject, minW: 80f, prefW: 80f);

        var filterRow = new GameObject("FilterRow");
        filterRow.transform.SetParent(mainHead.transform, false);
        var frLayout = filterRow.AddComponent<HorizontalLayoutGroup>();
        frLayout.spacing = 6f;
        frLayout.childControlWidth = true;
        frLayout.childControlHeight = true;
        frLayout.childForceExpandWidth = false;
        UiKit.SetLayoutSize(filterRow, minH: 26f, prefH: 26f);

        var fAll = UiKit.CreateButton("FilterAll", filterRow.transform, "Todos", theme.AccentDim, theme.TextPrimary, 11f, () => controller.SetSaveFilter(0));
        UiKit.SetLayoutSize(fAll.gameObject, minW: 72f, prefW: 72f);
        var fMan = UiKit.CreateButton("FilterManual", filterRow.transform, "Manuais", theme.BgButton, theme.TextSecondary, 11f, () => controller.SetSaveFilter(1));
        UiKit.SetLayoutSize(fMan.gameObject, minW: 82f, prefW: 82f);
        var fAuto = UiKit.CreateButton("FilterAuto", filterRow.transform, "AutoSaves", theme.BgButton, theme.TextSecondary, 11f, () => controller.SetSaveFilter(2));
        UiKit.SetLayoutSize(fAuto.gameObject, minW: 92f, prefW: 92f);

        var saveScroll = UiKit.CreateScrollView("SaveList", mainPane.transform, theme, spacing: 8f, pad: 10);
        UiKit.Stretch(saveScroll.Root.GetComponent<RectTransform>(), 0f, 0f, 130f, 6f);

        // TAB 2: Auto Save & Routing
        var tabAutoRoot = UiKit.CreateRoundedPanel("TabAutoSaveRoot", body.transform, theme.BgSurface, 7);
        UiKit.Stretch(tabAutoRoot.GetComponent<RectTransform>());
        var autoScroll = UiKit.CreateScrollView("AutoSaveScroll", tabAutoRoot.transform, theme, spacing: 10f, pad: 14);
        UiKit.Stretch(autoScroll.Root.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
        tabAutoRoot.SetActive(false);

        // TAB 3: Triggers
        var tabTrigRoot = UiKit.CreateRoundedPanel("TabTriggersRoot", body.transform, theme.BgSurface, 7);
        UiKit.Stretch(tabTrigRoot.GetComponent<RectTransform>());
        var trigScroll = UiKit.CreateScrollView("TriggersScroll", tabTrigRoot.transform, theme, spacing: 10f, pad: 14);
        UiKit.Stretch(trigScroll.Root.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
        tabTrigRoot.SetActive(false);

        // Modal overlay
        var modalOverlay = UiKit.CreateFlatPanel("ModalOverlay", windowGo.transform, new Color(0f, 0f, 0f, 0.65f));
        UiKit.Stretch(modalOverlay.GetComponent<RectTransform>());
        var modalBox = UiKit.CreateRoundedPanel("ModalBox", modalOverlay.transform, theme.BgCard, 8);
        var mbRt = modalBox.GetComponent<RectTransform>();
        mbRt.anchorMin = new Vector2(0.5f, 0.5f);
        mbRt.anchorMax = new Vector2(0.5f, 0.5f);
        mbRt.pivot = new Vector2(0.5f, 0.5f);
        mbRt.sizeDelta = new Vector2(520f, 280f);
        var mbOutline = modalBox.AddComponent<Outline>();
        mbOutline.effectColor = theme.Accent;
        mbOutline.effectDistance = new Vector2(1f, -1f);
        modalOverlay.SetActive(false);

        return new SaveManagerPanelWidgets
        {
            RootCanvas = canvasGo,
            Backdrop = backdrop,
            Window = winRt,
            Header = headerRt,
            HeaderBadge = badge,
            FooterStatus = footerStatus,
            ThemeButton = themeBtn,
            TabProfilesBtn = tabProfilesBtn,
            TabAutoSaveBtn = tabAutoBtn,
            TabTriggersBtn = tabTriggersBtn,
            TabProfilesRoot = tabProfilesRoot,
            TabAutoSaveRoot = tabAutoRoot,
            TabTriggersRoot = tabTrigRoot,
            ProfileListScroll = profScroll,
            SaveListScroll = saveScroll,
            SelectedProfileTitle = selTitle,
            SelectedProfileOrigin = selOrigin,
            ActivateProfileBtn = activateBtn,
            SaveNowBtn = saveNowBtn,
            ForkCurrentBtn = forkNowBtn,
            RenameProfileBtn = renameBtn,
            DeleteProfileBtn = deleteProfBtn,
            FilterAllBtn = fAll,
            FilterManualBtn = fMan,
            FilterAutoBtn = fAuto,
            AutoSaveScroll = autoScroll,
            TriggersScroll = trigScroll,
            ModalOverlay = modalOverlay,
            ModalBox = mbRt,
            ToastPanel = toastPanel,
            ToastText = toastText
        };
    }
}
