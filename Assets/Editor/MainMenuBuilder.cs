using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Rendering;

/// <summary>
/// Builds the main menu (Canvas, EventSystem, localized labels and the 3D dust atmosphere) into the open scene.
/// Menu: Tools > Main Menu > Rebuild Menu UI. Rebuilding replaces "MainMenuCanvas" and "MenuAtmosphere",
/// so hand-made changes to those objects are lost; tweak colours and sizes here instead.
/// Run Tools > Main Menu > Update Localization first so the string table exists.
/// </summary>
public static class MainMenuBuilder
{
    const string TextureFolder = "Assets/UI/MainMenu";
    const string CanvasName = "MainMenuCanvas";
    const string AtmosphereName = "MenuAtmosphere";

    // Mars palette
    static readonly Color Ink = new Color(0.075f, 0.045f, 0.035f, 1f);       // warm near-black
    static readonly Color Panel = new Color(0.11f, 0.07f, 0.055f, 0.93f);   // card background
    static readonly Color RowBg = new Color(0.17f, 0.115f, 0.09f, 0.7f);
    static readonly Color Ember = new Color(0.88f, 0.48f, 0.29f, 1f);       // terracotta accent
    static readonly Color Sand = new Color(0.95f, 0.8f, 0.62f, 1f);
    static readonly Color TextMain = new Color(0.95f, 0.91f, 0.86f, 1f);
    static readonly Color TextMuted = new Color(0.74f, 0.66f, 0.59f, 1f);

    static Sprite gradientRight, gradientUp, vignette, softGlow, rounded, circle, fadeLineH, fadeLineV;
    static Texture2D softDot;

    [MenuItem("Tools/Main Menu/Rebuild Menu UI")]
    public static void Build()
    {
        EnsureTextures();
        foreach (var n in new[] { CanvasName, AtmosphereName })
        {
            var old = GameObject.Find(n);
            if (old != null) Object.DestroyImmediate(old);
        }

        // ---------- Canvas ----------
        var canvasGo = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)canvasGo.transform;

        // ---------- Backdrop: warm shading, sun glow, vignette ----------
        var backdrop = Rect("Backdrop", root); Stretch(backdrop);
        var left = Rect("LeftShade", backdrop);
        left.anchorMin = Vector2.zero; left.anchorMax = new Vector2(0.62f, 1f); left.offsetMin = left.offsetMax = Vector2.zero;
        Img(left, new Color(Ink.r, Ink.g, Ink.b, 0.88f), gradientRight);
        var bottom = Rect("BottomShade", backdrop);
        bottom.anchorMin = Vector2.zero; bottom.anchorMax = new Vector2(1f, 0f); bottom.pivot = new Vector2(0.5f, 0f); bottom.sizeDelta = new Vector2(0f, 360f);
        Img(bottom, new Color(Ink.r, Ink.g, Ink.b, 0.8f), gradientUp);
        var sun = Rect("SunGlow", backdrop);
        Anchor(sun, new Vector2(1f, 1f)); sun.sizeDelta = new Vector2(1500f, 1100f); sun.anchoredPosition = new Vector2(380f, 300f);
        var sunImg = Img(sun, new Color(1f, 0.72f, 0.45f, 0.22f), softGlow);
        var vig = Rect("Vignette", backdrop); Stretch(vig);
        Img(vig, new Color(Ink.r, Ink.g, Ink.b, 0.55f), vignette);
        var ambient = backdrop.gameObject.AddComponent<MenuAmbientFX>();
        SetRef(ambient, "sunGlow", sunImg);

        // ---------- Main panel ----------
        var main = Rect("MainPanel", root);
        main.anchorMin = new Vector2(0f, 0f); main.anchorMax = new Vector2(0f, 1f); main.pivot = new Vector2(0f, 0.5f);
        main.sizeDelta = new Vector2(620f, 0f); main.anchoredPosition = new Vector2(150f, 0f);
        var mainGroup = main.gameObject.AddComponent<CanvasGroup>();

        var list = Rect("Buttons", main);
        list.anchorMin = list.anchorMax = new Vector2(0f, 0.5f); list.pivot = new Vector2(0f, 0.5f);
        list.sizeDelta = new Vector2(480f, 4 * 66f + 3 * 6f); list.anchoredPosition = new Vector2(0f, -90f);
        var listLayout = list.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        listLayout.spacing = 6f; listLayout.childControlWidth = true; listLayout.childControlHeight = true;
        listLayout.childForceExpandWidth = true; listLayout.childForceExpandHeight = false;
        var rail = Rect("Rail", main);
        rail.anchorMin = rail.anchorMax = new Vector2(0f, 0.5f); rail.pivot = new Vector2(0.5f, 0.5f);
        rail.sizeDelta = new Vector2(2f, 4 * 66f + 3 * 6f + 40f); rail.anchoredPosition = new Vector2(-28f, -90f);
        Img(rail, new Color(Sand.r, Sand.g, Sand.b, 0.18f), fadeLineV);

        var newGame = MenuButton(list, "NewGameButton", "menu.new_game", 480f, 66f, 30f, 0.15f);
        var cont = MenuButton(list, "ContinueButton", "menu.continue", 480f, 66f, 30f, 0.25f);
        var settingsBtn = MenuButton(list, "SettingsButton", "menu.settings", 480f, 66f, 30f, 0.35f);
        var quit = MenuButton(list, "QuitButton", "menu.quit", 480f, 66f, 30f, 0.45f);

