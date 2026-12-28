using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Services;

namespace NivalisSaveManager.Core.Storage;

public sealed record SyncSwitchResult(
    string PreviousProfileId,
    string NewProfileId,
    int FlushedFiles,
    int RestoredFiles,
    int RemovedFiles,
    string BackupPath,
    string? LatestTargetSaveName);

public sealed class AtomicDeltaSyncEngine
{
    private readonly StoragePaths _paths;
    private readonly ManifestStore _manifestStore;
    private readonly ProfileRepository _repository;
    private readonly int _maxSwitchBackups;

    public AtomicDeltaSyncEngine(
        StoragePaths paths,
        ManifestStore manifestStore,
        ProfileRepository repository,
        int maxSwitchBackups = 5)
    {
        _paths = paths;
        _manifestStore = manifestStore;
        _repository = repository;
        _maxSwitchBackups = Math.Max(1, maxSwitchBackups);
    }

    public int FlushActiveProfileToRepository()
    {
        Manifest manifest = _manifestStore.LoadOrCreate(_paths.ManifestPath);
        ProfileMetadata? active = _repository.GetProfile(manifest.ActiveProfileId);
        if (active == null || !Directory.Exists(_paths.GameSaveRoot))
            return 0;

        _repository.EnsureProfileDirectories(active.Id);
        int copied = 0;

        foreach (string file in Directory.EnumerateFiles(_paths.GameSaveRoot, "*", SearchOption.TopDirectoryOnly))
        {
            string fileName = Path.GetFileName(file);
            if (!AtomicFileOps.IsManagedSaveFileName(fileName))
                continue;

            string saveName = Path.GetFileNameWithoutExtension(fileName);
            if (AutoSaveClassifier.IsRoutedTempName(saveName))
                continue;

            SaveKind kind = active.Saves.TryGetValue(saveName, out SaveEntryMetadata? existing)
                ? existing.Kind
                : AutoSaveClassifier.Classify(saveName, isAutoSaveFlag: false, isTriggerOrigin: false);

            string dstDir = AutoSaveClassifier.IsAutoSave(kind)
                ? _paths.GetProfileAutoSavesDir(active.Id)
                : _paths.GetProfileSavesDir(active.Id);

            string dstPath = Path.Combine(dstDir, fileName);
            if (!AtomicFileOps.FilesMatchFast(file, dstPath))
            {
                AtomicFileOps.CopyFileAtomic(file, dstPath);
                copied++;
            }

            if (AtomicFileOps.IsManagedSaveDataFile(fileName))
            {
                var fi = new FileInfo(file);
                if (existing != null)
                {
                    existing.FileSizeBytes = fi.Length;
                    existing.LastWriteUtc = fi.LastWriteTimeUtc;
                    existing.StoredInDirectory = dstDir;
                }
                else
                {
                    active.Saves[saveName] = new SaveEntryMetadata
                    {
                        SaveName = saveName,
                        Kind = kind,
                        CreatedAtUtc = fi.CreationTimeUtc,
                        LastWriteUtc = fi.LastWriteTimeUtc,
                        FileSizeBytes = fi.Length,
                        StoredInDirectory = dstDir
                    };
                }

                copied += SidecarSync.CaptureSidecarsForSave(_paths.GameSaveRoot, saveName, _paths.GetProfileSidecarsDir(active.Id));
            }
        }

        _repository.SaveProfileMetadata(active);
        return copied;
    }

    public SyncSwitchResult SwitchActiveProfile(string targetProfileId)
    {
        Manifest manifest = _manifestStore.LoadOrCreate(_paths.ManifestPath);
        string previousId = manifest.ActiveProfileId;

        ProfileMetadata targetProfile = _repository.GetProfile(targetProfileId)
            ?? throw new InvalidOperationException($"Target profile '{targetProfileId}' does not exist.");

        // Step 1: clean stale temp files in GameSaveRoot and repo
        AtomicFileOps.CleanupStaleTempFiles(_paths.GameSaveRoot);
        AtomicFileOps.CleanupStaleTempFiles(_paths.RepositoryRoot);

        // Step 2: flush active profile changes to repository
        int flushed = FlushActiveProfileToRepository();

        // Step 3: create rolling pre-switch backup (snapshot of active save files)
        string backupPath = CreateRollingSwitchBackup();

        if (string.Equals(previousId, targetProfileId, StringComparison.OrdinalIgnoreCase))
        {
            return new SyncSwitchResult(previousId, targetProfileId, flushed, 0, 0, backupPath, FindLatestSaveName(targetProfile));
        }

        // Step 4: remove ONLY managed save files tracked by previous profile from GameSaveRoot
        int removed = RemovePreviousProfileSavesFromGameRoot(previousId);

        // Step 5: delta-copy target profile saves (and autosaves if mirroring enabled) + sidecars into GameSaveRoot
        Directory.CreateDirectory(_paths.GameSaveRoot);
        int restored = 0;

        restored += DeltaCopyManagedFiles(_paths.GetProfileSavesDir(targetProfile.Id), _paths.GameSaveRoot);

        if (_paths.ShouldMirrorAutoSavesToGameRoot())
        {
            string autoDir = _paths.GetEffectiveAutoSaveDir(targetProfile.Id);
            restored += DeltaCopyManagedFiles(autoDir, _paths.GameSaveRoot);
            if (!string.Equals(autoDir, _paths.GetProfileAutoSavesDir(targetProfile.Id), StringComparison.OrdinalIgnoreCase))
            {
                restored += DeltaCopyManagedFiles(_paths.GetProfileAutoSavesDir(targetProfile.Id), _paths.GameSaveRoot);
            }
        }

        restored += SidecarSync.CopyAllSidecarsToGameRoot(_paths.GetProfileSidecarsDir(targetProfile.Id), _paths.GameSaveRoot);

        // Step 6: commit manifest & target metadata atomically
        manifest.ActiveProfileId = targetProfile.Id;
        _manifestStore.Save(_paths.ManifestPath, manifest);

        targetProfile.LastPlayedAtUtc = DateTime.UtcNow;
        _repository.SaveProfileMetadata(targetProfile);

        return new SyncSwitchResult(
            previousId,
            targetProfile.Id,
            flushed,
            restored,
            removed,
            backupPath,
            FindLatestSaveName(targetProfile));
    }

