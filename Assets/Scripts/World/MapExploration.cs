using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fog of war for the region map (M): which parts of the map the player has seen. A new game starts with the
/// area around the landing site uncovered (what you saw while landing); walking around uncovers a circle around the
/// player. Kept as a 256² byte mask over <see cref="RegionSystem.WorldRect"/> with soft edges; saved run-length
/// encoded in <see cref="SaveData.explored"/>. Added by <see cref="RegionSystem"/> once the map is measured.
/// </summary>
public class MapExploration : MonoBehaviour
{
    public const int Size = 256;
    const float RevealMeters = 130f;        // seen around the player
    const float LandingMeters = 520f;       // seen around the shuttle at the start
    const float Interval = 0.5f;

    public static MapExploration Instance { get; private set; }
    public int Version { get; private set; }

    byte[] seen;
    RegionSystem rs;
    Transform player, shuttle;
    float next;
    static string pending; static bool hasPending; // a save loaded before the map was measured

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { pending = null; hasPending = false; }

    /// <summary>Restores a save's explored map now or as soon as the map is ready.</summary>
    public static void Load(string data)
    {
        if (Instance != null && Instance.seen != null) Instance.Import(data);
        else { pending = data; hasPending = true; }
    }
    Texture2D tex; int texVersion = -1;
    Color32[] px;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        rs = GetComponent<RegionSystem>();
        var mover = FindAnyObjectByType<AstronautController>();
        if (mover != null) player = mover.transform;
        var s = GameObject.Find("Shuttle");
        if (s != null) shuttle = s.transform;
        seen = new byte[Size * Size];
        if (hasPending) { hasPending = false; Import(pending); }
        else RevealLanding();
    }

    float Units(float meters) => meters * (rs != null ? rs.UnitsPerMeter : 0.211f);

    void RevealLanding()
    {
        if (shuttle != null) Reveal(new Vector2(shuttle.position.x, shuttle.position.z), Units(LandingMeters));
        if (player != null) Reveal(new Vector2(player.position.x, player.position.z), Units(RevealMeters));
    }

    void Update()
    {
        if (seen == null || rs == null || !rs.Ready || player == null || Time.unscaledTime < next) return;
        next = Time.unscaledTime + Interval;
        if (InteriorEnvironment.Inside) return;
        Reveal(new Vector2(player.position.x, player.position.z), Units(RevealMeters));
    }

    /// <summary>Uncovers a soft circle (world x,z, radius in world units).</summary>
    public void Reveal(Vector2 c, float radius)
    {
        if (seen == null || rs == null || !rs.Ready) return;
        var rect = rs.WorldRect;
        float texel = rect.width / Size;
        int cx = Mathf.FloorToInt((c.x - rect.xMin) / texel), cy = Mathf.FloorToInt((c.y - rect.yMin) / texel);
        int rr = Mathf.CeilToInt(radius / texel) + 1;
        float soft = radius * 0.35f;
        bool changed = false;
        for (int y = Mathf.Max(0, cy - rr); y <= Mathf.Min(Size - 1, cy + rr); y++)
        for (int x = Mathf.Max(0, cx - rr); x <= Mathf.Min(Size - 1, cx + rr); x++)
        {
            float wx = rect.xMin + (x + 0.5f) * texel, wy = rect.yMin + (y + 0.5f) * texel;
            float d = Mathf.Sqrt((wx - c.x) * (wx - c.x) + (wy - c.y) * (wy - c.y));
            if (d >= radius) continue;
            byte v = (byte)Mathf.RoundToInt(Mathf.Clamp01((radius - d) / soft) * 255f);
            int i = y * Size + x;
            if (v > seen[i]) { seen[i] = v; changed = true; }
        }
        if (changed) Version++;
    }

    /// <summary>How much of a world position has been seen (0..1).</summary>
    public float SeenAt(Vector2 world)
    {
        if (seen == null || rs == null || !rs.Ready) return 1f;
        var rect = rs.WorldRect;
        int x = Mathf.Clamp(Mathf.FloorToInt((world.x - rect.xMin) / rect.width * Size), 0, Size - 1);
        int y = Mathf.Clamp(Mathf.FloorToInt((world.y - rect.yMin) / rect.height * Size), 0, Size - 1);
        return seen[y * Size + x] / 255f;
    }

    /// <summary>The fog for the map picture: dark and opaque where nothing was seen, clear where it was.</summary>
    public Texture2D FogTexture(Color fog)
    {
        if (seen == null) return null;
        if (tex == null)
        {
            tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "MapFog", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            px = new Color32[Size * Size];
        }
        if (texVersion != Version)
        {
            texVersion = Version;
            Color32 f = fog;
            for (int i = 0; i < seen.Length; i++) { f.a = (byte)((255 - seen[i]) * fog.a); px[i] = f; }
            tex.SetPixels32(px);
            tex.Apply(false);
        }
        return tex;
    }

    // ---- saves: run-length encoded bytes (value, count ≤ 255 pairs), base64 ----

    public string Export()
    {
        if (seen == null) return null;
        var bytes = new List<byte>(4096);
        int i = 0;
        while (i < seen.Length)
        {
            byte v = seen[i]; int n = 1;
            while (i + n < seen.Length && seen[i + n] == v && n < 255) n++;
            bytes.Add(v); bytes.Add((byte)n);
            i += n;
        }
        return Convert.ToBase64String(bytes.ToArray());
    }

    /// <summary>Restores what was seen (null or broken data: only the landing area, as in a new game).</summary>
    public void Import(string data)
    {
        if (seen == null) { Load(data); return; }
        Array.Clear(seen, 0, seen.Length);
        bool ok = false;
        if (!string.IsNullOrEmpty(data))
        {
            try
            {
                var bytes = Convert.FromBase64String(data);
                int i = 0;
                for (int b = 0; b + 1 < bytes.Length && i < seen.Length; b += 2)
                    for (int n = 0; n < bytes[b + 1] && i < seen.Length; n++) seen[i++] = bytes[b];
                ok = i == seen.Length;
            }
            catch (FormatException) { ok = false; }
        }
        if (!ok) { Array.Clear(seen, 0, seen.Length); RevealLanding(); }
        Version++;
    }
}
