using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using static GameHudBuilder;

/// <summary>
/// Builds the chat (right side, middle), the /items panel (top right) and the map highlight overlay in the open game scene.
/// Menu: Tools > HUD > Rebuild Chat (replaces "ChatCanvas" and "WorldMarkers").
/// </summary>
public static class ChatBuilder
{
    const string ChatName = "ChatCanvas";
    const string MarkersName = "WorldMarkers";
    const string MaterialPath = "Assets/UI/HUD/ChatTextUnderlay.mat";

    [MenuItem("Tools/HUD/Rebuild Chat")]
    public static void Build()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var player = Object.FindAnyObjectByType<AstronautController>();
        if (player == null)
        {
            EditorUtility.DisplayDialog("Chat", "Bu sahnede oyuncu (AstronautController) bulunamadı. Önce oyun sahnesini açın.", "Tamam");
            return;
        }
        LocalizationSetup.Run();
        MakeSprites();
        var softGlow = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/MainMenu/SoftGlow.png");
        foreach (var n in new[] { ChatName, MarkersName })
        {
            var old = GameObject.Find(n);
            if (old != null) Object.DestroyImmediate(old);
        }

        // ---- highlight markers (below the HUD) ----
        var markersRoot = NewCanvas(MarkersName, 3, false);
        var markerArea = Rect("Area", markersRoot); Stretch(markerArea, 0f, 0f);
        var highlighter = markersRoot.gameObject.AddComponent<WorldHighlighter>();
        highlighter.area = markerArea;
        highlighter.markerSprite = diamond;
        highlighter.glowSprite = softGlow;

        // ---- chat + items panel ----
        var root = NewCanvas(ChatName, 15, true);
        var chatSystem = root.gameObject.AddComponent<ChatSystem>();

        var chat = Rect("Chat", root);
        chat.anchorMin = chat.anchorMax = chat.pivot = new Vector2(1f, 0.5f);
        chat.sizeDelta = new Vector2(440f, 340f);
        chat.anchoredPosition = new Vector2(-28f, -40f);

