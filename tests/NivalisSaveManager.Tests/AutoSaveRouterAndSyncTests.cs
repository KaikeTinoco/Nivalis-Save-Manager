using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Services;
using NivalisSaveManager.Core.Storage;
using Xunit;

namespace NivalisSaveManager.Tests;

public sealed class AutoSaveRouterAndSyncTests : IDisposable
{
    private readonly string _rootDir;
    private readonly string _gameRoot;
    private readonly string _repoRoot;
    private readonly string _customAutoDir;

    public AutoSaveRouterAndSyncTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), $"nsm_router_tests_{Guid.NewGuid():N}");
        _gameRoot = Path.Combine(_rootDir, "GameSaves");
        _repoRoot = Path.Combine(_rootDir, "RepoData");
        _customAutoDir = Path.Combine(_rootDir, "CustomAutoSaves");
        Directory.CreateDirectory(_gameRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_rootDir))
                Directory.Delete(_rootDir, recursive: true);
        }
        catch { }
    }

    private void WriteSavePair(string dir, string saveName, string payload)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{saveName}.sav"), payload);
        File.WriteAllText(Path.Combine(dir, $"{saveName}.png"), $"png:{payload}");
    }

    private (StoragePaths Paths, ManifestStore Store, ProfileRepository Repo, SimultaneousSyncCoordinator Sync, AutoSaveRouter Router) Setup(
        string? customAutoDir = null,
        bool mirrorAuto = true,
        AutoSaveRoutingSettings? routing = null)
    {
        var paths = new StoragePaths(_gameRoot, _repoRoot, customAutoDir, SteamCloudCompatibleMirror: false, MirrorAutoSavesToGameRoot: mirrorAuto);
        var store = new ManifestStore();
        var repo = new ProfileRepository(paths, store);
        repo.EnsureInitialized();
        var sync = new SimultaneousSyncCoordinator(paths, store, repo);
        var router = new AutoSaveRouter(paths, store, repo, sync, routing ?? new AutoSaveRoutingSettings());
        return (paths, store, repo, sync, router);
    }

    [Fact]
    public void CrossProfileAutoSave_PrefixRewritesSaveName_DoesNotOverwriteActiveProfileAutosave1()
    {
        WriteSavePair(_gameRoot, "autosave_1", "active-profile-autosave-1");
        var ctx = Setup();
        ProfileMetadata target = ctx.Repo.CreateEmptyProfile("Backup Vault");

        Manifest manifest = ctx.Store.LoadOrCreate(ctx.Paths.ManifestPath);
        manifest.AutoSaveTargetProfileId = target.Id;
        ctx.Store.Save(ctx.Paths.ManifestPath, manifest);

        SaveRoutePlan plan = ctx.Router.PrepareSavePrefix("autosave_1", isAutoSaveFlag: true, isTriggerOrigin: false, null, null);
        Assert.True(plan.IsCrossProfileRedirect);
        Assert.StartsWith(AutoSaveClassifier.RoutedTempPrefix, plan.EffectiveSaveName);

        // Simulate game writing the rewritten staging save name
        WriteSavePair(_gameRoot, plan.EffectiveSaveName, "routed-new-autosave");
        CompletedSaveResult done = ctx.Router.CompleteSavePostfix(plan, saveSucceeded: true, header: new SaveHeaderSummary { GameDay = 5 });

        Assert.True(done.Success);
        Assert.Equal(target.Id, done.TargetProfileId);

        // Active profile autosave_1 MUST remain untouched
        Assert.Equal("active-profile-autosave-1", File.ReadAllText(Path.Combine(_gameRoot, "autosave_1.sav")));
        // Staging temp file cleaned from GameSaveRoot
        Assert.False(File.Exists(Path.Combine(_gameRoot, $"{plan.EffectiveSaveName}.sav")));
        // Routed file stored cleanly inside target profile autosaves/
        string targetSav = Path.Combine(ctx.Paths.GetProfileAutoSavesDir(target.Id), $"{done.FinalSaveName}.sav");
        Assert.True(File.Exists(targetSav));
        Assert.Equal("routed-new-autosave", File.ReadAllText(targetSav));
    }

    [Fact]
    public void CustomAutoSaveDirectory_RoutesToTargetProfileSubfolder_RespectsMirrorSetting()
    {
        var ctx = Setup(customAutoDir: _customAutoDir, mirrorAuto: false, new AutoSaveRoutingSettings { MirrorAutoSavesToGameRoot = false });
        SaveRoutePlan plan = ctx.Router.PrepareSavePrefix("nsm_auto_venue_20261228_220000", true, true, TriggerKind.VenueWorkingHoursEnded, "Ramen Noir");

        Assert.True(plan.IsCrossProfileRedirect);
        WriteSavePair(_gameRoot, plan.EffectiveSaveName, "ramen-close");
        CompletedSaveResult done = ctx.Router.CompleteSavePostfix(plan, true, null);

        string expected = Path.Combine(_customAutoDir, "default", $"{done.FinalSaveName}.sav");
        Assert.True(File.Exists(expected));
        Assert.False(File.Exists(Path.Combine(_gameRoot, $"{done.FinalSaveName}.sav")));
        Assert.Equal("Ramen Noir", ctx.Repo.GetProfile("default")!.Saves[done.FinalSaveName].TriggerContext);
    }

    [Fact]
    public void SlotRotator_PrunesOldestAutoSavesPerProfile_NeverDeletesManualSaves()
    {
        var ctx = Setup();
        string autoDir = ctx.Paths.GetProfileAutoSavesDir("default");
        string manualDir = ctx.Paths.GetProfileSavesDir("default");
        WriteSavePair(manualDir, "save_manual_keep", "manual");

        ProfileMetadata meta = ctx.Repo.GetProfile("default")!;
        meta.Saves["save_manual_keep"] = new SaveEntryMetadata
        {
            SaveName = "save_manual_keep",
            Kind = SaveKind.Manual,
            CreatedAtUtc = DateTime.UtcNow.AddDays(-10),
            StoredInDirectory = manualDir
        };

        DateTime baseTime = DateTime.UtcNow.AddHours(-5);
        for (int i = 1; i <= 5; i++)
        {
            string name = $"nsm_auto_quest_{i}";
            WriteSavePair(autoDir, name, $"auto-{i}");
            WriteSavePair(_gameRoot, name, $"auto-{i}");
            meta.Saves[name] = new SaveEntryMetadata
            {
                SaveName = name,
                Kind = SaveKind.TriggerAutoSave,
                CreatedAtUtc = baseTime.AddMinutes(i),
                LastWriteUtc = baseTime.AddMinutes(i),
                StoredInDirectory = autoDir
            };
        }

        IReadOnlyList<string> pruned = SlotRotator.PruneAutoSaves(autoDir, meta, maxSlots: 2, gameRootToPrune: _gameRoot);

        Assert.Equal(3, pruned.Count);
        Assert.Contains("nsm_auto_quest_1", pruned);
        Assert.Contains("nsm_auto_quest_2", pruned);
        Assert.Contains("nsm_auto_quest_3", pruned);
        Assert.True(File.Exists(Path.Combine(autoDir, "nsm_auto_quest_4.sav")));
        Assert.True(File.Exists(Path.Combine(autoDir, "nsm_auto_quest_5.sav")));
        Assert.False(File.Exists(Path.Combine(autoDir, "nsm_auto_quest_1.sav")));
        Assert.False(File.Exists(Path.Combine(_gameRoot, "nsm_auto_quest_1.sav")));
        Assert.True(File.Exists(Path.Combine(manualDir, "save_manual_keep.sav")));
        Assert.Contains("save_manual_keep", meta.Saves.Keys);
    }

    [Fact]
    public void SimultaneousSync_AdditiveReplication_RespectsSyncScope_NeverOverwritesOrDeletesTargetHistory()
    {
        var ctx = Setup();
        ProfileMetadata peer = ctx.Repo.CreateEmptyProfile("Peer Branch");
        WriteSavePair(ctx.Paths.GetProfileSavesDir(peer.Id), "save_peer_old", "peer-old");
        WriteSavePair(ctx.Paths.GetProfileSavesDir(peer.Id), "save_same_name", "peer-original");
        var peerMeta = ctx.Repo.GetProfile(peer.Id)!;
        peerMeta.Saves["save_peer_old"] = new SaveEntryMetadata { SaveName = "save_peer_old", Kind = SaveKind.Manual, StoredInDirectory = ctx.Paths.GetProfileSavesDir(peer.Id) };
        peerMeta.Saves["save_same_name"] = new SaveEntryMetadata { SaveName = "save_same_name", Kind = SaveKind.Manual, StoredInDirectory = ctx.Paths.GetProfileSavesDir(peer.Id) };
        ctx.Repo.SaveProfileMetadata(peerMeta);

        Manifest manifest = ctx.Store.LoadOrCreate(ctx.Paths.ManifestPath);
        manifest.SyncGroupProfileIds = new List<string> { "default", peer.Id };
        manifest.SyncScope = SyncScope.ManualOnly;
        ctx.Store.Save(ctx.Paths.ManifestPath, manifest);

        // Save manual with colliding name -> peer keeps original AND gets collision-safe copy
        WriteSavePair(_gameRoot, "save_same_name", "source-new");
        SaveRoutePlan manualPlan = ctx.Router.PrepareSavePrefix("save_same_name", false, false, null, null);
        ctx.Router.CompleteSavePostfix(manualPlan, true, null);

        // Save autosave -> skipped because SyncScope is ManualOnly
        WriteSavePair(_gameRoot, "autosave_1", "source-auto");
        SaveRoutePlan autoPlan = ctx.Router.PrepareSavePrefix("autosave_1", true, false, null, null);
        ctx.Router.CompleteSavePostfix(autoPlan, true, null);

        peerMeta = ctx.Repo.GetProfile(peer.Id)!;
        Assert.Equal("peer-original", File.ReadAllText(Path.Combine(ctx.Paths.GetProfileSavesDir(peer.Id), "save_same_name.sav")));
        Assert.True(File.Exists(Path.Combine(ctx.Paths.GetProfileSavesDir(peer.Id), "save_peer_old.sav")));
        Assert.Contains(peerMeta.Saves.Keys, k => k.StartsWith("sync_default_save_same_name"));
        Assert.DoesNotContain(peerMeta.Saves.Keys, k => k.Contains("autosave_1"));
    }

    [Fact]
    public void DeleteSave_RemovesOnlyFromActiveProfile_NeverFromSyncGroupTargets()
    {
        var ctx = Setup();
        ProfileMetadata peer = ctx.Repo.CreateEmptyProfile("Peer Keep");
        WriteSavePair(_gameRoot, "save_shared", "shared-data");

        Manifest manifest = ctx.Store.LoadOrCreate(ctx.Paths.ManifestPath);
        manifest.SyncGroupProfileIds = new List<string> { "default", peer.Id };
        manifest.SyncScope = SyncScope.Both;
        ctx.Store.Save(ctx.Paths.ManifestPath, manifest);

        SaveRoutePlan plan = ctx.Router.PrepareSavePrefix("save_shared", false, false, null, null);
        ctx.Router.CompleteSavePostfix(plan, true, null);

        Assert.True(File.Exists(Path.Combine(ctx.Paths.GetProfileSavesDir("default"), "save_shared.sav")));
        Assert.True(File.Exists(Path.Combine(ctx.Paths.GetProfileSavesDir(peer.Id), "save_shared.sav")));

        ctx.Router.HandleDeleteSave("save_shared");

        Assert.False(File.Exists(Path.Combine(ctx.Paths.GetProfileSavesDir("default"), "save_shared.sav")));
        Assert.DoesNotContain("save_shared", ctx.Repo.GetProfile("default")!.Saves.Keys);
        // Peer MUST still have its copy
        Assert.True(File.Exists(Path.Combine(ctx.Paths.GetProfileSavesDir(peer.Id), "save_shared.sav")));
        Assert.Contains("save_shared", ctx.Repo.GetProfile(peer.Id)!.Saves.Keys);
    }

    [Fact]
    public void SendSaveToProfiles_ReplicatesSingleSelectedSaveAndSidecar()
    {
        var ctx = Setup();
        WriteSavePair(_gameRoot, "save_pick_me", "pick-payload");
        string slotsDir = Path.Combine(_gameRoot, "NivalisCharacterProfile", "Slots");
        Directory.CreateDirectory(slotsDir);
        File.WriteAllText(Path.Combine(slotsDir, "PICK.json"), "{\"SaveName\":\"save_pick_me\",\"ProfileId\":\"x\"}");

        SaveRoutePlan plan = ctx.Router.PrepareSavePrefix("save_pick_me", false, false, null, null);
        ctx.Router.CompleteSavePostfix(plan, true, null);

        ProfileMetadata destA = ctx.Repo.CreateEmptyProfile("Dest A");
        ProfileMetadata destB = ctx.Repo.CreateEmptyProfile("Dest B");

        int replicated = ctx.Sync.SendSaveToProfiles("default", "save_pick_me", new[] { destA.Id, destB.Id });

        Assert.Equal(2, replicated);
        Assert.True(File.Exists(Path.Combine(ctx.Paths.GetProfileSavesDir(destA.Id), "save_pick_me.sav")));
        Assert.True(File.Exists(Path.Combine(ctx.Paths.GetProfileSidecarsDir(destA.Id), "PICK.json")));
        Assert.True(File.Exists(Path.Combine(ctx.Paths.GetProfileSavesDir(destB.Id), "save_pick_me.sav")));
        Assert.True(File.Exists(Path.Combine(ctx.Paths.GetProfileSidecarsDir(destB.Id), "PICK.json")));
    }
}
