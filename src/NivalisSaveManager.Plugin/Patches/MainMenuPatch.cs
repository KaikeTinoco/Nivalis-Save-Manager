using HarmonyLib;
using Nivalis;
using Nivalis.Localization;
using NivalisSaveManager.Plugin.Runtime;
using NivalisSaveManager.Plugin.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisSaveManager.Plugin.Patches;

[HarmonyPatch(typeof(MainMenuUI))]
public static class MainMenuPatch
{
    private const string ButtonName = "NivalisSaveManager_MenuButton";

    [HarmonyPatch(nameof(MainMenuUI.Show))]
    [HarmonyPostfix]
    public static void ShowPostfix(MainMenuUI __instance)
    {
        SaveManagerRuntime.RegisterMainMenu(__instance);
        TryInjectButton(__instance);
    }

    [HarmonyPatch(nameof(MainMenuUI.Open))]
    [HarmonyPostfix]
    public static void OpenPostfix(MainMenuUI __instance)
    {
        SaveManagerRuntime.RegisterMainMenu(__instance);
        TryInjectButton(__instance);
    }

    private static void TryInjectButton(MainMenuUI? menu)
    {
        var runtime = SaveManagerRuntime.Instance;
        if (menu == null || runtime == null || !runtime.Config.InjectMenuButtons.Value)
            return;

        try
        {
            Button? template = menu.exitToTitleButton ?? menu.toggleHudButton ?? menu.settingsButton ?? menu.loadButton ?? menu.saveButton;
            if (template == null || template.transform.parent == null)
                return;

            Transform parent = template.transform.parent;
            if (parent.Find(ButtonName) != null)
                return;

            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, parent);
            clone.name = ButtonName;
            clone.SetActive(true);
            clone.transform.localScale = Vector3.one;

            // Place right before Exit to Title (matches Nivalis Auto Save button area cleanly)
            if (menu.exitToTitleButton != null && menu.exitToTitleButton.transform.parent == parent)
            {
                clone.transform.SetSiblingIndex(menu.exitToTitleButton.transform.GetSiblingIndex());
            }
            else
            {
                clone.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
            }

            // Remove localization so the game doesn't overwrite our label
            try
            {
                var locs = clone.GetComponentsInChildren<LocalizedStaticUILabel>(true);
                if (locs != null)
                {
                    for (int i = 0; i < locs.Length; i++)
                    {
                        if (locs[i] != null) UnityEngine.Object.Destroy(locs[i]);
                    }
                }
            }
            catch { }

            var btn = clone.GetComponent<Button>();
            if (btn != null)
            {
                btn.onClick = new Button.ButtonClickedEvent();
                btn.onClick.AddListener((UnityAction)(() =>
                {
                    SaveManagerPanelController.Instance?.Open();
                }));
                btn.interactable = true;
            }

            var tmp = clone.GetComponentInChildren<TextMeshProUGUI>(true);
            if (tmp != null)
            {
                tmp.text = "SAVE PROFILES";
                tmp.enableWordWrapping = false;
                tmp.overflowMode = TextOverflowModes.Overflow;
            }
            else
            {
                var legacy = clone.GetComponentInChildren<Text>(true);
                if (legacy != null) legacy.text = "SAVE PROFILES";
            }

            // Ensure generous button width/height in VerticalLayoutGroup
            var tmplRt = template.GetComponent<RectTransform>();
            var cloneRt = clone.GetComponent<RectTransform>();
            float targetW = tmplRt != null ? Mathf.Max(tmplRt.sizeDelta.x, 300f) : 300f;
            float targetH = tmplRt != null && tmplRt.sizeDelta.y > 0f ? tmplRt.sizeDelta.y : 42f;
            if (cloneRt != null)
            {
                cloneRt.sizeDelta = new Vector2(targetW, targetH);
            }

            var le = clone.GetComponent<LayoutElement>() ?? clone.AddComponent<LayoutElement>();
            le.minWidth = 260f;
            le.preferredWidth = targetW;
            le.minHeight = targetH;
            le.preferredHeight = targetH;

            var parentRt = parent.TryCast<RectTransform>();
            if (parentRt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(parentRt);
            }

            runtime.Log.LogInfo($"Injected 'SAVE PROFILES' button into MainMenuUI (title={menu.title}).");
        }
        catch (Exception ex)
        {
            runtime.Log.LogWarning($"Could not inject 'Save Profiles' button into MainMenuUI: {ex.Message}");
        }
    }
}
