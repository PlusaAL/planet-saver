using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Graphics quality presets. Custom = the player changed an individual option.</summary>
public enum GraphicsPreset { Low, Medium, High, Ultra, Custom }

/// <summary>
/// Player preferences: audio, display and graphics. Every setter applies the change immediately and stores it
/// in PlayerPrefs; everything is re-applied automatically at startup and to the cameras of each loaded scene.
///
/// Graphics options change real rendering cost:
///  - Texture quality  → texture mip level (VRAM, bandwidth) and anisotropic filtering
///  - View distance    → camera far clip plane, with distance haze so the cut-off isn't visible
///  - Shadows          → shadow distance, shadow map resolution and cascades (Off disables camera shadows)
///  - Anti-aliasing    → per-camera FXAA / SMAA, or MSAA 4× on the pipeline asset (sharpest for thin grass and leaves)
///  - Render scale     → internal 3D resolution (the biggest FPS lever on weak GPUs)
///  - Post-processing  → per-camera post-processing on/off
///
/// Music / sound-effect volumes have no AudioMixer yet: put an <see cref="AudioVolumeChannel"/> on each AudioSource.
/// The master volume drives AudioListener.volume.
/// </summary>
public static class GameSettings
{
    // ---- option tables (index = stored value) ----
    public static readonly int[] TextureMipLimits = { 2, 1, 0 };                 // Low, Medium, High
    public static readonly float[] ViewDistances = { 40f, 80f, 160f, 400f };     // scene units (1 unit ≈ 4.7 m)
    public static readonly float[] ShadowDistances = { 0f, 12f, 30f, 60f };      // Off, Low, Medium, High
    // High was 4096 px with 4 cascades: ~1.5 ms more GPU per frame for no visible gain at this world scale.
    public static readonly int[] ShadowResolutions = { 512, 1024, 2048, 2048 };
    public static readonly int[] ShadowCascades = { 2, 2, 2, 2 };   // never 1: keeps the same (cascade) shader variant in builds
    public static readonly float[] RenderScales = { 0.5f, 0.7f, 0.85f, 1f };
    public static readonly int[] FrameRateLimits = { 30, 60, 120, -1 };          // -1 = unlimited

    // Preset → (texture, view, shadow, aa, renderScale, post)
    static readonly int[,] Presets =
    {
        // tex view shadow aa scale post
        { 0, 0, 0, 0, 1, 0 }, // Low
        { 1, 1, 1, 1, 2, 1 }, // Medium
        { 2, 2, 2, 3, 3, 1 }, // High   (MSAA 4×: FXAA smeared the thin grass, petals and leaves into a blur)
        { 2, 3, 3, 3, 3, 1 }, // Ultra
    };

    const string Prefix = "settings.";

    // ---- audio ----
    public static float MasterVolume { get; private set; } = 1f;
    public static float MusicVolume { get; private set; } = 0.8f;
    public static float SfxVolume { get; private set; } = 0.8f;
    // ---- display ----
    public static int ResolutionWidth { get; private set; }
    public static int ResolutionHeight { get; private set; }
    public static bool Fullscreen { get; private set; } = true;
    public static bool VSync { get; private set; } = true;
    public static int FrameRateLimit { get; private set; } = 1;   // index into FrameRateLimits
    // ---- graphics ----
    public static GraphicsPreset Preset { get; private set; } = GraphicsPreset.High;
    public static int TextureQuality { get; private set; } = 2;
    public static int ViewDistance { get; private set; } = 2;
    public static int ShadowQuality { get; private set; } = 2;
    public static int AntiAliasing { get; private set; } = 3;     // 0 off, 1 FXAA, 2 SMAA, 3 MSAA 4× (default)
    public static int RenderScale { get; private set; } = 3;
    public static bool PostProcessing { get; private set; } = true;
    // ---- controls & gameplay (the settings panel's "Controls" tab) ----
    /// <summary>Multiplier on the camera's mouse speed (0.2 … 3, 1 = default).</summary>
    public static float MouseSensitivity { get; private set; } = 1f;
    public static bool InvertY { get; private set; }
    /// <summary>The green-Mars quest card at the top left (also toggled in game with J).</summary>
    public static bool ShowQuestPanel { get; private set; } = true;
    /// <summary>The light pillars over regions that are still bare.</summary>
    public static bool ShowRegionBeacons { get; private set; } = true;
    /// <summary>The small FPS readout in the top-right corner (<see cref="FpsCounter"/>).</summary>
    public static bool ShowFps { get; private set; }
    public const float MinSensitivity = 0.2f, MaxSensitivity = 3f;