        // Tooltip for the disabled Continue button
        var tip = Rect("Tooltip", cont.transform);
        tip.anchorMin = tip.anchorMax = new Vector2(1f, 0.5f); tip.pivot = new Vector2(0f, 0.5f);
        tip.sizeDelta = new Vector2(420f, 50f); tip.anchoredPosition = new Vector2(8f, 0f);
        Rounded(tip, new Color(0.16f, 0.1f, 0.08f, 0.96f));
        var tipText = Txt(Rect("Text", tip), "menu.no_save", 19f, TextMain, FontStyles.Normal, TextAlignmentOptions.Left, 0.5f, autoMin: 13f);
        Stretch(tipText.rectTransform, 20f, 0f, 14f, 0f);
        var tipGroup = tip.gameObject.AddComponent<CanvasGroup>();
        tipGroup.alpha = 0f; tipGroup.blocksRaycasts = false; tipGroup.interactable = false;
        var tooltip = cont.gameObject.AddComponent<HoverTooltip>();
        SetRef(tooltip, "tooltip", tipGroup);

        var version = TxtRaw(Rect("Version", root), "v0.1.0", 15f, new Color(TextMuted.r, TextMuted.g, TextMuted.b, 0.6f), FontStyles.Normal, TextAlignmentOptions.BottomRight, 2f);
        Anchor(version.rectTransform, new Vector2(1f, 0f)); version.rectTransform.sizeDelta = new Vector2(300f, 30f); version.rectTransform.anchoredPosition = new Vector2(-60f, 44f);

        // ---------- Settings panel ----------
        var settings = Rect("SettingsPanel", root);
        Anchor(settings, new Vector2(0.5f, 0.5f)); settings.sizeDelta = new Vector2(1040f, 840f);
        var settingsGroup = settings.gameObject.AddComponent<CanvasGroup>();
        Rounded(settings, Panel, true);
        var sAccent = Rect("TopAccent", settings); sAccent.anchorMin = new Vector2(0.5f, 1f); sAccent.anchorMax = new Vector2(0.5f, 1f); sAccent.pivot = new Vector2(0.5f, 1f);
        sAccent.sizeDelta = new Vector2(980f, 2f); sAccent.anchoredPosition = new Vector2(0f, -1f);
        Img(sAccent, new Color(Ember.r, Ember.g, Ember.b, 0.8f), fadeLineH);

        var title = Txt(Rect("Title", settings), "settings.title", 40f, TextMain, FontStyles.Normal, TextAlignmentOptions.TopLeft, 1f);
        TopStrip(title.rectTransform, 60f, 46f, 52f);

        // Tabs
        var tabBar = Rect("Tabs", settings);
        TopStrip(tabBar, 60f, 118f, 52f);
        var tabLayout = tabBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        tabLayout.childAlignment = TextAnchor.MiddleLeft; tabLayout.spacing = 8f;
        tabLayout.childControlWidth = true; tabLayout.childControlHeight = true; tabLayout.childForceExpandWidth = false; tabLayout.childForceExpandHeight = true;
        string[] tabKeys = { "tab.audio", "tab.display", "tab.graphics", "tab.language" };
        var tabButtons = new UnityEngine.UI.Button[4];
        var tabLabels = new TMP_Text[4];
        for (int i = 0; i < 4; i++) (tabButtons[i], tabLabels[i]) = TabButton(tabBar, tabKeys[i]);
        var indicator = Rect("Indicator", tabBar);
        indicator.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
        indicator.anchorMin = indicator.anchorMax = new Vector2(0f, 0f); indicator.pivot = new Vector2(0.5f, 0f);
        indicator.sizeDelta = new Vector2(150f, 3f); indicator.anchoredPosition = new Vector2(95f, 0f);
        Img(indicator, Ember);
        var tabLine = Rect("TabLine", settings);
        TopStrip(tabLine, 60f, 170f, 1f);
        Img(tabLine, new Color(Sand.r, Sand.g, Sand.b, 0.12f));

        // Pages
        var pagesRoot = Rect("Pages", settings); Stretch(pagesRoot, 60f, 196f, 60f, 120f);
        var audioPage = Page(pagesRoot, "AudioPage");
        var master = SliderRow(audioPage, "audio.master");
        var music = SliderRow(audioPage, "audio.music");
        var sfx = SliderRow(audioPage, "audio.sfx");
        var displayPage = Page(pagesRoot, "DisplayPage");
        var resolution = SelectorRow(displayPage, "display.resolution");
        var displayMode = SelectorRow(displayPage, "display.mode");
        var vsync = SelectorRow(displayPage, "display.vsync");
        var fps = SelectorRow(displayPage, "display.fps_limit");
        var graphicsPage = Page(pagesRoot, "GraphicsPage");
        var preset = SelectorRow(graphicsPage, "graphics.preset", true);
        var textures = SelectorRow(graphicsPage, "graphics.textures");
        var view = SelectorRow(graphicsPage, "graphics.view_distance");
        var shadows = SelectorRow(graphicsPage, "graphics.shadows");
        var aa = SelectorRow(graphicsPage, "graphics.aa");
        var renderScale = SelectorRow(graphicsPage, "graphics.render_scale");
        var post = SelectorRow(graphicsPage, "graphics.post");
        var languagePage = Page(pagesRoot, "LanguagePage");
        var language = SelectorRow(languagePage, "language.label", true);

        // Footer
        var back = MenuButton(settings, "BackButton", "common.back", 220f, 56f, 26f, -1f);
        var backRt = (RectTransform)back.transform; Anchor(backRt, new Vector2(0f, 0f)); backRt.sizeDelta = new Vector2(220f, 56f); backRt.anchoredPosition = new Vector2(64f, 40f);
        Object.DestroyImmediate(back.GetComponent<UnityEngine.UI.LayoutElement>());
        var hint = Txt(Rect("Hint", settings), "settings.hint", 17f, TextMuted, FontStyles.Italic, TextAlignmentOptions.BottomRight, 0f, autoMin: 12f);
        Anchor(hint.rectTransform, new Vector2(1f, 0f)); hint.rectTransform.sizeDelta = new Vector2(600f, 30f); hint.rectTransform.anchoredPosition = new Vector2(-60f, 56f);

