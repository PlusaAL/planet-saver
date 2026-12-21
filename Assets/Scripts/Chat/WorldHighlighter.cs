using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows glowing markers on the screen at the positions of map objects of the highlighted types
/// (turned on from the /items panel). Markers are visible through terrain, larger when close and pulse gently.
/// </summary>
public class WorldHighlighter : MonoBehaviour
{
    [Tooltip("İşaretlerin çizildiği alan (tam ekran).")]
    public RectTransform area;
    public Sprite markerSprite;
    public Sprite glowSprite;
    [Tooltip("Yakındaki işaret boyutu (piksel).")]
    public float nearSize = 30f;
    [Tooltip("Uzaktaki işaret boyutu (piksel).")]
    public float farSize = 11f;
    [Tooltip("Bu mesafeden (sahne birimi) sonra işaret en küçük boyuttadır.")]
    public float farDistance = 120f;
    [Tooltip("İşaretin nesnenin ne kadar üstünde duracağı (sahne birimi).")]
    public float heightOffset = 0.3f;

    readonly HashSet<string> active = new HashSet<string>();
    readonly List<RectTransform> pool = new List<RectTransform>();
    readonly List<Image> poolDiamonds = new List<Image>();
    readonly List<Image> poolGlows = new List<Image>();

    public event System.Action Changed;

    public bool IsActive(string id) => active.Contains(id);
    public int ActiveCount => active.Count;

    public void SetActive(string id, bool on)
    {
        if (on ? active.Add(id) : active.Remove(id)) Changed?.Invoke();
    }

    public void Toggle(string id) => SetActive(id, !IsActive(id));

    void LateUpdate()
    {
        int used = 0;
        var cam = Camera.main;
        if (active.Count > 0 && cam != null && area != null)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            Vector3 camPos = cam.transform.position;
            foreach (var node in ResourceNode.All)
            {
                if (node == null || !active.Contains(node.resourceId)) continue;
                Vector3 world = node.transform.position + Vector3.up * heightOffset;
                Vector3 screen = cam.WorldToScreenPoint(world);
                if (screen.z <= 0f || screen.x < -50f || screen.y < -50f || screen.x > Screen.width + 50f || screen.y > Screen.height + 50f) continue;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, null, out Vector2 local)) continue;

                float dist = Vector3.Distance(camPos, world);
                float size = Mathf.Lerp(nearSize, farSize, Mathf.Clamp01(dist / farDistance));
                var m = Get(used++);
                m.anchoredPosition = local;
                m.sizeDelta = new Vector2(size, size);
                Color c = ResourceCatalog.ColorFor(node.resourceId);
                poolDiamonds[used - 1].color = Color.Lerp(c, Color.white, 0.25f * pulse);
                c.a = Mathf.Lerp(0.35f, 0.75f, pulse);
                poolGlows[used - 1].color = c;
            }
        }
        for (int i = used; i < pool.Count; i++)
            if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
    }

    RectTransform Get(int i)
    {
        while (pool.Count <= i)
        {
            var go = new GameObject("Marker", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(area, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);

            var glow = new GameObject("Glow", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            glow.rectTransform.SetParent(rt, false);
            glow.rectTransform.anchorMin = Vector2.zero; glow.rectTransform.anchorMax = Vector2.one;
            glow.rectTransform.offsetMin = new Vector2(-1f, -1f) * 0f; glow.rectTransform.offsetMax = Vector2.zero;
            glow.rectTransform.localScale = Vector3.one * 2.6f;
            glow.sprite = glowSprite; glow.raycastTarget = false;

            var diamond = new GameObject("Diamond", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            diamond.rectTransform.SetParent(rt, false);
            diamond.rectTransform.anchorMin = Vector2.zero; diamond.rectTransform.anchorMax = Vector2.one;
            diamond.rectTransform.offsetMin = diamond.rectTransform.offsetMax = Vector2.zero;
            diamond.sprite = markerSprite; diamond.raycastTarget = false;

            pool.Add(rt); poolGlows.Add(glow); poolDiamonds.Add(diamond);
        }
        var r = pool[i];
        if (!r.gameObject.activeSelf) r.gameObject.SetActive(true);
        return r;
    }
}
