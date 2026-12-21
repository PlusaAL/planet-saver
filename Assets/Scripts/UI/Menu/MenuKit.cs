using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Small helpers that build menu UI in code in the main menu's style (warm dark cards, terracotta accent).
/// Used by the pause menu and the save slot screen, which create themselves at runtime in either scene.
/// </summary>
public static class MenuKit
{
    public static readonly Color Ink = new Color(0.075f, 0.045f, 0.035f, 1f);
    public static readonly Color Card = new Color(0.11f, 0.07f, 0.055f, 0.96f);
    public static readonly Color RowBg = new Color(0.17f, 0.115f, 0.09f, 0.85f);
    public static readonly Color RowHover = new Color(0.3f, 0.18f, 0.12f, 0.95f);
    public static readonly Color Ember = new Color(0.88f, 0.48f, 0.29f, 1f);
    public static readonly Color Sand = new Color(0.95f, 0.8f, 0.62f, 1f);
    public static readonly Color TextMain = new Color(0.95f, 0.91f, 0.86f, 1f);
    public static readonly Color TextMuted = new Color(0.74f, 0.66f, 0.59f, 1f);
    public static readonly Color Danger = new Color(1f, 0.45f, 0.36f, 1f);

    /// <summary>Frame in which a menu used the Esc / back press, so a second menu doesn't react to the same press.</summary>
    public static int CancelUsedFrame = -1;
    public static bool CancelFree => CancelUsedFrame != Time.frameCount;
    public static void UseCancel() => CancelUsedFrame = Time.frameCount;

    static Sprite rounded;

    /// <summary>The main menu's rounded-rectangle sprite (Assets/UI/MainMenu/RoundedRect.png), handed in once by a scene component.</summary>
    public static void SetSprite(Sprite s) { if (s != null) rounded = s; }

    public static Canvas NewCanvas(string name, int sortingOrder)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5; // UI
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    public static void Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
    }

    public static void Center(RectTransform rt, float w, float h, float y = 0f)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(0f, y);
    }

    public static Image Panel(RectTransform rt, Color color, bool raycast = false)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = rounded;
        img.type = rounded != null ? Image.Type.Sliced : Image.Type.Simple;
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    public static Image Fill(RectTransform rt, Color color, bool raycast = false)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    public static TextMeshProUGUI Text(RectTransform parent, string text, float size, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.Left, FontStyles style = FontStyles.Normal)
    {
        var rt = Rect("Text", parent);
        Stretch(rt);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = size; t.color = color; t.alignment = align; t.fontStyle = style;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Truncate; // the default font has no "…" glyph
        return t;
    }

    /// <summary>A rounded button with a centred label; primary buttons are terracotta.</summary>
    public static Button Button(RectTransform parent, string label, bool primary, Action onClick, float fontSize = 24f)
    {
        var bg = Panel(parent, primary ? new Color(Ember.r, Ember.g, Ember.b, 0.9f) : RowBg, true);
        var b = parent.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        var c = b.colors;
        // tint × 1.6 multiplier: normal ≈ the background colour as given, hover brightens it
        c.normalColor = new Color(0.625f, 0.625f, 0.625f);
        c.highlightedColor = primary ? new Color(0.72f, 0.7f, 0.68f) : new Color(1f, 0.9f, 0.84f);
        c.pressedColor = new Color(0.52f, 0.5f, 0.48f);
        c.selectedColor = c.normalColor;
        c.disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.5f);
        c.colorMultiplier = 1.6f;
        c.fadeDuration = 0.08f;
        b.colors = c;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        var t = Text(parent, label, fontSize, primary ? new Color(0.14f, 0.07f, 0.04f) : TextMain, TextAlignmentOptions.Center, FontStyles.Bold);
        t.characterSpacing = 1.5f;
        if (onClick != null) b.onClick.AddListener(() => onClick());
        return b;
    }

    /// <summary>Single-line text field (rounded box, placeholder).</summary>
    public static TMP_InputField Input(RectTransform parent, string placeholder, int maxLength, float fontSize = 26f)
    {
        Panel(parent, new Color(0.06f, 0.035f, 0.028f, 0.98f), true);
        var outline = parent.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(Ember.r, Ember.g, Ember.b, 0.6f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        var viewport = Rect("Viewport", parent);
        Stretch(viewport, 18f, 6f, 18f, 6f);
        viewport.gameObject.AddComponent<RectMask2D>();
        var text = Text(viewport, "", fontSize, TextMain, TextAlignmentOptions.MidlineLeft);
        text.overflowMode = TextOverflowModes.Overflow;
        var ph = Text(viewport, placeholder, fontSize, new Color(TextMuted.r, TextMuted.g, TextMuted.b, 0.5f), TextAlignmentOptions.MidlineLeft, FontStyles.Italic);

        bool wasActive = parent.gameObject.activeSelf;
        parent.gameObject.SetActive(false); // wire everything up before the field wakes up
        var input = parent.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = viewport;
        input.textComponent = text;
        input.placeholder = ph;
        input.characterLimit = maxLength;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.caretColor = Sand;
        input.customCaretColor = true;
        input.selectionColor = new Color(Ember.r, Ember.g, Ember.b, 0.45f);
        input.navigation = new Navigation { mode = Navigation.Mode.None };
        parent.gameObject.SetActive(wasActive);
        return input;
    }

    public static void Select(GameObject go)
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go);
    }
}