        var settingsPanel = settings.gameObject.AddComponent<SettingsPanel>();
        SetArray(settingsPanel, "tabButtons", tabButtons);
        SetArray(settingsPanel, "tabLabels", tabLabels);
        SetArray(settingsPanel, "pages", new Object[] { audioPage.gameObject, displayPage.gameObject, graphicsPage.gameObject, languagePage.gameObject });
        SetRef(settingsPanel, "tabIndicator", indicator);
        SetRef(settingsPanel, "masterSlider", master.slider); SetRef(settingsPanel, "masterValue", master.value);
        SetRef(settingsPanel, "musicSlider", music.slider); SetRef(settingsPanel, "musicValue", music.value);
        SetRef(settingsPanel, "sfxSlider", sfx.slider); SetRef(settingsPanel, "sfxValue", sfx.value);
        SetRef(settingsPanel, "resolutionSelector", resolution); SetRef(settingsPanel, "displayModeSelector", displayMode);
        SetRef(settingsPanel, "vsyncSelector", vsync); SetRef(settingsPanel, "fpsLimitSelector", fps);
        SetRef(settingsPanel, "presetSelector", preset); SetRef(settingsPanel, "textureSelector", textures);
        SetRef(settingsPanel, "viewDistanceSelector", view); SetRef(settingsPanel, "shadowSelector", shadows);
        SetRef(settingsPanel, "antiAliasingSelector", aa); SetRef(settingsPanel, "renderScaleSelector", renderScale);
        SetRef(settingsPanel, "postProcessingSelector", post); SetRef(settingsPanel, "languageSelector", language);
        for (int i = 1; i < 4; i++) pagesRoot.GetChild(i).gameObject.SetActive(false);

        // ---------- Quit dialog ----------
        var quitDialog = Rect("QuitDialog", root); Stretch(quitDialog);
        var quitGroup = quitDialog.gameObject.AddComponent<CanvasGroup>();
        var dim = Rect("Dim", quitDialog); Stretch(dim);
        Img(dim, new Color(0.03f, 0.015f, 0.01f, 0.72f), null, true);
        var card = Rect("Card", quitDialog); Anchor(card, new Vector2(0.5f, 0.5f)); card.sizeDelta = new Vector2(660f, 320f);
        Rounded(card, Panel, true);
        var qTitle = Txt(Rect("Title", card), "quit.title", 36f, TextMain, FontStyles.Normal, TextAlignmentOptions.TopLeft, 1f);
        TopStrip(qTitle.rectTransform, 56f, 50f, 50f);
        var qMsg = Txt(Rect("Message", card), "quit.message", 22f, TextMuted, FontStyles.Normal, TextAlignmentOptions.TopLeft, 0f, autoMin: 15f);
        TopStrip(qMsg.rectTransform, 56f, 112f, 40f);
        var qButtons = Rect("Buttons", card);
        qButtons.anchorMin = new Vector2(0f, 0f); qButtons.anchorMax = new Vector2(1f, 0f); qButtons.pivot = new Vector2(0.5f, 0f);
        qButtons.sizeDelta = new Vector2(-112f, 60f); qButtons.anchoredPosition = new Vector2(0f, 48f);
        var qLayout = qButtons.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        qLayout.spacing = 16f; qLayout.childControlWidth = true; qLayout.childControlHeight = true; qLayout.childForceExpandWidth = true; qLayout.childForceExpandHeight = true;
        var yes = DialogButton(qButtons, "YesButton", "quit.yes", true);
        var no = DialogButton(qButtons, "NoButton", "quit.no", false);

