namespace NivalisSaveManager.Core.Models;

public sealed class Manifest
{
    public int SchemaVersion { get; set; } = 1;
    public string ActiveProfileId { get; set; } = "default";
    public List<string> SyncGroupProfileIds { get; set; } = new();
    public SyncScope SyncScope { get; set; } = SyncScope.Both;
    public string? AutoSaveTargetProfileId { get; set; }
    public string AutoSaveCustomDirectory { get; set; } = string.Empty;
    public bool FirstRunMigrated { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed record StoragePaths(
    string GameSaveRoot,
    string RepositoryRoot,
    string? CustomAutoSaveRoot,
    bool SteamCloudCompatibleMirror,
    bool MirrorAutoSavesToGameRoot)
{
    public string ManifestPath => Path.Combine(RepositoryRoot, "manifest.json");
    public string GetProfilesRoot() => Path.Combine(RepositoryRoot, "Profiles");
    public string GetProfileDir(string profileId) => Path.Combine(GetProfilesRoot(), profileId);
    public string GetProfileMetadataPath(string profileId) => Path.Combine(GetProfileDir(profileId), "profile.json");
    public string GetProfileSavesDir(string profileId) => Path.Combine(GetProfileDir(profileId), "saves");
    public string GetProfileAutoSavesDir(string profileId) => Path.Combine(GetProfileDir(profileId), "autosaves");
    public string GetProfileSidecarsDir(string profileId) => Path.Combine(GetProfileDir(profileId), "sidecars");
    public string GetBackupsRoot() => Path.Combine(RepositoryRoot, "_backups");
    public string GetGameSidecarsDir() => Path.Combine(GameSaveRoot, "NivalisCharacterProfile", "Slots");

    public bool HasCustomAutoSaveRoot => !string.IsNullOrWhiteSpace(CustomAutoSaveRoot);

    public string GetEffectiveAutoSaveDir(string profileId)
    {
        if (HasCustomAutoSaveRoot)
            return Path.Combine(CustomAutoSaveRoot!, profileId);
        return GetProfileAutoSavesDir(profileId);
    }

    public bool ShouldMirrorAutoSavesToGameRoot()
        => !HasCustomAutoSaveRoot || MirrorAutoSavesToGameRoot;
}
