using UnityEngine;

namespace NivalisSaveManager.Plugin.UI;

public sealed class SaveManagerTheme
{
    public string Name { get; init; } = "Obsidian";

    public Color BgBackdrop { get; init; }
    public Color BgWindow { get; init; }
    public Color BgHeader { get; init; }
    public Color BgSurface { get; init; }
    public Color BgCard { get; init; }
    public Color BgRowAlt { get; init; }
    public Color BgButton { get; init; }
    public Color BgButtonClose { get; init; }
    public Color Border { get; init; }
    public Color BorderSubtle { get; init; }
    public Color Accent { get; init; }
    public Color AccentDim { get; init; }
    public Color TextPrimary { get; init; }
    public Color TextSecondary { get; init; }
    public Color TextMuted { get; init; }
    public Color Good { get; init; }
    public Color Warning { get; init; }
    public Color Critical { get; init; }
    public Color ScrollbarTrack { get; init; }
    public Color ScrollbarHandle { get; init; }

    private static Color Hex(string hex, float alpha = 1f)
    {
        string h = hex.Trim().TrimStart('#');
        if (h.Length != 6) return new Color(1f, 1f, 1f, alpha);
        int r = Convert.ToInt32(h.Substring(0, 2), 16);
        int g = Convert.ToInt32(h.Substring(2, 2), 16);
        int b = Convert.ToInt32(h.Substring(4, 2), 16);
        return new Color(r / 255f, g / 255f, b / 255f, alpha);
    }

    public static readonly SaveManagerTheme Obsidian = Make("Obsidian", "#68D2E8", "#1D4E5F", "#0D0F12", "#121417", "#181B20", "#1E2229");
    public static readonly SaveManagerTheme Amber = Make("Amber", "#F2BE52", "#594114", "#100D0A", "#16120E", "#1D1813", "#241E18");
    public static readonly SaveManagerTheme Cyan = Make("Cyan", "#4EE1E8", "#124A4F", "#0A1014", "#0E161B", "#141F26", "#1A2932");
    public static readonly SaveManagerTheme Emerald = Make("Emerald", "#5FD99A", "#184F35", "#0A110E", "#0E1713", "#14201B", "#1B2A23");
    public static readonly SaveManagerTheme Crimson = Make("Crimson", "#F87272", "#5A2126", "#120B0C", "#180F11", "#201517", "#281B1E");
    public static readonly SaveManagerTheme Violet = Make("Violet", "#B595FF", "#3F2B6B", "#0E0C14", "#14111C", "#1B1726", "#231E31");
    public static readonly SaveManagerTheme Mono = Make("Mono", "#E2E8F0", "#38414E", "#0D0E10", "#131417", "#1A1C20", "#22252A");

    public static readonly IReadOnlyList<SaveManagerTheme> All = new[]
    {
        Obsidian, Amber, Cyan, Emerald, Crimson, Violet, Mono
    };

    public static SaveManagerTheme ByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Obsidian;
        return All.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Obsidian;
    }

    public static SaveManagerTheme NextTheme(SaveManagerTheme current)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Name, current.Name, StringComparison.OrdinalIgnoreCase))
                return All[(i + 1) % All.Count];
        }
        return Obsidian;
    }

    private static SaveManagerTheme Make(string name, string accent, string accentDim, string header, string window, string surface, string card) => new()
    {
        Name = name,
        BgBackdrop = Hex("#06080B", 0.58f),
        BgWindow = Hex(window, 0.97f),
        BgHeader = Hex(header, 0.98f),
        BgSurface = Hex(surface, 0.96f),
        BgCard = Hex(card, 0.96f),
        BgRowAlt = Hex("#1A1F26", 0.90f),
        BgButton = Hex("#242B35", 1f),
        BgButtonClose = Hex("#5C2229", 1f),
        Border = Hex("#3A4554", 0.85f),
        BorderSubtle = Hex("#2B3440", 0.78f),
        Accent = Hex(accent),
        AccentDim = Hex(accentDim),
        TextPrimary = Hex("#F0F3F7"),
        TextSecondary = Hex("#C6D0DC"),
        TextMuted = Hex("#94A3B4"),
        Good = Hex("#5CD68D"),
        Warning = Hex("#F2BE52"),
        Critical = Hex("#F87272"),
        ScrollbarTrack = Hex("#0F1216"),
        ScrollbarHandle = Hex("#4D5B6E")
    };
}
