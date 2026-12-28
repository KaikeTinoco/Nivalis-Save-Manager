using NivalisSaveManager.Core.Models;

namespace NivalisSaveManager.Core.Services;

public sealed record PendingTriggerRequest(
    TriggerKind Kind,
    string Tag,
    string Context,
    DateTime EnqueuedAtUtc);

public sealed class TriggerPolicy
{
    private TriggerSettings _settings;
    private readonly Dictionary<TriggerKind, DateTime> _lastExecutedPerTrigger = new();
    private readonly List<PendingTriggerRequest> _pendingQueue = new();
    private DateTime? _lastAnyAutoSaveUtc;

    public TriggerSettings Settings => _settings;

    public int PendingCount => _pendingQueue.Count;

    public TriggerPolicy(TriggerSettings settings)
    {
        _settings = settings;
    }

    public void UpdateSettings(TriggerSettings settings) => _settings = settings;

    public void RecordExternalAutoSave(DateTime utcNow)
    {
        _lastAnyAutoSaveUtc = utcNow;
    }

    public bool IsWithinGlobalCooldown(DateTime utcNow)
    {
        if (!_lastAnyAutoSaveUtc.HasValue)
            return false;

        int cooldown = Math.Max(0, _settings.GlobalAutoSaveCooldownSeconds);
        return (utcNow - _lastAnyAutoSaveUtc.Value).TotalSeconds < cooldown;
    }

    public static RegionTriggerTiming ResolveEffectiveRegionTiming(TriggerSettings settings, bool nivalisAutoSaveSaveBeforeTravel)
    {
        if (settings.RegionTriggerMode != RegionTriggerTiming.Auto)
            return settings.RegionTriggerMode;

        return nivalisAutoSaveSaveBeforeTravel
            ? RegionTriggerTiming.AfterArrival
            : RegionTriggerTiming.BeforeTravel;
    }

    public static bool ShouldAcceptVenueClose(
        TriggerSettings settings,
        string venueId,
        string venueDisplayName,
        bool isPlayerOwned,
        bool oldInWorkingHours,
        bool newInWorkingHours)
    {
        if (!settings.VenueCloseEnabled)
            return false;

        if (!isPlayerOwned)
            return false;

        // Only open -> closed transition
        if (!oldInWorkingHours || newInWorkingHours)
            return false;

        if (settings.WatchAllPlayerVenues)
            return true;

        return settings.WatchedVenues.Any(w =>
            (!string.IsNullOrWhiteSpace(venueId) && string.Equals(w, venueId, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(venueDisplayName) && venueDisplayName.Contains(w, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(w) && string.Equals(w, venueDisplayName, StringComparison.OrdinalIgnoreCase)));
    }

    public bool TryEnqueue(
        TriggerKind kind,
        string context,
        DateTime utcNow,
        double? dialogueDurationSeconds = null)
    {
        if (!IsTriggerEnabled(kind))
            return false;

        if (kind == TriggerKind.DialogueCompleted &&
            _settings.MinDialogueDurationSeconds > 0 &&
            dialogueDurationSeconds.HasValue &&
            dialogueDurationSeconds.Value < _settings.MinDialogueDurationSeconds)
        {
            return false;
        }

        if (IsWithinGlobalCooldown(utcNow))
            return false;

        if (_lastExecutedPerTrigger.TryGetValue(kind, out DateTime lastKind))
        {
            int perCooldown = GetCooldownSeconds(kind);
            if ((utcNow - lastKind).TotalSeconds < perCooldown)
                return false;
        }

        // Deduplicate same trigger kind already queued
        int existingIdx = _pendingQueue.FindIndex(p => p.Kind == kind);
        var req = new PendingTriggerRequest(kind, AutoSaveClassifier.ToTriggerTag(kind), context ?? string.Empty, utcNow);
        if (existingIdx >= 0)
            _pendingQueue[existingIdx] = req;
        else
            _pendingQueue.Add(req);

        return true;
    }

    public bool TryDequeueReady(
        DateTime utcNow,
        bool canSaveNow,
        out PendingTriggerRequest? request,
        out int expiredCount)
    {
        request = null;
        expiredCount = 0;

        int maxAge = Math.Max(5, _settings.PendingQueueExpirationSeconds);
        for (int i = _pendingQueue.Count - 1; i >= 0; i--)
        {
            if ((utcNow - _pendingQueue[i].EnqueuedAtUtc).TotalSeconds > maxAge)
            {
                _pendingQueue.RemoveAt(i);
                expiredCount++;
            }
        }

        if (!canSaveNow || _pendingQueue.Count == 0)
            return false;

        // Priority order: Quest > Venue > Region > Dialogue
        PendingTriggerRequest next = _pendingQueue
            .OrderBy(p => GetPriority(p.Kind))
            .ThenBy(p => p.EnqueuedAtUtc)
            .First();

        _pendingQueue.Remove(next);
        _lastExecutedPerTrigger[next.Kind] = utcNow;
        _lastAnyAutoSaveUtc = utcNow;
        request = next;
        return true;
    }

    public static string BuildTriggerSaveName(TriggerKind kind, DateTime utcNow)
        => $"{AutoSaveClassifier.TriggerPrefix}{AutoSaveClassifier.ToTriggerTag(kind)}_{utcNow:yyyyMMdd_HHmmss}";

    private bool IsTriggerEnabled(TriggerKind kind) => kind switch
    {
        TriggerKind.QuestCompleted => _settings.QuestCompletedEnabled,
        TriggerKind.DialogueCompleted => _settings.DialogueCompletedEnabled,
        TriggerKind.VenueWorkingHoursEnded => _settings.VenueCloseEnabled,
        TriggerKind.RegionChanged => _settings.RegionChangedEnabled,
        _ => false
    };

    private int GetCooldownSeconds(TriggerKind kind) => kind switch
    {
        TriggerKind.QuestCompleted => Math.Max(0, _settings.QuestCooldownSeconds),
        TriggerKind.DialogueCompleted => Math.Max(0, _settings.DialogueCooldownSeconds),
        TriggerKind.VenueWorkingHoursEnded => Math.Max(0, _settings.VenueCloseCooldownSeconds),
        TriggerKind.RegionChanged => Math.Max(0, _settings.RegionChangedCooldownSeconds),
        _ => 15
    };

    private static int GetPriority(TriggerKind kind) => kind switch
    {
        TriggerKind.QuestCompleted => 0,
        TriggerKind.VenueWorkingHoursEnded => 1,
        TriggerKind.RegionChanged => 2,
        TriggerKind.DialogueCompleted => 3,
        _ => 9
    };
}
