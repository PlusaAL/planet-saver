using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Settings panel with category tabs (Audio, Display, Graphics, Language, plus Controls and Keys, which
/// <see cref="SettingsControls"/> adds at runtime).
/// Reads values from <see cref="GameSettings"/>, applies every change immediately, and re-labels
/// itself when the language changes.
/// </summary>
public class SettingsPanel : MonoBehaviour
{
    [Header("Sekmeler")]
    [SerializeField] UnityEngine.UI.Button[] tabButtons;
    [SerializeField] TMP_Text[] tabLabels;
    [SerializeField] GameObject[] pages;
    [SerializeField] RectTransform tabIndicator;
    [SerializeField] Color tabActiveColor = new Color(0.97f, 0.92f, 0.86f);
    [SerializeField] Color tabInactiveColor = new Color(0.72f, 0.64f, 0.57f);

    [Header("Ses")]
    [SerializeField] UnityEngine.UI.Slider masterSlider;
    [SerializeField] TMP_Text masterValue;
    [SerializeField] UnityEngine.UI.Slider musicSlider;
    [SerializeField] TMP_Text musicValue;
    [SerializeField] UnityEngine.UI.Slider sfxSlider;
    [SerializeField] TMP_Text sfxValue;

    [Header("Görüntü")]
    [SerializeField] OptionSelector resolutionSelector;
    [SerializeField] OptionSelector displayModeSelector;
    [SerializeField] OptionSelector vsyncSelector;
    [SerializeField] OptionSelector fpsLimitSelector;

    [Header("Grafik")]
    [SerializeField] OptionSelector presetSelector;
    [SerializeField] OptionSelector textureSelector;
    [SerializeField] OptionSelector viewDistanceSelector;
    [SerializeField] OptionSelector shadowSelector;
    [SerializeField] OptionSelector antiAliasingSelector;
    [SerializeField] OptionSelector renderScaleSelector;
    [SerializeField] OptionSelector postProcessingSelector;

    [Header("Dil")]
    [SerializeField] OptionSelector languageSelector;

    public int CurrentTab { get; private set; }

    List<Vector2Int> resolutions = new List<Vector2Int>();
    bool refreshing;
    SettingsControls controls;

    void Awake()
    {
        // the Controls and Keys tabs are built from this panel's own tab, page and rows
        if (GetComponent<SettingsControls>() == null && tabButtons.Length > 0 && pages.Length > 0)
        {
            var tabs = new List<UnityEngine.UI.Button>(tabButtons);
            var labels = new List<TMP_Text>(tabLabels);
            var pageList = new List<GameObject>(pages);
            SettingsControls.Attach(this, tabButtons[tabButtons.Length - 1], pages[0], masterSlider, vsyncSelector, tabs, labels, pageList);
            tabButtons = tabs.ToArray(); tabLabels = labels.ToArray(); pages = pageList.ToArray();
        }
        controls = GetComponent<SettingsControls>();
        for (int i = 0; i < tabButtons.Length; i++)
        {
            int index = i;
            tabButtons[i].onClick.AddListener(() => ShowTab(index));
        }

        masterSlider.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetMasterVolume(v); UpdateVolumeLabels(); });
        musicSlider.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetMusicVolume(v); UpdateVolumeLabels(); });
        sfxSlider.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetSfxVolume(v); UpdateVolumeLabels(); });

        resolutionSelector.ValueChanged += i => GameSettings.SetResolution(resolutions[i].x, resolutions[i].y);
        displayModeSelector.ValueChanged += i => GameSettings.SetFullscreen(i == 0);
        vsyncSelector.ValueChanged += i => GameSettings.SetVSync(i == 1);
        fpsLimitSelector.ValueChanged += GameSettings.SetFrameRateLimit;

        presetSelector.ValueChanged += i => GameSettings.SetPreset((GraphicsPreset)i);
        textureSelector.ValueChanged += GameSettings.SetTextureQuality;
        viewDistanceSelector.ValueChanged += GameSettings.SetViewDistance;
        shadowSelector.ValueChanged += GameSettings.SetShadowQuality;
        antiAliasingSelector.ValueChanged += GameSettings.SetAntiAliasing;
        renderScaleSelector.ValueChanged += GameSettings.SetRenderScale;
        postProcessingSelector.ValueChanged += i => GameSettings.SetPostProcessing(i == 1);

        languageSelector.ValueChanged += i => L10n.SetLanguage(L10n.Languages[i]);
    }

    void OnEnable()
    {
        GameSettings.Changed += OnSettingsChanged;
        L10n.LanguageChanged += RefreshFromSettings;
        RefreshFromSettings();
    }

    void OnDisable()
    {
        GameSettings.Changed -= OnSettingsChanged;
        L10n.LanguageChanged -= RefreshFromSettings;
    }

    void OnSettingsChanged()
    {
        if (!refreshing) RefreshFromSettings();
    }

    void Update()
    {
        // Slide the underline under the active tab.
        if (tabIndicator == null || tabButtons.Length == 0) return;
        var target = (RectTransform)tabButtons[CurrentTab].transform;
        var pos = tabIndicator.anchoredPosition;
        pos.x = Mathf.Lerp(pos.x, target.anchoredPosition.x, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
        tabIndicator.anchoredPosition = pos;
        var size = tabIndicator.sizeDelta;
        size.x = Mathf.Lerp(size.x, target.rect.width, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
        tabIndicator.sizeDelta = size;
    }

    /// <summary>Shows one category page. Hidden pages are deactivated so keyboard navigation can't reach them.</summary>
    public void ShowTab(int index)
    {
        CurrentTab = Mathf.Clamp(index, 0, pages.Length - 1);
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].SetActive(i == CurrentTab);
            if (i < tabLabels.Length) tabLabels[i].color = i == CurrentTab ? tabActiveColor : tabInactiveColor;
        }
        var fade = pages[CurrentTab].GetComponent<PageFade>();
        if (fade != null) fade.Play();
    }

    /// <summary>The control to focus when the panel opens (the active tab's button).</summary>
    public GameObject FirstSelectable => tabButtons.Length > 0 ? tabButtons[CurrentTab].gameObject : null;

    /// <summary>Pulls the current values (and current-language labels) into every control without re-applying them.</summary>
    public void RefreshFromSettings()
    {
        refreshing = true;
        masterSlider.SetValueWithoutNotify(GameSettings.MasterVolume);
        musicSlider.SetValueWithoutNotify(GameSettings.MusicVolume);
        sfxSlider.SetValueWithoutNotify(GameSettings.SfxVolume);
        UpdateVolumeLabels();

        // Display
        resolutions = GameSettings.GetAvailableResolutions();
        var resLabels = new List<string>();
        int current = resolutions.Count - 1;
        for (int i = 0; i < resolutions.Count; i++)
        {
            resLabels.Add($"{resolutions[i].x} × {resolutions[i].y}");
            if (resolutions[i].x == GameSettings.ResolutionWidth && resolutions[i].y == GameSettings.ResolutionHeight) current = i;
        }
        resolutionSelector.SetOptions(resLabels, current);
        displayModeSelector.SetOptions(new[] { L10n.Get("display.fullscreen"), L10n.Get("display.windowed") }, GameSettings.Fullscreen ? 0 : 1);
        string off = L10n.Get("common.off"), on = L10n.Get("common.on");
        vsyncSelector.SetOptions(new[] { off, on }, GameSettings.VSync ? 1 : 0);
        var fps = new List<string>();
        foreach (var f in GameSettings.FrameRateLimits) fps.Add(f < 0 ? L10n.Get("common.unlimited") : f + " FPS");
        fpsLimitSelector.SetOptions(fps, GameSettings.FrameRateLimit);
        fpsLimitSelector.interactable = !GameSettings.VSync; // the cap has no effect while V-Sync is on

        // Graphics
        string low = L10n.Get("level.low"), med = L10n.Get("level.medium"), high = L10n.Get("level.high"), ultra = L10n.Get("level.ultra");
        presetSelector.SetOptions(new[] { low, med, high, ultra, L10n.Get("level.custom") }, (int)GameSettings.Preset);
        presetSelector.SetCycleCount(4); // the arrows cycle the four presets; "Custom" is only shown, never picked
        textureSelector.SetOptions(new[] { low, med, high }, GameSettings.TextureQuality);
        viewDistanceSelector.SetOptions(new[] { L10n.Get("distance.near"), L10n.Get("distance.medium"), L10n.Get("distance.far"), L10n.Get("distance.very_far") }, GameSettings.ViewDistance);
        shadowSelector.SetOptions(new[] { off, low, med, high }, GameSettings.ShadowQuality);
        antiAliasingSelector.SetOptions(new[] { off, "FXAA", "SMAA", "MSAA 4×" }, GameSettings.AntiAliasing);
        var scales = new List<string>();
        foreach (var s in GameSettings.RenderScales) scales.Add(Mathf.RoundToInt(s * 100f) + "%");
        renderScaleSelector.SetOptions(scales, GameSettings.RenderScale);
        postProcessingSelector.SetOptions(new[] { off, on }, GameSettings.PostProcessing ? 1 : 0);

        // Language
        var langs = new List<string>();
        int langIndex = 0;
        for (int i = 0; i < L10n.Languages.Count; i++)
        {
            langs.Add(L10n.NativeName(L10n.Languages[i]));
            if (L10n.Languages[i] == L10n.Current) langIndex = i;
        }
        languageSelector.SetOptions(langs, langIndex);
        refreshing = false;
        if (controls != null) controls.Refresh();
    }

    void UpdateVolumeLabels()
    {
        masterValue.text = Percent(masterSlider.value);
        musicValue.text = Percent(musicSlider.value);
        sfxValue.text = Percent(sfxSlider.value);
    }

    static string Percent(float v) => Mathf.RoundToInt(v * 100f) + "%";
}
