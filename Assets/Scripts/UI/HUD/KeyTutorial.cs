using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// A short key tutorial for a new game: a card at the bottom of the screen asks for one thing at a time (look, walk,
/// run, jump, camera, inventory, interact, guide, research, map) and moves on when the player has done it, so the keys
/// are learnt by using them. Key names come from the current bindings (Settings > Keys). Enter skips a step,
/// Backspace closes the tutorial. Shown once: PlayerPrefs "tutorial.done" is set when it ends or is closed.
/// Built in code, created automatically when the game scene starts a new game.
/// </summary>
public class KeyTutorial : MonoBehaviour
{
    const string DoneKey = "tutorial.done";
    static readonly Color Ember = new Color(1f, 0.62f, 0.36f);
    static readonly Color KeyCol = new Color(1f, 0.83f, 0.5f);
    static readonly Color Good = new Color(0.45f, 1f, 0.55f);
    static readonly Color Ink = new Color(0.95f, 0.91f, 0.86f);
    static readonly Color Dim = new Color(0.72f, 0.66f, 0.6f);

    struct Step
    {
        public string tr, en;          // {0}, {1}… are key names
        public string[] keys;          // action names whose keys fill the text
        public Func<KeyTutorial, bool> done;
        public float autoSeconds;      // > 0: an info step that also ends by itself after this long
    }

    Step[] steps;
    int index;
    float stepStart, doneAt = -1f, lookTotal, runTime;
    Vector3 startPos;
    bool jumped, viewPressed, interactPressed, sawInventory, sawGuide, sawResearch, sawMap;

    AstronautController player;
    InputAction look, toggleView, interact;
    CanvasGroup group;
    TMP_Text title, body, hint;
    Image fill;

