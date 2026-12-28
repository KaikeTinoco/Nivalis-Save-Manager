using System.Text.Json;
using NivalisSaveManager.Core.Models;

namespace NivalisSaveManager.Core.Storage;

/// <summary>
/// Preserves optional NivalisCharacterProfile sidecar JSON files matching a SaveName.
/// Never fails if NivalisCharacterProfile is not installed.
/// </summary>
public static class SidecarSync
{
    public static int CaptureSidecarsForSave(string gameSaveRoot, string saveName, string targetSidecarsDir)
    {
        string slotsDir = Path.Combine(gameSaveRoot, "NivalisCharacterProfile", "Slots");
        if (!Directory.Exists(slotsDir))
            return 0;

        int copied = 0;
        foreach (string file in Directory.EnumerateFiles(slotsDir, "*.json", SearchOption.TopDirectoryOnly))
        {
            if (MatchesSaveName(file, saveName))
            {
                Directory.CreateDirectory(targetSidecarsDir);
                string dst = Path.Combine(targetSidecarsDir, Path.GetFileName(file));
                if (!AtomicFileOps.FilesMatchFast(file, dst))
                {
                    AtomicFileOps.CopyFileAtomic(file, dst);
                    copied++;
                }
            }
        }
        return copied;
    }

    public static int RestoreSidecarsForSave(string sourceSidecarsDir, string saveName, string gameSaveRoot)
    {
        if (!Directory.Exists(sourceSidecarsDir))
            return 0;

        string slotsDir = Path.Combine(gameSaveRoot, "NivalisCharacterProfile", "Slots");
        int copied = 0;
        foreach (string file in Directory.EnumerateFiles(sourceSidecarsDir, "*.json", SearchOption.TopDirectoryOnly))
        {
            if (MatchesSaveName(file, saveName))
            {
                Directory.CreateDirectory(slotsDir);
                string dst = Path.Combine(slotsDir, Path.GetFileName(file));
                if (!AtomicFileOps.FilesMatchFast(file, dst))
                {
                    AtomicFileOps.CopyFileAtomic(file, dst);
                    copied++;
                }
            }
        }
        return copied;
    }

    public static int CopySidecarsBetweenProfiles(string sourceSidecarsDir, string saveName, string targetSidecarsDir)
    {
        if (!Directory.Exists(sourceSidecarsDir))
            return 0;

        int copied = 0;
        foreach (string file in Directory.EnumerateFiles(sourceSidecarsDir, "*.json", SearchOption.TopDirectoryOnly))
        {
            if (MatchesSaveName(file, saveName))
            {
                Directory.CreateDirectory(targetSidecarsDir);
                string dst = Path.Combine(targetSidecarsDir, Path.GetFileName(file));
                if (!AtomicFileOps.FilesMatchFast(file, dst))
                {
                    AtomicFileOps.CopyFileAtomic(file, dst);
                    copied++;
                }
            }
        }
        return copied;
    }

    public static int CopyAllSidecarsToGameRoot(string sourceSidecarsDir, string gameSaveRoot)
    {
        if (!Directory.Exists(sourceSidecarsDir))
            return 0;

        string slotsDir = Path.Combine(gameSaveRoot, "NivalisCharacterProfile", "Slots");
        int copied = 0;
        foreach (string file in Directory.EnumerateFiles(sourceSidecarsDir, "*.json", SearchOption.TopDirectoryOnly))
        {
            Directory.CreateDirectory(slotsDir);
            string dst = Path.Combine(slotsDir, Path.GetFileName(file));
            if (!AtomicFileOps.FilesMatchFast(file, dst))
            {
                AtomicFileOps.CopyFileAtomic(file, dst);
                copied++;
            }
        }
        return copied;
    }

    private static bool MatchesSaveName(string jsonPath, string expectedSaveName)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            if (doc.RootElement.TryGetProperty("SaveName", out JsonElement prop) && prop.ValueKind == JsonValueKind.String)
            {
                return string.Equals(prop.GetString(), expectedSaveName, StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { }
        return false;
    }
}
