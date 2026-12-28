using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Storage;

namespace NivalisSaveManager.Core.Services;

public sealed class SimultaneousSyncCoordinator
{
    private readonly StoragePaths _paths;
    private readonly ManifestStore _manifestStore;
    private readonly ProfileRepository _repository;

    public SimultaneousSyncCoordinator(
        StoragePaths paths,
        ManifestStore manifestStore,
        ProfileRepository repository)
    {
        _paths = paths;
        _manifestStore = manifestStore;
        _repository = repository;
    }

    public IReadOnlyList<string> ReplicateIfConfigured(
        string sourceProfileId,
        string saveName,
        SaveKind kind,
        SaveHeaderSummary? header)
    {
        Manifest manifest = _manifestStore.LoadOrCreate(_paths.ManifestPath);
        if (manifest.SyncGroupProfileIds.Count == 0)
            return Array.Empty<string>();

        if (!MatchesSyncScope(kind, manifest.SyncScope))
            return Array.Empty<string>();

        // Only replicate if source is in the sync group
        if (!manifest.SyncGroupProfileIds.Any(id => string.Equals(id, sourceProfileId, StringComparison.OrdinalIgnoreCase)))
            return Array.Empty<string>();

        var targets = manifest.SyncGroupProfileIds
            .Where(id => !string.Equals(id, sourceProfileId, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var replicated = new List<string>();
        foreach (string targetId in targets)
        {
            if (CopySaveAdditive(sourceProfileId, saveName, targetId, kind, header))
                replicated.Add(targetId);
        }

        return replicated;
    }

    public int SendSaveToProfiles(string sourceProfileId, string saveName, IEnumerable<string> targetProfileIds)
    {
        ProfileMetadata? sourceProfile = _repository.GetProfile(sourceProfileId);
        if (sourceProfile == null)
            return 0;

        sourceProfile.Saves.TryGetValue(saveName, out SaveEntryMetadata? srcMeta);
        SaveKind kind = srcMeta?.Kind ?? AutoSaveClassifier.Classify(saveName, false, false);

        int count = 0;
        foreach (string targetId in targetProfileIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.Equals(targetId, sourceProfileId, StringComparison.OrdinalIgnoreCase))
                continue;

            if (CopySaveAdditive(sourceProfileId, saveName, targetId, kind, srcMeta?.Header))
                count++;
        }

        return count;
    }

    private bool CopySaveAdditive(
        string sourceProfileId,
        string saveName,
        string targetProfileId,
        SaveKind kind,
        SaveHeaderSummary? header)
    {
        ProfileMetadata? sourceProfile = _repository.GetProfile(sourceProfileId);
        ProfileMetadata? targetProfile = _repository.GetProfile(targetProfileId);
        if (sourceProfile == null || targetProfile == null)
            return false;

        string? srcDir = _repository.ResolveSaveDirectory(sourceProfileId, saveName, sourceProfile);
        if (srcDir == null)
            return false;

        string srcSav = Path.Combine(srcDir, $"{saveName}.sav");
        if (!File.Exists(srcSav))
            return false;

        _repository.EnsureProfileDirectories(targetProfileId);
        string targetDir = AutoSaveClassifier.IsAutoSave(kind)
            ? _paths.GetEffectiveAutoSaveDir(targetProfileId)
            : _paths.GetProfileSavesDir(targetProfileId);
        Directory.CreateDirectory(targetDir);

        string targetSaveName = ResolveNonCollidingName(targetDir, sourceProfileId, saveName, srcSav);
        string dstSav = Path.Combine(targetDir, $"{targetSaveName}.sav");
        AtomicFileOps.CopyFileAtomic(srcSav, dstSav);

        string srcPng = Path.Combine(srcDir, $"{saveName}.png");
        if (File.Exists(srcPng))
            AtomicFileOps.CopyFileAtomic(srcPng, Path.Combine(targetDir, $"{targetSaveName}.png"));

        SidecarSync.CopySidecarsBetweenProfiles(
            _paths.GetProfileSidecarsDir(sourceProfileId),
            saveName,
            _paths.GetProfileSidecarsDir(targetProfileId));

        var fi = new FileInfo(dstSav);
        sourceProfile.Saves.TryGetValue(saveName, out SaveEntryMetadata? srcMeta);
        targetProfile.Saves[targetSaveName] = new SaveEntryMetadata
        {
            SaveName = targetSaveName,
            Kind = kind,
            TriggerReason = srcMeta?.TriggerReason,
            TriggerContext = srcMeta?.TriggerContext,
            CreatedAtUtc = DateTime.UtcNow,
            LastWriteUtc = fi.LastWriteTimeUtc,
            FileSizeBytes = fi.Length,
            ReplicatedFromProfileId = sourceProfileId,
            StoredInDirectory = targetDir,
            Header = header ?? srcMeta?.Header
        };

        _repository.SaveProfileMetadata(targetProfile);
        return true;
    }

    private static string ResolveNonCollidingName(string targetDir, string sourceProfileId, string originalName, string srcSavPath)
    {
        string directPath = Path.Combine(targetDir, $"{originalName}.sav");
        if (!File.Exists(directPath) || AtomicFileOps.FilesMatchFast(srcSavPath, directPath))
            return originalName;

        string candidateBase = $"sync_{AtomicFileOps.SanitizeSlug(sourceProfileId)}_{originalName}";
        string candidate = candidateBase;
        int suffix = 2;
        while (File.Exists(Path.Combine(targetDir, $"{candidate}.sav")))
        {
            candidate = $"{candidateBase}_{suffix}";
            suffix++;
        }
        return candidate;
    }

    private static bool MatchesSyncScope(SaveKind kind, SyncScope scope) => scope switch
    {
        SyncScope.ManualOnly => kind == SaveKind.Manual,
        SyncScope.AutoSaveOnly => AutoSaveClassifier.IsAutoSave(kind),
        SyncScope.Both => true,
        _ => true
    };
}