    /// <summary>Raised after any setting changes.</summary>
    public static event Action Changed;

    static UniversalRenderPipelineAsset urp;
    // the Mars sky's horizon colour (Assets/UI/MainMenu/MarsSky.mat): far terrain fades into the sky, never into blue
    public static readonly Color hazeColor = new Color(0.86f, 0.68f, 0.53f); // daytime haze; DayNightCycle darkens it at night

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InitializeOnStartup()
    {
        // In the Editor, Assets/Editor/GraphicsPlayModeGuard puts the URP asset and quality values back when Play mode ends.
        urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        Load();
        LoadBindings();
        AudioListener.volume = MasterVolume;
        ApplyDisplay(applyResolution:
#if UNITY_EDITOR
            false // in the Editor the Game view decides the size
#else
            PlayerPrefs.HasKey(Prefix + "resolutionWidth")
#endif
        );
        ApplyGraphics();
        // Unity can reset some of these while the first scene starts (e.g. listener volume, texture mip limit),
        // and every new scene brings new cameras, so everything is applied again on each scene load.
        SceneManager.sceneLoaded += (s, m) =>
        {
            AudioListener.volume = MasterVolume;
            ApplyDisplay(false);
            ApplyGraphics();
        };
    }

    static void Load()
    {
        MasterVolume = PlayerPrefs.GetFloat(Prefix + "masterVolume", 1f);
        MusicVolume = PlayerPrefs.GetFloat(Prefix + "musicVolume", 0.8f);
        SfxVolume = PlayerPrefs.GetFloat(Prefix + "sfxVolume", 0.8f);
        ResolutionWidth = PlayerPrefs.GetInt(Prefix + "resolutionWidth", Screen.currentResolution.width);
        ResolutionHeight = PlayerPrefs.GetInt(Prefix + "resolutionHeight", Screen.currentResolution.height);
        Fullscreen = PlayerPrefs.GetInt(Prefix + "fullscreen", Screen.fullScreen ? 1 : 0) == 1;
        VSync = PlayerPrefs.GetInt(Prefix + "vsync", 1) == 1;
        FrameRateLimit = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "fpsLimit", 1), 0, FrameRateLimits.Length - 1);

        MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "mouseSensitivity", 1f), MinSensitivity, MaxSensitivity);
        InvertY = PlayerPrefs.GetInt(Prefix + "invertY", 0) == 1;
        ShowQuestPanel = PlayerPrefs.GetInt(Prefix + "questPanel", 1) == 1;
        ShowRegionBeacons = PlayerPrefs.GetInt(Prefix + "regionBeacons", 1) == 1;
        ShowFps = PlayerPrefs.GetInt(Prefix + "showFps", 0) == 1;

        Preset = (GraphicsPreset)Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "preset", (int)GraphicsPreset.High), 0, 4);
        if (Preset != GraphicsPreset.Custom) CopyPreset(Preset);
        else
        {
            TextureQuality = Clamp("textures", 2, TextureMipLimits.Length);
            ViewDistance = Clamp("viewDistance", 2, ViewDistances.Length);
            ShadowQuality = Clamp("shadows", 2, ShadowDistances.Length);
            AntiAliasing = Clamp("antiAliasing", 3, 4);
            RenderScale = Clamp("renderScale", 3, RenderScales.Length);
            PostProcessing = PlayerPrefs.GetInt(Prefix + "postProcessing", 1) == 1;
        }
    }

    static int Clamp(string key, int def, int count) => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + key, def), 0, count - 1);

    /// <summary>Writes PlayerPrefs to disk. Called when the settings panel closes and when quitting.</summary>
    public static void SaveToDisk() => PlayerPrefs.Save();

    // ================= audio =================

    public static void SetMasterVolume(float v) { MasterVolume = Mathf.Clamp01(v); AudioListener.volume = MasterVolume; PlayerPrefs.SetFloat(Prefix + "masterVolume", MasterVolume); Changed?.Invoke(); }
    public static void SetMusicVolume(float v) { MusicVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(Prefix + "musicVolume", MusicVolume); Changed?.Invoke(); }
    public static void SetSfxVolume(float v) { SfxVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(Prefix + "sfxVolume", SfxVolume); Changed?.Invoke(); }

    // ================= controls & gameplay =================

    public static void SetMouseSensitivity(float v) { MouseSensitivity = Mathf.Clamp(v, MinSensitivity, MaxSensitivity); PlayerPrefs.SetFloat(Prefix + "mouseSensitivity", MouseSensitivity); Changed?.Invoke(); }
    public static void SetInvertY(bool on) { InvertY = on; PlayerPrefs.SetInt(Prefix + "invertY", on ? 1 : 0); Changed?.Invoke(); }
    public static void SetShowQuestPanel(bool on) { ShowQuestPanel = on; PlayerPrefs.SetInt(Prefix + "questPanel", on ? 1 : 0); Changed?.Invoke(); }
    public static void SetShowRegionBeacons(bool on) { ShowRegionBeacons = on; PlayerPrefs.SetInt(Prefix + "regionBeacons", on ? 1 : 0); Changed?.Invoke(); }
    public static void SetShowFps(bool on) { ShowFps = on; PlayerPrefs.SetInt(Prefix + "showFps", on ? 1 : 0); Changed?.Invoke(); }

    // Key bindings changed in the Controls tab are stored as Input System binding overrides (JSON).
    static void LoadBindings()
    {
        string json = PlayerPrefs.GetString(Prefix + "bindings", "");
        if (string.IsNullOrEmpty(json) || InputSystem.actions == null) return;
        try { InputSystem.actions.LoadBindingOverridesFromJson(json); }
        catch (Exception e) { Debug.LogWarning("[Settings] key bindings could not be loaded: " + e.Message); }
    }

    /// <summary>Stores the current key binding overrides (after a rebind or a reset).</summary>
    public static void SaveBindings()
    {
        if (InputSystem.actions == null) return;
        PlayerPrefs.SetString(Prefix + "bindings", InputSystem.actions.SaveBindingOverridesAsJson());
        Changed?.Invoke();
    }

    // ================= display =================

    public static void SetResolution(int width, int height)
    {
        ResolutionWidth = width; ResolutionHeight = height;
        PlayerPrefs.SetInt(Prefix + "resolutionWidth", width);
        PlayerPrefs.SetInt(Prefix + "resolutionHeight", height);
        ApplyDisplay(true);
        Changed?.Invoke();
    }

    public static void SetFullscreen(bool on)
    {
        Fullscreen = on;
        PlayerPrefs.SetInt(Prefix + "fullscreen", on ? 1 : 0);
        ApplyDisplay(true);
        Changed?.Invoke();
    }

    public static void SetVSync(bool on)
    {
        VSync = on;
        PlayerPrefs.SetInt(Prefix + "vsync", on ? 1 : 0);
        ApplyDisplay(false);
        Changed?.Invoke();
    }

    public static void SetFrameRateLimit(int index)
    {
        FrameRateLimit = Mathf.Clamp(index, 0, FrameRateLimits.Length - 1);
        PlayerPrefs.SetInt(Prefix + "fpsLimit", FrameRateLimit);
        ApplyDisplay(false);
        Changed?.Invoke();
    }

    static void ApplyDisplay(bool applyResolution)
    {
        if (applyResolution)
            Screen.SetResolution(ResolutionWidth, ResolutionHeight, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        QualitySettings.vSyncCount = VSync ? 1 : 0;
        // The frame cap only matters without V-Sync (with V-Sync the monitor's refresh rate is the limit).
        Application.targetFrameRate = VSync ? -1 : FrameRateLimits[FrameRateLimit];
    }

    /// <summary>Supported resolutions without refresh-rate duplicates, smallest first.</summary>
    public static List<Vector2Int> GetAvailableResolutions()
    {
        var list = new List<Vector2Int>();
        foreach (var r in Screen.resolutions)
        {
            var size = new Vector2Int(r.width, r.height);
            if (!list.Contains(size)) list.Add(size);
        }
        var current = new Vector2Int(ResolutionWidth, ResolutionHeight);
        if (current.x > 0 && current.y > 0 && !list.Contains(current)) list.Add(current);
        list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        return list;
    }

    // ================= graphics =================

    public static void SetPreset(GraphicsPreset preset)
    {
        if (preset == GraphicsPreset.Custom) return; // Custom is only reached by changing an option
        CopyPreset(preset);
        SaveGraphics();
    }

    public static void SetTextureQuality(int i) { TextureQuality = Mathf.Clamp(i, 0, TextureMipLimits.Length - 1); OptionChanged(); }
    public static void SetViewDistance(int i) { ViewDistance = Mathf.Clamp(i, 0, ViewDistances.Length - 1); OptionChanged(); }
    public static void SetShadowQuality(int i) { ShadowQuality = Mathf.Clamp(i, 0, ShadowDistances.Length - 1); OptionChanged(); }
    public static void SetAntiAliasing(int i) { AntiAliasing = Mathf.Clamp(i, 0, 3); OptionChanged(); }
    public static void SetRenderScale(int i) { RenderScale = Mathf.Clamp(i, 0, RenderScales.Length - 1); OptionChanged(); }
    public static void SetPostProcessing(bool on) { PostProcessing = on; OptionChanged(); }

    static void CopyPreset(GraphicsPreset p)
    {
        Preset = p;
        int i = (int)p;
        TextureQuality = Presets[i, 0];
        ViewDistance = Presets[i, 1];
        ShadowQuality = Presets[i, 2];
        AntiAliasing = Presets[i, 3];
        RenderScale = Presets[i, 4];
        PostProcessing = Presets[i, 5] == 1;
    }

    // An individual change keeps the preset name only if the options still match it exactly.
    static void OptionChanged()
    {
        Preset = GraphicsPreset.Custom;
        for (int p = 0; p < 4; p++)
        {
            if (Presets[p, 0] == TextureQuality && Presets[p, 1] == ViewDistance && Presets[p, 2] == ShadowQuality &&
                Presets[p, 3] == AntiAliasing && Presets[p, 4] == RenderScale && (Presets[p, 5] == 1) == PostProcessing)
            { Preset = (GraphicsPreset)p; break; }
        }
        SaveGraphics();
    }

    static void SaveGraphics()
    {
        PlayerPrefs.SetInt(Prefix + "preset", (int)Preset);
        PlayerPrefs.SetInt(Prefix + "textures", TextureQuality);
        PlayerPrefs.SetInt(Prefix + "viewDistance", ViewDistance);
        PlayerPrefs.SetInt(Prefix + "shadows", ShadowQuality);
        PlayerPrefs.SetInt(Prefix + "antiAliasing", AntiAliasing);
        PlayerPrefs.SetInt(Prefix + "renderScale", RenderScale);
        PlayerPrefs.SetInt(Prefix + "postProcessing", PostProcessing ? 1 : 0);
        ApplyGraphics();
        Changed?.Invoke();
    }

    static void ApplyGraphics()
    {
        QualitySettings.globalTextureMipmapLimit = TextureMipLimits[TextureQuality];
        QualitySettings.anisotropicFiltering = TextureQuality == 0 ? AnisotropicFiltering.Disable
                                             : TextureQuality == 1 ? AnisotropicFiltering.Enable
                                             : AnisotropicFiltering.ForceEnable;
        if (urp != null)
        {
            urp.renderScale = RenderScales[RenderScale];
            urp.msaaSampleCount = AntiAliasing == 3 ? 4 : 1;
            if (ShadowQuality > 0)
            {
                urp.shadowDistance = ShadowDistances[ShadowQuality];
                urp.mainLightShadowmapResolution = ShadowResolutions[ShadowQuality];
                urp.shadowCascadeCount = ShadowCascades[ShadowQuality];
            }
        }
        ApplyCameras();
    }

    /// <summary>Applies the per-camera options (view distance, shadows on/off, anti-aliasing, post-processing) to every camera.</summary>
    public static void ApplyCameras()
    {
        float setting = ViewDistances[ViewDistance];
        float far = setting;   // distance used for the haze: the main camera's
        foreach (var cam in Camera.allCameras)
        {
            if (cam.targetTexture != null) continue; // leave render-to-texture cameras alone
            var floor = cam.GetComponent<ViewDistanceFloor>();
            float camFar = floor != null ? Mathf.Max(setting, floor.minimum) : setting;
            cam.farClipPlane = camFar;
            if (cam == Camera.main) far = camFar;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderShadows = ShadowQuality > 0;
            data.renderPostProcessing = PostProcessing;
            data.antialiasing = AntiAliasing == 0 || AntiAliasing == 3 ? AntialiasingMode.None
                              : AntiAliasing == 1 ? AntialiasingMode.FastApproximateAntialiasing
                              : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        }
        // Dusty haze that hides the far clip edge; it starts well before the cut-off.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = hazeColor;
        RenderSettings.fogStartDistance = far * 0.45f;
        RenderSettings.fogEndDistance = far * 0.97f;
    }
}
