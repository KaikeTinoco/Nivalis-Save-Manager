namespace NivalisSaveManager.Core.Models;

public sealed class ForkOrigin
{
    public string SourceProfileId { get; set; } = string.Empty;
    public string SourceProfileName { get; set; } = string.Empty;
    public string SourceSaveName { get; set; } = string.Empty;
    public DateTime ForkedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class SaveHeaderSummary
{
    public int GameDay { get; set; }
    public string GameTimeText { get; set; } = string.Empty;
    public int MoneyLimCents { get; set; }
    public int ActiveQuestCount { get; set; }
    public int OwnedPropertyCount { get; set; }
    public int UnixTimestamp { get; set; }
    public bool IsAutoSave { get; set; }
}

public sealed class SaveEntryMetadata
{
    public string SaveName { get; set; } = string.Empty;
    public SaveKind Kind { get; set; } = SaveKind.Manual;
    public string? TriggerReason { get; set; }
    public string? TriggerContext { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastWriteUtc { get; set; } = DateTime.UtcNow;
    public long FileSizeBytes { get; set; }
    public string? ReplicatedFromProfileId { get; set; }
    public string? StoredInDirectory { get; set; }
    public SaveHeaderSummary? Header { get; set; }
}

public sealed class ProfileMetadata
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string ColorTag { get; set; } = "cyan";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastPlayedAtUtc { get; set; } = DateTime.UtcNow;
    public ForkOrigin? ForkOrigin { get; set; }
    public Dictionary<string, SaveEntryMetadata> Saves { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
