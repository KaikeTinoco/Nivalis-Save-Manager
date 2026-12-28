using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Services;
using Xunit;

namespace NivalisSaveManager.Tests;

public sealed class TriggerPolicyTests
{
    [Fact]
    public void QuestAndDialogueBurst_RespectsGlobalAndPerTriggerCooldowns()
    {
        var settings = new TriggerSettings
        {
            QuestCooldownSeconds = 30,
            DialogueCooldownSeconds = 45,
            GlobalAutoSaveCooldownSeconds = 15
        };
        var policy = new TriggerPolicy(settings);
        var t0 = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Utc);

        Assert.True(policy.TryEnqueue(TriggerKind.QuestCompleted, "Find Kiyo", t0));
        // Dequeue & execute immediately at t0
        Assert.True(policy.TryDequeueReady(t0, canSaveNow: true, out PendingTriggerRequest? req, out int expired));
        Assert.NotNull(req);
        Assert.Equal(0, expired);

        // Dialogue 5s later is suppressed by global 15s cooldown
        Assert.False(policy.TryEnqueue(TriggerKind.DialogueCompleted, "Kiyo", t0.AddSeconds(5), dialogueDurationSeconds: 10));

        // Quest 20s later passes global cooldown (15s) but blocked by quest cooldown (30s)
        Assert.False(policy.TryEnqueue(TriggerKind.QuestCompleted, "Another Quest", t0.AddSeconds(20)));

        // Dialogue 20s later passes both global (15s) and its own cooldown (never fired yet)
        Assert.True(policy.TryEnqueue(TriggerKind.DialogueCompleted, "Lisa", t0.AddSeconds(20), dialogueDurationSeconds: 12));
    }

    [Fact]
    public void ExternalSaveBeforeTravel_SuppressesDuplicateRegionTriggerWithinCooldown()
    {
        var settings = new TriggerSettings
        {
            GlobalAutoSaveCooldownSeconds = 15,
            RegionChangedCooldownSeconds = 20
        };
        var policy = new TriggerPolicy(settings);
        var t0 = new DateTime(2026, 12, 28, 18, 10, 0, DateTimeKind.Utc);

        policy.RecordExternalAutoSave(t0);

        Assert.False(policy.TryEnqueue(TriggerKind.RegionChanged, "Downtown", t0.AddSeconds(5)));
        Assert.True(policy.TryEnqueue(TriggerKind.RegionChanged, "Downtown", t0.AddSeconds(16)));
    }

    [Fact]
    public void PendingQueue_WaitsWhileLocked_AndExpiresAfter30Seconds()
    {
        var settings = new TriggerSettings { PendingQueueExpirationSeconds = 30 };
        var policy = new TriggerPolicy(settings);
        var t0 = new DateTime(2026, 12, 28, 18, 20, 0, DateTimeKind.Utc);

        Assert.True(policy.TryEnqueue(TriggerKind.DialogueCompleted, "Bartender", t0, 8));

        // Locked at t0 + 10s -> still waiting, not expired
        Assert.False(policy.TryDequeueReady(t0.AddSeconds(10), canSaveNow: false, out PendingTriggerRequest? r1, out int exp1));
        Assert.Null(r1);
        Assert.Equal(0, exp1);

        // Locked past 30s -> expires cleanly
        Assert.False(policy.TryDequeueReady(t0.AddSeconds(31), canSaveNow: true, out PendingTriggerRequest? r2, out int exp2));
        Assert.Null(r2);
        Assert.Equal(1, exp2);
    }

    [Fact]
    public void VenueClose_TriggersOnlyOnTrueToFalse_MatchesRamenNoirDefaultAndMultiSelectAndAllMode()
    {
        var settings = new TriggerSettings();
        // Only true -> false
        Assert.False(TriggerPolicy.ShouldAcceptVenueClose(settings, "ramen", "Ramen Noir", true, false, true));
        Assert.False(TriggerPolicy.ShouldAcceptVenueClose(settings, "ramen", "Ramen Noir", true, false, false));
        Assert.True(TriggerPolicy.ShouldAcceptVenueClose(settings, "ramen", "Ramen Noir", true, true, false));
        Assert.False(TriggerPolicy.ShouldAcceptVenueClose(settings, "club", "Club Zero", true, true, false));

        // Multi-select
        settings.WatchedVenues.Add("Club Zero");
        Assert.True(TriggerPolicy.ShouldAcceptVenueClose(settings, "club", "Club Zero", true, true, false));

        // All player venues mode
        settings.WatchAllPlayerVenues = true;
        Assert.True(TriggerPolicy.ShouldAcceptVenueClose(settings, "bar", "Sky Bar", true, true, false));
        Assert.False(TriggerPolicy.ShouldAcceptVenueClose(settings, "npc-bar", "NPC Bar", false, true, false));
    }

    [Fact]
    public void DialogueTrigger_FiltersBelowMinDurationSeconds()
    {
        var settings = new TriggerSettings { MinDialogueDurationSeconds = 5.0 };
        var policy = new TriggerPolicy(settings);
        var t0 = new DateTime(2026, 12, 28, 18, 30, 0, DateTimeKind.Utc);

        Assert.False(policy.TryEnqueue(TriggerKind.DialogueCompleted, "Quick NPC", t0, dialogueDurationSeconds: 2.5));
        Assert.True(policy.TryEnqueue(TriggerKind.DialogueCompleted, "Story NPC", t0.AddSeconds(1), dialogueDurationSeconds: 7.0));
    }

    [Fact]
    public void RegionTrigger_SmartDefaultAfterArrivalWhenNivalisAutoSaveSaveBeforeTravelOn()
    {
        var settings = new TriggerSettings { RegionTriggerMode = RegionTriggerTiming.Auto };
        Assert.Equal(RegionTriggerTiming.AfterArrival, TriggerPolicy.ResolveEffectiveRegionTiming(settings, nivalisAutoSaveSaveBeforeTravel: true));
        Assert.Equal(RegionTriggerTiming.BeforeTravel, TriggerPolicy.ResolveEffectiveRegionTiming(settings, nivalisAutoSaveSaveBeforeTravel: false));

        settings.RegionTriggerMode = RegionTriggerTiming.Both;
        Assert.Equal(RegionTriggerTiming.Both, TriggerPolicy.ResolveEffectiveRegionTiming(settings, nivalisAutoSaveSaveBeforeTravel: true));
    }

    [Fact]
    public void BuildTriggerSaveName_UsesCleanTimestampedPrefix()
    {
        var ts = new DateTime(2026, 12, 28, 22, 15, 05, DateTimeKind.Utc);
        Assert.Equal("nsm_auto_venue_20261228_221505", TriggerPolicy.BuildTriggerSaveName(TriggerKind.VenueWorkingHoursEnded, ts));
        Assert.Equal("nsm_auto_quest_20261228_221505", TriggerPolicy.BuildTriggerSaveName(TriggerKind.QuestCompleted, ts));
    }
}