        var panel = Rect("Panel", chat); Stretch(panel, 0f, 0f);
        var panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
        var back = Rect("Back", panel); Stretch(back, 0f, 0f);
        var backImg = Sliced(back, chamfer, new Color(SpaceBack.r, SpaceBack.g, SpaceBack.b, 0.8f), 1.2f);
        backImg.raycastTarget = true;
        var frame = Rect("Frame", panel); Stretch(frame, 0f, 0f);
        Sliced(frame, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.6f), 1.2f);

        // input row
        var inputRow = Rect("Input", panel);
        inputRow.anchorMin = new Vector2(0f, 0f); inputRow.anchorMax = new Vector2(1f, 0f); inputRow.pivot = new Vector2(0.5f, 0f);
        inputRow.offsetMin = new Vector2(12f, 12f); inputRow.offsetMax = new Vector2(-12f, 56f);
        var inputBg = Sliced(inputRow, chamfer, new Color(0.01f, 0.012f, 0.02f, 0.9f), 2f);
        inputBg.raycastTarget = true;
        var inputFrame = Rect("Frame", inputRow); Stretch(inputFrame, 0f, 0f);
        Sliced(inputFrame, chamferFrame, new Color(Ember.r, Ember.g, Ember.b, 0.75f), 2f);
        var input = InputField(inputRow, inputBg, "chat.placeholder", 17f, TextMain, new Color(TextMain.r, TextMain.g, TextMain.b, 0.4f), 120, 14f);
        inputFrame.SetAsLastSibling();

        // messages (outside the panel group so they stay visible, fading, while the chat is closed)
        var messages = Rect("Messages", chat);
        messages.anchorMin = Vector2.zero; messages.anchorMax = Vector2.one;
        messages.offsetMin = new Vector2(14f, 64f); messages.offsetMax = new Vector2(-14f, -12f);
        var hit = Img(messages, new Color(0f, 0f, 0f, 0f), null, true); // mouse wheel target
        messages.gameObject.AddComponent<RectMask2D>();
        var content = Rect("Content", messages);
        content.anchorMin = new Vector2(0f, 0f); content.anchorMax = new Vector2(1f, 0f); content.pivot = new Vector2(0.5f, 0f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.LowerLeft; layout.spacing = 3f;
        layout.padding = new RectOffset(4, 4, 4, 4);
        layout.childControlWidth = true; layout.childControlHeight = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = messages.gameObject.AddComponent<ScrollRect>();
        scroll.content = content; scroll.viewport = messages;
        scroll.horizontal = false; scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 24f;

        var template = Text(Rect("LineTemplate", messages), "", 17f, TextMain, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        template.textWrappingMode = TextWrappingModes.Normal;
        template.richText = true;
        template.fontSharedMaterial = UnderlayMaterial(template.font);

        // keep the panel (background + input) behind the messages
        panel.SetAsFirstSibling();

        var chatUi = root.gameObject.AddComponent<ChatUI>();
        chatUi.chat = chatSystem;
        chatUi.panel = panelGroup;
        chatUi.scroll = scroll;
        chatUi.content = content;
        chatUi.input = input;
        chatUi.lineTemplate = template;
        panelGroup.alpha = 0f; panelGroup.blocksRaycasts = false; panelGroup.interactable = false;

        // ---- /items panel (top right) ----
        var items = Rect("ItemsPanel", root);
        items.anchorMin = items.anchorMax = items.pivot = new Vector2(1f, 1f);
        items.sizeDelta = new Vector2(360f, 370f);
        items.anchoredPosition = new Vector2(-28f, -24f);
        var itemsGroup = items.gameObject.AddComponent<CanvasGroup>();
        var iBack = Rect("Back", items); Stretch(iBack, 0f, 0f);
        Sliced(iBack, chamfer, new Color(SpaceBack.r, SpaceBack.g, SpaceBack.b, 0.9f), 1.2f).raycastTarget = true;
        var iFrame = Rect("Frame", items); Stretch(iFrame, 0f, 0f);
        Sliced(iFrame, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.75f), 1.2f);

        var title = LocalizedText(Rect("Title", items), "items.title", 20f, new Color(0.98f, 0.84f, 0.66f), FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        title.characterSpacing = 2f;
        var tRt = title.rectTransform;
        tRt.anchorMin = new Vector2(0f, 1f); tRt.anchorMax = new Vector2(1f, 1f); tRt.pivot = new Vector2(0f, 1f);
        tRt.offsetMin = new Vector2(20f, -46f); tRt.offsetMax = new Vector2(-50f, -14f);
        var hint = LocalizedText(Rect("Hint", items), "items.hint", 13f, TextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        var hRt = hint.rectTransform;
        hRt.anchorMin = new Vector2(0f, 1f); hRt.anchorMax = new Vector2(1f, 1f); hRt.pivot = new Vector2(0f, 1f);
        hRt.offsetMin = new Vector2(20f, -68f); hRt.offsetMax = new Vector2(-20f, -46f);
        var line = Rect("Line", items);
        line.anchorMin = new Vector2(0f, 1f); line.anchorMax = new Vector2(1f, 1f); line.pivot = new Vector2(0.5f, 1f);
        line.offsetMin = new Vector2(16f, -76f); line.offsetMax = new Vector2(-16f, -74f);
        Img(line, new Color(Ember.r, Ember.g, Ember.b, 0.55f), fadeLine, false);

        var close = Rect("Close", items);
        close.anchorMin = close.anchorMax = close.pivot = new Vector2(1f, 1f);
        close.sizeDelta = new Vector2(30f, 30f); close.anchoredPosition = new Vector2(-12f, -14f);
        var closeBg = Sliced(close, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.7f), 2f);
        closeBg.raycastTarget = true;
        var closeBtn = close.gameObject.AddComponent<Button>();
        closeBtn.targetGraphic = closeBg;
        var closeText = Text(Rect("X", close), "×", 22f, TextMain, FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(closeText.rectTransform, 0f, 0f);

        var listView = Rect("List", items);
        listView.anchorMin = Vector2.zero; listView.anchorMax = Vector2.one;
        listView.offsetMin = new Vector2(12f, 12f); listView.offsetMax = new Vector2(-12f, -84f);
        Img(listView, new Color(0f, 0f, 0f, 0f), null, true);
        listView.gameObject.AddComponent<RectMask2D>();
        var listContent = Rect("Content", listView);
        listContent.anchorMin = new Vector2(0f, 1f); listContent.anchorMax = new Vector2(1f, 1f); listContent.pivot = new Vector2(0.5f, 1f);
        listContent.offsetMin = listContent.offsetMax = Vector2.zero;
        var lLayout = listContent.gameObject.AddComponent<VerticalLayoutGroup>();
        lLayout.spacing = 4f; lLayout.padding = new RectOffset(0, 0, 2, 2);
        lLayout.childControlWidth = true; lLayout.childControlHeight = true;
        lLayout.childForceExpandWidth = true; lLayout.childForceExpandHeight = false;
        listContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var lScroll = listView.gameObject.AddComponent<ScrollRect>();
        lScroll.content = listContent; lScroll.viewport = listView; lScroll.horizontal = false;
        lScroll.movementType = ScrollRect.MovementType.Clamped; lScroll.scrollSensitivity = 24f;

        var mapPanel = items.gameObject.AddComponent<MapObjectsPanel>();
        mapPanel.group = itemsGroup;
        mapPanel.list = listContent;
        mapPanel.closeButton = closeBtn;
        mapPanel.highlighter = highlighter;
        mapPanel.rowSprite = chamfer;
        mapPanel.markerSprite = diamond;
        itemsGroup.alpha = 0f; itemsGroup.blocksRaycasts = false; itemsGroup.interactable = false;

        var admin = root.gameObject.AddComponent<AdminCommands>();
        admin.player = player;
        admin.itemsPanel = mapPanel;

        Undo.RegisterCreatedObjectUndo(root.gameObject, "Rebuild Chat");
        Undo.RegisterCreatedObjectUndo(markersRoot.gameObject, "Rebuild Chat");
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[ChatBuilder] Chat, /items panel and markers built in " + scene.path);
    }

    static RectTransform NewCanvas(string name, int order, bool raycaster)
    {
        var go = raycaster
            ? new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))
            : new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.layer = LayerMask.NameToLayer("UI");
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return (RectTransform)go.transform;
    }

    // Chat text gets a soft dark shadow so it reads over bright sand while the chat background is hidden.
    static Material UnderlayMaterial(TMP_FontAsset font)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            mat = new Material(font.material) { name = "ChatTextUnderlay" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        mat.shader = font.material.shader;
        mat.SetTexture("_MainTex", font.material.GetTexture("_MainTex"));
        mat.EnableKeyword("UNDERLAY_ON");
        mat.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.85f));
        mat.SetFloat("_UnderlayOffsetX", 0.6f);
        mat.SetFloat("_UnderlayOffsetY", -0.6f);
        mat.SetFloat("_UnderlaySoftness", 0.35f);
        mat.SetFloat("_UnderlayDilate", 0.1f);
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
