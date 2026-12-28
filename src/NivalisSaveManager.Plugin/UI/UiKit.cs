using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisSaveManager.Plugin.UI;

public sealed class ScrollViewWidgets
{
    public GameObject Root { get; init; } = null!;
    public RectTransform Viewport { get; init; } = null!;
    public RectTransform Content { get; init; } = null!;
    public ScrollRect Scroll { get; init; } = null!;
    public Image TrackBg { get; init; } = null!;
    public Image HandleBg { get; init; } = null!;
}

public static class UiKit
{
    private static readonly Dictionary<string, Sprite> SpriteCache = new(StringComparer.Ordinal);
    private static TMP_FontAsset? _cachedFont;

    public static TMP_FontAsset? FindFont()
    {
        if (_cachedFont != null) return _cachedFont;
        try
        {
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (fonts != null && fonts.Length > 0)
            {
                _cachedFont = fonts[0];
                foreach (var f in fonts)
                {
                    if (f != null && (f.name.Contains("Liberation") || f.name.Contains("Inter") || f.name.Contains("Roboto") || f.name.Contains("Body")))
                    {
                        _cachedFont = f;
                        break;
                    }
                }
            }
        }
        catch { }
        return _cachedFont;
    }

    public static Sprite GetRoundedSolid(int radius = 8)
    {
        radius = Math.Clamp(radius, 2, 14);
        string key = $"solid_{radius}";
        if (SpriteCache.TryGetValue(key, out var cached) && cached != null)
            return cached;

        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float r = radius;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, r, size - r);
                float cy = Mathf.Clamp(y + 0.5f, r, size - r);
                float dist = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                float a = (x + 0.5f >= r && x + 0.5f <= size - r && y + 0.5f >= r && y + 0.5f <= size - r)
                    ? 1f
                    : Mathf.Clamp01(r + 0.5f - dist);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();

