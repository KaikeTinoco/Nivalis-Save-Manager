using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NivalisSaveManager.Core.Storage;

public static class AtomicFileOps
{
    public const string TempSuffix = ".nsm.tmp";

    private static readonly HashSet<string> ProtectedFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "global.sav",
        "graphicsSettings.cfg",
        "settings.cfg",
        "Player.log",
        "Player-prev.log"
    };

    private static readonly Regex InvalidSlugChars = new(@"[^a-z0-9\-]+", RegexOptions.Compiled);
    private static readonly Regex MultiDash = new(@"-{2,}", RegexOptions.Compiled);

    public static bool IsManagedSaveFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return false;

        string name = Path.GetFileName(fileName);
        if (ProtectedFileNames.Contains(name))
            return false;

        if (name.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase))
            return false;

        string ext = Path.GetExtension(name);
        return string.Equals(ext, ".sav", StringComparison.OrdinalIgnoreCase)
               || string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsManagedSaveDataFile(string fileName)
    {
        if (!IsManagedSaveFileName(fileName))
            return false;
        return string.Equals(Path.GetExtension(fileName), ".sav", StringComparison.OrdinalIgnoreCase);
    }

    public static string SanitizeSlug(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return "profile";

        string normalized = displayName.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (char c in normalized)
        {
            UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark)
                continue;

            char lower = char.ToLowerInvariant(c);
            if ((lower >= 'a' && lower <= 'z') || (lower >= '0' && lower <= '9'))
                sb.Append(lower);
            else if (char.IsWhiteSpace(lower) || lower == '_' || lower == '-')
                sb.Append('-');
        }

        string slug = MultiDash.Replace(InvalidSlugChars.Replace(sb.ToString(), "-"), "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? "profile" : (slug.Length > 48 ? slug[..48].Trim('-') : slug);
    }

    public static void WriteAllTextAtomic(string path, string content)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string tempPath = path + TempSuffix;
        File.WriteAllText(tempPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, path, overwrite: true);
    }

    public static void CopyFileAtomic(string sourcePath, string destinationPath)
    {
        string? dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string tempPath = destinationPath + TempSuffix;
        File.Copy(sourcePath, tempPath, overwrite: true);

        try
        {
            File.SetLastWriteTimeUtc(tempPath, File.GetLastWriteTimeUtc(sourcePath));
        }
        catch { }

        File.Move(tempPath, destinationPath, overwrite: true);
    }

    public static bool FilesMatchFast(string pathA, string pathB)
    {
        if (!File.Exists(pathA) || !File.Exists(pathB))
            return false;

        var infoA = new FileInfo(pathA);
        var infoB = new FileInfo(pathB);
        if (infoA.Length != infoB.Length)
            return false;

        double diffSeconds = Math.Abs((infoA.LastWriteTimeUtc - infoB.LastWriteTimeUtc).TotalSeconds);
        return diffSeconds <= 2.0;
    }

    public static int CleanupStaleTempFiles(string directory)
    {
        if (!Directory.Exists(directory))
            return 0;

        int removed = 0;
        foreach (string file in Directory.EnumerateFiles(directory, "*" + TempSuffix, SearchOption.TopDirectoryOnly))
        {
            try
            {
                File.Delete(file);
                removed++;
            }
            catch { }
        }
        return removed;
    }
}
