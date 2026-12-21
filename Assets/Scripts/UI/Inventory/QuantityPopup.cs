using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// "How many?" for a stack: a small window with the item's name, a slider from 1 to the stack size, − / + buttons,
/// "All" and a confirm button ("Take", "Put", "Split"). Enter confirms, Esc or a click outside cancels; the mouse
/// wheel over the window changes the amount. Built in code by <see cref="InventoryUI"/> on its own canvas.
/// </summary>
public class QuantityPopup : MonoBehaviour
{
    RectTransform window;
    CanvasGroup group;
    Image blocker;
    TMP_Text title, value, confirmLabel;
    Slider slider;
    Action<int> onConfirm;
    int max = 1;

    public bool IsOpen { get; private set; }

    class Catcher : MonoBehaviour, IPointerClickHandler { public QuantityPopup popup; public void OnPointerClick(PointerEventData e) => popup.Close(); }

    public static QuantityPopup Create(Transform canvasRoot, TMP_FontAsset font)
    {
        var go = new GameObject("QuantityPopup", typeof(RectTransform));
        go.layer = 5;
        var rt = (RectTransform)go.transform;
        rt.SetParent(canvasRoot, false);
        MenuKit.Stretch(rt);
        var p = go.AddComponent<QuantityPopup>();
        p.Build(font);
        return p;
    }

    void Build(TMP_FontAsset font)
    {
        group = gameObject.AddComponent<CanvasGroup>();
        var b = MenuKit.Rect("Blocker", transform); MenuKit.Stretch(b);
        blocker = MenuKit.Fill(b, new Color(0f, 0f, 0f, 0.35f), true);
        b.gameObject.AddComponent<Catcher>().popup = this;

        window = MenuKit.Rect("Window", transform);
        window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
        window.pivot = new Vector2(0f, 1f);
        window.sizeDelta = new Vector2(360f, 176f);
        MenuKit.Panel(window, new Color(0.08f, 0.06f, 0.05f, 0.97f), true);
        var accent = MenuKit.Rect("Accent", window);
        accent.anchorMin = new Vector2(0f, 1f); accent.anchorMax = new Vector2(1f, 1f); accent.pivot = new Vector2(0.5f, 1f);
        accent.sizeDelta = new Vector2(-24f, 3f); accent.anchoredPosition = new Vector2(0f, -1f);
        MenuKit.Fill(accent, MenuKit.Ember);

        title = Label(window, font, 18f, MenuKit.Sand, FontStyles.Bold, new Vector2(18f, -12f), new Vector2(324f, 24f), TextAlignmentOptions.TopLeft);
        value = Label(window, font, 26f, Color.white, FontStyles.Bold, new Vector2(18f, -40f), new Vector2(324f, 32f), TextAlignmentOptions.Top);

        // − [slider] +
        var minus = MenuKit.Rect("Minus", window); Place(minus, 18f, -82f, 40f, 34f);
        MenuKit.Button(minus, "−", false, () => Step(-1), 22f);
        var plus = MenuKit.Rect("Plus", window); Place(plus, 302f, -82f, 40f, 34f);
        MenuKit.Button(plus, "+", false, () => Step(1), 22f);
        var sRt = MenuKit.Rect("Slider", window); Place(sRt, 68f, -90f, 224f, 18f);
        var track = MenuKit.Rect("Track", sRt);
        track.anchorMin = new Vector2(0f, 0.5f); track.anchorMax = new Vector2(1f, 0.5f); track.sizeDelta = new Vector2(0f, 6f);
        MenuKit.Panel(track, new Color(0.3f, 0.21f, 0.17f, 0.95f), true);
        var fillArea = MenuKit.Rect("Fill Area", sRt);
        fillArea.anchorMin = new Vector2(0f, 0.5f); fillArea.anchorMax = new Vector2(1f, 0.5f); fillArea.sizeDelta = new Vector2(0f, 6f);
        var fill = MenuKit.Rect("Fill", fillArea); fill.sizeDelta = Vector2.zero;
        MenuKit.Panel(fill, MenuKit.Ember);
        var handleArea = MenuKit.Rect("Handle Slide Area", sRt); MenuKit.Stretch(handleArea, 8f, 0f, 8f, 0f);
        var handle = MenuKit.Rect("Handle", handleArea); handle.sizeDelta = new Vector2(18f, 18f);
        var handleImg = MenuKit.Panel(handle, MenuKit.Sand, true);
        slider = sRt.gameObject.AddComponent<Slider>();
        slider.fillRect = fill; slider.handleRect = handle; slider.targetGraphic = handleImg;
        slider.wholeNumbers = true;
        slider.onValueChanged.AddListener(_ => UpdateValue());

        // All · Cancel · Confirm
        var all = MenuKit.Rect("All", window); Place(all, 18f, -128f, 90f, 36f);
        MenuKit.Button(all, MachineText.Get("qty.all", "Tümü"), false, () => slider.value = max, 17f);
        var cancel = MenuKit.Rect("Cancel", window); Place(cancel, 116f, -128f, 100f, 36f);
        MenuKit.Button(cancel, MachineText.Get("common.cancel", "Vazgeç"), false, Close, 17f);
        var ok = MenuKit.Rect("Confirm", window); Place(ok, 224f, -128f, 118f, 36f);
        MenuKit.Button(ok, "", true, Confirm, 17f);
        confirmLabel = ok.GetComponentInChildren<TMP_Text>();
        foreach (var t in GetComponentsInChildren<TMP_Text>(true)) if (font != null) t.font = font;
        SetVisible(false);
    }

