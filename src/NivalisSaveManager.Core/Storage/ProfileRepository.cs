using System.Text.Json;
using NivalisSaveManager.Core.Models;
using NivalisSaveManager.Core.Services;

namespace NivalisSaveManager.Core.Storage;

public sealed class ProfileRepository
{
    public const string DefaultProfileId = "default";

    private readonly StoragePaths _paths;
    private readonly ManifestStore _manifestStore;

    public StoragePaths Paths => _paths;

    public ProfileRepository(StoragePaths paths, ManifestStore manifestStore)
    {
        _paths = paths;
        _manifestStore = manifestStore;
    }

    public Manifest EnsureInitialized()
    {
        Directory.CreateDirectory(_paths.RepositoryRoot);
        Directory.CreateDirectory(_paths.GetProfilesRoot());
        Directory.CreateDirectory(_paths.GetBackupsRoot());

        Manifest manifest = _manifestStore.LoadOrCreate(_paths.ManifestPath);

        if (!manifest.FirstRunMigrated)
        {
            RunFirstTimeMigration(manifest);
        }
        else if (GetProfile(manifest.ActiveProfileId) == null)
        {
            ProfileMetadata? first = ListProfiles().FirstOrDefault();
            if (first == null)
            {
                first = CreateProfileInternal(DefaultProfileId, "Default", "Imported saves", "cyan", null);
            }
            manifest.ActiveProfileId = first.Id;
            _manifestStore.Save(_paths.ManifestPath, manifest);
        }

        return manifest;
    }

    private void RunFirstTimeMigration(Manifest manifest)
    {
        ProfileMetadata defaultProfile = GetProfile(DefaultProfileId)
            ?? CreateProfileInternal(DefaultProfileId, "Default", "Default profile migrated from game saves", "cyan", null);

        string backupDir = Path.Combine(_paths.GetBackupsRoot(), $"pre-migration-{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}");
        bool createdBackup = false;

        if (Directory.Exists(_paths.GameSaveRoot))
        {
            foreach (string file in Directory.EnumerateFiles(_paths.GameSaveRoot, "*", SearchOption.TopDirectoryOnly))
            {
                string fileName = Path.GetFileName(file);
                if (!AtomicFileOps.IsManagedSaveFileName(fileName))
                    continue;

                if (!createdBackup)
                {
                    Directory.CreateDirectory(backupDir);
                    createdBackup = true;
                }

                AtomicFileOps.CopyFileAtomic(file, Path.Combine(backupDir, fileName));

                string saveName = Path.GetFileNameWithoutExtension(fileName);
                SaveKind kind = AutoSaveClassifier.Classify(saveName, isAutoSaveFlag: false, isTriggerOrigin: false);
                string dstDir = AutoSaveClassifier.IsAutoSave(kind)
                    ? _paths.GetProfileAutoSavesDir(defaultProfile.Id)
                    : _paths.GetProfileSavesDir(defaultProfile.Id);

                AtomicFileOps.CopyFileAtomic(file, Path.Combine(dstDir, fileName));

                if (AtomicFileOps.IsManagedSaveDataFile(fileName))
                {
                    var fi = new FileInfo(file);
                    defaultProfile.Saves[saveName] = new SaveEntryMetadata
                    {
                        SaveName = saveName,
                        Kind = kind,
                        CreatedAtUtc = fi.CreationTimeUtc,
                        LastWriteUtc = fi.LastWriteTimeUtc,
                        FileSizeBytes = fi.Length,
                        StoredInDirectory = dstDir
                    };
                    SidecarSync.CaptureSidecarsForSave(_paths.GameSaveRoot, saveName, _paths.GetProfileSidecarsDir(defaultProfile.Id));
                }
            }
        }

        SaveProfileMetadata(defaultProfile);
        manifest.ActiveProfileId = defaultProfile.Id;
        manifest.FirstRunMigrated = true;
        _manifestStore.Save(_paths.ManifestPath, manifest);
    }

    public ProfileMetadata CreateEmptyProfile(string displayName, string description = "", string colorTag = "cyan")
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new ArgumentException("Profile display name is required.", nameof(displayName));

