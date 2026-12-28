using NivalisSaveManager.Core.Models;

namespace NivalisSaveManager.Core.Services;

public static class AutoSaveClassifier
{
    public const string RoutedTempPrefix = "__nsm_routed_";
    public const string TriggerPrefix = "nsm_auto_";
    public const string NivalisAutoSavePrefix = "autosave_";
    public const string NativeAutoSavePrefix = "AUTOSAVE_";

    public static SaveKind Classify(string saveName, bool isAutoSaveFlag, bool isTriggerOrigin)
    {
        if (isTriggerOrigin || saveName.StartsWith(TriggerPrefix, StringComparison.OrdinalIgnoreCase))
            return SaveKind.TriggerAutoSave;

        // Nivalis Auto Save uses lowercase "autosave_1..N"
        if (saveName.StartsWith(NivalisAutoSavePrefix, StringComparison.Ordinal))
            return SaveKind.NivalisAutoSave;

        // Native game autosave uses uppercase "AUTOSAVE_YYYY_MM_DD_..."
        if (saveName.StartsWith(NativeAutoSavePrefix, StringComparison.Ordinal) || isAutoSaveFlag)
            return SaveKind.NativeAutoSave;

        if (saveName.StartsWith(NivalisAutoSavePrefix, StringComparison.OrdinalIgnoreCase))
            return SaveKind.NativeAutoSave;

        return SaveKind.Manual;
    }

    public static bool IsAutoSave(SaveKind kind) => kind != SaveKind.Manual;

    public static bool IsRoutedTempName(string saveName)
        => saveName.StartsWith(RoutedTempPrefix, StringComparison.OrdinalIgnoreCase);

    public static string ToTriggerTag(TriggerKind kind) => kind switch
    {
        TriggerKind.QuestCompleted => "quest",
        TriggerKind.DialogueCompleted => "dialogue",
        TriggerKind.VenueWorkingHoursEnded => "venue",
        TriggerKind.RegionChanged => "region",
        _ => "event"
    };
}
