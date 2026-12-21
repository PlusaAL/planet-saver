using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

/// <summary>
/// Builds the in-game HUD in the open game scene: four small vital bars (oxygen, stamina, hunger, thirst)
/// in the bottom-left corner and a compass bar at the top. Also adds <see cref="PlayerVitals"/> to the player.
/// Menu: Tools > HUD > Rebuild Game HUD (replaces the "GameHUD" object; icons are generated into Assets/UI/HUD).
/// </summary>
public static class GameHudBuilder
{
    const string HudName = "GameHUD";
    const string IconFolder = "Assets/UI/HUD";

    // Palette: dark "space glass" panels with vivid coloured frames; each vital has its own colour.
    internal static readonly Color SpaceBack = new Color(0.025f, 0.03f, 0.045f, 0.72f);
    internal static readonly Color TextMain = new Color(0.97f, 0.93f, 0.88f, 1f);
    internal static readonly Color TextMuted = new Color(0.97f, 0.93f, 0.88f, 0.7f);
    internal static readonly Color Ember = new Color(0.98f, 0.55f, 0.3f, 1f);
    static readonly Color TickColor = new Color(0.02f, 0.02f, 0.03f, 0.55f);
    static readonly Color OxygenColor = new Color(0.45f, 0.88f, 1f, 1f);
    static readonly Color StaminaColor = new Color(0.55f, 0.95f, 0.4f, 1f);
    static readonly Color HungerColor = new Color(1f, 0.66f, 0.22f, 1f);
    static readonly Color ThirstColor = new Color(0.3f, 0.58f, 1f, 1f);

    const float BarWidth = 250f, BarHeight = 16f, BarInset = 3f, RowHeight = 32f, RowGap = 10f, PlateSize = 32f, IconSize = 20f;

    internal static Sprite pill, glow, triangle, fadeLine, iconHunger, iconThirst, iconStamina;
    internal static Sprite chamfer, chamferFrame, chamferFrameThin, corner, floorRing, diamond;

    [MenuItem("Tools/HUD/Rebuild Game HUD")]
    public static void Build()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var playerVitals = EnsureVitals();
        if (playerVitals == null)
        {
            EditorUtility.DisplayDialog("Game HUD", "Bu sahnede oyuncu (AstronautController) bulunamadı. Önce oyun sahnesini açın.", "Tamam");
            return;
        }
        LocalizationSetup.Run(); // makes sure the compass letters exist in the string table
        MakeSprites();

        var old = GameObject.Find(HudName);
        if (old != null) Object.DestroyImmediate(old);

        var canvasGo = new GameObject(HudName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)canvasGo.transform;

        BuildVitals(root, playerVitals);
        BuildCompass(root);
        BuildInteractPrompt(root);

