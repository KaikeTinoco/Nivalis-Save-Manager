using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Storage;
using Xunit;

namespace NivalisSaveManager.Tests;

public sealed class AtomicDeltaSyncEngineTests : IDisposable
{
    private readonly string _rootDir;
    private readonly string _gameRoot;
    private readonly string _repoRoot;
    private readonly string _customAutoDir;

    public AtomicDeltaSyncEngineTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), $"nsm_sync_tests_{Guid.NewGuid():N}");
        _gameRoot = Path.Combine(_rootDir, "GameSaves");
        _repoRoot = Path.Combine(_rootDir, "BepInEx", "NivalisSaveManagerData");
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

    [Fact]
    public void SwitchActiveProfile_PreservesGlobalSavGraphicsCfgLogsAndOtherModDirs()
    {
        WriteSavePair(_gameRoot, "save_default_1", "def-1");
        File.WriteAllText(Path.Combine(_gameRoot, "global.sav"), "global-data");
        File.WriteAllText(Path.Combine(_gameRoot, "graphicsSettings.cfg"), "gfx-data");
        File.WriteAllText(Path.Combine(_gameRoot, "Player.log"), "log-data");
        string otherModDir = Path.Combine(_gameRoot, "OtherMod");
        Directory.CreateDirectory(otherModDir);
        File.WriteAllText(Path.Combine(otherModDir, "state.json"), "{}");

        var paths = new StoragePaths(_gameRoot, _repoRoot, null, false, true);
        var manifestStore = new ManifestStore();
        var repo = new ProfileRepository(paths, manifestStore);
        repo.EnsureInitialized();
        var other = repo.CreateEmptyProfile("Fresh Start");
        var engine = new AtomicDeltaSyncEngine(paths, manifestStore, repo);

        SyncSwitchResult result = engine.SwitchActiveProfile(other.Id);

        Assert.Equal("default", result.PreviousProfileId);
        Assert.Equal(other.Id, result.NewProfileId);
        Assert.Null(result.LatestTargetSaveName);
        Assert.False(File.Exists(Path.Combine(_gameRoot, "save_default_1.sav")));
        Assert.True(File.Exists(Path.Combine(_gameRoot, "global.sav")));
        Assert.True(File.Exists(Path.Combine(_gameRoot, "graphicsSettings.cfg")));
        Assert.True(File.Exists(Path.Combine(_gameRoot, "Player.log")));
        Assert.True(File.Exists(Path.Combine(otherModDir, "state.json")));
    }

    [Fact]
    public void SwitchActiveProfile_FlushesNewSaves_SwapsToTarget_AndReturnsLatestSaveName()
    {
        WriteSavePair(_gameRoot, "save_alpha", "alpha-1");
        var paths = new StoragePaths(_gameRoot, _repoRoot, null, false, true);
        var manifestStore = new ManifestStore();
        var repo = new ProfileRepository(paths, manifestStore);
        repo.EnsureInitialized();
        var branch = repo.ForkFromSave("default", "save_alpha", "Branch B");
        WriteSavePair(paths.GetProfileSavesDir(branch.Id), "save_branch_newer", "branch-newer-payload");
        File.SetLastWriteTimeUtc(Path.Combine(paths.GetProfileSavesDir(branch.Id), "save_branch_newer.sav"), DateTime.UtcNow.AddMinutes(5));
        ProfileMetadata branchMeta = repo.GetProfile(branch.Id)!;
        branchMeta.Saves["save_branch_newer"] = new SaveEntryMetadata
        {
            SaveName = "save_branch_newer",
            Kind = SaveKind.Manual,
            CreatedAtUtc = DateTime.UtcNow.AddMinutes(5),
            LastWriteUtc = DateTime.UtcNow.AddMinutes(5)
        };
        repo.SaveProfileMetadata(branchMeta);

        // Player creates a new save on default before switching
        WriteSavePair(_gameRoot, "save_alpha_new", "alpha-2");

        var engine = new AtomicDeltaSyncEngine(paths, manifestStore, repo);
        SyncSwitchResult res = engine.SwitchActiveProfile(branch.Id);

        Assert.Equal("save_branch_newer", res.LatestTargetSaveName);
        Assert.True(File.Exists(Path.Combine(paths.GetProfileSavesDir("default"), "save_alpha_new.sav")));
        Assert.False(File.Exists(Path.Combine(_gameRoot, "save_alpha_new.sav")));
        Assert.True(File.Exists(Path.Combine(_gameRoot, "save_branch_newer.sav")));
    }

    [Fact]
    public void SwitchActiveProfile_DeltaCopy_SkipsUnchangedFiles()
    {
        WriteSavePair(_gameRoot, "save_shared", "same-content");
        var paths = new StoragePaths(_gameRoot, _repoRoot, null, false, true);
        var manifestStore = new ManifestStore();
        var repo = new ProfileRepository(paths, manifestStore);
        repo.EnsureInitialized();
        var branch = repo.ForkFromSave("default", "save_shared", "Mirror Branch");

        var engine = new AtomicDeltaSyncEngine(paths, manifestStore, repo);
        int flushedFirst = engine.FlushActiveProfileToRepository();
        Assert.Equal(0, flushedFirst); // already identical after migration

        SyncSwitchResult res = engine.SwitchActiveProfile(branch.Id);
        Assert.Equal(0, res.FlushedFiles);
    }

    [Fact]
    public void SwitchActiveProfile_RollingBackups_RetainsAtMostFive()
    {
        WriteSavePair(_gameRoot, "save_base", "base");
        var paths = new StoragePaths(_gameRoot, _repoRoot, null, false, true);
        var manifestStore = new ManifestStore();
        var repo = new ProfileRepository(paths, manifestStore);
        repo.EnsureInitialized();
        var p2 = repo.ForkFromSave("default", "save_base", "Second");
        var engine = new AtomicDeltaSyncEngine(paths, manifestStore, repo, maxSwitchBackups: 5);

        for (int i = 0; i < 8; i++)
        {
            string target = i % 2 == 0 ? p2.Id : "default";
            engine.SwitchActiveProfile(target);
            Thread.Sleep(5);
        }

        string[] backups = Directory.GetDirectories(paths.GetBackupsRoot(), "pre-switch-*");
        Assert.Equal(5, backups.Length);
    }

    [Fact]
    public void SwitchActiveProfile_CleansStaleTmpFiles_AndPreservesSidecars()
    {
        WriteSavePair(_gameRoot, "save_base", "base");
        string slotsDir = Path.Combine(_gameRoot, "NivalisCharacterProfile", "Slots");
        Directory.CreateDirectory(slotsDir);
        File.WriteAllText(Path.Combine(slotsDir, "S1.json"), "{\"SaveName\":\"save_base\",\"ProfileId\":\"p1\"}");
        File.WriteAllText(Path.Combine(_gameRoot, "broken.sav.nsm.tmp"), "partial");

        var paths = new StoragePaths(_gameRoot, _repoRoot, null, false, true);
        var manifestStore = new ManifestStore();
        var repo = new ProfileRepository(paths, manifestStore);
        repo.EnsureInitialized();
        var p2 = repo.CreateEmptyProfile("Empty");
        var engine = new AtomicDeltaSyncEngine(paths, manifestStore, repo);

        engine.SwitchActiveProfile(p2.Id);
        Assert.False(File.Exists(Path.Combine(_gameRoot, "broken.sav.nsm.tmp")));
        Assert.True(File.Exists(Path.Combine(paths.GetProfileSidecarsDir("default"), "S1.json")));

        // Switch back and ensure sidecar restored
        File.Delete(Path.Combine(slotsDir, "S1.json"));
        engine.SwitchActiveProfile("default");
        Assert.True(File.Exists(Path.Combine(slotsDir, "S1.json")));
    }

    [Fact]
    public void OfflineMode_RepositoryOutsideGameRoot_WorksAndRespectsMirrorAutoSavesFlag()
    {
        WriteSavePair(_gameRoot, "save_manual", "manual-data");
        WriteSavePair(_gameRoot, "autosave_1", "auto-data");
        var paths = new StoragePaths(_gameRoot, _repoRoot, _customAutoDir, SteamCloudCompatibleMirror: false, MirrorAutoSavesToGameRoot: false);
        var manifestStore = new ManifestStore();
        var repo = new ProfileRepository(paths, manifestStore);
        repo.EnsureInitialized();
        Assert.False(Directory.Exists(Path.Combine(_gameRoot, "NivalisSaveManager")));

        var p2 = repo.CreateEmptyProfile("Other");
        WriteSavePair(Path.Combine(_customAutoDir, p2.Id), "nsm_auto_quest_20261228_120000", "quest-auto");
        var p2Meta = repo.GetProfile(p2.Id)!;
        p2Meta.Saves["nsm_auto_quest_20261228_120000"] = new SaveEntryMetadata
        {
            SaveName = "nsm_auto_quest_20261228_120000",
            Kind = SaveKind.TriggerAutoSave,
            StoredInDirectory = Path.Combine(_customAutoDir, p2.Id)
        };
        repo.SaveProfileMetadata(p2Meta);

        var engine = new AtomicDeltaSyncEngine(paths, manifestStore, repo);
        engine.SwitchActiveProfile(p2.Id);

        // MirrorAutoSavesToGameRoot=false => custom autosave NOT copied automatically on switch
        Assert.False(File.Exists(Path.Combine(_gameRoot, "nsm_auto_quest_20261228_120000.sav")));

        // On-demand staging for loading from F8 panel works
        bool staged = engine.StageSaveToGameRoot(p2.Id, "nsm_auto_quest_20261228_120000");
        Assert.True(staged);
        Assert.True(File.Exists(Path.Combine(_gameRoot, "nsm_auto_quest_20261228_120000.sav")));
    }
}