        float border = Math.Clamp(radius + 2, 4, 14);
        var sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        SpriteCache[key] = sprite;
        return sprite;
    }

    public static GameObject CreateRoundedPanel(string name, Transform parent, Color color, int radius = 8)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.sprite = GetRoundedSolid(radius);
        img.type = Image.Type.Sliced;
        img.color = color;
        return go;
    }

    public static GameObject CreateFlatPanel(string name, Transform parent, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        return go;
    }

    public static void Stretch(RectTransform rt, float left = 0f, float right = 0f, float top = 0f, float bottom = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    public static LayoutElement SetLayoutSize(GameObject go, float minW = -1f, float prefW = -1f, float flexW = -1f,
        float minH = -1f, float prefH = -1f, float flexH = -1f)
    {
        var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        if (minW >= 0f) le.minWidth = minW;
        if (prefW >= 0f) le.preferredWidth = prefW;
        if (flexW >= 0f) le.flexibleWidth = flexW;
        if (minH >= 0f) le.minHeight = minH;
        if (prefH >= 0f) le.preferredHeight = prefH;
        if (flexH >= 0f) le.flexibleHeight = flexH;
        return le;
    }

    public static TextMeshProUGUI CreateText(string name, Transform parent, string text, float fontSize, Color color,
        FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.Left, bool wrap = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        var font = FindFont();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.enableWordWrapping = wrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    public static Button CreateButton(string name, Transform parent, string label, Color bgColor, Color textColor,
        float fontSize, Action onClick, int radius = 5)
    {
        var go = CreateRoundedPanel(name, parent, bgColor, radius);
        var img = go.GetComponent<Image>();
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
        colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.45f);
        btn.colors = colors;
        btn.onClick.AddListener((UnityAction)(() => onClick()));

        var tmp = CreateText("Label", go.transform, label, fontSize, textColor, FontStyles.Bold, TextAlignmentOptions.Center, wrap: false);
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        Stretch(tmp.rectTransform, 6f, 6f, 2f, 2f);

        float autoW = Mathf.Max(56f, label.Length * (fontSize * 0.66f) + 28f);
        SetLayoutSize(go, minW: autoW, prefW: autoW, minH: 30f, prefH: 30f);
        return btn;
    }

    public static TMP_InputField CreateInputField(string name, Transform parent, string value, string placeholder,
        SaveManagerTheme theme, float fontSize = 13f)
    {
        var go = CreateRoundedPanel(name, parent, theme.BgHeader, 5);
        var input = go.AddComponent<TMP_InputField>();

        var textArea = new GameObject("TextArea");
        textArea.transform.SetParent(go.transform, false);
        var taRt = textArea.AddComponent<RectTransform>();
        Stretch(taRt, 8f, 8f, 4f, 4f);
        textArea.AddComponent<RectMask2D>();

        var ph = CreateText("Placeholder", textArea.transform, placeholder, fontSize, theme.TextMuted, FontStyles.Italic, TextAlignmentOptions.MidlineLeft);
        Stretch(ph.rectTransform);
        var txt = CreateText("Text", textArea.transform, value, fontSize, theme.TextPrimary, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        Stretch(txt.rectTransform);
        txt.raycastTarget = true;

        input.textViewport = taRt;
        input.textComponent = txt;
        input.placeholder = ph;
        input.text = value;
        input.caretColor = theme.Accent;
        input.customCaretColor = true;
        input.selectionColor = new Color(theme.Accent.r, theme.Accent.g, theme.Accent.b, 0.30f);
        return input;
    }

    public static ScrollViewWidgets CreateScrollView(string name, Transform parent, SaveManagerTheme theme, float spacing = 6f, int pad = 6)
    {
        var root = CreateFlatPanel(name, parent, new Color(0f, 0f, 0f, 0f));
        var rootImg = root.GetComponent<Image>();
        rootImg.raycastTarget = true;

        var scroll = root.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 36f;

        var viewportGo = new GameObject("Viewport");
        viewportGo.transform.SetParent(root.transform, false);
        var vpRt = viewportGo.AddComponent<RectTransform>();
        Stretch(vpRt, 0f, 10f, 0f, 0f);
        viewportGo.AddComponent<RectMask2D>();
        var vpImg = viewportGo.AddComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0.001f);

        var contentGo = new GameObject("Content");
        contentGo.transform.SetParent(viewportGo.transform, false);
        var contentRt = contentGo.AddComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.offsetMin = Vector2.zero;
        contentRt.offsetMax = Vector2.zero;

        var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(pad, pad, pad, pad);
        vlg.spacing = spacing;
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var fitter = contentGo.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Visible scrollbar
        var sbGo = CreateRoundedPanel("Scrollbar", root.transform, theme.ScrollbarTrack, 3);
        var sbRt = sbGo.GetComponent<RectTransform>();
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.offsetMin = new Vector2(-8f, 2f);
        sbRt.offsetMax = new Vector2(-2f, -2f);

        var handleGo = CreateRoundedPanel("Handle", sbGo.transform, theme.ScrollbarHandle, 3);
        var handleRt = handleGo.GetComponent<RectTransform>();
        Stretch(handleRt);

        var sb = sbGo.AddComponent<Scrollbar>();
        sb.handleRect = handleRt;
        sb.targetGraphic = handleGo.GetComponent<Image>();
        sb.direction = Scrollbar.Direction.BottomToTop;

        scroll.viewport = vpRt;
        scroll.content = contentRt;
        scroll.verticalScrollbar = sb;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        return new ScrollViewWidgets
        {
            Root = root,
            Viewport = vpRt,
            Content = contentRt,
            Scroll = scroll,
            TrackBg = sbGo.GetComponent<Image>(),
            HandleBg = handleGo.GetComponent<Image>()
        };
    }

    public static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            child.SetParent(null, false);
            UnityEngine.Object.Destroy(child.gameObject);
        }
    }

    public static Sprite? LoadPngThumbnail(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;

            byte[] bytes = File.ReadAllBytes(path);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            if (!ImageConversion.LoadImage(tex, bytes))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        }
        catch
        {
            return null;
        }
    }
}