    static bool Tr => LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code.StartsWith("tr");
    static string T(string tr, string en) => Tr ? tr : en;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); // the scene the game started in
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SceneNames.Game || GameSession.StartMode != GameStartMode.NewGame) return;
        if (PlayerPrefs.GetInt(DoneKey, 0) == 1 || FindAnyObjectByType<KeyTutorial>() != null) return;
        new GameObject("[KeyTutorial]").AddComponent<KeyTutorial>();
    }

    /// <summary>Shows the tutorial again in the next new game.</summary>
    public static void ResetSeen() { PlayerPrefs.DeleteKey(DoneKey); PlayerPrefs.Save(); }

    void Start()
    {
        player = FindAnyObjectByType<AstronautController>();
        if (player == null) { Destroy(gameObject); return; }
        var actions = InputSystem.actions;
        look = actions.FindAction("Player/Look", false);
        toggleView = actions.FindAction("Player/ToggleView", false);
        interact = actions.FindAction("Player/Interact", false);

        steps = new[]
        {
            new Step { tr = "Etrafına bakmak için <b>fareyi</b> hareket ettir.", en = "Move the <b>mouse</b> to look around.",
                done = t => t.lookTotal > 300f },
            new Step { tr = "{0} {1} {2} {3} ile yürü. Karakter kameranın baktığı yöne gider.", en = "Walk with {0} {1} {2} {3}. You move the way the camera looks.",
                keys = new[] { "Move/up", "Move/left", "Move/down", "Move/right" }, done = t => t.Moved() > 3f },
            new Step { tr = "Koşmak için yürürken {0} tuşunu basılı tut. Koşmak enerjini (yeşil çubuk) harcar.", en = "Hold {0} while walking to run. Running uses stamina (the green bar).",
                keys = new[] { "Sprint" }, done = t => t.runTime > 1f },
            new Step { tr = "{0} ile zıpla. Mars'ta yerçekimi az: yüksek zıplarsın!", en = "Jump with {0}. Mars has low gravity: you jump high!",
                keys = new[] { "Jump" }, done = t => t.jumped },
            new Step { tr = "{0} ile birinci şahıs kameraya geç (tekrar {0} ile geri dön).", en = "Press {0} for the first-person view (press {0} again to go back).",
                keys = new[] { "ToggleView" }, done = t => t.viewPressed },
            new Step { tr = "{0} ile envanterini aç. Eşyaları sürükleyebilir, sağ tıkla kullanabilirsin.", en = "Open your inventory with {0}. Drag items around, right-click to use them.",
                keys = new[] { "Inventory" }, done = t => t.sawInventory },
            new Step { tr = "{0}: yakındaki madenleri topla, sandık ve depoları aç, yerdeki eşyaları al. Bir taşa ya da mekiğin parlayan kargo halkasına git ve {0}'ye bas.",
                en = "{0}: mine ores, open chests and storages, pick items up. Walk to a rock or the shuttle's glowing cargo ring and press {0}.",
                keys = new[] { "Interact" }, done = t => t.interactPressed },
            new Step { tr = "{0} ile teknoloji rehberini aç: burada alet ve makine üretirsin.", en = "Open the technology guide with {0}: craft tools and machines here.",
                keys = new[] { "Guide" }, done = t => t.sawGuide },
            new Step { tr = "{0} ile araştırma ağacını aç: yeni makineler araştırmayla açılır.", en = "Open the research tree with {0}: new machines unlock through research.",
                keys = new[] { "Research" }, done = t => t.sawResearch },
            new Step { tr = "{0} ile bölge haritasını aç. Görev paneli sol üstte, {1} ile gizlenir.", en = "Open the region map with {0}. The quest card is at the top left; {1} hides it.",
                keys = new[] { "Map", "Quest" }, done = t => t.sawMap },
            new Step { tr = "Mekiğin mavi alanının dışında <b>oksijenin azalır</b>: mekiğe dön ya da oksijen tüpü kullan. {0} sohbet ve komutlar, <b>Esc</b> menü ve kayıt.",
                en = "Outside the shuttle's blue area <b>your oxygen drops</b>: go back or use an oxygen tank. {0} opens chat, <b>Esc</b> the menu and saving.",
                keys = new[] { "Chat" }, autoSeconds = 14f },
            new Step { tr = "Hazırsın! Görevin: makineler kurup <b>Mars'ı yeşillendirmek</b>. Tuşları Ayarlar > Tuşlar'dan değiştirebilirsin.",
                en = "You're ready! Your quest: build machines and <b>turn Mars green</b>. Change keys in Settings > Keys.", autoSeconds = 9f },
        };
        BuildCard();
        Begin(0);
    }

    float Moved()
    {
        var d = player.transform.position - startPos; d.y = 0f;
        return d.magnitude / Mathf.Max(0.001f, Sfx.UnitsPerMeter);
    }

    void Begin(int i)
    {
        index = i;
        stepStart = Time.unscaledTime;
        doneAt = -1f;
        lookTotal = 0f; runTime = 0f; jumped = viewPressed = interactPressed = false;
        sawInventory = sawGuide = sawResearch = sawMap = false;
        startPos = player.transform.position;
        Show();
    }

    void Update()
    {
        if (steps == null || player == null) return;
        bool typing = GameplayInput.Typing;
        var kb = Keyboard.current;

        // watch what the player does
        if (look != null && !GameplayInput.LookBlocked) lookTotal += look.ReadValue<Vector2>().magnitude;
        if (player.IsRunning) runTime += Time.unscaledDeltaTime;
        if (player.IsJumping) jumped = true;
        if (toggleView != null && toggleView.WasPressedThisFrame() && !typing) viewPressed = true;
        if (interact != null && interact.WasPressedThisFrame() && !typing) interactPressed = true;
        sawInventory |= InventoryUI.IsOpen;
        sawGuide |= GuideUI.IsOpen;
        sawResearch |= ResearchUI.IsOpen;
        sawMap |= RegionQuestUI.IsOpen;

        if (kb != null && !typing && !ChatUI.IsOpen && !PauseMenu.IsOpen)
        {
            if (kb.backspaceKey.wasPressedThisFrame) { Finish(); return; }
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { Next(); return; }
        }

        var s = steps[index];
        if (doneAt < 0f)
        {
            bool done = s.done != null && s.done(this);
            if (s.autoSeconds > 0f && Time.unscaledTime - stepStart >= s.autoSeconds) done = true;
            if (done) { doneAt = Time.unscaledTime; body.color = Good; Sfx.Play2D(Sfx.UiClick, 0.5f); }
        }
        else if (Time.unscaledTime - doneAt > 0.9f) { Next(); return; }

        // hidden while another screen or the pause menu is up
        float target = GameplayInput.Blocked || PauseMenu.IsOpen ? 0f : 1f;
        group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime / 0.25f);
        if (s.autoSeconds > 0f && doneAt < 0f) fill.fillAmount = (Time.unscaledTime - stepStart) / s.autoSeconds;
    }

    void Next()
    {
        if (index + 1 >= steps.Length) { Finish(); return; }
        Begin(index + 1);
    }

    void Finish()
    {
        PlayerPrefs.SetInt(DoneKey, 1);
        PlayerPrefs.Save();
        Destroy(gameObject);
    }

    void Show()
    {
        var s = steps[index];
        var names = new object[s.keys != null ? s.keys.Length : 0];
        for (int i = 0; i < names.Length; i++) names[i] = Cap(KeyName(s.keys[i]));
        body.text = string.Format(T(s.tr, s.en), names);
        body.color = Ink;
        title.text = string.Format(T("EĞİTİM · {0}/{1}", "TUTORIAL · {0}/{1}"), index + 1, steps.Length);
        hint.text = T("[Enter] bu adımı geç   ·   [Backspace] eğitimi kapat", "[Enter] skip this step   ·   [Backspace] close the tutorial");
        fill.fillAmount = (float)index / steps.Length;
    }

    static string Cap(string key) => "<color=#" + ColorUtility.ToHtmlStringRGB(KeyCol) + "><b>[" + key + "]</b></color>";

    // "Move/up" = the up part of the Move composite; otherwise the action's keyboard key.
    static string KeyName(string id)
    {
        string action = id, part = null;
        int slash = id.IndexOf('/');
        if (slash > 0) { action = id.Substring(0, slash); part = id.Substring(slash + 1); }
        var a = InputSystem.actions.FindAction("Player/" + action, false);
        if (a == null) return id;
        for (int i = 0; i < a.bindings.Count; i++)
        {
            var b = a.bindings[i];
            if (b.isComposite) continue;
            if (part != null ? !(b.isPartOfComposite && string.Equals(b.name, part, StringComparison.OrdinalIgnoreCase)) : b.isPartOfComposite) continue;
            if (!b.effectivePath.StartsWith("<Keyboard>")) continue;
            return a.GetBindingDisplayString(i).ToUpperInvariant();
        }
        return action;
    }

    void BuildCard()
    {
        var canvas = MenuKit.NewCanvas("Tutorial", 40);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false; group.interactable = false; group.alpha = 0f;
        TMP_FontAsset font = null;
        foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include)) if (t.font != null) { font = t.font; break; }

        var card = MenuKit.Rect("Card", canvas.transform);
        // bottom right: the interaction prompt sits at the bottom centre and the vital bars at the bottom left
        card.anchorMin = card.anchorMax = card.pivot = new Vector2(1f, 0f);
        card.sizeDelta = new Vector2(600f, 128f); card.anchoredPosition = new Vector2(-28f, 28f);
        var bg = card.gameObject.AddComponent<Image>();
        bg.sprite = ScreenNotice.RoundedSprite(64, 14); bg.type = Image.Type.Sliced;
        bg.color = new Color(0.07f, 0.045f, 0.035f, 0.9f); bg.raycastTarget = false;
        var accent = MenuKit.Rect("Accent", card);
        accent.anchorMin = new Vector2(0f, 1f); accent.anchorMax = new Vector2(1f, 1f); accent.pivot = new Vector2(0.5f, 1f);
        accent.sizeDelta = new Vector2(-24f, 3f); accent.anchoredPosition = new Vector2(0f, -1f);
        MenuKit.Fill(accent, new Color(Ember.r, Ember.g, Ember.b, 0.85f));

        title = Label(card, font, 14f, Ember, FontStyles.Bold, new Vector2(22f, -12f), new Vector2(-22f, 20f));
        title.characterSpacing = 4f;
        body = Label(card, font, 21f, Ink, FontStyles.Normal, new Vector2(22f, -36f), new Vector2(-22f, 56f));
        body.textWrappingMode = TextWrappingModes.Normal;
        body.enableAutoSizing = true; body.fontSizeMin = 15f; body.fontSizeMax = 21f;
        hint = Label(card, font, 13f, Dim, FontStyles.Normal, new Vector2(22f, -100f), new Vector2(-22f, 18f));

        var bar = MenuKit.Rect("Bar", card);
        bar.anchorMin = new Vector2(0f, 0f); bar.anchorMax = new Vector2(1f, 0f); bar.pivot = new Vector2(0.5f, 0f);
        bar.sizeDelta = new Vector2(-44f, 3f); bar.anchoredPosition = new Vector2(0f, 8f);
        MenuKit.Fill(bar, new Color(1f, 1f, 1f, 0.1f));
        var f = MenuKit.Rect("Fill", bar); MenuKit.Stretch(f);
        fill = MenuKit.Fill(f, Ember);
        fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillAmount = 0f;
        fill.sprite = ScreenNotice.RoundedSprite(8, 2);
    }

    static TextMeshProUGUI Label(RectTransform parent, TMP_FontAsset font, float size, Color color, FontStyles style, Vector2 topLeft, Vector2 widthHeight)
    {
        var rt = MenuKit.Rect("Text", parent);
        rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0f, 1f);
        rt.offsetMin = new Vector2(topLeft.x, topLeft.y - widthHeight.y); rt.offsetMax = new Vector2(widthHeight.x, topLeft.y);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = size; t.color = color; t.fontStyle = style; t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap; t.alignment = TextAlignmentOptions.TopLeft;
        return t;
    }
}
