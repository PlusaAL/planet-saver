using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small frame-rate readout in the top-right corner (every scene), switched on in Settings > Controls
/// ("FPS Göstergesi", <see cref="GameSettings.ShowFps"/>). Averages over half a second; shows FPS and frame time,
/// coloured green / amber / red. Uses unscaled time, so a paused game still shows the real rate.
/// No per-frame allocations (TMP SetText with numbers).
/// </summary>
public class FpsCounter : MonoBehaviour
{
    const float Interval = 0.5f;
    static FpsCounter instance;

    Canvas canvas;
    TMP_Text label;
    Image bg;
    float elapsed;
    int frames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (instance != null) return;
        var go = new GameObject("[FPS Counter]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<FpsCounter>();
        instance.Build();
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100; // above every game screen and menu
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        var rt = box.GetComponent<RectTransform>();
        rt.SetParent(transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-8f, -6f);
        rt.sizeDelta = new Vector2(98f, 18f);
        bg = box.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.22f);
        bg.raycastTarget = false;

        var t = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        var trt = t.GetComponent<RectTransform>();
        trt.SetParent(rt, false);
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(4f, 0f); trt.offsetMax = new Vector2(-4f, 0f);
        label = t.GetComponent<TextMeshProUGUI>();
        foreach (var other in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
            if (other != label && other.font != null) { label.font = other.font; break; }
        if (label.font == null) label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = 12f;
        label.fontStyle = FontStyles.Normal;
        label.characterSpacing = 1f;
        label.alignment = TextAlignmentOptions.Right;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        label.text = "-- FPS";

        Apply();
        GameSettings.Changed += Apply;
    }

    void OnDisable() => GameSettings.Changed -= Apply;
    void OnEnable() { if (canvas != null) { GameSettings.Changed -= Apply; GameSettings.Changed += Apply; } }

    void Apply()
    {
        if (canvas == null) return;
        bool on = GameSettings.ShowFps;
        if (canvas.enabled != on) { canvas.enabled = on; elapsed = 0f; frames = 0; }
    }

    void Update()
    {
        if (!canvas.enabled) return;
        float dt = Time.unscaledDeltaTime;
        elapsed += dt; frames++;
        if (elapsed < Interval) return;

        float fps = frames / elapsed;
        float ms = 1000f * elapsed / frames;
        label.SetText("{0} fps  {1:1} ms", Mathf.RoundToInt(fps), ms);
        label.color = fps >= 55f ? new Color(0.72f, 0.95f, 0.76f, 0.85f) : fps >= 30f ? new Color(1f, 0.88f, 0.55f, 0.9f) : new Color(1f, 0.6f, 0.58f, 0.95f);
        elapsed = 0f; frames = 0;
    }
}
