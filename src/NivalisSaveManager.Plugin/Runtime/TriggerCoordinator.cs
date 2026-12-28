using BepInEx.Logging;
using Nivalis;
using Nivalis.GhostSystem.CustomerLoop;
using Nivalis.Locale.UI;
using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Services;
using NivalisSaveManager.Plugin.Integrations;

namespace NivalisSaveManager.Plugin.Runtime;

public sealed class TriggerCoordinator
{
    private readonly ManualLogSource _log;
    private readonly SaveManagerRuntime _runtime;
    private readonly TriggerPolicy _policy;
    private readonly NivalisAutoSaveBridge _nasBridge;

    private float _pollAccumulator;
    private float _slowPollAccumulator;
    private DateTime? _dialogueStartUtc;
    private string? _lastLocationKey;
    private int _lastCompletedQuestCount = -1;
    private readonly HashSet<string> _knownCompletedQuestGuids = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _venueWorkingHoursState = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<IntPtr, (string Id, string Name, bool PlayerOwned)> _venueMetaCache = new();
    private bool _venueBaselineCaptured;

    public TriggerCoordinator(
        ManualLogSource log,
        SaveManagerRuntime runtime,
        TriggerPolicy policy,
        NivalisAutoSaveBridge nasBridge)
    {
        _log = log;
        _runtime = runtime;
        _policy = policy;
        _nasBridge = nasBridge;
    }

    public void Tick()
    {
        float dt = UnityEngine.Time.unscaledDeltaTime;
        _pollAccumulator += dt;
        _slowPollAccumulator += dt;

        if (_pollAccumulator < 0.25f)
            return;
        _pollAccumulator = 0f;

        if (!_runtime.IsInGameplaySession())
        {
            _venueBaselineCaptured = false;
            _venueWorkingHoursState.Clear();
            _venueMetaCache.Clear();
            _lastCompletedQuestCount = -1;
            _knownCompletedQuestGuids.Clear();
            _slowPollAccumulator = 0f;
            return;
        }

        if (_policy.PendingCount > 0)
        {
            ProcessPendingQueue();
        }

        if (_slowPollAccumulator >= 1.0f)
        {
            _slowPollAccumulator = 0f;
            PollVenueWorkingHours();
            PollCompletedQuestsFallback();
        }
    }

    public void OnQuestCompleted(string? questGuid, string? questTitle)
    {
        if (!string.IsNullOrWhiteSpace(questGuid) && !_knownCompletedQuestGuids.Add(questGuid!))
            return;

        string ctx = string.IsNullOrWhiteSpace(questTitle) ? (questGuid ?? "Quest") : questTitle!;
        if (_policy.TryEnqueue(TriggerKind.QuestCompleted, ctx, DateTime.UtcNow))
        {
            _log.LogInfo($"[Trigger] Queued QuestCompleted: {ctx}");
        }
    }

    public void OnDialogueStarted()
    {
        _dialogueStartUtc = DateTime.UtcNow;
    }

    public void OnDialogueEnded(string? speakerName)
    {
        double? duration = null;
        if (_dialogueStartUtc.HasValue)
        {
            duration = (DateTime.UtcNow - _dialogueStartUtc.Value).TotalSeconds;
            _dialogueStartUtc = null;
        }

        string ctx = string.IsNullOrWhiteSpace(speakerName) ? "Conversa" : speakerName!;
        if (_policy.TryEnqueue(TriggerKind.DialogueCompleted, ctx, DateTime.UtcNow, duration))
        {
            _log.LogInfo($"[Trigger] Queued DialogueCompleted: {ctx} ({duration?.ToString("0.0") ?? "?"}s)");
        }
    }

    public void OnBeforeTravelRequested(string? destinationHint)
    {
        RegionTriggerTiming effective = TriggerPolicy.ResolveEffectiveRegionTiming(_policy.Settings, _nasBridge.SaveBeforeTravel);
        if (effective != RegionTriggerTiming.BeforeTravel && effective != RegionTriggerTiming.Both)
            return;

        if (!_policy.Settings.RegionChangedEnabled)
            return;

        DateTime now = DateTime.UtcNow;
        if (_policy.IsWithinGlobalCooldown(now))
        {
            _log.LogInfo("[Trigger] Skipped BeforeTravel save (within global anti-duplicate cooldown).");
            return;
        }

        if (!_runtime.CanSaveNow())
            return;

        string saveName = TriggerPolicy.BuildTriggerSaveName(TriggerKind.RegionChanged, now);
        string ctx = string.IsNullOrWhiteSpace(destinationHint) ? "Viagem" : destinationHint!;
        bool ok = _runtime.TriggerSaveNow(saveName, isAutoSave: true, TriggerKind.RegionChanged, ctx);
        if (ok)
        {
            _policy.RecordExternalAutoSave(now);
            _log.LogInfo($"[Trigger] Saved BeforeTravel ({ctx}).");
        }
    }

