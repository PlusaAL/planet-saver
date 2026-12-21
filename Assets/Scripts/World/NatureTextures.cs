using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Textures for the realistic plants, painted in code once per session (cached): leaf sprays (twig + leaves on a
/// transparent background, 2×2 variants per atlas), pine needle sprays, flowering shrub sprays, tiling bark
/// (dark furrowed bark and white birch bark), flower heads seen from above and a flower leaf.
/// Alpha-cutout textures get mipmaps that keep their coverage, so foliage does not thin out in the distance, and
/// their transparent pixels carry the leaf colour so no dark fringes appear.
/// </summary>
public static class NatureTextures
{
    public enum Leaf { Broad, Birch, Bush, Blossom, Needle, Juniper }

    static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => cache.Clear();

    // ---- public textures ---------------------------------------------------------------------------------------

    public static Texture2D LeafAtlas(Leaf kind)
    {
        string key = "leaf_" + kind;
        if (cache.TryGetValue(key, out var t) && t != null) return t;
        const int S = 512, C = 256;
        var buf = new Color[S * S];
        for (int cell = 0; cell < 4; cell++)
        {
            var rng = new System.Random(911 + (int)kind * 131 + cell * 17);
            int ox = (cell % 2) * C, oy = (cell / 2) * C;
            switch (kind)
            {
                case Leaf.Needle: NeedleSpray(buf, S, ox, oy, C, rng, new Color(0.13f, 0.24f, 0.11f), 1f); break;
                case Leaf.Juniper: NeedleSpray(buf, S, ox, oy, C, rng, new Color(0.15f, 0.26f, 0.17f), 0.6f); break;
                default: LeafSpray(buf, S, ox, oy, C, rng, kind); break;
            }
        }
        t = Finish(buf, S, S, "Leaves_" + kind, true);
        cache[key] = t;
        return t;
    }

    public static Texture2D Bark(bool birch)
    {
        string key = birch ? "bark_birch" : "bark";
        if (cache.TryGetValue(key, out var t) && t != null) return t;
        const int W = 256, H = 512;
        var buf = new Color[W * H];
        var rng = new System.Random(birch ? 77 : 55);
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float u = x / (float)W, v = y / (float)H;
            if (!birch)
            {
                // deep vertical furrows between plates of bark, broken up along the length
                float f = Periodic(u * 9f, v * 2.2f, 9, 3) * 0.6f + Periodic(u * 23f, v * 6f, 23, 7) * 0.3f + Periodic(u * 61f, v * 19f, 61, 19) * 0.1f;
                float ridge = Mathf.Pow(Mathf.Abs(Periodic(u * 11f + f * 1.7f, v * 1.2f, 11, 2) * 2f - 1f), 0.6f);
                float l = Mathf.Lerp(0.35f, 1f, ridge) * (0.8f + 0.35f * f);
                var c = Color.Lerp(new Color(0.2f, 0.15f, 0.11f), new Color(0.47f, 0.4f, 0.33f), l);
                c = Color.Lerp(c, new Color(0.36f, 0.38f, 0.27f), Mathf.Clamp01(Periodic(u * 5f, v * 3f, 5, 3) - 0.62f) * 1.6f); // lichen
                buf[y * W + x] = c;
            }
            else
            {
                float n = Periodic(u * 13f, v * 7f, 13, 7) * 0.6f + Periodic(u * 41f, v * 23f, 41, 23) * 0.4f;
                var c = Color.Lerp(new Color(0.82f, 0.8f, 0.74f), new Color(0.96f, 0.95f, 0.91f), n);
                // dark horizontal lenticels and patches
                float lent = Periodic(u * 3f, v * 46f, 3, 46);
                if (lent > 0.72f) c = Color.Lerp(c, new Color(0.16f, 0.14f, 0.12f), Mathf.Clamp01((lent - 0.72f) * 6f) * Mathf.Clamp01(Periodic(u * 17f, v * 5f, 17, 5) * 1.6f - 0.3f));
                float patch = Periodic(u * 4f, v * 2f, 4, 2);
                if (patch > 0.78f) c = Color.Lerp(c, new Color(0.22f, 0.2f, 0.18f), (patch - 0.78f) * 3.5f);
                buf[y * W + x] = c;
            }
        }
        t = Finish(buf, W, H, birch ? "BirchBark" : "Bark", false);
        cache[key] = t;
        return t;
    }

    /// <summary>2×2 atlas of flower heads seen from above: 0 purple aster, 1 white daisy, 2 red poppy, 3 yellow buttercup.</summary>
    public static Texture2D FlowerAtlas()
    {
        if (cache.TryGetValue("flowers", out var t) && t != null) return t;
        const int S = 512, C = 256;
        var buf = new Color[S * S];
        for (int cell = 0; cell < 4; cell++)
        {
            var rng = new System.Random(301 + cell * 7);
            int ox = (cell % 2) * C, oy = (cell / 2) * C;
            float cx = ox + C * 0.5f, cy = oy + C * 0.5f;
            switch (cell)
            {
                case 0: RayFlower(buf, S, cx, cy, C, rng, 26, 0.45f, 0.05f, new Color(0.55f, 0.36f, 0.82f), new Color(0.38f, 0.22f, 0.62f), new Color(0.95f, 0.75f, 0.2f), 0.13f); break;
                case 1: RayFlower(buf, S, cx, cy, C, rng, 22, 0.46f, 0.075f, new Color(0.97f, 0.97f, 0.95f), new Color(0.8f, 0.8f, 0.82f), new Color(0.98f, 0.76f, 0.12f), 0.16f); break;
                case 2: Poppy(buf, S, cx, cy, C, rng); break;
                default: Buttercup(buf, S, cx, cy, C, rng); break;
            }
        }
        t = Finish(buf, S, S, "FlowerHeads", true);
        cache["flowers"] = t;
        return t;
    }

    /// <summary>One long flower / grass-like leaf, base at the bottom, tip at the top; the middle column is the midrib (opaque).</summary>
    public static Texture2D FlowerLeaf()
    {
        if (cache.TryGetValue("flowerleaf", out var t) && t != null) return t;
        const int W = 64, H = 256;
        var buf = new Color[W * H];
        DrawLeaf(buf, W, W * 0.5f, 2f, 90f, H - 6f, W * 0.42f, new Color(0.28f, 0.46f, 0.18f), 0f, 0.35f, new System.Random(5));
        // stem colour column so stems can sample the middle of the texture
        for (int y = 0; y < H; y++) for (int x = W / 2 - 2; x <= W / 2 + 1; x++) { var c = buf[y * W + x]; c.a = 1f; if (c.r + c.g + c.b < 0.1f) c = new Color(0.27f, 0.42f, 0.17f, 1f); buf[y * W + x] = c; }
        t = Finish(buf, W, H, "FlowerLeaf", true);
        cache["flowerleaf"] = t;
        return t;
    }

    // ---- painting ----------------------------------------------------------------------------------------------

    // A twig with leaves on both sides, from the bottom centre of the cell towards its top.
    static void LeafSpray(Color[] buf, int S, int ox, int oy, int C, System.Random rng, Leaf kind)
    {
        float R() => (float)rng.NextDouble();
        Color baseCol; float leafLen, leafW, serr; int count;
        switch (kind)
        {
            case Leaf.Birch: baseCol = new Color(0.4f, 0.56f, 0.2f); leafLen = 0.2f; leafW = 0.13f; serr = 0.6f; count = 36; break;
            case Leaf.Bush: baseCol = new Color(0.22f, 0.4f, 0.16f); leafLen = 0.24f; leafW = 0.13f; serr = 0.2f; count = 40; break;
            case Leaf.Blossom: baseCol = new Color(0.24f, 0.42f, 0.17f); leafLen = 0.23f; leafW = 0.13f; serr = 0.3f; count = 34; break;
            default: baseCol = new Color(0.25f, 0.42f, 0.15f); leafLen = 0.27f; leafW = 0.16f; serr = 0.25f; count = 28; break;
        }
        // main twig with a gentle curve and two side twigs
        float bx = ox + C * 0.5f, by = oy + 4f;
        float bend = (R() - 0.5f) * 0.35f;
        var twig = new List<Vector2>();
        for (int i = 0; i <= 16; i++)
        {
            float t = i / 16f;
            twig.Add(new Vector2(bx + Mathf.Sin(t * 2.4f) * bend * C * 0.4f, by + t * C * 0.86f));
        }
        var twigCol = new Color(0.3f, 0.24f, 0.17f);
        for (int i = 0; i < twig.Count - 1; i++) Line(buf, S, twig[i], twig[i + 1], Mathf.Lerp(3.2f, 1.2f, i / 16f), twigCol);
        var sides = new List<(Vector2 a, Vector2 dir)>();
        for (int s = 0; s < 4; s++)
        {
            var a = twig[3 + s * 3];
            var dir = new Vector2(s % 2 == 0 ? -0.75f : 0.75f, 0.55f + 0.1f * s).normalized;
            var e = a + dir * C * 0.3f;
            Line(buf, S, a, e, 1.8f, twigCol);
            sides.Add((a, dir));
        }
        // leaves along the twigs, alternating, smaller towards the tips
        for (int i = 0; i < count; i++)
        {
            float t = 0.12f + i / (float)count * 0.88f;
            int seg = Mathf.Min(15, Mathf.FloorToInt(t * 16f));
            Vector2 p = Vector2.Lerp(twig[seg], twig[seg + 1], t * 16f - seg);
            Vector2 along = (twig[seg + 1] - twig[seg]).normalized;
            float side = (i % 2 == 0) ? 1f : -1f;
            float ang = Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg + side * (38f + 25f * R());
            float size = Mathf.Lerp(1f, 0.6f, t) * (0.85f + 0.3f * R());
            var col = Tint(baseCol, rng, 0.12f);
            DrawLeaf(buf, S, p.x, p.y, ang, leafLen * C * size, leafW * C * size, col, serr, 0.5f, rng);
        }
        foreach (var (a, dir) in sides)
            for (int i = 0; i < count / 4; i++)
            {
                float t = 0.25f + i / (float)(count / 4) * 0.75f;
                var p = a + dir * C * 0.3f * t;
                float side = (i % 2 == 0) ? 1f : -1f;
                float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + side * (40f + 20f * R());
                float size = Mathf.Lerp(0.9f, 0.55f, t) * (0.85f + 0.3f * R());
                DrawLeaf(buf, S, p.x, p.y, ang, leafLen * C * size, leafW * C * size, Tint(baseCol, rng, 0.12f), serr, 0.5f, rng);
            }
        // a terminal leaf
        DrawLeaf(buf, S, twig[16].x, twig[16].y - 4f, 90f + bend * 30f, leafLen * C * 0.7f, leafW * C * 0.7f, Tint(baseCol * 1.1f, rng, 0.1f), serr, 0.5f, rng);
        if (kind == Leaf.Blossom)
        {
            // clusters of small five-petal flowers among the leaves
            for (int i = 0; i < 22; i++)
            {
                var p = new Vector2(ox + C * (0.2f + 0.6f * R()), oy + C * (0.3f + 0.62f * R()));
                bool pink = R() < 0.55f;
                var pc = pink ? new Color(0.97f, 0.72f, 0.82f) : new Color(0.98f, 0.96f, 0.95f);
                SmallFlower(buf, S, p.x, p.y, C * (0.035f + 0.02f * R()), pc, rng);
            }
        }
    }

    static void NeedleSpray(Color[] buf, int S, int ox, int oy, int C, System.Random rng, Color baseCol, float lengthScale)
    {
        float R() => (float)rng.NextDouble();
        float bx = ox + C * 0.5f, by = oy + 4f;
        var twigCol = new Color(0.32f, 0.24f, 0.16f);
        // main twig and side twigs, all covered with needles pointing forward
        var twigs = new List<(Vector2 a, Vector2 b)>();
        var top = new Vector2(bx + (R() - 0.5f) * C * 0.15f, oy + C * 0.92f);
        twigs.Add((new Vector2(bx, by), top));
        for (int s = 0; s < 8; s++)
        {
            float t = 0.15f + s * 0.1f;
            var a = Vector2.Lerp(new Vector2(bx, by), top, t);
            var dir = new Vector2(s % 2 == 0 ? -0.8f : 0.8f, 0.6f + 0.3f * R()).normalized;
            twigs.Add((a, a + dir * C * (0.36f - s * 0.03f)));
        }
        foreach (var (a, b) in twigs) Line(buf, S, a, b, 1.6f, twigCol);
        foreach (var (a, b) in twigs)
        {
            var d = (b - a); float len = d.magnitude; d /= len;
            var n = new Vector2(-d.y, d.x);
            int needles = Mathf.RoundToInt(len / 1.5f);
            for (int i = 0; i < needles; i++)
            {
                float t = i / (float)needles;
                var p = a + d * len * t;
                for (int side = -1; side <= 1; side += 2)
                {
                    float l = C * 0.11f * lengthScale * (0.75f + 0.4f * R()) * Mathf.Lerp(1f, 0.65f, t);
                    var dir = (d * 0.75f + n * side * (0.6f + 0.25f * R())).normalized;
                    var col = Tint(baseCol, rng, 0.1f);
                    Line(buf, S, p, p + dir * l, 1.6f, col, Color.Lerp(col, new Color(0.3f, 0.45f, 0.25f), 0.35f));
                }
            }
        }
    }

    // A leaf with a pointed tip, slightly toothed edge, lighter midrib and side veins.
    static void DrawLeaf(Color[] buf, int S, float px, float py, float angleDeg, float length, float width, Color col, float serr, float veins, System.Random rng)
    {
        float a = angleDeg * Mathf.Deg2Rad;
        var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        var n = new Vector2(-d.y, d.x);
        int H = buf.Length / S;
        float reach = length + width;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(px - reach)), x1 = Mathf.Min(S - 1, Mathf.CeilToInt(px + reach));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(py - reach)), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(py + reach));
        float bendAmt = ((float)rng.NextDouble() - 0.5f) * 0.25f;
        float light = 0.9f + 0.2f * (float)rng.NextDouble();
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            var q = new Vector2(x + 0.5f - px, y + 0.5f - py);
            float u = Vector2.Dot(q, d) / length;
            if (u < 0f || u > 1f) continue;
            float v = Vector2.Dot(q, n) - bendAmt * width * Mathf.Sin(u * Mathf.PI);
            float half = width * 0.5f * Mathf.Pow(Mathf.Sin(Mathf.Clamp01(u * 1.05f) * Mathf.PI), 0.75f) * (u < 0.08f ? u / 0.08f * 0.4f + 0.6f * u / 0.08f : 1f);
            half *= 1f + serr * 0.07f * Mathf.Sin(u * 55f);
            float edge = half - Mathf.Abs(v);
            if (edge <= -1f) continue;
            float alpha = Mathf.Clamp01(edge + 0.5f);
            float rel = Mathf.Abs(v) / Mathf.Max(0.5f, half);
            float shade = light * (0.82f + 0.22f * (1f - rel) + 0.12f * u);
            var c = col * shade;
            // midrib and veins
            if (Mathf.Abs(v) < 0.9f) c = Color.Lerp(c, col * 1.45f, 0.6f);
            else if (veins > 0f)
            {
                float vein = Mathf.Abs(Mathf.Repeat(u * 9f - Mathf.Abs(v) / Mathf.Max(1f, width) * 3f, 1f) - 0.5f);
                if (vein < 0.06f) c = Color.Lerp(c, col * 1.25f, veins * 0.6f);
            }
            c.a = 1f;
            Blend(buf, y * S + x, c, alpha);
        }
    }

    static void SmallFlower(Color[] buf, int S, float cx, float cy, float r, Color col, System.Random rng)
    {
        float rot = (float)rng.NextDouble() * 6.283f;
        int H = buf.Length / S;
        for (int y = Mathf.Max(0, (int)(cy - r - 2)); y <= Mathf.Min(H - 1, (int)(cy + r + 2)); y++)
        for (int x = Mathf.Max(0, (int)(cx - r - 2)); x <= Mathf.Min(S - 1, (int)(cx + r + 2)); x++)
        {
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy, d = Mathf.Sqrt(dx * dx + dy * dy);
            float ang = Mathf.Atan2(dy, dx) + rot;
            float petal = r * (0.62f + 0.38f * Mathf.Abs(Mathf.Cos(ang * 2.5f)));
            float a = Mathf.Clamp01(petal - d + 0.5f);
            if (a <= 0f) continue;
            var c = col * (0.85f + 0.2f * d / r);
            if (d < r * 0.22f) c = new Color(0.95f, 0.8f, 0.3f);
            c.a = 1f;
            Blend(buf, y * S + x, c, a);
        }
    }

    // Daisy / aster: many narrow rays around a domed disc of tiny florets.
    static void RayFlower(Color[] buf, int S, float cx, float cy, int C, System.Random rng, int rays, float len, float width, Color tip, Color root, Color disc, float discR)
    {
        float R() => (float)rng.NextDouble();
        for (int i = 0; i < rays; i++)
        {
            float ang = i / (float)rays * 360f + (R() - 0.5f) * 8f;
            float l = C * len * (0.88f + 0.18f * R());
            var a = ang * Mathf.Deg2Rad;
            var start = new Vector2(cx, cy) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * C * discR * 0.6f;
            PetalStrip(buf, S, start, ang, l - C * discR * 0.6f, C * width * (0.85f + 0.3f * R()), root, tip);
        }
        Disc(buf, S, cx, cy, C * discR, disc, rng);
    }

    static void PetalStrip(Color[] buf, int S, Vector2 p, float angleDeg, float length, float width, Color root, Color tip)
    {
        float a = angleDeg * Mathf.Deg2Rad;
        var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        var n = new Vector2(-d.y, d.x);
        int H = buf.Length / S;
        float reach = length + width;
        for (int y = Mathf.Max(0, (int)(p.y - reach)); y <= Mathf.Min(H - 1, (int)(p.y + reach)); y++)
        for (int x = Mathf.Max(0, (int)(p.x - reach)); x <= Mathf.Min(S - 1, (int)(p.x + reach)); x++)
        {
            var q = new Vector2(x + 0.5f - p.x, y + 0.5f - p.y);
            float u = Vector2.Dot(q, d) / length;
            if (u < 0f || u > 1f) continue;
            float half = width * 0.5f * (u < 0.85f ? Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(u * 3f)) : Mathf.Sqrt(Mathf.Max(0f, 1f - (u - 0.85f) / 0.15f)));
            float v = Vector2.Dot(q, n);
            float alpha = Mathf.Clamp01(half - Mathf.Abs(v) + 0.5f);
            if (alpha <= 0f) continue;
            var c = Color.Lerp(root, tip, Mathf.Sqrt(u));
            float groove = 1f - 0.12f * Mathf.Exp(-v * v / Mathf.Max(0.5f, width * width * 0.01f));
            c *= groove * (0.92f + 0.1f * (1f - Mathf.Abs(v) / Mathf.Max(0.5f, half)));
            c.a = 1f;
            Blend(buf, y * S + x, c, alpha);
        }
    }

    static void Disc(Color[] buf, int S, float cx, float cy, float r, Color col, System.Random rng)
    {
        int H = buf.Length / S;
        for (int y = Mathf.Max(0, (int)(cy - r - 2)); y <= Mathf.Min(H - 1, (int)(cy + r + 2)); y++)
        for (int x = Mathf.Max(0, (int)(cx - r - 2)); x <= Mathf.Min(S - 1, (int)(cx + r + 2)); x++)
        {
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy, d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(r - d + 0.5f);
            if (a <= 0f) continue;
            // florets in a spiral pattern, darker towards the rim
            float ang = Mathf.Atan2(dy, dx);
            float spiral = Mathf.Sin(d * 0.9f + ang * 8f) * Mathf.Sin(d * 0.9f - ang * 13f);
            var c = col * (0.75f + 0.2f * spiral + 0.25f * (1f - d / r));
            c.a = 1f;
            Blend(buf, y * S + x, c, a);
        }
    }

    static void Poppy(Color[] buf, int S, float cx, float cy, int C, System.Random rng)
    {
        float R() => (float)rng.NextDouble();
        int H = buf.Length / S;
        float rot = R() * 6.283f;
        float r = C * 0.47f;
        for (int y = Mathf.Max(0, (int)(cy - r - 2)); y <= Mathf.Min(H - 1, (int)(cy + r + 2)); y++)
        for (int x = Mathf.Max(0, (int)(cx - r - 2)); x <= Mathf.Min(S - 1, (int)(cx + r + 2)); x++)
        {
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy, d = Mathf.Sqrt(dx * dx + dy * dy);
            float ang = Mathf.Atan2(dy, dx) + rot;
            // four broad, overlapping, slightly wavy petals
            float lobe = Mathf.Abs(Mathf.Cos(ang * 2f));
            float edge = r * (0.82f + 0.18f * Mathf.Pow(lobe, 0.4f)) * (1f + 0.025f * Mathf.Sin(ang * 23f));
            float a = Mathf.Clamp01(edge - d + 0.5f);
            if (a <= 0f) continue;
            float t = d / r;
            var c = Color.Lerp(new Color(0.62f, 0.05f, 0.05f), new Color(0.93f, 0.2f, 0.12f), Mathf.Clamp01(t * 1.4f));
            float streak = 0.9f + 0.1f * Mathf.Sin(ang * 60f + d * 0.2f);
            float overlap = 1f - 0.15f * Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sin(ang * 2f)) * 6f) * t; // petal seams
            c *= streak * overlap;
            if (t < 0.22f) c = Color.Lerp(new Color(0.05f, 0.04f, 0.05f), c, Mathf.Clamp01((t - 0.15f) * 14f)); // dark blotch
            if (t < 0.12f) c = new Color(0.28f, 0.32f, 0.2f) * (0.8f + 0.2f * Mathf.Sin(ang * 10f)); // seed head
            c.a = 1f;
            Blend(buf, y * S + x, c, a);
        }
    }

    static void Buttercup(Color[] buf, int S, float cx, float cy, int C, System.Random rng)
    {
        int H = buf.Length / S;
        float r = C * 0.45f, rot = (float)rng.NextDouble() * 6.283f;
        for (int y = Mathf.Max(0, (int)(cy - r - 2)); y <= Mathf.Min(H - 1, (int)(cy + r + 2)); y++)
        for (int x = Mathf.Max(0, (int)(cx - r - 2)); x <= Mathf.Min(S - 1, (int)(cx + r + 2)); x++)
        {
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy, d = Mathf.Sqrt(dx * dx + dy * dy);
            float ang = Mathf.Atan2(dy, dx) + rot;
            float edge = r * (0.7f + 0.3f * Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 2.5f)), 0.5f));
            float a = Mathf.Clamp01(edge - d + 0.5f);
            if (a <= 0f) continue;
            float t = d / r;
            var c = Color.Lerp(new Color(0.9f, 0.62f, 0.05f), new Color(1f, 0.86f, 0.2f), t) * (0.9f + 0.15f * Mathf.Cos(ang * 5f));
            if (t < 0.2f) c = new Color(0.75f, 0.6f, 0.15f);
            c.a = 1f;
            Blend(buf, y * S + x, c, a);
        }
    }

    // ---- helpers -----------------------------------------------------------------------------------------------

    static Color Tint(Color c, System.Random rng, float amount)
    {
        float k = 1f + ((float)rng.NextDouble() - 0.5f) * 2f * amount;
        float yellow = ((float)rng.NextDouble() - 0.4f) * amount;
        return new Color(c.r * k + yellow * 0.5f, c.g * k + yellow * 0.2f, c.b * k, 1f);
    }

    static void Line(Color[] buf, int S, Vector2 a, Vector2 b, float width, Color col) => Line(buf, S, a, b, width, col, col);

    static void Line(Color[] buf, int S, Vector2 a, Vector2 b, float width, Color colA, Color colB)
    {
        int H = buf.Length / S;
        float r = width * 0.5f + 1f;
        int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x) - r)), x1 = Mathf.Min(S - 1, (int)(Mathf.Max(a.x, b.x) + r));
        int y0 = Mathf.Max(0, (int)(Mathf.Min(a.y, b.y) - r)), y1 = Mathf.Min(H - 1, (int)(Mathf.Max(a.y, b.y) + r));
        var ab = b - a; float len2 = Mathf.Max(1e-4f, ab.sqrMagnitude);
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            float d = (a + ab * t - p).magnitude;
            float w = width * 0.5f * Mathf.Lerp(1f, 0.6f, t);
            float alpha = Mathf.Clamp01(w - d + 0.5f);
            if (alpha <= 0f) continue;
            var c = Color.Lerp(colA, colB, t); c.a = 1f;
            Blend(buf, y * S + x, c, alpha);
        }
    }

    static void Blend(Color[] buf, int i, Color c, float alpha)
    {
        var dst = buf[i];
        float outA = alpha + dst.a * (1f - alpha);
        if (outA <= 0f) return;
        var rgb = (new Color(c.r, c.g, c.b) * alpha + new Color(dst.r, dst.g, dst.b) * dst.a * (1f - alpha)) * (1f / outA);
        buf[i] = new Color(rgb.r, rgb.g, rgb.b, outA);
    }

    // Value noise that tiles with integer periods (px, py) — for seamless bark.
    static float Periodic(float x, float y, int px, int py)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi;
        float u = fx * fx * (3f - 2f * fx), v = fy * fy * (3f - 2f * fy);
        float H(int a, int b)
        {
            a = ((a % px) + px) % px; b = ((b % py) + py) % py;
            uint h = (uint)(a * 374761393 + b * 668265263) ^ 0x5bd1e995u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h & 0xffff) / 65535f;
        }
        return Mathf.Lerp(Mathf.Lerp(H(xi, yi), H(xi + 1, yi), u), Mathf.Lerp(H(xi, yi + 1), H(xi + 1, yi + 1), u), v);
    }

    // Upload with mipmaps. Cutout textures: transparent pixels take the average leaf colour (no fringes) and
    // every mip's alpha is rescaled so the share of pixels above the cutoff stays the same.
    static Texture2D Finish(Color[] buf, int W, int H, string name, bool cutout)
    {
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true, false)
        { name = name, wrapMode = cutout ? TextureWrapMode.Clamp : TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        if (cutout)
        {
            Color avg = Color.black; float n = 0f;
            for (int i = 0; i < buf.Length; i++) if (buf[i].a > 0.5f) { avg += buf[i]; n++; }
            if (n > 0f) avg /= n;
            for (int i = 0; i < buf.Length; i++)
            {
                var c = buf[i];
                if (c.a < 1f) { float k = c.a; buf[i] = new Color(Mathf.Lerp(avg.r, c.r, k), Mathf.Lerp(avg.g, c.g, k), Mathf.Lerp(avg.b, c.b, k), c.a); }
            }
        }
        tex.SetPixels(buf, 0);
        const float Cut = 0.5f;
        float coverage = 0f;
        if (cutout) { int k = 0; foreach (var c in buf) if (c.a > Cut) k++; coverage = k / (float)buf.Length; }
        var prev = buf; int pw = W, ph = H;
        for (int mip = 1; mip < tex.mipmapCount; mip++)
        {
            int w = Mathf.Max(1, pw / 2), h = Mathf.Max(1, ph / 2);
            var cur = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int x0 = Mathf.Min(pw - 1, x * 2), y0 = Mathf.Min(ph - 1, y * 2);
                int x1 = Mathf.Min(pw - 1, x0 + 1), y1 = Mathf.Min(ph - 1, y0 + 1);
                cur[y * w + x] = (prev[y0 * pw + x0] + prev[y0 * pw + x1] + prev[y1 * pw + x0] + prev[y1 * pw + x1]) * 0.25f;
            }
            if (cutout && coverage > 0f)
            {
                // find the alpha scale that keeps the coverage
                float lo = 0.5f, hi = 6f;
                for (int it = 0; it < 10; it++)
                {
                    float mid = (lo + hi) * 0.5f; int k = 0;
                    foreach (var c in cur) if (c.a * mid > Cut) k++;
                    if (k / (float)cur.Length < coverage) lo = mid; else hi = mid;
                }
                float s = (lo + hi) * 0.5f;
                var scaled = new Color[cur.Length];
                for (int i = 0; i < cur.Length; i++) { var c = cur[i]; c.a = Mathf.Clamp01(c.a * s); scaled[i] = c; }
                tex.SetPixels(scaled, mip);
            }
            else tex.SetPixels(cur, mip);
            prev = cur; pw = w; ph = h;
        }
        tex.Apply(false, true);
        return tex;
    }
}
