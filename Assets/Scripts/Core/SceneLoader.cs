using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Loads a scene behind a full-screen fade with a small loading bar.
/// Only one load can run at a time, so double-clicking a menu button can't start two loads.
/// The overlay builds itself in code, so no prefab is needed.
/// </summary>
public class SceneLoader : MonoBehaviour
{
    const float FadeDuration = 0.45f;
    const float MinimumVisibleTime = 0.6f; // keeps the loading screen from flashing on fast loads

    static SceneLoader instance;

    public static bool IsLoading => instance != null;

    CanvasGroup group;
    RectTransform barFill;

    public static void Load(string sceneName)
    {
        if (instance != null) return;
        var go = new GameObject("[SceneLoader]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<SceneLoader>();
        instance.BuildOverlay();
        instance.StartCoroutine(instance.LoadRoutine(sceneName));
    }

    IEnumerator LoadRoutine(string sceneName)
    {
        yield return Fade(0f, 1f);
        float shownAt = Time.unscaledTime;

        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        op.allowSceneActivation = false;
        while (op.progress < 0.9f || Time.unscaledTime - shownAt < MinimumVisibleTime)
        {
            SetProgress(Mathf.Clamp01(op.progress / 0.9f) * Mathf.Clamp01((Time.unscaledTime - shownAt) / MinimumVisibleTime));
            yield return null;
        }
        SetProgress(1f);
        op.allowSceneActivation = true;
        while (!op.isDone) yield return null;
        yield return null; // let the new scene run its Start() once before revealing it

        yield return Fade(1f, 0f);
        instance = null;
        Destroy(gameObject);
    }

    IEnumerator Fade(float from, float to)
    {
        for (float t = 0f; t < FadeDuration; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / FadeDuration));
            yield return null;
        }
        group.alpha = to;
    }

    void SetProgress(float p)
    {
        if (barFill != null) barFill.anchorMax = new Vector2(p, 1f);
    }

    void BuildOverlay()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        var scaler = gameObject.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = true; // swallow clicks while loading

        var bg = NewChild("Background", transform);
        Stretch(bg);
        bg.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color(0.06f, 0.035f, 0.03f, 1f);

        var label = NewChild("Label", transform);
        label.anchorMin = label.anchorMax = new Vector2(0.5f, 0f);
        label.pivot = new Vector2(0.5f, 0f);
        label.sizeDelta = new Vector2(600f, 40f);
        label.anchoredPosition = new Vector2(0f, 120f);
        var text = label.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = L10n.Get("loading");
        text.fontSize = 22f;
        text.characterSpacing = 6f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.93f, 0.86f, 0.78f, 0.9f);
        text.raycastTarget = false;

        var track = NewChild("BarTrack", transform);
        track.anchorMin = track.anchorMax = new Vector2(0.5f, 0f);
        track.pivot = new Vector2(0.5f, 0f);
        track.sizeDelta = new Vector2(420f, 3f);
        track.anchoredPosition = new Vector2(0f, 100f);
        var trackImg = track.gameObject.AddComponent<UnityEngine.UI.Image>();
        trackImg.color = new Color(1f, 1f, 1f, 0.12f);
        trackImg.raycastTarget = false;

        barFill = NewChild("BarFill", track);
        barFill.anchorMin = Vector2.zero;
        barFill.anchorMax = new Vector2(0f, 1f);
        barFill.offsetMin = barFill.offsetMax = Vector2.zero;
        var fillImg = barFill.gameObject.AddComponent<UnityEngine.UI.Image>();
        fillImg.color = new Color(0.88f, 0.48f, 0.29f, 1f);
        fillImg.raycastTarget = false;
    }

    static RectTransform NewChild(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