        Undo.RegisterCreatedObjectUndo(canvasGo, "Rebuild Game HUD");
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = canvasGo;
        Debug.Log("[GameHudBuilder] HUD built in " + scene.path);
    }

    static PlayerVitals EnsureVitals()
    {
        var mover = Object.FindAnyObjectByType<AstronautController>();
        if (mover == null) return null;
        var v = mover.GetComponent<PlayerVitals>();
        if (v == null) v = Undo.AddComponent<PlayerVitals>(mover.gameObject);
        return v;
    }

    // ================= vitals =================

    static void BuildVitals(RectTransform root, PlayerVitals vitals)
    {
        var panel = Rect("Vitals", root);
        panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.zero;
        panel.anchoredPosition = new Vector2(34f, 32f);
        panel.sizeDelta = new Vector2(PlateSize + 10f + BarWidth, 4 * RowHeight + 3 * RowGap);

        var rows = new[]
        {
            (VitalType.Oxygen, OxygenColor, (Sprite)null),
            (VitalType.Stamina, StaminaColor, iconStamina),
            (VitalType.Hunger, HungerColor, iconHunger),
            (VitalType.Thirst, ThirstColor, iconThirst),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            var (type, color, icon) = rows[i];
            var row = Rect(type.ToString(), panel);
            row.anchorMin = new Vector2(0f, 1f); row.anchorMax = new Vector2(1f, 1f); row.pivot = new Vector2(0f, 1f);
            row.offsetMin = new Vector2(0f, -(i * (RowHeight + RowGap)) - RowHeight);
            row.offsetMax = new Vector2(0f, -(i * (RowHeight + RowGap)));
            BuildBar(row, vitals, type, color, icon);
        }
    }

    static void BuildBar(RectTransform row, PlayerVitals vitals, VitalType type, Color color, Sprite iconSprite)
    {
        var body = Rect("Body", row); Stretch(body, 0f, 0f); // shaken on sudden loss

        // Icon plate: dark chamfered square with a coloured frame.
        var plate = Rect("Plate", body);
        plate.anchorMin = plate.anchorMax = new Vector2(0f, 0.5f); plate.pivot = new Vector2(0f, 0.5f);
        plate.sizeDelta = new Vector2(PlateSize, PlateSize);
        var plateBack = Rect("Back", plate); Stretch(plateBack, 0f, 0f);
        Sliced(plateBack, chamfer, SpaceBack, 1.6f);
        var plateFrame = Rect("Frame", plate); Stretch(plateFrame, 0f, 0f);
        var plateFrameImg = Sliced(plateFrame, chamferFrame, color, 1.6f);

        var iconRt = Rect("Icon", plate);
        iconRt.anchorMin = iconRt.anchorMax = iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.sizeDelta = new Vector2(IconSize + 4f, IconSize);
        Graphic icon;
        if (iconSprite != null)
        {
            var img = iconRt.gameObject.AddComponent<Image>();
            img.sprite = iconSprite; img.preserveAspect = true; img.raycastTarget = false;
            icon = img;
        }
        else icon = Text(iconRt, "O<sub>2</sub>", 17f, TextMain, FontStyles.Bold, TextAlignmentOptions.Center);
        icon.color = TextMain;

        // Bar: glow, dark back, inner fill area with loss/gain sections and 10% ticks, coloured frame on top.
        var bar = Rect("Bar", body);
        bar.anchorMin = bar.anchorMax = new Vector2(0f, 0.5f); bar.pivot = new Vector2(0f, 0.5f);
        bar.anchoredPosition = new Vector2(PlateSize + 10f, 0f);
        bar.sizeDelta = new Vector2(BarWidth, BarHeight);

        var glowRt = Rect("Glow", bar); Stretch(glowRt, -18f, -14f);
        var glowImg = Img(glowRt, new Color(color.r, color.g, color.b, 0f), glow, false);
        var back = Rect("Back", bar); Stretch(back, 0f, 0f);
        Sliced(back, chamfer, SpaceBack, 2f);

        var inner = Rect("Inner", bar); Stretch(inner, BarInset, BarInset);
        var trail = Rect("Loss", inner); var trailImg = Sliced(trail, chamfer, new Color(1f, 0.36f, 0.28f, 0.95f), 3.3f);
        var gain = Rect("Gain", inner); Sliced(gain, chamfer, Color.Lerp(color, Color.white, 0.6f), 3.3f);
        var fill = Rect("Fill", inner); var fillImg = Sliced(fill, chamfer, color, 3.3f);
        for (int i = 1; i < 10; i++)
        {
            var tick = Rect("Tick" + i, inner);
            tick.anchorMin = new Vector2(i / 10f, 0f); tick.anchorMax = new Vector2(i / 10f, 1f); tick.pivot = new Vector2(0.5f, 0.5f);
            tick.sizeDelta = new Vector2(i == 5 ? 2.5f : 1.5f, 0f);
            Img(tick, TickColor, null, false);
        }
        var frame = Rect("Frame", bar); Stretch(frame, 0f, 0f);
        var frameImg = Sliced(frame, chamferFrame, color, 2f);

        var vb = row.gameObject.AddComponent<VitalBar>();
        vb.vitals = vitals; vb.type = type; vb.color = color;
        vb.fill = fill; vb.trail = trail; vb.gain = gain;
        vb.fillGraphic = fillImg; vb.trailGraphic = trailImg; vb.iconGraphic = icon; vb.glowGraphic = glowImg;
        vb.frames = new Graphic[] { frameImg, plateFrameImg };
        vb.shakeTarget = body;
        vb.iconColor = TextMain;
    }

    // ================= interact prompt =================

    // "[E] Collect: Copper" under the middle of the screen.
    static void BuildInteractPrompt(RectTransform root)
    {
        var prompt = Rect("InteractPrompt", root);
        prompt.anchorMin = prompt.anchorMax = new Vector2(0.5f, 0f); prompt.pivot = new Vector2(0.5f, 0f);
        prompt.sizeDelta = new Vector2(460f, 44f); prompt.anchoredPosition = new Vector2(0f, 120f);
        var group = prompt.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false;

        var back = Rect("Back", prompt);
        back.anchorMin = back.anchorMax = back.pivot = new Vector2(0.5f, 0.5f);
        back.sizeDelta = new Vector2(380f, 40f);
        Sliced(back, chamfer, SpaceBack, 1.6f);
        var frame = Rect("Frame", back); Stretch(frame, 0f, 0f);
        Sliced(frame, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.8f), 1.6f);

        var key = Rect("Key", back);
        key.anchorMin = key.anchorMax = key.pivot = new Vector2(0f, 0.5f);
        key.sizeDelta = new Vector2(28f, 28f); key.anchoredPosition = new Vector2(8f, 0f);
        Sliced(key, chamfer, Ember, 2f);
        var keyText = Text(Rect("Text", key), "E", 17f, new Color(0.08f, 0.04f, 0.02f), FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(keyText.rectTransform, 0f, 0f);

        var label = Text(Rect("Label", back), "", 18f, TextMain, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        var lrt = label.rectTransform;
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = new Vector2(46f, 0f); lrt.offsetMax = new Vector2(-10f, 0f);
        label.richText = true;

        var ui = prompt.gameObject.AddComponent<InteractPromptUI>();
        ui.group = group; ui.label = label;
    }

        // ================= compass =================

    static void BuildCompass(RectTransform root)
    {
        const float width = 520f, height = 30f;
        var compass = Rect("Compass", root);
        compass.anchorMin = compass.anchorMax = new Vector2(0.5f, 1f); compass.pivot = new Vector2(0.5f, 1f);
        compass.anchoredPosition = new Vector2(0f, -18f);
        compass.sizeDelta = new Vector2(width, height);

        // Soft dark band so it reads on bright sand and sky; fades out at both ends.
        var band = Rect("Band", compass); Stretch(band, -40f, -4f);
        Img(band, new Color(0.05f, 0.03f, 0.02f, 0.28f), fadeLine, false);
        var line = Rect("Line", compass);
        line.anchorMin = new Vector2(0f, 0f); line.anchorMax = new Vector2(1f, 0f); line.pivot = new Vector2(0.5f, 0f);
        line.offsetMin = new Vector2(0f, 1f); line.offsetMax = new Vector2(0f, 2.5f);
        Img(line, new Color(1f, 0.95f, 0.9f, 0.4f), fadeLine, false);

        var strip = Rect("Strip", compass); Stretch(strip, 0f, 0f);
        strip.gameObject.AddComponent<RectMask2D>();

        var markers = new List<CompassBar.Marker>();
        string[] keys = { "compass.n", "compass.e", "compass.s", "compass.w" };
        for (int a = 0; a < 360; a += 15)
        {
            RectTransform rt; Graphic g; float alpha;
            if (a % 90 == 0)
            {
                string key = keys[a / 90];
                rt = Rect("Dir_" + key.Substring(8).ToUpper(), strip);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(30f, height); rt.anchoredPosition = new Vector2(0f, 1f);
                var t = LocalizedText(rt, key, 19f, a == 0 ? Ember : TextMain, FontStyles.Bold, TextAlignmentOptions.Center);
                g = t; alpha = 1f;
            }
            else
            {
                bool mid = a % 45 == 0;
                rt = Rect("Tick_" + a, strip);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f); rt.pivot = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(mid ? 2f : 1.5f, mid ? 11f : 6f);
                rt.anchoredPosition = new Vector2(0f, 3f);
                g = Img(rt, TextMain, null, false);
                alpha = mid ? 0.75f : 0.45f;
            }
            markers.Add(new CompassBar.Marker { rect = rt, graphic = g, angle = a, alpha = alpha });
        }

        // Pointer above the centre and the heading in degrees below it.
        var pointer = Rect("Pointer", compass);
        pointer.anchorMin = pointer.anchorMax = new Vector2(0.5f, 1f); pointer.pivot = new Vector2(0.5f, 0f);
        pointer.sizeDelta = new Vector2(12f, 7f); pointer.anchoredPosition = new Vector2(0f, 8f);
        Img(pointer, Ember, triangle, false);
        pointer.localEulerAngles = new Vector3(0f, 0f, 180f);

        var heading = Rect("Heading", compass);
        heading.anchorMin = heading.anchorMax = new Vector2(0.5f, 0f); heading.pivot = new Vector2(0.5f, 1f);
        heading.sizeDelta = new Vector2(60f, 18f); heading.anchoredPosition = new Vector2(0f, -3f);
        var headingText = Text(heading, "0°", 12.5f, TextMuted, FontStyles.Bold, TextAlignmentOptions.Top);
        var hsh = heading.gameObject.AddComponent<Shadow>();
        hsh.effectColor = new Color(0f, 0f, 0f, 0.4f); hsh.effectDistance = new Vector2(1f, -1f);

        var cb = compass.gameObject.AddComponent<CompassBar>();
        cb.strip = strip;
        cb.markers = markers.ToArray();
        cb.headingText = headingText;
        cb.pixelsPerDegree = width / 180f;
    }

    // ================= helpers =================

    internal static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    internal static void Stretch(RectTransform rt, float padX, float padY)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(padX, padY); rt.offsetMax = new Vector2(-padX, -padY);
    }

    /// <summary>Single-line text field on <paramref name="rt"/> (which should already have its background Image).</summary>
    internal static TMP_InputField InputField(RectTransform rt, Graphic background, string placeholderKey, float fontSize, Color textColor, Color placeholderColor, int characterLimit, float padding = 12f)
    {
        var input = rt.gameObject.AddComponent<TMP_InputField>();
        var area = Rect("Text Area", rt);
        Stretch(area, padding, 2f);
        area.gameObject.AddComponent<RectMask2D>();
        var placeholder = LocalizedText(Rect("Placeholder", area), placeholderKey, fontSize, placeholderColor, FontStyles.Italic, TextAlignmentOptions.MidlineLeft);
        Stretch(placeholder.rectTransform, 0f, 0f);
        placeholder.overflowMode = TextOverflowModes.Truncate;
        var text = Text(Rect("Text", area), "", fontSize, textColor, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        Stretch(text.rectTransform, 0f, 0f);
        text.richText = false;
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.targetGraphic = background;
        input.fontAsset = text.font;
        input.pointSize = fontSize;
        input.characterLimit = characterLimit;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.richText = false;
        input.customCaretColor = true;
        input.caretColor = Ember;
        input.caretWidth = 2;
        input.selectionColor = new Color(Ember.r, Ember.g, Ember.b, 0.35f);
        input.restoreOriginalTextOnEscape = false;
        var colors = input.colors;
        colors.normalColor = Color.white; colors.highlightedColor = new Color(1.1f, 1.1f, 1.1f, 1f);
        colors.selectedColor = new Color(1.2f, 1.15f, 1.1f, 1f); colors.pressedColor = Color.white;
        colors.colorMultiplier = 1.3f;
        input.colors = colors;
        return input;
    }

    internal static Image Sliced(RectTransform rt, Sprite sprite, Color color, float pixelsPerUnitMultiplier)
    {
        var img = Img(rt, color, sprite, false);
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
        return img;
    }

    internal static Image Img(RectTransform rt, Color color, Sprite sprite, bool raycast)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite; img.color = color; img.raycastTarget = raycast;
        return img;
    }

    static Image Pill(RectTransform rt, Color color)
    {
        var img = Img(rt, color, pill, false);
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = 16f / (BarHeight * 0.5f); // 16px source radius → half the bar height
        return img;
    }

    internal static TextMeshProUGUI Text(RectTransform rt, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
    {
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style; t.alignment = align;
        t.raycastTarget = false; t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Overflow;
        return t;
    }

    internal static TextMeshProUGUI LocalizedText(RectTransform rt, string key, float size, Color color, FontStyles style, TextAlignmentOptions align)
    {
        var t = Text(rt, LocalizationSetup.Turkish(key), size, color, style, align);
        var ev = rt.gameObject.AddComponent<LocalizeStringEvent>();
        ev.StringReference = new LocalizedString(L10n.Table, key);
        var setText = (UnityAction<string>)System.Delegate.CreateDelegate(typeof(UnityAction<string>), t, "set_text");
        UnityEventTools.AddPersistentListener(ev.OnUpdateString, setText);
        ev.OnUpdateString.SetPersistentListenerState(ev.OnUpdateString.GetPersistentEventCount() - 1, UnityEventCallState.EditorAndRuntime);
        return t;
    }

    // ================= generated sprites =================

    internal static void MakeSprites()
    {
        if (!AssetDatabase.IsValidFolder("Assets/UI")) AssetDatabase.CreateFolder("Assets", "UI");
        if (!AssetDatabase.IsValidFolder(IconFolder)) AssetDatabase.CreateFolder("Assets/UI", "HUD");

        // 32x32 pill/rounded rect with 16px corners (sliced).
        pill = SpriteTex("Pill.png", 32, 32, (x, y) =>
        {
            float r = 16f, cx = Mathf.Clamp(x * 32f, r, 32f - r), cy = Mathf.Clamp(y * 32f, r, 32f - r);
            float d = Mathf.Sqrt((x * 32f - cx) * (x * 32f - cx) + (y * 32f - cy) * (y * 32f - cy));
            return Mathf.Clamp01(r - d + 0.5f);
        }, new Vector4(15f, 15f, 15f, 15f), 1);
        glow = SpriteTex("Glow.png", 128, 32, (x, y) =>
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x - 0.5f) * 2f - 0.6f) / 0.4f, dy = Mathf.Abs(y - 0.5f) * 2f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            return Mathf.Pow(Mathf.Clamp01(1f - d), 2f);
        }, default, 1);
        fadeLine = SpriteTex("FadeLine.png", 256, 4, (x, y) => Mathf.Pow(Mathf.Sin(x * Mathf.PI), 0.8f), default, 1);
        triangle = SpriteTex("Triangle.png", 32, 20, (x, y) => Inside(x, y, new[] { new Vector2(0.06f, 0.05f), new Vector2(0.94f, 0.05f), new Vector2(0.5f, 0.95f) }) ? 1f : 0f, default, 4);

        // Sci-fi panels: chamfered top-left and bottom-right corners (filled, and as a frame).
        chamfer = SpriteTex("Chamfer.png", 32, 32, (x, y) => Chamfered(x * 32f, y * 32f, 0f, 10f) ? 1f : 0f, new Vector4(12f, 12f, 12f, 12f), 4);
        chamferFrame = SpriteTex("ChamferFrame.png", 32, 32, (x, y) =>
            Chamfered(x * 32f, y * 32f, 0f, 10f) && !Chamfered(x * 32f, y * 32f, 3f, 10f - 3f * 0.41f) ? 1f : 0f, new Vector4(12f, 12f, 12f, 12f), 4);
        chamferFrameThin = SpriteTex("ChamferFrameThin.png", 32, 32, (x, y) =>
            Chamfered(x * 32f, y * 32f, 0f, 10f) && !Chamfered(x * 32f, y * 32f, 2f, 10f - 2f * 0.41f) ? 1f : 0f, new Vector4(12f, 12f, 12f, 12f), 4);
        // L-shaped corner bracket (top-left orientation).
        corner = SpriteTex("Corner.png", 32, 32, (x, y) => (y >= 0.8f && x <= 1f) || (x <= 0.2f && y >= 0f) ? 1f : 0f, default, 4);
        floorRing = SpriteTex("FloorRing.png", 256, 64, (x, y) =>
        {
            float dx = (x - 0.5f) * 2f, dy = (y - 0.5f) * 2f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 0.88f) / 0.07f);
            float fill = Mathf.Clamp01(1f - d) * 0.35f;
            return Mathf.Max(ring, fill);
        }, default, 2);

        diamond = SpriteTex("Diamond.png", 32, 32, (x, y) => Mathf.Abs(x - 0.5f) + Mathf.Abs(y - 0.5f) <= 0.46f ? 1f : 0f, default, 4);

        // Pictograms (white, tinted by the HUD).
        iconThirst = SpriteTex("IconThirst.png", 64, 64, (x, y) =>
        {
            // water drop: circle with a tapering top
            float cx = 0.5f, cy = 0.38f, r = 0.27f, tip = 0.93f;
            float dx = x - cx, dy = y - cy;
            if (dx * dx + dy * dy <= r * r) return 1f;
            if (y >= cy && y <= tip)
            {
                float k = (tip - y) / (tip - cy);
                return Mathf.Abs(dx) <= r * Mathf.Pow(k, 0.75f) ? 1f : 0f;
            }
            return 0f;
        }, default, 4);
        iconStamina = SpriteTex("IconStamina.png", 64, 64, (x, y) => Inside(x, y, new[]
        {
            new Vector2(0.60f, 0.97f), new Vector2(0.22f, 0.45f), new Vector2(0.47f, 0.45f), new Vector2(0.36f, 0.03f),
            new Vector2(0.80f, 0.59f), new Vector2(0.55f, 0.59f), new Vector2(0.72f, 0.97f),
        }) ? 1f : 0f, default, 4);
        iconHunger = SpriteTex("IconHunger.png", 64, 64, (x, y) =>
        {
            // apple: two lobes, a notch on top, a stem and a leaf
            bool body = Circle(x, y, 0.37f, 0.42f, 0.25f) || Circle(x, y, 0.63f, 0.42f, 0.25f) || Circle(x, y, 0.5f, 0.3f, 0.22f);
            if (Circle(x, y, 0.5f, 0.72f, 0.075f)) body = false;
            bool stem = x >= 0.475f && x <= 0.54f && y >= 0.62f && y <= 0.86f;
            float lx = x - 0.66f, ly = y - 0.84f;
            float rx = lx * 0.80f + ly * 0.60f, ry = -lx * 0.60f + ly * 0.80f; // rotate ~37°
            bool leaf = (rx * rx) / (0.13f * 0.13f) + (ry * ry) / (0.055f * 0.055f) <= 1f;
            return body || stem || leaf ? 1f : 0f;
        }, default, 4);
    }

    // Inside a 32×32 box (shrunk by inset) whose top-left and bottom-right corners are cut at 45°.
    static bool Chamfered(float x, float y, float inset, float cut)
    {
        float min = inset, max = 32f - inset;
        if (x < min || x > max || y < min || y > max) return false;
        if ((x - min) + (max - y) < cut) return false; // top-left
        if ((max - x) + (y - min) < cut) return false; // bottom-right
        return true;
    }

    internal static bool Circle(float x, float y, float cx, float cy, float r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;

    internal static bool Inside(float x, float y, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if ((poly[i].y > y) != (poly[j].y > y) &&
                x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>Writes a white texture whose alpha comes from <paramref name="alpha"/> (supersampled), imported as a sprite.</summary>
    internal static Sprite SpriteTex(string file, int w, int h, System.Func<float, float, float> alpha, Vector4 border, int supersample)
    {
        string path = IconFolder + "/" + file;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        int s = Mathf.Max(1, supersample);
        for (int px = 0; px < w; px++)
            for (int py = 0; py < h; py++)
            {
                float sum = 0f;
                for (int sx = 0; sx < s; sx++)
                    for (int sy = 0; sy < s; sy++)
                        sum += Mathf.Clamp01(alpha((px + (sx + 0.5f) / s) / w, (py + (sy + 0.5f) / s) / h));
                tex.SetPixel(px, py, new Color(1f, 1f, 1f, sum / (s * s)));
            }
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spriteBorder = border;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
