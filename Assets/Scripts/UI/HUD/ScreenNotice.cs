using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// On-screen notifications (top centre, under the compass): the game's messages (research finished, a machine
/// starts or stops, inventory full, first rain, a tree has grown…) appear as glassy cards with a coloured accent
/// that slide in, stay a few seconds and fade out. Up to four at once, newest on top; the same text again only
/// refreshes its card. Works while the game is paused. Built in code; <see cref="MachineText.Say"/> sends here.
/// Chat keeps only chat and command replies.
/// </summary>
public class ScreenNotice : MonoBehaviour
{
    public enum Kind { Info, Success, Warning, Error }

    const int MaxCards = 4;
    const float Width = 640f, FadeIn = 0.25f, FadeOut = 0.45f;

    class Card
    {
        public RectTransform rt; public CanvasGroup group; public TMP_Text text; public Image accent;
        public string message; public float born, life; public float y, targetY;
    }

    static ScreenNotice instance;
    readonly List<Card> cards = new List<Card>();
    RectTransform root;
    TMP_FontAsset font;
    Sprite rounded, dot;

    static readonly Color Panel = new Color(0.03f, 0.07f, 0.11f, 0.86f);
    static readonly Color[] Accents =
    {
        new Color(0.35f, 0.85f, 1f),   // info: ice blue
        new Color(0.4f, 1f, 0.6f),     // success: green
        new Color(1f, 0.82f, 0.32f),   // warning: amber
        new Color(1f, 0.42f, 0.42f),   // error: red
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => instance = null;

    /// <summary>Shows a notification card (creates the overlay on first use).</summary>
    public static void Show(string message, Kind kind = Kind.Info)
    {
        if (string.IsNullOrEmpty(message)) return;
        if (instance == null)
        {
            var go = new GameObject("Screen Notices");
            instance = go.AddComponent<ScreenNotice>();
            instance.Build();
        }
        instance.Add(message, kind);
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 45;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = new GameObject("Cards", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(transform, false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
        root.pivot = new Vector2(0.5f, 1f);
        root.anchoredPosition = new Vector2(0f, -120f);
        root.sizeDelta = new Vector2(Width, 10f);

        foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
            if (t.font != null) { font = t.font; break; }
        if (font == null) font = TMP_Settings.defaultFontAsset;
        rounded = RoundedSprite(64, 14);
        dot = RoundedSprite(32, 16);
    }

    void Add(string message, Kind kind)
    {
        float now = Time.unscaledTime;
        foreach (var c in cards)
            if (c.message == message) { c.born = now - FadeIn; c.life = Life(message); return; }

        if (cards.Count >= MaxCards) { var oldest = cards[cards.Count - 1]; Destroy(oldest.rt.gameObject); cards.RemoveAt(cards.Count - 1); }

        var card = new Card { message = message, born = now, life = Life(message) };
        var go = new GameObject("Notice", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        card.rt = go.GetComponent<RectTransform>();
        card.rt.SetParent(root, false);
        card.rt.anchorMin = card.rt.anchorMax = card.rt.pivot = new Vector2(0.5f, 1f);
        card.group = go.GetComponent<CanvasGroup>();
        card.group.alpha = 0f; card.group.blocksRaycasts = false; card.group.interactable = false;
        var bg = go.GetComponent<Image>();
        bg.sprite = rounded; bg.type = Image.Type.Sliced; bg.color = Panel; bg.raycastTarget = false;

        Color accent = Accents[(int)kind];
        // a glowing bar on the left and a dot like a status light
        card.accent = Child(card.rt, "Accent", rounded, accent);
        var a = card.accent.rectTransform;
        a.anchorMin = new Vector2(0f, 0f); a.anchorMax = new Vector2(0f, 1f); a.pivot = new Vector2(0f, 0.5f);
        a.offsetMin = new Vector2(8f, 10f); a.offsetMax = new Vector2(13f, -10f);
        var glow = Child(card.rt, "Dot", dot, accent);
        var g = glow.rectTransform;
        g.anchorMin = g.anchorMax = new Vector2(0f, 1f); g.pivot = new Vector2(0.5f, 0.5f);
        g.sizeDelta = new Vector2(12f, 12f); g.anchoredPosition = new Vector2(34f, -28f);
        // a thin line along the top in the accent colour
        var line = Child(card.rt, "Line", null, new Color(accent.r, accent.g, accent.b, 0.55f));
        var l = line.rectTransform;
        l.anchorMin = new Vector2(0f, 1f); l.anchorMax = new Vector2(1f, 1f); l.pivot = new Vector2(0.5f, 1f);
        l.offsetMin = new Vector2(18f, -2f); l.offsetMax = new Vector2(-18f, 0f);

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(card.rt, false);
        card.text = textGo.AddComponent<TextMeshProUGUI>();
        card.text.font = font; card.text.fontSize = 23f; card.text.color = new Color(0.9f, 0.96f, 1f);
        card.text.text = message; card.text.textWrappingMode = TextWrappingModes.Normal; card.text.raycastTarget = false;
        card.text.alignment = TextAlignmentOptions.MidlineLeft;
        var tr = card.text.rectTransform;
        tr.anchorMin = new Vector2(0f, 0f); tr.anchorMax = new Vector2(1f, 1f);
        tr.offsetMin = new Vector2(54f, 12f); tr.offsetMax = new Vector2(-22f, -12f);
        float textH = card.text.GetPreferredValues(message, Width - 76f, 0f).y;
        card.rt.sizeDelta = new Vector2(Width, Mathf.Max(56f, textH + 26f));

        cards.Insert(0, card);
        card.y = 30f; // slides down into place
        Relayout();
        Sfx.Play2D(kind == Kind.Error || kind == Kind.Warning ? Sfx.Error : kind == Kind.Success ? Sfx.Produce : Sfx.UiOpen, 0.6f);
    }

    static float Life(string message) => Mathf.Clamp(3.8f + message.Length * 0.035f, 4f, 11f);

    void Relayout()
    {
        float y = 0f;
        foreach (var c in cards) { c.targetY = -y; y += c.rt.sizeDelta.y + 10f; }
    }

    void Update()
    {
        float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
        bool removed = false;
        for (int i = cards.Count - 1; i >= 0; i--)
        {
            var c = cards[i];
            float age = now - c.born;
            float alpha = age < FadeIn ? age / FadeIn : age > c.life ? 1f - (age - c.life) / FadeOut : 1f;
            if (alpha <= 0f && age > c.life) { Destroy(c.rt.gameObject); cards.RemoveAt(i); removed = true; continue; }
            c.group.alpha = Mathf.Clamp01(alpha);
            c.y = Mathf.Lerp(c.y, c.targetY, 1f - Mathf.Exp(-dt * 14f));
            c.rt.anchoredPosition = new Vector2(0f, c.y);
            // the accent gently pulses while the card is fresh
            float pulse = 0.75f + 0.25f * Mathf.Sin(age * 6f) * Mathf.Clamp01(2f - age);
            var col = c.accent.color; col.a = pulse; c.accent.color = col;
        }
        if (removed) Relayout();
    }

    static Image Child(RectTransform parent, string name, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = sprite; img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        img.color = color; img.raycastTarget = false;
        return img;
    }

    // a white rounded rectangle for sliced images
    internal static Sprite RoundedSprite(int size, int radius)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(0f, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
            float dy = Mathf.Max(0f, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255f);
            px[y * size + x] = new Color32(255, 255, 255, a);
        }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
    }
}
