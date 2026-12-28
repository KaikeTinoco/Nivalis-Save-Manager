using HarmonyLib;
using Nivalis;
using Nivalis.Boat;
using Nivalis.Dialogue;
using NivalisSaveManager.Plugin.Runtime;

namespace NivalisSaveManager.Plugin.Patches;

public static class TriggerPatches
{
    [HarmonyPatch(typeof(QuestManager), nameof(QuestManager.CompleteQuestImmediate))]
    public static class QuestCompleteImmediatePatch
    {
        [HarmonyPostfix]
        public static void Postfix(Quest quest)
        {
            try
            {
                if (quest == null) return;
                SaveManagerRuntime.Instance?.TriggerCoordinator.OnQuestCompleted(quest.Guid, quest.Title);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(QuestManager), nameof(QuestManager.ForceCompleteQuest))]
    public static class QuestForceCompletePatch
    {
        [HarmonyPostfix]
        public static void Postfix(Quest quest)
        {
            try
            {
                if (quest == null) return;
                SaveManagerRuntime.Instance?.TriggerCoordinator.OnQuestCompleted(quest.Guid, quest.Title);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(DialogueUI), nameof(DialogueUI.OnDialogueStart))]
    public static class DialogueStartPatch
    {
        [HarmonyPrefix]
        public static void Prefix()
        {
            try
            {
                SaveManagerRuntime.Instance?.TriggerCoordinator.OnDialogueStarted();
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(DialogueUI), nameof(DialogueUI.OnDialogueEnd))]
    public static class DialogueEndPatch
    {
        [HarmonyPostfix]
        public static void Postfix(DialogueUI __instance, DialogueEventArgs args)
        {
            try
            {
                string? speaker = null;
                try
                {
                    if (__instance?._currentSpeaker != null)
                        speaker = __instance._currentSpeaker.name;
                    else if (args?.Character != null)
                        speaker = args.Character.name;
                }
                catch { }

                SaveManagerRuntime.Instance?.TriggerCoordinator.OnDialogueEnded(speaker);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(TravelManager), nameof(TravelManager.RequestTravel), new[] { typeof(PortalKey), typeof(bool), typeof(bool) })]
    public static class TravelRequestPatch
    {
        [HarmonyPrefix]
        public static void Prefix(PortalKey keyTo, bool isCabTravel)
        {
            HandleTravelPrefix(keyTo, isCabTravel);
        }
    }

    [HarmonyPatch(typeof(TravelManager), nameof(TravelManager.RequestTravel), new[] { typeof(PortalKey), typeof(bool), typeof(bool), typeof(BoatGhost) })]
    public static class TravelRequestBoatPatch
    {
        [HarmonyPrefix]
        public static void Prefix(PortalKey keyTo, bool isCabTravel)
        {
            HandleTravelPrefix(keyTo, isCabTravel);
        }
    }

    private static void HandleTravelPrefix(PortalKey keyTo, bool isCabTravel)
    {
        try
        {
            string hint = isCabTravel ? "Táxi / Viagem" : "Portal";
            try
            {
                if (keyTo != null && !string.IsNullOrWhiteSpace(keyTo.ToString()))
                    hint = keyTo.ToString()!;
            }
            catch { }

            SaveManagerRuntime.Instance?.TriggerCoordinator.OnBeforeTravelRequested(hint);
        }
        catch { }
    }

    [HarmonyPatch(typeof(MainMenuUI), nameof(MainMenuUI.PostArrival))]
    public static class AreaArrivalPatch
    {
        [HarmonyPostfix]
        public static void Postfix(WorldLocation obj)
        {
            try
            {
                SaveManagerRuntime.Instance?.TriggerCoordinator.OnAreaArrived(obj);
            }
            catch { }
        }
    }
}