    public void OnAreaArrived(WorldLocation? location)
    {
        if (location == null)
            return;

        string key = !string.IsNullOrWhiteSpace(location.Guid)
            ? location.Guid
            : (!string.IsNullOrWhiteSpace(location.SceneName) ? location.SceneName : location.DisplayName ?? string.Empty);

        if (string.IsNullOrWhiteSpace(key))
            return;

        bool changed = _lastLocationKey != null && !string.Equals(_lastLocationKey, key, StringComparison.OrdinalIgnoreCase);
        _lastLocationKey = key;

        if (!changed)
            return;

        RegionTriggerTiming effective = TriggerPolicy.ResolveEffectiveRegionTiming(_policy.Settings, _nasBridge.SaveBeforeTravel);
        if (effective != RegionTriggerTiming.AfterArrival && effective != RegionTriggerTiming.Both)
            return;

        string display = !string.IsNullOrWhiteSpace(location.DisplayName) ? location.DisplayName : key;
        if (_policy.TryEnqueue(TriggerKind.RegionChanged, display, DateTime.UtcNow))
        {
            _log.LogInfo($"[Trigger] Queued RegionChanged (AfterArrival): {display}");
        }
    }

    public List<(string Id, string Name, bool IsStartingVenue)> GetPlayerVenues()
    {
        var result = new List<(string Id, string Name, bool IsStartingVenue)>();
        try
        {
            if (!VenueManager.InstanceNotNull())
                return result;

            var manager = VenueManager._instance;
            if (manager == null || !manager.RuntimeVenueDataIsInitialized)
                return result;

            var list = new Il2CppSystem.Collections.Generic.List<Venue>();
            try
            {
                VenueWindow.GetNavigableVenues(list);
                for (int i = 0; i < list.Count; i++)
                {
                    var v = list[i];
                    if (v == null) continue;
                    result.Add((SafeVenueId(v), SafeVenueName(v), SafeIsStartingVenue(v)));
                }
            }
            catch { }

            if (result.Count == 0 && manager._venues != null)
            {
                for (int i = 0; i < manager._venues.Length; i++)
                {
                    var v = manager._venues[i];
                    if (v == null) continue;
                    var rt = manager.GetRuntimeData(v);
                    if (rt != null && rt.PlayerOwned)
                        result.Add((SafeVenueId(v), SafeVenueName(v), SafeIsStartingVenue(v)));
                }
            }
        }
        catch { }

        return result;
    }

    private void PollVenueWorkingHours()
    {
        try
        {
            if (!VenueManager.InstanceNotNull())
            {
                _venueBaselineCaptured = false;
                _venueWorkingHoursState.Clear();
                return;
            }

            var manager = VenueManager._instance;
            if (manager == null || !manager.RuntimeVenueDataIsInitialized)
            {
                _venueBaselineCaptured = false;
                _venueWorkingHoursState.Clear();
                return;
            }

            var workingDict = manager._currentlyInWorkingHours;
            if (workingDict == null)
                return;

            var iter = workingDict.GetEnumerator();
            while (iter.MoveNext())
            {
                Venue? venue = iter.Current.Key;
                bool isOpenNow = iter.Current.Value;
                if (venue == null) continue;

                IntPtr ptr = venue.Pointer;
                if (!_venueMetaCache.TryGetValue(ptr, out var meta))
                {
                    meta = (SafeVenueId(venue), SafeVenueName(venue), SafeIsPlayerOwned(manager, venue));
                    _venueMetaCache[ptr] = meta;
                }
                else
                {
                    // Refresh ownership only if previously false (player may buy a venue later)
                    if (!meta.PlayerOwned)
                    {
                        bool ownedNow = SafeIsPlayerOwned(manager, venue);
                        if (ownedNow)
                        {
                            meta = (meta.Id, meta.Name, true);
                            _venueMetaCache[ptr] = meta;
                        }
                    }
                }

                string id = meta.Id;
                string name = meta.Name;
                bool playerOwned = meta.PlayerOwned;

                if (_venueBaselineCaptured && _venueWorkingHoursState.TryGetValue(id, out bool wasOpen))
                {
                    if (TriggerPolicy.ShouldAcceptVenueClose(_policy.Settings, id, name, playerOwned, wasOpen, isOpenNow))
                    {
                        if (_policy.TryEnqueue(TriggerKind.VenueWorkingHoursEnded, name, DateTime.UtcNow))
                        {
                            _log.LogInfo($"[Trigger] Queued VenueWorkingHoursEnded: {name}");
                        }
                    }
                }

                _venueWorkingHoursState[id] = isOpenNow;
            }

            _venueBaselineCaptured = true;
        }
        catch (Exception ex)
        {
            _log.LogDebug($"Venue polling skipped: {ex.Message}");
        }
    }