        // ---------- Name dialog (New Game) ----------
        var nameDialog = Rect("NameDialog", root); Stretch(nameDialog);
        var nameGroup = nameDialog.gameObject.AddComponent<CanvasGroup>();
        var nDim = Rect("Dim", nameDialog); Stretch(nDim);
        Img(nDim, new Color(0.03f, 0.015f, 0.01f, 0.72f), null, true);
        var nCard = Rect("Card", nameDialog); Anchor(nCard, new Vector2(0.5f, 0.5f)); nCard.sizeDelta = new Vector2(660f, 420f);
        Rounded(nCard, Panel, true);
        var nAccent = Rect("TopAccent", nCard); nAccent.anchorMin = nAccent.anchorMax = new Vector2(0.5f, 1f); nAccent.pivot = new Vector2(0.5f, 1f);
        nAccent.sizeDelta = new Vector2(600f, 2f); nAccent.anchoredPosition = new Vector2(0f, -1f);
        Img(nAccent, new Color(Ember.r, Ember.g, Ember.b, 0.8f), fadeLineH);
        var nTitle = Txt(Rect("Title", nCard), "name.title", 36f, TextMain, FontStyles.Normal, TextAlignmentOptions.TopLeft, 1f);
        TopStrip(nTitle.rectTransform, 56f, 50f, 50f);
        var nMsg = Txt(Rect("Message", nCard), "name.message", 22f, TextMuted, FontStyles.Normal, TextAlignmentOptions.TopLeft, 0f, autoMin: 15f);
        TopStrip(nMsg.rectTransform, 56f, 108f, 36f);
        var nField = Rect("NameField", nCard); TopStrip(nField, 56f, 164f, 62f);
        var nFieldBg = Rounded(nField, new Color(0.06f, 0.035f, 0.028f, 0.95f), true);
        var nInput = GameHudBuilder.InputField(nField, nFieldBg, "name.placeholder", 26f, TextMain, new Color(TextMuted.r, TextMuted.g, TextMuted.b, 0.55f), PlayerProfile.MaxLength, 20f);
        var nOutline = nField.gameObject.AddComponent<UnityEngine.UI.Outline>();
        nOutline.effectColor = new Color(Ember.r, Ember.g, Ember.b, 0.6f); nOutline.effectDistance = new Vector2(1.5f, -1.5f);
        var nError = Txt(Rect("Error", nCard), "name.invalid", 17f, new Color(1f, 0.5f, 0.4f, 1f), FontStyles.Normal, TextAlignmentOptions.TopLeft, 0f, autoMin: 12f);
        TopStrip(nError.rectTransform, 56f, 236f, 28f);
        var nErrorGroup = nError.gameObject.AddComponent<CanvasGroup>();
        nErrorGroup.alpha = 0f; nErrorGroup.blocksRaycasts = false; nErrorGroup.interactable = false;
        var nButtons = Rect("Buttons", nCard);
        nButtons.anchorMin = new Vector2(0f, 0f); nButtons.anchorMax = new Vector2(1f, 0f); nButtons.pivot = new Vector2(0.5f, 0f);
        nButtons.sizeDelta = new Vector2(-112f, 60f); nButtons.anchoredPosition = new Vector2(0f, 48f);
        var nLayout = nButtons.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        nLayout.spacing = 16f; nLayout.childControlWidth = true; nLayout.childControlHeight = true; nLayout.childForceExpandWidth = true; nLayout.childForceExpandHeight = true;
        var nStart = DialogButton(nButtons, "StartButton", "name.start", true);
        var nBack = DialogButton(nButtons, "BackButton", "common.back", false);
        nameGroup.alpha = 0f; nameGroup.interactable = false; nameGroup.blocksRaycasts = false;

        // ---------- Screen fader (intro) ----------
        var fader = Rect("ScreenFader", root); Stretch(fader);
        Img(fader, new Color(0.05f, 0.03f, 0.025f, 1f));
        var faderGroup = fader.gameObject.AddComponent<CanvasGroup>();
        faderGroup.blocksRaycasts = false;

        settingsGroup.alpha = 0f; settingsGroup.interactable = false; settingsGroup.blocksRaycasts = false;
        quitGroup.alpha = 0f; quitGroup.interactable = false; quitGroup.blocksRaycasts = false;
        faderGroup.alpha = 0f;

        // ---------- Controller ----------
        var ctrl = canvasGo.AddComponent<MainMenuController>();
        SetRef(ctrl, "mainPanel", mainGroup); SetRef(ctrl, "settingsPanel", settingsGroup); SetRef(ctrl, "quitDialog", quitGroup); SetRef(ctrl, "screenFader", faderGroup);
        SetRef(ctrl, "newGameButton", newGame); SetRef(ctrl, "continueButton", cont); SetRef(ctrl, "settingsButton", settingsBtn); SetRef(ctrl, "quitButton", quit);
        SetRef(ctrl, "settingsBackButton", back); SetRef(ctrl, "quitYesButton", yes); SetRef(ctrl, "quitNoButton", no);
        SetRef(ctrl, "nameDialog", nameGroup); SetRef(ctrl, "nameInput", nInput); SetRef(ctrl, "nameError", nErrorGroup);
        SetRef(ctrl, "nameStartButton", nStart); SetRef(ctrl, "nameBackButton", nBack);
        SetRef(ctrl, "settings", settingsPanel); SetRef(ctrl, "continueTooltip", tooltip); SetRef(ctrl, "versionLabel", version);
        SetRef(ctrl, "roundedSprite", AssetDatabase.LoadAssetAtPath<Sprite>(TextureFolder + "/RoundedRect.png")); // save slot screen