    static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y); rt.sizeDelta = new Vector2(w, h);
    }

    static TextMeshProUGUI Label(RectTransform parent, TMP_FontAsset font, float size, Color c, FontStyles style, Vector2 pos, Vector2 wh, TextAlignmentOptions align)
    {
        var rt = MenuKit.Rect("Text", parent); Place(rt, pos.x, pos.y, wh.x, wh.y);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = size; t.color = c; t.fontStyle = style; t.alignment = align; t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Truncate;
        return t;
    }

    /// <summary>Opens next to <paramref name="screenPos"/> for a stack of <paramref name="count"/>.</summary>
    public void Open(string itemName, int count, int start, string confirmText, Vector2 screenPos, Action<int> confirm)
    {
        max = Mathf.Max(1, count);
        onConfirm = confirm;
        title.text = itemName;
        confirmLabel.text = confirmText;
        slider.minValue = 1; slider.maxValue = max;
        slider.SetValueWithoutNotify(Mathf.Clamp(start, 1, max));
        UpdateValue();
        transform.SetAsLastSibling();
        var area = (RectTransform)transform;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screenPos, null, out var local))
        {
            Rect r = area.rect;
            Vector2 size = window.sizeDelta, pos = local + new Vector2(8f, -8f);
            if (pos.x + size.x > r.xMax - 8f) pos.x = local.x - 8f - size.x;
            if (pos.y - size.y < r.yMin + 8f) pos.y = local.y + 8f + size.y;
            window.anchoredPosition = pos;
        }
        SetVisible(true);
    }

    public void Close() { onConfirm = null; SetVisible(false); }

    void Confirm()
    {
        var a = onConfirm;
        int n = Mathf.RoundToInt(slider.value);
        Close();
        a?.Invoke(n);
    }

    void Step(int d) => slider.value = Mathf.Clamp(slider.value + d, 1, max);

    void UpdateValue() => value.text = Mathf.RoundToInt(slider.value) + "  /  " + max;

    void Update()
    {
        if (!IsOpen) return;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { Confirm(); return; }
            if (kb.escapeKey.wasPressedThisFrame) { MenuKit.UseCancel(); Close(); return; }
            if (kb.rightArrowKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) Step(1);
            if (kb.leftArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) Step(-1);
        }
        var mouse = Mouse.current;
        if (mouse != null)
        {
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel > 0.1f) Step(1); else if (wheel < -0.1f) Step(-1);
        }
    }

    void SetVisible(bool on)
    {
        IsOpen = on;
        group.alpha = on ? 1f : 0f;
        group.blocksRaycasts = group.interactable = on;
        blocker.raycastTarget = on;
    }
}
