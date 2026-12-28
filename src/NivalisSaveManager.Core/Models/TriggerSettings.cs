namespace NivalisSaveManager.Core.Models;

public sealed class TriggerSettings
{
    public bool QuestCompletedEnabled { get; set; } = true;
    public int QuestCooldownSeconds { get; set; } = 30;

    public bool DialogueCompletedEnabled { get; set; } = true;
    public int DialogueCooldownSeconds { get; set; } = 45;
    public double MinDialogueDurationSeconds { get; set; } = 0;

    public bool VenueCloseEnabled { get; set; } = true;
    public int VenueCloseCooldownSeconds { get; set; } = 60;
    public bool WatchAllPlayerVenues { get; set; }
    public HashSet<string> WatchedVenues { get; set; } = new(StringComparer.OrdinalIgnoreCase) { "Ramen Noir" };

    public bool RegionChangedEnabled { get; set; } = true;
    public int RegionChangedCooldownSeconds { get; set; } = 20;
    public RegionTriggerTiming RegionTriggerMode { get; set; } = RegionTriggerTiming.Auto;

    public int GlobalAutoSaveCooldownSeconds { get; set; } = 15;
    public int PendingQueueExpirationSeconds { get; set; } = 30;
}

public sealed class AutoSaveRoutingSettings
{
    public bool InterceptNativeAutoSaves { get; set; } = true;
    public int MaxAutoSaveSlotsPerProfile { get; set; } = 5;
    public bool MirrorAutoSavesToGameRoot { get; set; } = true;
}
