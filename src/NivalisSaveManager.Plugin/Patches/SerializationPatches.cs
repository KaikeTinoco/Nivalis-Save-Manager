using HarmonyLib;
using Nivalis;
using NivalisSaveManager.Core.Services;
using NivalisSaveManager.Plugin.Integrations;
using NivalisSaveManager.Plugin.Runtime;

namespace NivalisSaveManager.Plugin.Patches;

[HarmonyPatch(typeof(SerializationManager))]
public static class SerializationPatches
{
    [HarmonyPatch(nameof(SerializationManager.Save), new[] { typeof(string), typeof(bool) })]
    [HarmonyPrefix]
    public static void SavePrefix(ref string saveName, bool isAutoSave, out SaveRoutePlan? __state)
    {
        __state = null;
        var runtime = SaveManagerRuntime.Instance;
        if (runtime == null || string.IsNullOrWhiteSpace(saveName))
            return;

        try
        {
            if (AutoSaveClassifier.IsRoutedTempName(saveName))
                return;

            SaveRoutePlan plan = runtime.Router.PrepareSavePrefix(
                saveName,
                isAutoSave,
                runtime.IsInternalTriggerSaveInFlight,
                runtime.ActiveTriggerKind,
                runtime.ActiveTriggerContext);

            __state = plan;
            if (plan.IsCrossProfileRedirect)
            {
                saveName = plan.EffectiveSaveName;
            }
        }
        catch (Exception ex)
        {
            runtime.Log.LogWarning($"SavePrefix failed safely: {ex.Message}");
        }
    }

    [HarmonyPatch(nameof(SerializationManager.Save), new[] { typeof(string), typeof(bool) })]
    [HarmonyPostfix]
    public static void SavePostfix(string saveName, bool isAutoSave, bool __result, SaveRoutePlan? __state)
    {
        var runtime = SaveManagerRuntime.Instance;
        if (runtime == null || __state == null)
            return;

        try
        {
            var header = __result ? SaveHeaderReader.TryRead(__state.EffectiveSaveName, runtime.Log) : null;
            CompletedSaveResult completed = runtime.Router.CompleteSavePostfix(__state, __result, header);

            if (!completed.Success)
                return;

            if (AutoSaveClassifier.IsAutoSave(completed.Kind))
            {
                runtime.TriggerPolicy.RecordExternalAutoSave(DateTime.UtcNow);
                var target = runtime.Repository.GetProfile(completed.TargetProfileId);
                string profileName = target?.DisplayName ?? completed.TargetProfileId;
                string tag = !string.IsNullOrWhiteSpace(__state.TriggerContext)
                    ? __state.TriggerContext!
                    : completed.Kind == Core.Models.SaveKind.NivalisAutoSave
                        ? "Nivalis Auto Save"
                        : "AutoSave";

                runtime.EmitToast($"AutoSave [{tag}] -> Perfil '{profileName}'");
            }
            else if (completed.ReplicatedToProfiles.Count > 0)
            {
                runtime.EmitToast($"Save sincronizado com +{completed.ReplicatedToProfiles.Count} perfil(is).");
            }

            runtime.NotifyStateChanged();
        }
        catch (Exception ex)
        {
            runtime.Log.LogWarning($"SavePostfix failed safely: {ex.Message}");
        }
    }

    [HarmonyPatch(nameof(SerializationManager.DeleteSave), new[] { typeof(string) })]
    [HarmonyPostfix]
    public static void DeleteSavePostfix(string saveName, bool __result)
    {
        var runtime = SaveManagerRuntime.Instance;
        if (runtime == null || !__result || string.IsNullOrWhiteSpace(saveName))
            return;

        try
        {
            runtime.Router.HandleDeleteSave(saveName);
            runtime.NotifyStateChanged();
        }
        catch (Exception ex)
        {
            runtime.Log.LogWarning($"DeleteSavePostfix failed safely: {ex.Message}");
        }
    }
}