        string id = AllocateUniqueId(displayName);
        return CreateProfileInternal(id, displayName.Trim(), description.Trim(), colorTag, forkOrigin: null);
    }

    public ProfileMetadata ForkFromSave(string sourceProfileId, string sourceSaveName, string newDisplayName, string description = "")
    {
        ProfileMetadata sourceProfile = GetProfile(sourceProfileId)
            ?? throw new InvalidOperationException($"Source profile '{sourceProfileId}' not found.");

        string? sourceDir = ResolveSaveDirectory(sourceProfileId, sourceSaveName, sourceProfile);
        if (sourceDir == null)
            throw new FileNotFoundException($"Save '{sourceSaveName}' not found in profile '{sourceProfileId}'.");

        string sourceSav = Path.Combine(sourceDir, $"{sourceSaveName}.sav");
        if (!File.Exists(sourceSav))
            throw new FileNotFoundException($"Save file '{sourceSav}' not found.");

        string newId = AllocateUniqueId(newDisplayName);
        var forkOrigin = new ForkOrigin
        {
            SourceProfileId = sourceProfile.Id,
            SourceProfileName = sourceProfile.DisplayName,
            SourceSaveName = sourceSaveName,
            ForkedAtUtc = DateTime.UtcNow
        };

        ProfileMetadata forked = CreateProfileInternal(newId, newDisplayName.Trim(), description.Trim(), "amber", forkOrigin);

        string dstDir = _paths.GetProfileSavesDir(forked.Id);
        string dstSav = Path.Combine(dstDir, $"{sourceSaveName}.sav");
        AtomicFileOps.CopyFileAtomic(sourceSav, dstSav);

        string sourcePng = Path.Combine(sourceDir, $"{sourceSaveName}.png");
        if (File.Exists(sourcePng))
            AtomicFileOps.CopyFileAtomic(sourcePng, Path.Combine(dstDir, $"{sourceSaveName}.png"));

        SidecarSync.CopySidecarsBetweenProfiles(
            _paths.GetProfileSidecarsDir(sourceProfile.Id),
            sourceSaveName,
            _paths.GetProfileSidecarsDir(forked.Id));

        // Also capture straight from GameSaveRoot in case sidecar was created recently
        SidecarSync.CaptureSidecarsForSave(_paths.GameSaveRoot, sourceSaveName, _paths.GetProfileSidecarsDir(forked.Id));

        var fi = new FileInfo(dstSav);
        sourceProfile.Saves.TryGetValue(sourceSaveName, out SaveEntryMetadata? srcMeta);
        forked.Saves[sourceSaveName] = new SaveEntryMetadata
        {
            SaveName = sourceSaveName,
            Kind = SaveKind.Manual,
            CreatedAtUtc = srcMeta?.CreatedAtUtc ?? fi.CreationTimeUtc,
            LastWriteUtc = fi.LastWriteTimeUtc,
            FileSizeBytes = fi.Length,
            ReplicatedFromProfileId = sourceProfile.Id,
            StoredInDirectory = dstDir,
            Header = srcMeta?.Header
        };

        SaveProfileMetadata(forked);
        return forked;
    }

    public ProfileMetadata RenameProfile(string profileId, string newDisplayName)
    {
        if (string.IsNullOrWhiteSpace(newDisplayName))
            throw new ArgumentException("Profile display name cannot be empty.", nameof(newDisplayName));

        ProfileMetadata profile = GetProfile(profileId)
            ?? throw new InvalidOperationException($"Profile '{profileId}' not found.");

        profile.DisplayName = newDisplayName.Trim();
        SaveProfileMetadata(profile);
        return profile;
    }

    public void DeleteProfile(string profileId)
    {
        Manifest manifest = _manifestStore.LoadOrCreate(_paths.ManifestPath);
        if (string.Equals(profileId, manifest.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot delete the currently active profile.");

        IReadOnlyList<ProfileMetadata> all = ListProfiles();
        if (all.Count <= 1)
            throw new InvalidOperationException("Cannot delete the last remaining profile.");

        string dir = _paths.GetProfileDir(profileId);
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);

        bool changed = manifest.SyncGroupProfileIds.RemoveAll(id => string.Equals(id, profileId, StringComparison.OrdinalIgnoreCase)) > 0;
        if (string.Equals(manifest.AutoSaveTargetProfileId, profileId, StringComparison.OrdinalIgnoreCase))
        {
            manifest.AutoSaveTargetProfileId = null;
            changed = true;
        }
        if (changed)
            _manifestStore.Save(_paths.ManifestPath, manifest);
    }

    public IReadOnlyList<ProfileMetadata> ListProfiles()
    {
        string profilesRoot = _paths.GetProfilesRoot();
        if (!Directory.Exists(profilesRoot))
            return Array.Empty<ProfileMetadata>();

        var list = new List<ProfileMetadata>();
        foreach (string dir in Directory.EnumerateDirectories(profilesRoot))
        {
            string metaPath = Path.Combine(dir, "profile.json");
            if (!File.Exists(metaPath))
                continue;

            try
            {
                ProfileMetadata? meta = JsonSerializer.Deserialize<ProfileMetadata>(File.ReadAllText(metaPath), ManifestStore.JsonOptions);
                if (meta != null && !string.IsNullOrWhiteSpace(meta.Id))
                    list.Add(meta);
            }
            catch { }
        }

        return list
            .OrderByDescending(p => p.Id == DefaultProfileId)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public ProfileMetadata? GetProfile(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
            return null;

        string metaPath = _paths.GetProfileMetadataPath(profileId);
        if (!File.Exists(metaPath))
            return null;

        try
        {
            return JsonSerializer.Deserialize<ProfileMetadata>(File.ReadAllText(metaPath), ManifestStore.JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public void SaveProfileMetadata(ProfileMetadata profile)
    {
        EnsureProfileDirectories(profile.Id);
        string json = JsonSerializer.Serialize(profile, ManifestStore.JsonOptions);
        AtomicFileOps.WriteAllTextAtomic(_paths.GetProfileMetadataPath(profile.Id), json);
    }

    public string? ResolveSaveDirectory(string profileId, string saveName, ProfileMetadata? metadata = null)
    {
        metadata ??= GetProfile(profileId);
        if (metadata != null && metadata.Saves.TryGetValue(saveName, out SaveEntryMetadata? entry) &&
            !string.IsNullOrWhiteSpace(entry.StoredInDirectory) &&
            File.Exists(Path.Combine(entry.StoredInDirectory, $"{saveName}.sav")))
        {
            return entry.StoredInDirectory;
        }

        string[] candidates =
        {
            _paths.GetProfileSavesDir(profileId),
            _paths.GetEffectiveAutoSaveDir(profileId),
            _paths.GetProfileAutoSavesDir(profileId)
        };

        foreach (string dir in candidates)
        {
            if (File.Exists(Path.Combine(dir, $"{saveName}.sav")))
                return dir;
        }

        return null;
    }

    public void EnsureProfileDirectories(string profileId)
    {
        Directory.CreateDirectory(_paths.GetProfileDir(profileId));
        Directory.CreateDirectory(_paths.GetProfileSavesDir(profileId));
        Directory.CreateDirectory(_paths.GetProfileAutoSavesDir(profileId));
        Directory.CreateDirectory(_paths.GetProfileSidecarsDir(profileId));
    }

    private ProfileMetadata CreateProfileInternal(string id, string displayName, string description, string colorTag, ForkOrigin? forkOrigin)
    {
        EnsureProfileDirectories(id);
        var meta = new ProfileMetadata
        {
            Id = id,
            DisplayName = displayName,
            Description = description,
            ColorTag = colorTag,
            CreatedAtUtc = DateTime.UtcNow,
            LastPlayedAtUtc = DateTime.UtcNow,
            ForkOrigin = forkOrigin
        };
        SaveProfileMetadata(meta);
        return meta;
    }

    private string AllocateUniqueId(string displayName)
    {
        string baseSlug = AtomicFileOps.SanitizeSlug(displayName);
        string candidate = baseSlug;
        int suffix = 2;
        while (Directory.Exists(_paths.GetProfileDir(candidate)))
        {
            candidate = $"{baseSlug}-{suffix}";
            suffix++;
        }
        return candidate;
    }
}