        EnsureEventSystem();
        BuildAtmosphere();
        ApplyMenuSky();
        Undo.RegisterCreatedObjectUndo(canvasGo, "Build Main Menu");
        EditorSceneManager.MarkSceneDirty(canvasGo.scene);
        Debug.Log("[MainMenuBuilder] Main menu UI built.");
    }

    // ================= menu-only sky: dusty Mars daylight =================

    static void ApplyMenuSky()
    {
        // Butterscotch Mars sky as a vertical gradient (lat-long texture: bottom = nadir, middle = horizon, top = zenith).
        var gradient = SkyGradientTexture();
        string path = TextureFolder + "/MarsSky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
        var panoramic = Shader.Find("Skybox/Panoramic");
        if (sky == null)
        {
            sky = new Material(panoramic);
            AssetDatabase.CreateAsset(sky, path);
        }
        if (sky.shader != panoramic) sky.shader = panoramic;
        sky.SetTexture("_MainTex", gradient);
        sky.SetFloat("_Exposure", 1f);
        sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f)); // neutral (shader doubles the tint)
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;   // only this (menu) scene's lighting settings change

        var sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindAnyObjectByType<Light>();
        if (sun != null)
        {
            Undo.RecordObject(sun, "Warm menu sun");
            sun.color = new Color(1f, 0.9f, 0.78f);
        }
        DynamicGI.UpdateEnvironment();
    }

    static Texture2D SkyGradientTexture()
    {
        string path = TextureFolder + "/MarsSkyGradient.png";
        if (!File.Exists(path))
        {
            Color ground = new Color(0.42f, 0.28f, 0.2f), horizon = new Color(0.88f, 0.7f, 0.54f),
                  mid = new Color(0.78f, 0.56f, 0.41f), zenith = new Color(0.52f, 0.34f, 0.26f);
            var tex = new Texture2D(16, 256, TextureFormat.RGB24, false);
            for (int y = 0; y < 256; y++)
            {
                float v = (y + 0.5f) / 256f;
                Color c;
                if (v < 0.5f) c = Color.Lerp(ground, horizon, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.5f, v)));
                else if (v < 0.62f) c = Color.Lerp(horizon, mid, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.62f, v)));
                else c = Color.Lerp(mid, zenith, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1f, v)));
                for (int x = 0; x < 16; x++) tex.SetPixel(x, y, c);
            }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapModeU = TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false; imp.sRGBTexture = true;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ================= 3D atmosphere: drifting dust =================

    static void BuildAtmosphere()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var drift = cam.GetComponent<MenuCameraDrift>();
        Vector3 center = drift != null && drift.focus != null ? drift.focus.position : cam.transform.position + cam.transform.forward * 2f;

        // Keep the menu backdrop visible even when the player picks a short View Distance.
        if (cam.GetComponent<ViewDistanceFloor>() == null) Undo.AddComponent<ViewDistanceFloor>(cam.gameObject);

        var root = new GameObject(AtmosphereName);
        root.transform.position = center;
        var mat = DustMaterial();

        // Fine dust motes drifting through the air around the astronaut.
        var motes = Particles(root.transform, "DustMotes", mat);
        var m = motes.main;
        m.maxParticles = 260; m.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
        m.startSpeed = 0f; m.startSize = new ParticleSystem.MinMaxCurve(0.0035f, 0.009f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.86f, 0.68f, 0.55f), new Color(1f, 0.7f, 0.5f, 0.3f));
        m.simulationSpace = ParticleSystemSimulationSpace.World; m.prewarm = true; m.loop = true;
        var e = motes.emission; e.rateOverTime = 22f;
        var s = motes.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(4.5f, 1.2f, 4.5f); s.position = new Vector3(0f, 0.5f, 0f);
        var v = motes.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(0.05f, 0.11f); v.y = new ParticleSystem.MinMaxCurve(-0.01f, 0.012f); v.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
        var n = motes.noise; n.enabled = true; n.strength = 0.03f; n.frequency = 0.6f; n.scrollSpeed = 0.15f;
        FadeInOut(motes);

        // Low, slow haze of blowing dust over the ground.
        var haze = Particles(root.transform, "DustHaze", mat);
        var h = haze.main;
        h.maxParticles = 40; h.startLifetime = new ParticleSystem.MinMaxCurve(14f, 22f);
        h.startSpeed = 0f; h.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
        h.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.62f, 0.45f, 0.07f), new Color(0.95f, 0.75f, 0.55f, 0.12f));
        h.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        h.simulationSpace = ParticleSystemSimulationSpace.World; h.prewarm = true; h.loop = true;
        var he = haze.emission; he.rateOverTime = 2.2f;
        var hs = haze.shape; hs.shapeType = ParticleSystemShapeType.Box; hs.scale = new Vector3(7f, 0.1f, 7f); hs.position = new Vector3(0f, 0.12f, 0f);
        var hv = haze.velocityOverLifetime; hv.enabled = true; hv.space = ParticleSystemSimulationSpace.World;
        hv.x = new ParticleSystem.MinMaxCurve(0.06f, 0.12f); hv.y = new ParticleSystem.MinMaxCurve(0f, 0f); hv.z = new ParticleSystem.MinMaxCurve(-0.015f, 0.015f);
        var hr = haze.rotationOverLifetime; hr.enabled = true; hr.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        FadeInOut(haze);
        haze.GetComponent<ParticleSystemRenderer>().sortingFudge = 10f;

        Undo.RegisterCreatedObjectUndo(root, "Build Menu Atmosphere");
    }

    static ParticleSystem Particles(Transform parent, string name, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static void FadeInOut(ParticleSystem ps)
    {
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
    }

    static Material DustMaterial()
    {
        string path = TextureFolder + "/DustParticle.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetTexture("_BaseMap", softDot);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Surface", 1f);   // transparent
        mat.SetFloat("_Blend", 0f);     // alpha
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ================= UI pieces =================

    static UnityEngine.UI.Button MenuButton(Transform parent, string name, string key, float width, float height, float fontSize, float introDelay)
    {
        var rt = Rect(name, parent);
        Layout(rt, width, height);
        var hit = Img(rt, new Color(0f, 0f, 0f, 0f), null, true); // invisible hit area
        var button = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
        button.transition = UnityEngine.UI.Selectable.Transition.None;
        button.targetGraphic = hit;
        rt.gameObject.AddComponent<CanvasGroup>();

        var glow = Rect("Glow", rt); Stretch(glow, -24f, -6f, 0f, -6f);
        var glowImg = Img(glow, new Color(Ember.r, Ember.g, Ember.b, 0f), gradientRight);

        var content = Rect("Content", rt); Stretch(content);
        var bar = Rect("Accent", content);
        bar.anchorMin = bar.anchorMax = new Vector2(0f, 0.5f); bar.pivot = new Vector2(1f, 0.5f);
        bar.sizeDelta = new Vector2(0f, 2f); bar.anchoredPosition = new Vector2(-8f, 0f);
        Img(bar, Ember);
        var label = Txt(Rect("Label", content), key, fontSize, TextMain, FontStyles.Normal, TextAlignmentOptions.Left, 1.5f, autoMin: fontSize * 0.6f);
        Stretch(label.rectTransform);

        var fx = rt.gameObject.AddComponent<MenuButtonFX>();
        SetRef(fx, "background", glowImg); SetRef(fx, "accentBar", bar); SetRef(fx, "content", content); SetRef(fx, "label", label);
        SetFloat(fx, "introDelay", introDelay);
        SetFloat(fx, "hoverSlide", 36f);
        return button;
    }

    static UnityEngine.UI.Button DialogButton(Transform parent, string name, string key, bool primary)
    {
        var rt = Rect(name, parent);
        Layout(rt, 260f, 60f);
        var bg = Rounded(rt, primary ? new Color(Ember.r, Ember.g, Ember.b, 0.85f) : new Color(0.25f, 0.17f, 0.135f, 0.9f), true);
        var button = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
        button.transition = UnityEngine.UI.Selectable.Transition.None;
        button.targetGraphic = bg;
        var content = Rect("Content", rt); Stretch(content);
        var label = Txt(Rect("Label", content), key, 24f, primary ? new Color(0.12f, 0.06f, 0.04f) : TextMain, FontStyles.Bold, TextAlignmentOptions.Center, 1f, autoMin: 15f);
        Stretch(label.rectTransform, 12f, 0f, 12f, 0f);
        var fx = rt.gameObject.AddComponent<MenuButtonFX>();
        SetRef(fx, "background", bg); SetRef(fx, "content", content); SetRef(fx, "label", label);
        SetFloat(fx, "hoverSlide", 0f);
        if (primary)
        {
            SetColor(fx, "backgroundIdle", new Color(Ember.r, Ember.g, Ember.b, 0.8f));
            SetColor(fx, "backgroundHover", new Color(1f, 0.6f, 0.38f, 1f));
            SetColor(fx, "labelIdle", new Color(0.14f, 0.07f, 0.04f));
            SetColor(fx, "labelHover", new Color(0.1f, 0.04f, 0.02f));
        }
        else
        {
            SetColor(fx, "backgroundIdle", new Color(0.25f, 0.17f, 0.135f, 0.9f));
            SetColor(fx, "backgroundHover", new Color(0.36f, 0.23f, 0.17f, 1f));
        }
        return button;
    }

    static (UnityEngine.UI.Button, TMP_Text) TabButton(Transform parent, string key)
    {
        var rt = Rect("Tab_" + key, parent);
        Layout(rt, 190f, 52f);
        var hit = Img(rt, Color.white, null, true);
        var b = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
        b.targetGraphic = hit;
        var c = b.colors;
        c.normalColor = new Color(1f, 1f, 1f, 0f);
        c.highlightedColor = new Color(0.26f, 0.17f, 0.13f, 0.7f);
        c.selectedColor = new Color(0.26f, 0.17f, 0.13f, 0.7f);
        c.pressedColor = new Color(0.34f, 0.21f, 0.15f, 0.8f);
        c.disabledColor = new Color(1f, 1f, 1f, 0f); // closed / fading panel: no grey boxes
        b.colors = c;
        var label = Txt(Rect("Label", rt), key, 24f, TextMuted, FontStyles.Normal, TextAlignmentOptions.Center, 1f, autoMin: 15f);
        Stretch(label.rectTransform, 8f, 0f, 8f, 4f);
        return (b, label);
    }

    static RectTransform Page(Transform parent, string name)
    {
        var page = Rect(name, parent); Stretch(page);
        var layout = page.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        layout.childControlWidth = true; layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        layout.spacing = 8f;
        page.gameObject.AddComponent<CanvasGroup>();
        page.gameObject.AddComponent<PageFade>();
        return page;
    }

    static RectTransform RowBase(Transform parent, string key, bool highlight = false)
    {
        var row = Rect("Row_" + key, parent);
        Layout(row, -1f, 58f);
        Rounded(row, highlight ? new Color(0.29f, 0.15f, 0.095f, 0.8f) : RowBg);
        var l = Txt(Rect("Label", row), key, 22f, TextMain, FontStyles.Normal, TextAlignmentOptions.Left, 0.5f, autoMin: 14f);
        l.rectTransform.anchorMin = Vector2.zero; l.rectTransform.anchorMax = new Vector2(0f, 1f); l.rectTransform.pivot = new Vector2(0f, 0.5f);
        l.rectTransform.sizeDelta = new Vector2(400f, 0f); l.rectTransform.anchoredPosition = new Vector2(24f, 0f);
        return row;
    }

    static (UnityEngine.UI.Slider slider, TMP_Text value) SliderRow(Transform parent, string key)
    {
        var row = RowBase(parent, key);
        var sRt = Rect("Slider", row);
        sRt.anchorMin = sRt.anchorMax = new Vector2(1f, 0.5f); sRt.pivot = new Vector2(1f, 0.5f);
        sRt.sizeDelta = new Vector2(380f, 28f); sRt.anchoredPosition = new Vector2(-110f, 0f);
        var track = Rect("Track", sRt);
        track.anchorMin = new Vector2(0f, 0.5f); track.anchorMax = new Vector2(1f, 0.5f); track.sizeDelta = new Vector2(0f, 6f);
        Rounded(track, new Color(0.3f, 0.21f, 0.17f, 0.95f), true);
        var fillArea = Rect("Fill Area", sRt);
        fillArea.anchorMin = new Vector2(0f, 0.5f); fillArea.anchorMax = new Vector2(1f, 0.5f); fillArea.sizeDelta = new Vector2(0f, 6f);
        var fill = Rect("Fill", fillArea); fill.sizeDelta = Vector2.zero;
        Rounded(fill, Ember);
        var handleArea = Rect("Handle Slide Area", sRt); Stretch(handleArea, 10f, 0f, 10f, 0f);
        var handle = Rect("Handle", handleArea); handle.sizeDelta = new Vector2(22f, 22f);
        var handleImg = Img(handle, Color.white, circle, true);
        var slider = sRt.gameObject.AddComponent<UnityEngine.UI.Slider>();
        slider.fillRect = fill; slider.handleRect = handle; slider.targetGraphic = handleImg;
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        slider.minValue = 0f; slider.maxValue = 1f; slider.value = 0.8f;
        var colors = slider.colors;
        colors.normalColor = Sand; colors.highlightedColor = Color.white; colors.selectedColor = new Color(1f, 0.75f, 0.55f); colors.pressedColor = Ember;
        slider.colors = colors;
        var value = TxtRaw(Rect("Value", row), "80%", 21f, Sand, FontStyles.Normal, TextAlignmentOptions.Right, 0.5f);
        value.rectTransform.anchorMin = value.rectTransform.anchorMax = new Vector2(1f, 0.5f); value.rectTransform.pivot = new Vector2(1f, 0.5f);
        value.rectTransform.sizeDelta = new Vector2(80f, 40f); value.rectTransform.anchoredPosition = new Vector2(-22f, 0f);
        return (slider, value);
    }

    static OptionSelector SelectorRow(Transform parent, string key, bool highlight = false)
    {
        var row = RowBase(parent, key, highlight);
        var sel = Rect("Selector", row);
        sel.anchorMin = sel.anchorMax = new Vector2(1f, 0.5f); sel.pivot = new Vector2(1f, 0.5f);
        sel.sizeDelta = new Vector2(440f, 44f); sel.anchoredPosition = new Vector2(-12f, 0f);
        var selBg = Rounded(sel, Color.white, true); // tinted by the colour block below
        var prev = ArrowButton(sel, "Prev", "‹", new Vector2(0f, 0.5f));
        var next = ArrowButton(sel, "Next", "›", new Vector2(1f, 0.5f));
        var value = TxtRaw(Rect("Value", sel), "-", 21f, TextMain, FontStyles.Normal, TextAlignmentOptions.Center, 0.5f, autoMin: 13f);
        Stretch(value.rectTransform, 52f, 0f, 52f, 0f);
        var selector = sel.gameObject.AddComponent<OptionSelector>();
        selector.targetGraphic = selBg;
        var colors = selector.colors;
        colors.normalColor = new Color(0.25f, 0.17f, 0.135f, 0.9f);
        colors.highlightedColor = new Color(0.32f, 0.21f, 0.16f, 0.95f);
        colors.selectedColor = new Color(0.46f, 0.24f, 0.15f, 0.95f);
        colors.pressedColor = new Color(0.56f, 0.28f, 0.17f, 1f);
        colors.disabledColor = new Color(0.2f, 0.14f, 0.11f, 0.6f);
        colors.colorMultiplier = 1f;
        selector.colors = colors;
        SetRef(selector, "valueText", value); SetRef(selector, "previousButton", prev); SetRef(selector, "nextButton", next);
        return selector;
    }

    static UnityEngine.UI.Button ArrowButton(Transform parent, string name, string glyph, Vector2 anchor)
    {
        var rt = Rect(name, parent);
        rt.anchorMin = rt.anchorMax = anchor; rt.pivot = anchor;
        rt.sizeDelta = new Vector2(48f, 44f);
        var img = Img(rt, Color.white, null, true);
        var b = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
        b.targetGraphic = img;
        b.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
        var c = b.colors;
        c.normalColor = new Color(1f, 1f, 1f, 0f);
        c.highlightedColor = new Color(0.5f, 0.26f, 0.16f, 0.7f);
        c.pressedColor = new Color(0.62f, 0.31f, 0.18f, 0.85f);
        c.selectedColor = c.normalColor; c.disabledColor = c.normalColor;
        b.colors = c;
        var t = TxtRaw(Rect("Glyph", rt), glyph, 34f, Sand, FontStyles.Normal, TextAlignmentOptions.Center, 0f);
        Stretch(t.rectTransform, 0f, 0f, 0f, 4f);
        return b;
    }

    // ================= helpers =================

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
    }

    // Full-width strip at a fixed distance from the top of the parent.
    static void TopStrip(RectTransform rt, float sidePadding, float top, float height)
    {
        rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(sidePadding, -top - height); rt.offsetMax = new Vector2(-sidePadding, -top);
    }

    static void Anchor(RectTransform rt, Vector2 point) { rt.anchorMin = rt.anchorMax = point; rt.pivot = point; }

    static UnityEngine.UI.Image Img(RectTransform rt, Color color, Sprite sprite = null, bool raycast = false)
    {
        var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
        img.color = color; img.sprite = sprite; img.raycastTarget = raycast;
        return img;
    }

    static UnityEngine.UI.Image Rounded(RectTransform rt, Color color, bool raycast = false)
    {
        var img = Img(rt, color, rounded, raycast);
        img.type = UnityEngine.UI.Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = 2f;
        return img;
    }

    /// <summary>Localized text: binds the label to a key in the "UI" table (updates when the language changes).</summary>
    static TextMeshProUGUI Txt(RectTransform rt, string key, float size, Color color, FontStyles style, TextAlignmentOptions align, float spacing, float autoMin = -1f)
    {
        var t = TxtRaw(rt, LocalizationSetup.Turkish(key), size, color, style, align, spacing, autoMin);
        var ev = rt.gameObject.AddComponent<LocalizeStringEvent>();
        ev.StringReference = new LocalizedString(L10n.Table, key);
        var setText = (UnityAction<string>)System.Delegate.CreateDelegate(typeof(UnityAction<string>), t, "set_text");
        UnityEventTools.AddPersistentListener(ev.OnUpdateString, setText);
        ev.OnUpdateString.SetPersistentListenerState(ev.OnUpdateString.GetPersistentEventCount() - 1, UnityEventCallState.EditorAndRuntime);
        return t;
    }

    /// <summary>Plain text that is not translated (numbers, glyphs) or that code fills in.</summary>
    static TextMeshProUGUI TxtRaw(RectTransform rt, string text, float size, Color color, FontStyles style, TextAlignmentOptions align, float spacing, float autoMin = -1f)
    {
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style; t.alignment = align;
        t.characterSpacing = spacing; t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        if (autoMin > 0f)
        {
            // Long translations shrink to fit instead of overflowing.
            t.enableAutoSizing = true; t.fontSizeMax = size; t.fontSizeMin = autoMin;
            t.overflowMode = TextOverflowModes.Truncate; // LiberationSans has no "…" glyph
        }
        return t;
    }

    static void Layout(RectTransform rt, float width, float height)
    {
        var le = rt.gameObject.GetComponent<UnityEngine.UI.LayoutElement>();
        if (le == null) le = rt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        if (width >= 0f) { le.preferredWidth = width; le.minWidth = width; }
        if (height >= 0f) { le.preferredHeight = height; le.minHeight = height; }
    }

    static void SetRef(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { Debug.LogError($"[MainMenuBuilder] {target.GetType().Name}.{field} not found"); return; }
        p.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetArray(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { Debug.LogError($"[MainMenuBuilder] {target.GetType().Name}.{field} not found"); return; }
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetFloat(Object target, string field, float value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetColor(Object target, string field, Color value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).colorValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void EnsureEventSystem()
    {
        var es = Object.FindAnyObjectByType<EventSystem>();
        if (es == null) es = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
        var module = es.GetComponent<InputSystemUIInputModule>();
        if (module == null) module = es.gameObject.AddComponent<InputSystemUIInputModule>();
        var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
        if (asset != null)
        {
            module.actionsAsset = asset;
            module.point = InputActionReference.Create(asset.FindAction("UI/Point"));
            module.leftClick = InputActionReference.Create(asset.FindAction("UI/Click"));
            module.rightClick = InputActionReference.Create(asset.FindAction("UI/RightClick"));
            module.middleClick = InputActionReference.Create(asset.FindAction("UI/MiddleClick"));
            module.scrollWheel = InputActionReference.Create(asset.FindAction("UI/ScrollWheel"));
            module.move = InputActionReference.Create(asset.FindAction("UI/Navigate"));
            module.submit = InputActionReference.Create(asset.FindAction("UI/Submit"));
            module.cancel = InputActionReference.Create(asset.FindAction("UI/Cancel"));
            module.trackedDevicePosition = InputActionReference.Create(asset.FindAction("UI/TrackedDevicePosition"));
            module.trackedDeviceOrientation = InputActionReference.Create(asset.FindAction("UI/TrackedDeviceOrientation"));
        }
        EditorUtility.SetDirty(module);
    }

    // ================= generated textures =================

    static void EnsureTextures()
    {
        if (!AssetDatabase.IsValidFolder("Assets/UI")) AssetDatabase.CreateFolder("Assets", "UI");
        if (!AssetDatabase.IsValidFolder(TextureFolder)) AssetDatabase.CreateFolder("Assets/UI", "MainMenu");
        gradientRight = SpriteTex("GradientFadeRight.png", 256, 4, (u, v) => Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, u), 1.35f));
        gradientUp = SpriteTex("GradientFadeUp.png", 4, 256, (u, v) => Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, v), 1.35f));
        vignette = SpriteTex("Vignette.png", 256, 256, (u, v) =>
        {
            float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
            return Mathf.SmoothStep(0.55f, 1.45f, Mathf.Sqrt(dx * dx + dy * dy));
        });
        softGlow = SpriteTex("SoftGlow.png", 256, 256, (u, v) =>
        {
            float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
            return Mathf.Pow(1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy)), 2.2f);
        });
        circle = SpriteTex("Circle.png", 64, 64, (u, v) =>
        {
            float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 64f;
            return Mathf.Clamp01(31.5f - d);
        });
        rounded = SpriteTex("RoundedRect.png", 64, 64, (u, v) =>
        {
            // 64px square with 16px radius corners; sliced with a 20px border.
            float x = u * 64f, y = v * 64f, r = 16f;
            float cx = Mathf.Clamp(x, r, 64f - r), cy = Mathf.Clamp(y, r, 64f - r);
            float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            return Mathf.Clamp01(r - d + 0.5f);
        }, new Vector4(20f, 20f, 20f, 20f));
        fadeLineH = SpriteTex("FadeLineH.png", 256, 4, (u, v) => Mathf.Sin(u * Mathf.PI));
        fadeLineV = SpriteTex("FadeLineV.png", 4, 256, (u, v) => Mathf.Sin(v * Mathf.PI));
        softDot = SpriteTex("SoftDot.png", 64, 64, (u, v) =>
        {
            float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
            float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
            return Mathf.Exp(-d * d * 4.5f) * (1f - d);
        }).texture;
    }

    static Sprite SpriteTex(string file, int w, int h, System.Func<float, float, float> alpha, Vector4 border = default)
    {
        string path = TextureFolder + "/" + file;
        if (!File.Exists(path))
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x + 0.5f) / w, (y + 0.5f) / h))));
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
        }
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        if (imp.textureType != TextureImporterType.Sprite || imp.spriteImportMode != SpriteImportMode.Single || imp.spriteBorder != border)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = border;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
