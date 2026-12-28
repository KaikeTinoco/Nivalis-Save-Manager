namespace NivalisSaveManager.Core.Models;

public enum SaveKind
{
    Manual = 0,
    NativeAutoSave = 1,
    NivalisAutoSave = 2,
    TriggerAutoSave = 3
}

public enum TriggerKind
{
    QuestCompleted = 0,
    DialogueCompleted = 1,
    VenueWorkingHoursEnded = 2,
    RegionChanged = 3
}

public enum SyncScope
{
    ManualOnly = 0,
    AutoSaveOnly = 1,
    Both = 2
}

public enum RegionTriggerTiming
{
    Auto = 0,
    BeforeTravel = 1,
    AfterArrival = 2,
    Both = 3
}
