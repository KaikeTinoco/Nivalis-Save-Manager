using HarmonyLib;
using Nivalis;
using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Plugin.Runtime;
using NivalisSaveManager.Plugin.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisSaveManager.Plugin.Patches;

public static class SaveLoadUiPatch
{
    private const string BarObjectName = "NivalisSaveManager_ProfileBar";

    [HarmonyPatch(typeof(SaveUI), nameof(SaveUI.Show))]
    public static class SaveUiShowPatch
    {
        [HarmonyPostfix]
        public static void Postfix(SaveUI __instance)
        {
            TryInjectProfileBar(__instance?.transform, () => __instance?.Show(), "SaveUI");
        }
    }

    [HarmonyPatch(typeof(LoadUI), nameof(LoadUI.Show))]
    public static class LoadUiShowPatch
    {
        [HarmonyPostfix]
        public static void Postfix(LoadUI __instance)
        {
            TryInjectProfileBar(__instance?.transform, () => __instance?.Show(), "LoadUI");
        }
    }

    private static void TryInjectProfileBar(Transform? root, Action refreshAction, string label)
    {
        var runtime = SaveManagerRuntime.Instance;
        if (root == null || runtime == null || !runtime.Config.InjectSaveLoadProfileBar.Value)
            return;

        try
        {
            Transform? existing = root.Find(BarObjectName);
            if (existing != null)
            {
                UpdateBarLabel(existing, runtime);
                return;
            }

            var bar = UiKit.CreateRoundedPanel(BarObjectName, root, new Color(0.07f, 0.09f, 0.12f, 0.96f), 6);
            var barRt = bar.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.5f, 1f);
            barRt.anchorMax = new Vector2(0.5f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.anchoredPosition = new Vector2(0f, -14f);
            barRt.sizeDelta = new Vector2(460f, 38f);

            var layout = bar.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 4, 4);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;

            var prevBtn = UiKit.CreateButton("PrevBtn", bar.transform, "<", new Color(0.14f, 0.18f, 0.23f, 1f), Color.white, 13f, () =>
            {
                CycleProfile(runtime, -1);
                UpdateBarLabel(bar.transform, runtime);
                refreshAction();
            });
            UiKit.SetLayoutSize(prevBtn.gameObject, minW: 28f, prefW: 28f);

            var title = UiKit.CreateText("ProfileLabel", bar.transform, "", 13f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            UiKit.SetLayoutSize(title.gameObject, flexW: 1f);

            var nextBtn = UiKit.CreateButton("NextBtn", bar.transform, ">", new Color(0.14f, 0.18f, 0.23f, 1f), Color.white, 13f, () =>
            {
                CycleProfile(runtime, +1);
                UpdateBarLabel(bar.transform, runtime);
                refreshAction();
            });
            UiKit.SetLayoutSize(nextBtn.gameObject, minW: 28f, prefW: 28f);

            var openBtn = UiKit.CreateButton("ManageBtn", bar.transform, "Gerenciar (F8)", new Color(0.11f, 0.31f, 0.37f, 1f), Color.white, 12f, () =>
            {
                SaveManagerPanelController.Instance?.Open();
            });
            UiKit.SetLayoutSize(openBtn.gameObject, minW: 108f, prefW: 108f);

            UpdateBarLabel(bar.transform, runtime);
            runtime.Log.LogInfo($"Injected Active Profile bar into {label}.");
        }
        catch (Exception ex)
        {
            runtime.Log.LogWarning($"Could not inject profile bar into {label}: {ex.Message}");
        }
    }

    private static void UpdateBarLabel(Transform bar, SaveManagerRuntime runtime)
    {
        var label = bar.Find("ProfileLabel")?.GetComponent<TextMeshProUGUI>();
        if (label == null) return;

        Manifest manifest = runtime.GetManifest();
        ProfileMetadata? active = runtime.Repository.GetProfile(manifest.ActiveProfileId);
        string name = active?.DisplayName ?? manifest.ActiveProfileId;
        int syncCount = manifest.SyncGroupProfileIds.Count;
        string syncSuffix = syncCount > 1 ? $"  [Sync: {syncCount}]" : "";
        label.text = $"Perfil: {name}{syncSuffix}";
    }

    private static void CycleProfile(SaveManagerRuntime runtime, int delta)
    {
        var profiles = runtime.Repository.ListProfiles();
        if (profiles.Count <= 1) return;

        Manifest manifest = runtime.GetManifest();
        int idx = 0;
        for (int i = 0; i < profiles.Count; i++)
        {
            if (string.Equals(profiles[i].Id, manifest.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }

        int next = (idx + delta + profiles.Count) % profiles.Count;
        runtime.SwitchProfile(profiles[next].Id, promptIfInGame: false);
    }
}
