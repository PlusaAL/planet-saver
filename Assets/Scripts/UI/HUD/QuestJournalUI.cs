using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>
/// The quest journal (K, Esc closes; pauses the game like the guide): the story quest chain on the left (done ●,
/// current → with its progress, coming next •) and every achievement on the right with a progress bar and its
/// reward. Built in code by <see cref="QuestSystem"/>.
/// </summary>
public class QuestJournalUI : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    static readonly Color Good = new Color(0.5f, 0.95f, 0.55f);
    static readonly Color Amber = new Color(1f, 0.78f, 0.4f);
    static readonly Color Dim = new Color(0.6f, 0.55f, 0.5f);

    class Row { public Image bg, fill; public TMP_Text mark, title, sub, right; }

    QuestSystem qs;
    InputAction toggle, cancel;
    Canvas canvas;
    CanvasGroup group;
    TMP_Text header, summary;
    readonly List<Row> questRows = new List<Row>(), achRows = new List<Row>();
    TMP_FontAsset font;
    bool open;
    float savedTimeScale = 1f, nextRefresh;

    static bool Tr => LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code.StartsWith("tr");
    static string T(string tr, string en) => Tr ? tr : en;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => IsOpen = false;

    void Start()
    {
        qs = GetComponent<QuestSystem>();
        toggle = InputSystem.actions.FindAction("Player/Journal", false);
        cancel = InputSystem.actions.FindAction("UI/Cancel", false);
        toggle?.Enable(); cancel?.Enable();
        foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include)) if (t.font != null) { font = t.font; break; }
        Build();
        canvas.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (open) { Time.timeScale = savedTimeScale; GameplayInput.Unblock(this); }
        IsOpen = false;
        if (canvas != null) Destroy(canvas.gameObject);
    }

    void Update()
    {
        bool pressed = toggle != null && toggle.WasPressedThisFrame() && !GameplayInput.Typing;
        if (pressed && (open || !GameplayInput.Blocked)) SetOpen(!open);
        else if (open && cancel != null && cancel.WasPressedThisFrame() && MenuKit.CancelFree) { MenuKit.UseCancel(); SetOpen(false); }
        if (open && Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.5f; Refresh(); }
    }

    public void SetOpen(bool value)
    {
        if (open == value || canvas == null) return;
        open = value; IsOpen = value;
        canvas.gameObject.SetActive(value);
        if (value)
        {
            savedTimeScale = Time.timeScale; if (NetSession.CanPause) Time.timeScale = 0f; // online the world keeps running
            GameplayInput.Block(this);
            Refresh();
        }
        else
        {
            Time.timeScale = savedTimeScale;
            GameplayInput.Unblock(this);
        }
    }

    // ---- content -------------------------------------------------------------------------------------------------

    void Refresh()
    {
        if (qs == null) return;
        header.text = T("GÖREVLER VE BAŞARIMLAR", "QUESTS & ACHIEVEMENTS");
        summary.text = string.Format(T("Görev {0}/{1}   ·   Başarım {2}/{3}", "Quest {0}/{1}   ·   Achievements {2}/{3}"),
            Mathf.Min(qs.Index + 1, qs.Quests.Count), qs.Quests.Count, qs.UnlockedCount, qs.Achievements.Count);
        for (int i = 0; i < qs.Quests.Count && i < questRows.Count; i++)
        {
            var q = qs.Quests[i]; var r = questRows[i];
            bool done = i < qs.Index, current = i == qs.Index;
            r.mark.text = done ? "●" : current ? "→" : "•"; // the font (Liberation Sans) has no ✓ / ▶ / ★
            r.mark.color = done ? Good : current ? Amber : Dim;
            r.title.text = (i + 1) + ". " + q.Title;
            r.title.color = done ? new Color(0.8f, 0.9f, 0.8f) : current ? Color.white : Dim;
            r.sub.text = q.Goal + (q.rewards != null && q.rewards.Length > 0 ? "   <color=#E8B870>" + T("Ödül: ", "Reward: ") + QuestSystem.RewardText(q.rewards) + "</color>" : "");
            r.sub.color = current ? new Color(0.85f, 0.8f, 0.75f) : Dim;
            long p = current ? System.Math.Min(q.progress(), q.target) : done ? q.target : 0;
            r.right.text = current || done ? p + "/" + q.target : "";
            r.fill.fillAmount = q.target > 0 ? (float)p / q.target : 0f;
            r.fill.color = done ? Good : Amber;
            r.bg.color = current ? new Color(0.3f, 0.18f, 0.1f, 0.85f) : MenuKit.RowBg;
        }
        for (int i = 0; i < qs.Achievements.Count && i < achRows.Count; i++)
        {
            var a = qs.Achievements[i]; var r = achRows[i];
            bool got = qs.IsUnlocked(a);
            long p = got ? a.target : System.Math.Min(a.progress(), a.target);
            r.mark.text = got ? "●" : "•";
            r.mark.color = got ? new Color(1f, 0.85f, 0.35f) : Dim;
            r.title.text = a.Title;
            r.title.color = got ? Color.white : new Color(0.85f, 0.8f, 0.75f);
            r.sub.text = a.Description + "   <color=#E8B870>" + T("Ödül: ", "Reward: ") + QuestSystem.RewardText(a.rewards) + "</color>";
            r.right.text = got ? T("Kazanıldı", "Unlocked") : p + "/" + a.target;
            r.right.color = got ? Good : new Color(0.85f, 0.8f, 0.75f);
            r.fill.fillAmount = a.target > 0 ? (float)p / a.target : 0f;
            r.fill.color = got ? Good : Amber;
            r.bg.color = got ? new Color(0.16f, 0.24f, 0.12f, 0.85f) : MenuKit.RowBg;
        }
    }

    // ---- layout --------------------------------------------------------------------------------------------------

    void Build()
    {
        // a root object: this component lives on the guide screen's canvas, which is switched off while the guide is closed
        canvas = MenuKit.NewCanvas("Quest Journal", 33);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        var dim = MenuKit.Rect("Dim", canvas.transform); MenuKit.Stretch(dim);
        MenuKit.Fill(dim, new Color(0.03f, 0.015f, 0.01f, 0.82f), true);

        var win = MenuKit.Rect("Window", canvas.transform);
        MenuKit.Center(win, 1400f, 820f);
        MenuKit.Panel(win, MenuKit.Card, true);
        var accent = MenuKit.Rect("Accent", win);
        accent.anchorMin = new Vector2(0f, 1f); accent.anchorMax = new Vector2(1f, 1f); accent.pivot = new Vector2(0.5f, 1f);
        accent.sizeDelta = new Vector2(-40f, 3f); accent.anchoredPosition = new Vector2(0f, -1f);
        MenuKit.Fill(accent, MenuKit.Ember);

        header = Label(win, 30f, MenuKit.Sand, FontStyles.Bold, new Vector2(40f, -24f), new Vector2(800f, 40f));
        header.characterSpacing = 3f;
        summary = Label(win, 17f, MenuKit.TextMuted, FontStyles.Normal, new Vector2(40f, -66f), new Vector2(800f, 24f));
        var close = Label(win, 16f, MenuKit.TextMuted, FontStyles.Normal, new Vector2(1000f, -30f), new Vector2(360f, 24f));
        close.alignment = TextAlignmentOptions.TopRight;
        close.text = T("[K] / [Esc]  Kapat", "[K] / [Esc]  Close");

        // left: story quests
        var lt = Label(win, 18f, MenuKit.Ember, FontStyles.Bold, new Vector2(40f, -108f), new Vector2(620f, 26f));
        lt.text = T("GÖREV ZİNCİRİ", "STORY QUESTS"); lt.characterSpacing = 3f;
        var left = MenuKit.Rect("Quests", win);
        left.anchorMin = left.anchorMax = left.pivot = new Vector2(0f, 1f);
        left.sizeDelta = new Vector2(640f, 670f); left.anchoredPosition = new Vector2(40f, -140f);
        var lv = left.gameObject.AddComponent<VerticalLayoutGroup>();
        lv.spacing = 5f; lv.childControlWidth = true; lv.childControlHeight = true; lv.childForceExpandWidth = true; lv.childForceExpandHeight = false;
        if (qs != null) foreach (var _ in qs.Quests) questRows.Add(MakeRow(left, 50f));

        // right: achievements (scrolls)
        var rt = Label(win, 18f, MenuKit.Ember, FontStyles.Bold, new Vector2(720f, -108f), new Vector2(620f, 26f));
        rt.text = T("BAŞARIMLAR", "ACHIEVEMENTS"); rt.characterSpacing = 3f;
        var area = MenuKit.Rect("Achievements", win);
        area.anchorMin = area.anchorMax = area.pivot = new Vector2(0f, 1f);
        area.sizeDelta = new Vector2(640f, 650f); area.anchoredPosition = new Vector2(720f, -140f);
        var scroll = area.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30f;
        var viewport = MenuKit.Rect("Viewport", area); MenuKit.Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        MenuKit.Fill(viewport, new Color(0f, 0f, 0f, 0.001f), true);
        var content = MenuKit.Rect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var cv = content.gameObject.AddComponent<VerticalLayoutGroup>();
        cv.spacing = 5f; cv.childControlWidth = true; cv.childControlHeight = true; cv.childForceExpandWidth = true; cv.childForceExpandHeight = false;
        cv.padding = new RectOffset(0, 12, 0, 0);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport; scroll.content = content;
        if (qs != null) foreach (var _ in qs.Achievements) achRows.Add(MakeRow(content, 56f));
    }

    Row MakeRow(RectTransform parent, float height)
    {
        var row = MenuKit.Rect("Row", parent);
        var le = row.gameObject.AddComponent<LayoutElement>(); le.preferredHeight = le.minHeight = height;
        var r = new Row { bg = MenuKit.Panel(row, MenuKit.RowBg) };
        r.mark = Label(row, 22f, Dim, FontStyles.Bold, new Vector2(12f, -(height - 26f) * 0.5f + 1f), new Vector2(26f, 26f));
        r.mark.alignment = TextAlignmentOptions.Center;
        r.title = Label(row, 17f, Color.white, FontStyles.Bold, new Vector2(46f, -6f), new Vector2(430f, 22f));
        r.sub = Label(row, 13f, Dim, FontStyles.Normal, new Vector2(46f, -28f), new Vector2(560f, 18f));
        r.sub.enableAutoSizing = true; r.sub.fontSizeMin = 10f; r.sub.fontSizeMax = 13f;
        r.right = Label(row, 15f, Color.white, FontStyles.Bold, new Vector2(470f, -6f), new Vector2(140f, 22f));
        r.right.alignment = TextAlignmentOptions.TopRight;
        var bar = MenuKit.Rect("Bar", row);
        bar.anchorMin = new Vector2(0f, 0f); bar.anchorMax = new Vector2(1f, 0f); bar.pivot = new Vector2(0.5f, 0f);
        bar.offsetMin = new Vector2(46f, 5f); bar.offsetMax = new Vector2(-16f, 8f);
        MenuKit.Fill(bar, new Color(1f, 1f, 1f, 0.08f));
        var f = MenuKit.Rect("Fill", bar); MenuKit.Stretch(f);
        r.fill = MenuKit.Fill(f, Amber);
        r.fill.type = Image.Type.Filled; r.fill.fillMethod = Image.FillMethod.Horizontal;
        r.fill.sprite = ScreenNotice.RoundedSprite(8, 2);
        return r;
    }

    TextMeshProUGUI Label(RectTransform parent, float size, Color color, FontStyles style, Vector2 topLeft, Vector2 wh)
    {
        var rt = MenuKit.Rect("Text", parent);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = topLeft; rt.sizeDelta = wh;
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = size; t.color = color; t.fontStyle = style; t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Truncate;
        t.alignment = TextAlignmentOptions.TopLeft;
        return t;
    }
}