    private void PollCompletedQuestsFallback()
    {
        try
        {
            if (!QuestManager.InstanceNotNull())
            {
                _lastCompletedQuestCount = -1;
                _knownCompletedQuestGuids.Clear();
                return;
            }

            var qm = QuestManager._instance;
            if (qm == null)
            {
                _lastCompletedQuestCount = -1;
                _knownCompletedQuestGuids.Clear();
                return;
            }

            var completed = qm.CompletedQuests;
            if (completed == null) return;

            var completedList = completed.TryCast<Il2CppSystem.Collections.Generic.List<RuntimeQuest>>();
            int count = completed.Count;
            if (_lastCompletedQuestCount < 0)
            {
                // Baseline on initial load so existing completed quests don't fire
                _lastCompletedQuestCount = count;
                if (completedList != null)
                {
                    for (int i = 0; i < completedList.Count; i++)
                    {
                        var rq = completedList[i];
                        if (rq?.Quest != null && !string.IsNullOrWhiteSpace(rq.Quest.Guid))
                            _knownCompletedQuestGuids.Add(rq.Quest.Guid);
                    }
                }
                return;
            }

            if (count > _lastCompletedQuestCount)
            {
                _lastCompletedQuestCount = count;
                if (completedList != null)
                {
                    for (int i = 0; i < completedList.Count; i++)
                    {
                        var rq = completedList[i];
                        if (rq?.Quest == null) continue;
                        string guid = rq.Quest.Guid ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(guid) && _knownCompletedQuestGuids.Contains(guid))
                            continue;

                        OnQuestCompleted(guid, rq.Quest.Title);
                    }
                }
                else
                {
                    OnQuestCompleted(null, $"Quest #{count}");
                }
            }
            else if (count < _lastCompletedQuestCount)
            {
                _lastCompletedQuestCount = count;
            }
        }
        catch (Exception ex)
        {
            _log.LogDebug($"Quest polling skipped: {ex.Message}");
        }
    }

    private void ProcessPendingQueue()
    {
        if (_policy.PendingCount == 0)
            return;

        DateTime now = DateTime.UtcNow;
        bool canSave = _runtime.CanSaveNow();
        if (_policy.TryDequeueReady(now, canSave, out PendingTriggerRequest? req, out int expired))
        {
            if (expired > 0)
                _log.LogWarning($"[Trigger] Dropped {expired} expired trigger request(s) after lock timeout.");

            if (req != null)
            {
                string saveName = TriggerPolicy.BuildTriggerSaveName(req.Kind, now);
                bool ok = _runtime.TriggerSaveNow(saveName, isAutoSave: true, req.Kind, req.Context);
                _log.LogInfo($"[Trigger] Executed {req.Kind} ({req.Context}) -> {(ok ? "OK" : "FAILED")}");
            }
        }
        else if (expired > 0)
        {
            _log.LogWarning($"[Trigger] Dropped {expired} expired trigger request(s) after lock timeout.");
        }
    }

    private static string SafeVenueId(Venue v)
    {
        try { return !string.IsNullOrWhiteSpace(v.Guid) ? v.Guid : (v.name ?? "venue"); }
        catch { return "venue"; }
    }

    private static string SafeVenueName(Venue v)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(v.EntryName)) return v.EntryName;
            return v.name ?? "Venue";
        }
        catch { return "Venue"; }
    }

    private static bool SafeIsStartingVenue(Venue v)
    {
        try { return v.StartingVenue; }
        catch { return false; }
    }

    private static bool SafeIsPlayerOwned(VenueManager mgr, Venue v)
    {
        try
        {
            var rt = mgr.GetRuntimeData(v);
            return rt != null && rt.PlayerOwned;
        }
        catch { return false; }
    }
}
