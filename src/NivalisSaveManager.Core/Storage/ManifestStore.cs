using System.Text.Json;
using System.Text.Json.Serialization;
using NivalisSaveManager.Core.Models;

namespace NivalisSaveManager.Core.Storage;

public sealed class ManifestStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public Manifest LoadOrCreate(string manifestPath)
    {
        if (!File.Exists(manifestPath))
            return new Manifest();

        try
        {
            string json = File.ReadAllText(manifestPath);
            Manifest? parsed = JsonSerializer.Deserialize<Manifest>(json, JsonOptions);
            if (parsed != null && !string.IsNullOrWhiteSpace(parsed.ActiveProfileId))
                return parsed;

            BackupCorruptFile(manifestPath);
            return new Manifest();
        }
        catch
        {
            BackupCorruptFile(manifestPath);
            return new Manifest();
        }
    }

    public void Save(string manifestPath, Manifest manifest)
    {
        manifest.UpdatedAtUtc = DateTime.UtcNow;
        string json = JsonSerializer.Serialize(manifest, JsonOptions);
        AtomicFileOps.WriteAllTextAtomic(manifestPath, json);
    }

    private static void BackupCorruptFile(string manifestPath)
    {
        try
        {
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            string backupPath = $"{manifestPath}.corrupt-{stamp}";
            File.Copy(manifestPath, backupPath, overwrite: true);
        }
        catch { }
    }
}
