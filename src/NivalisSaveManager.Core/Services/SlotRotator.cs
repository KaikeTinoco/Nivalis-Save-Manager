using NivalisSaveManager.Core.Models;

namespace NivalisSaveManager.Core.Services;

public static class SlotRotator
{
    public static IReadOnlyList<string> PruneAutoSaves(
        string autoSaveDir,
        ProfileMetadata profile,
        int maxSlots,
        string? gameRootToPrune)
    {
        if (maxSlots < 1)
            maxSlots = 1;

        List<SaveEntryMetadata> autoSaves = profile.Saves.Values
            .Where(s => AutoSaveClassifier.IsAutoSave(s.Kind))
            .OrderByDescending(s => s.LastWriteUtc)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ThenByDescending(s => s.SaveName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var pruned = new List<string>();
        if (autoSaves.Count <= maxSlots)
            return pruned;

        for (int i = maxSlots; i < autoSaves.Count; i++)
        {
            SaveEntryMetadata entry = autoSaves[i];
            string entryDir = !string.IsNullOrWhiteSpace(entry.StoredInDirectory)
                ? entry.StoredInDirectory!
                : autoSaveDir;

            DeleteSavePair(entryDir, entry.SaveName);
            if (!string.IsNullOrWhiteSpace(gameRootToPrune))
            {
                DeleteSavePair(gameRootToPrune!, entry.SaveName);
            }

            profile.Saves.Remove(entry.SaveName);
            pruned.Add(entry.SaveName);
        }

        return pruned;
    }

    public static void DeleteSavePair(string directory, string saveName)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return;

        foreach (string ext in new[] { ".sav", ".png" })
        {
            string path = Path.Combine(directory, saveName + ext);
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch { }
            }
        }
    }
}
