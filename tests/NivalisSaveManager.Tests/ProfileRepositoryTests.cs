using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Storage;
using Xunit;

namespace NivalisSaveManager.Tests;

public sealed class ProfileRepositoryTests : IDisposable
{
    private readonly string _rootDir;
    private readonly string _gameRoot;
    private readonly string _repoRoot;

    public ProfileRepositoryTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), $"nsm_repo_tests_{Guid.NewGuid():N}");
        _gameRoot = Path.Combine(_rootDir, "GameSaves");
        _repoRoot = Path.Combine(_rootDir, "RepoData");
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

    private StoragePaths CreatePaths(bool steamCloud = false, string? customAutoSave = null, bool mirrorAuto = true)
        => new(_gameRoot, _repoRoot, customAutoSave, steamCloud, mirrorAuto);

    private void WriteSavePair(string dir, string saveName, string payload = "sav-bytes")
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{saveName}.sav"), payload);
        File.WriteAllText(Path.Combine(dir, $"{saveName}.png"), $"png-{saveName}");
    }

    private void WriteSidecar(string gameRoot, string fileName, string saveName, string profileId = "prof-1")
    {
        string slotsDir = Path.Combine(gameRoot, "NivalisCharacterProfile", "Slots");
        Directory.CreateDirectory(slotsDir);
        string json = $"{{\n  \"SaveName\": \"{saveName}\",\n  \"ProfileId\": \"{profileId}\"\n}}";
        File.WriteAllText(Path.Combine(slotsDir, fileName), json);
    }

    [Fact]
    public void EnsureInitialized_FirstRun_CreatesPreMigrationBackup_ImportsSavesAndAutosaves_IgnoresGlobalSav()
    {
        WriteSavePair(_gameRoot, "save_2026_12_01_10_00_00", "manual-data");
        WriteSavePair(_gameRoot, "autosave_1", "nas-data");
        WriteSavePair(_gameRoot, "AUTOSAVE_2026_12_01_11_00_00", "native-data");
        File.WriteAllText(Path.Combine(_gameRoot, "global.sav"), "global-keep");
        File.WriteAllText(Path.Combine(_gameRoot, "graphicsSettings.cfg"), "gfx-keep");
        File.WriteAllText(Path.Combine(_gameRoot, "Player.log"), "log-keep");
        WriteSidecar(_gameRoot, "ABC123.json", "save_2026_12_01_10_00_00");

        var paths = CreatePaths();
        var manifestStore = new ManifestStore();
        var repo = new ProfileRepository(paths, manifestStore);

        Manifest manifest = repo.EnsureInitialized();

        Assert.True(manifest.FirstRunMigrated);
        Assert.Equal("default", manifest.ActiveProfileId);

        // Pre-migration backup exists and contains saves, not global.sav
        var backups = Directory.GetDirectories(paths.GetBackupsRoot(), "pre-migration-*");
        Assert.Single(backups);
        Assert.True(File.Exists(Path.Combine(backups[0], "save_2026_12_01_10_00_00.sav")));
        Assert.True(File.Exists(Path.Combine(backups[0], "autosave_1.sav")));
        Assert.False(File.Exists(Path.Combine(backups[0], "global.sav")));
        Assert.False(File.Exists(Path.Combine(backups[0], "graphicsSettings.cfg")));

        // Default profile imported manual & autosaves correctly
        ProfileMetadata? def = repo.GetProfile("default");
        Assert.NotNull(def);
        Assert.True(File.Exists(Path.Combine(paths.GetProfileSavesDir("default"), "save_2026_12_01_10_00_00.sav")));
        Assert.True(File.Exists(Path.Combine(paths.GetProfileAutoSavesDir("default"), "autosave_1.sav")));
        Assert.True(File.Exists(Path.Combine(paths.GetProfileAutoSavesDir("default"), "AUTOSAVE_2026_12_01_11_00_00.sav")));
        Assert.False(File.Exists(Path.Combine(paths.GetProfileSavesDir("default"), "global.sav")));
        Assert.Equal(SaveKind.Manual, def!.Saves["save_2026_12_01_10_00_00"].Kind);
        Assert.Equal(SaveKind.NivalisAutoSave, def.Saves["autosave_1"].Kind);
        Assert.Equal(SaveKind.NativeAutoSave, def.Saves["AUTOSAVE_2026_12_01_11_00_00"].Kind);
        Assert.True(File.Exists(Path.Combine(paths.GetProfileSidecarsDir("default"), "ABC123.json")));

        // Originals remain intact in GameSaveRoot
        Assert.True(File.Exists(Path.Combine(_gameRoot, "global.sav")));
        Assert.True(File.Exists(Path.Combine(_gameRoot, "save_2026_12_01_10_00_00.sav")));
    }

    [Fact]
    public void EnsureInitialized_CorruptManifest_RecoversWithoutDeletingExistingSaves()
    {
        WriteSavePair(_gameRoot, "save_keep_me", "precious");
        var paths = CreatePaths();
        Directory.CreateDirectory(paths.RepositoryRoot);
        File.WriteAllText(paths.ManifestPath, "{ not valid json !!!");

        var manifestStore = new ManifestStore();
        var repo = new ProfileRepository(paths, manifestStore);

        Manifest manifest = repo.EnsureInitialized();

        Assert.True(manifest.FirstRunMigrated);
        Assert.True(File.Exists(Path.Combine(_gameRoot, "save_keep_me.sav")));
        var corruptBackups = Directory.GetFiles(paths.RepositoryRoot, "manifest.json.corrupt-*");
        Assert.Single(corruptBackups);
    }

    [Fact]
    public void CreateEmptyProfile_GeneratesUniqueSlug_AndPersistsMetadata()
    {
        var paths = CreatePaths();
        var repo = new ProfileRepository(paths, new ManifestStore());
        repo.EnsureInitialized();

        ProfileMetadata p1 = repo.CreateEmptyProfile("Ramen Noir!");
        ProfileMetadata p2 = repo.CreateEmptyProfile("Ramen Noir!");

        Assert.Equal("ramen-noir", p1.Id);
        Assert.NotEqual(p1.Id, p2.Id);
        Assert.StartsWith("ramen-noir", p2.Id);
        Assert.True(Directory.Exists(paths.GetProfileSavesDir(p1.Id)));
        Assert.NotNull(repo.GetProfile(p1.Id));
        Assert.NotNull(repo.GetProfile(p2.Id));
    }

    [Fact]
    public void ForkFromSave_CopiesSavPngAndCharacterProfileSidecar_AndSetsForkOrigin()
    {
        WriteSavePair(_gameRoot, "save_day_14", "day14-state");
        WriteSidecar(_gameRoot, "SLOT1.json", "save_day_14", "char-a");
        var paths = CreatePaths();
        var repo = new ProfileRepository(paths, new ManifestStore());
        repo.EnsureInitialized();

        ProfileMetadata forked = repo.ForkFromSave("default", "save_day_14", "Branch Casino", "Before casino choice");

        Assert.NotNull(forked.ForkOrigin);
        Assert.Equal("default", forked.ForkOrigin!.SourceProfileId);
        Assert.Equal("Default", forked.ForkOrigin.SourceProfileName);
        Assert.Equal("save_day_14", forked.ForkOrigin.SourceSaveName);
        Assert.True(File.Exists(Path.Combine(paths.GetProfileSavesDir(forked.Id), "save_day_14.sav")));
        Assert.True(File.Exists(Path.Combine(paths.GetProfileSavesDir(forked.Id), "save_day_14.png")));
        Assert.True(File.Exists(Path.Combine(paths.GetProfileSidecarsDir(forked.Id), "SLOT1.json")));
        Assert.Contains("save_day_14", forked.Saves.Keys);
    }

    [Fact]
    public void RenameProfile_KeepsImmutableIdAndFolder_UpdatesDisplayName()
    {
        var paths = CreatePaths();
        var repo = new ProfileRepository(paths, new ManifestStore());
        repo.EnsureInitialized();

        ProfileMetadata p = repo.CreateEmptyProfile("Old Name");
        ProfileMetadata renamed = repo.RenameProfile(p.Id, "New Shiny Name");

        Assert.Equal(p.Id, renamed.Id);
        Assert.Equal("New Shiny Name", renamed.DisplayName);
        Assert.Equal("New Shiny Name", repo.GetProfile(p.Id)!.DisplayName);
    }

    [Fact]
    public void DeleteProfile_RejectsActiveOrLastProfile_AllowsInactive_PreservesChildForkOriginName()
    {
        WriteSavePair(_gameRoot, "save_base", "base");
        var paths = CreatePaths();
        var repo = new ProfileRepository(paths, new ManifestStore());
        repo.EnsureInitialized();

        Assert.Throws<InvalidOperationException>(() => repo.DeleteProfile("default"));

        ProfileMetadata parent = repo.ForkFromSave("default", "save_base", "Parent Run");
        ProfileMetadata child = repo.ForkFromSave(parent.Id, "save_base", "Child Run");

        repo.DeleteProfile(parent.Id);

        Assert.Null(repo.GetProfile(parent.Id));
        Assert.False(Directory.Exists(paths.GetProfileDir(parent.Id)));

        ProfileMetadata? reloadedChild = repo.GetProfile(child.Id);
        Assert.NotNull(reloadedChild);
        Assert.Equal("Parent Run", reloadedChild!.ForkOrigin!.SourceProfileName);
    }
}