    public bool StageSaveToGameRoot(string profileId, string saveName)
    {
        ProfileMetadata? profile = _repository.GetProfile(profileId);
        if (profile == null)
            return false;

        string? srcDir = _repository.ResolveSaveDirectory(profileId, saveName, profile);
        if (srcDir == null)
            return false;

        string srcSav = Path.Combine(srcDir, $"{saveName}.sav");
        if (!File.Exists(srcSav))
            return false;

        Directory.CreateDirectory(_paths.GameSaveRoot);
        string dstSav = Path.Combine(_paths.GameSaveRoot, $"{saveName}.sav");
        if (!AtomicFileOps.FilesMatchFast(srcSav, dstSav))
            AtomicFileOps.CopyFileAtomic(srcSav, dstSav);

        string srcPng = Path.Combine(srcDir, $"{saveName}.png");
        if (File.Exists(srcPng))
        {
            string dstPng = Path.Combine(_paths.GameSaveRoot, $"{saveName}.png");
            if (!AtomicFileOps.FilesMatchFast(srcPng, dstPng))
                AtomicFileOps.CopyFileAtomic(srcPng, dstPng);
        }

        SidecarSync.RestoreSidecarsForSave(_paths.GetProfileSidecarsDir(profileId), saveName, _paths.GameSaveRoot);
        return true;
    }

    private string CreateRollingSwitchBackup()
    {
        Directory.CreateDirectory(_paths.GetBackupsRoot());
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
        string backupDir = Path.Combine(_paths.GetBackupsRoot(), $"pre-switch-{stamp}");
        Directory.CreateDirectory(backupDir);

        if (Directory.Exists(_paths.GameSaveRoot))
        {
            foreach (string file in Directory.EnumerateFiles(_paths.GameSaveRoot, "*", SearchOption.TopDirectoryOnly))
            {
                string fileName = Path.GetFileName(file);
                if (!AtomicFileOps.IsManagedSaveFileName(fileName))
                    continue;
                AtomicFileOps.CopyFileAtomic(file, Path.Combine(backupDir, fileName));
            }
        }

        if (File.Exists(_paths.ManifestPath))
        {
            AtomicFileOps.CopyFileAtomic(_paths.ManifestPath, Path.Combine(backupDir, "manifest.json"));
        }

        // Prune oldest pre-switch backups beyond _maxSwitchBackups
        string[] existing = Directory.GetDirectories(_paths.GetBackupsRoot(), "pre-switch-*")
            .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        for (int i = _maxSwitchBackups; i < existing.Length; i++)
        {
            try
            {
                Directory.Delete(existing[i], recursive: true);
            }
            catch { }
        }

        return backupDir;
    }

    private int RemovePreviousProfileSavesFromGameRoot(string previousProfileId)
    {
        if (!Directory.Exists(_paths.GameSaveRoot))
            return 0;

        ProfileMetadata? prevMeta = _repository.GetProfile(previousProfileId);
        var trackedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (prevMeta != null)
        {
            foreach (string name in prevMeta.Saves.Keys)
                trackedNames.Add(name);
        }

        int removed = 0;
        foreach (string file in Directory.EnumerateFiles(_paths.GameSaveRoot, "*", SearchOption.TopDirectoryOnly).ToList())
        {
            string fileName = Path.GetFileName(file);
            if (!AtomicFileOps.IsManagedSaveFileName(fileName))
                continue;

            string saveName = Path.GetFileNameWithoutExtension(fileName);
            if (trackedNames.Count > 0 && !trackedNames.Contains(saveName))
                continue;

            try
            {
                File.Delete(file);
                removed++;
            }
            catch { }
        }

        return removed;
    }

    private static int DeltaCopyManagedFiles(string sourceDir, string destinationDir)
    {
        if (!Directory.Exists(sourceDir))
            return 0;

        int copied = 0;
        foreach (string file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.TopDirectoryOnly))
        {
            string fileName = Path.GetFileName(file);
            if (!AtomicFileOps.IsManagedSaveFileName(fileName))
                continue;

            string dst = Path.Combine(destinationDir, fileName);
            if (!AtomicFileOps.FilesMatchFast(file, dst))
            {
                AtomicFileOps.CopyFileAtomic(file, dst);
                copied++;
            }
        }
        return copied;
    }

    private static string? FindLatestSaveName(ProfileMetadata profile)
    {
        if (profile.Saves.Count == 0)
            return null;

        return profile.Saves.Values
            .OrderByDescending(s => s.LastWriteUtc)
            .ThenByDescending(s => s.CreatedAtUtc)
            .Select(s => s.SaveName)
            .FirstOrDefault();
    }
}
