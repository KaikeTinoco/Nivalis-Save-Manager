using HarmonyLib;
using Nivalis;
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
    public static void ShowPostfix(MainMenuUI __instance) => TryInjectButton(__instance);

    [HarmonyPatch(nameof(MainMenuUI.Open))]
    [HarmonyPostfix]
    public static void OpenPostfix(MainMenuUI __instance) => TryInjectButton(__instance);

    private static void TryInjectButton(MainMenuUI? menu)
    {
        var runtime = SaveManagerRuntime.Instance;
        if (menu == null || runtime == null || !runtime.Config.InjectMenuButtons.Value)
            return;

        try
        {
            Button? template = menu.loadButton ?? menu.saveButton;
            if (template == null || template.transform.parent == null)
                return;

            Transform parent = template.transform.parent;
            if (parent.Find(ButtonName) != null)
                return;

            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, parent);
            clone.name = ButtonName;
            clone.SetActive(true);

            // Place right after Load button
            int idx = template.transform.GetSiblingIndex();
            clone.transform.SetSiblingIndex(idx + 1);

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
                tmp.text = "Save Profiles";
            else
            {
                var legacy = clone.GetComponentInChildren<Text>(true);
                if (legacy != null) legacy.text = "Save Profiles";
            }

            runtime.Log.LogInfo($"Injected 'Save Profiles' button into MainMenuUI (title={menu.title}).");
        }
        catch (Exception ex)
        {
            runtime.Log.LogWarning($"Could not inject 'Save Profiles' button into MainMenuUI: {ex.Message}");
        }
    }
}
