using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Realistic plants built in code (metres, root at the origin): big trees (spreading oak, tall pine, white birch),
/// shrubs (leafy, flowering, juniper) and wild flowers (aster, daisy, poppy).
/// A tree is grown as a branch structure (tapering tubes with root flare, bark-textured) carrying leaf-spray cards
/// (alpha-cutout textures from <see cref="NatureTextures"/>) whose normals point out of the crown, so the crown is
/// lit as one soft volume. Each plant is made at three levels of detail from the same structure:
/// LOD0 everything, LOD1 only trunk and main limbs with a third of the leaf cards (larger), LOD2 the trunk and a
/// few big cards for far away. Submesh 0 = bark, 1 = leaves (flowers: 0 stem and leaves, 1 heads, 2 centres).
/// <see cref="NatureAssets"/> builds and caches the meshes and their materials.
/// </summary>
public static class NatureMeshes
{
    public enum Species { Oak, Pine, Birch }
    public enum Shrub { Leafy, Blossom, Juniper }

    class Branch { public List<Vector3> pts = new List<Vector3>(); public List<float> radii = new List<float>(); public int depth; }
    class Card { public Vector3 pos, up, side; public float size; public int cell; public Color tint; public int rank; }

    class Model
    {
        public readonly List<Branch> branches = new List<Branch>();
        public readonly List<Card> cards = new List<Card>();
        public Vector3 crownCentre, crownScale = Vector3.one;
        public float barkTile = 0.8f;
        public int lod1Keep = 2;    // LOD1 keeps every n-th leaf card
    }

    // ---- trees -------------------------------------------------------------------------------------------------

    /// <summary>Meshes for LOD 0, 1 and 2 of one tree.</summary>
    public static Mesh[] Tree(Species species, int seed)
    {
        var rng = new System.Random(seed * 7919 + (int)species * 31);
        var m = new Model();
        switch (species)
        {
            case Species.Oak: Oak(m, rng); break;
            case Species.Pine: Pine(m, rng); break;
            default: Birch(m, rng); break;
        }
        Rank(m, rng);
        return new[] { Build(m, 0, species + "_" + seed + "_LOD0"), Build(m, 1, species + "_" + seed + "_LOD1"), Build(m, 2, species + "_" + seed + "_LOD2") };
    }

    /// <summary>
    /// A young tree of the species, for the growing tree sapling (one LOD, in metres, same bark / leaf materials as
    /// the grown tree): stage 0 = sapling (~2.2 m: a thin whip with a few twigs and small leaf sprays), stage 1 =
    /// young tree (~6–7 m: slim trunk, a sparse open crown). The sapling switches to the grown tree's mesh after these.
    /// </summary>
    public static Mesh Young(Species species, int seed, int stage)
    {
        var rng = new System.Random(seed * 4111 + (int)species * 53 + stage * 7);
        var m = new Model();
        bool sapling = stage == 0;
        var lean = new Vector3(R(rng) - 0.5f, 0f, R(rng) - 0.5f) * (sapling ? 0.12f : 0.35f);
        if (species == Species.Pine)
        {
            float H = sapling ? Range(rng, 1.9f, 2.3f) : Range(rng, 6.2f, 7.2f);
            var trunk = Trunk(m, H, sapling ? 0.04f : 0.16f, sapling ? 0.006f : 0.015f, lean, rng, sapling ? 6 : 10, 0.05f);
            float y = sapling ? 0.45f : 1.1f;
            while (y < H * 0.95f)
            {
                float rel = y / H;
                int count = sapling ? 3 + rng.Next(2) : 4 + rng.Next(2);
                float az = R(rng) * 360f;
                Vector3 start = PointAt(trunk, rel, out _);
                for (int i = 0; i < count; i++)
                {
                    float a = az + i * 360f / count + Range(rng, -15f, 15f);
                    Vector3 dir = Quaternion.Euler(0f, a, 0f) * (Quaternion.Euler(Mathf.Lerp(95f, 65f, rel), 0f, 0f) * Vector3.up);
                    float len = (1f - rel) * H * (sapling ? 0.3f : 0.32f) + 0.12f;
                    Vector3 end = start + dir * len + Vector3.down * len * 0.08f;
                    AddBranch(m, new[] { start, (start + end) * 0.5f, end }, new[] { sapling ? 0.008f : 0.03f, sapling ? 0.005f : 0.018f, 0.004f }, 1);
                    var flat = Vector3.Cross(Vector3.up, dir).normalized;
                    int cards = Mathf.Max(2, Mathf.CeilToInt(len / 0.35f));
                    for (int k = 0; k < cards; k++)
                    {
                        Vector3 sp = Vector3.Lerp(start, end, Mathf.Lerp(0.25f, 1f, k / (float)Mathf.Max(1, cards - 1)));
                        AddCard(m, rng, sp, dir, flat, sapling ? Range(rng, 0.45f, 0.65f) : Range(rng, 1.1f, 1.5f), 0.2f);
                    }
                }
                y += sapling ? Range(rng, 0.38f, 0.48f) : Range(rng, 0.6f, 0.8f);
            }
            var apex = PointAt(trunk, 1f, out _);
            for (int i = 0; i < 3; i++)
                AddCard(m, rng, apex - Vector3.up * (0.1f + i * 0.2f), Vector3.up, Vector3.zero, sapling ? 0.45f : 0.9f, 0.4f);
            m.crownCentre = new Vector3(lean.x, H * 0.55f, lean.z);
            m.crownScale = new Vector3(H * 0.22f, H * 0.42f, H * 0.22f);
        }
        else
        {
            bool birch = species == Species.Birch;
            float H = sapling ? Range(rng, 1.9f, 2.4f) : Range(rng, 5.8f, 7f);
            float trunkFrac = birch ? 0.92f : sapling ? 0.85f : 0.48f;
            var trunk = Trunk(m, H * trunkFrac, sapling ? 0.035f : (birch ? 0.11f : 0.16f), sapling ? 0.006f : (birch ? 0.02f : 0.09f), lean, rng, sapling ? 6 : 9, sapling ? 0.06f : 0.15f);
            int branches = sapling ? 4 + rng.Next(2) : birch ? 12 + rng.Next(4) : 5 + rng.Next(2);
            float az = R(rng) * 360f;
            for (int i = 0; i < branches; i++)
            {
                float rel = i / (float)Mathf.Max(1, branches - 1);
                float t = sapling ? Mathf.Lerp(0.45f, 0.95f, rel) : birch ? Mathf.Lerp(0.35f, 0.93f, rel) : Range(rng, 0.75f, 1f);
                Vector3 start = PointAt(trunk, t, out _);
                float a = az + i * 137.5f;
                float elev = sapling ? Range(rng, 35f, 55f) : birch ? Mathf.Lerp(50f, 25f, rel) : Range(rng, 30f, 50f);
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * (Quaternion.Euler(elev, 0f, 0f) * Vector3.up);
                if (sapling)
                {
                    float len = Range(rng, 0.35f, 0.6f) * (1.1f - 0.4f * rel);
                    Grow(m, rng, start, dir, len, 0.008f, 2, 2, 0.12f, 0.38f, 0.55f, birch ? 1 : 0);
                }
                else
                {
                    float len = birch ? H * 0.22f * (1f - 0.5f * rel) + 0.5f : H * Range(rng, 0.32f, 0.42f);
                    Grow(m, rng, start, dir, len, RadiusAt(trunk, t) * 0.5f + 0.01f, 1, 2, birch ? -0.04f : 0.08f, 1.1f, 1.6f, birch ? 1 : 0);
                }
            }
            var top = PointAt(trunk, 1f, out _);
            for (int i = 0; i < (sapling ? 3 : 4); i++)
                AddCard(m, rng, top + RandDir(rng) * 0.1f, Vector3.up, Vector3.zero, sapling ? Range(rng, 0.4f, 0.55f) : Range(rng, 1.1f, 1.4f), 0.5f);
            m.crownCentre = new Vector3(lean.x, H * (sapling ? 0.75f : 0.68f), lean.z);
            m.crownScale = new Vector3(H * (birch ? 0.2f : 0.34f), H * 0.28f, H * (birch ? 0.2f : 0.34f));
            m.barkTile = birch ? 0.6f : 0.8f;
        }
        Rank(m, rng);
        return Build(m, 0, species + "_young" + stage + "_" + seed);
    }

    static float R(System.Random r) => (float)r.NextDouble();
    static float Range(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();
    static Vector3 RandDir(System.Random r) { var v = new Vector3(R(r) * 2f - 1f, R(r) * 2f - 1f, R(r) * 2f - 1f); return v.sqrMagnitude < 1e-4f ? Vector3.up : v.normalized; }

    static void Oak(Model m, System.Random rng)
    {
        float H = Range(rng, 14f, 17.5f), r0 = Range(rng, 0.58f, 0.72f);
        float trunkLen = H * Range(rng, 0.38f, 0.46f);
        var lean = new Vector3(R(rng) - 0.5f, 0f, R(rng) - 0.5f) * 0.9f;
        var trunk = Trunk(m, trunkLen, r0, r0 * 0.62f, lean, rng, 9, 0.35f);
        Roots(m, rng, r0, 5);
        int top = Range(rng, 0f, 1f) < 0.5f ? 5 : 6;
        float az = R(rng) * 360f;
        for (int i = 0; i < top + 3; i++)
        {
            bool low = i >= top;
            float t = low ? Range(rng, 0.55f, 0.82f) : Range(rng, 0.9f, 1f);
            Vector3 start = PointAt(trunk, t, out _);
            float rad = RadiusAt(trunk, t) * (low ? 0.5f : 0.66f);
            float a = az + i * 360f / (top + 3) * (low ? 1.3f : 1f) + Range(rng, -18f, 18f);
            float elev = low ? Range(rng, 58f, 72f) : Range(rng, 28f, 52f);
            Vector3 dir = Quaternion.Euler(0f, a, 0f) * (Quaternion.Euler(elev, 0f, 0f) * Vector3.up);
            float len = H * (low ? Range(rng, 0.33f, 0.42f) : Range(rng, 0.44f, 0.56f));
            Grow(m, rng, start, dir, len, rad, 1, 3, 0.09f, 2.3f, 3.1f, 0);
        }
        m.crownCentre = new Vector3(lean.x, H * 0.66f, lean.z);
        m.crownScale = new Vector3(H * 0.42f, H * 0.3f, H * 0.42f);
    }

    static void Birch(Model m, System.Random rng)
    {
        float H = Range(rng, 14f, 18f), r0 = Range(rng, 0.27f, 0.33f);
        var lean = new Vector3(R(rng) - 0.5f, 0f, R(rng) - 0.5f) * 0.7f;
        var trunk = Trunk(m, H * 0.94f, r0, 0.03f, lean, rng, 12, 0.5f);
        Roots(m, rng, r0, 4);
        int n = Range(rng, 0f, 1f) < 0.5f ? 26 : 30;
        float az = R(rng) * 360f;
        for (int i = 0; i < n; i++)
        {
            float rel = i / (float)(n - 1);
            float t = Mathf.Lerp(0.32f, 0.93f, rel) + Range(rng, -0.02f, 0.02f);
            Vector3 start = PointAt(trunk, t, out _);
            float a = az + i * 137.5f;
            float elev = Mathf.Lerp(48f, 22f, rel) + Range(rng, -6f, 6f);
            Vector3 dir = Quaternion.Euler(0f, a, 0f) * (Quaternion.Euler(elev, 0f, 0f) * Vector3.up);
            float len = H * 0.3f * (1f - 0.55f * rel) + 1f;
            Grow(m, rng, start, dir, len, RadiusAt(trunk, t) * 0.45f + 0.015f, 1, 2, -0.06f, 2.0f, 2.7f, 1);
        }
        m.crownCentre = new Vector3(lean.x, H * 0.66f, lean.z);
        m.crownScale = new Vector3(H * 0.22f, H * 0.34f, H * 0.22f);
        m.barkTile = 0.6f;
    }

    static void Pine(Model m, System.Random rng)
    {
        float H = Range(rng, 18f, 23f), r0 = Range(rng, 0.45f, 0.55f);
        var lean = new Vector3(R(rng) - 0.5f, 0f, R(rng) - 0.5f) * 0.3f;
        var trunk = Trunk(m, H, r0, 0.02f, lean, rng, 14, 0.12f);
        Roots(m, rng, r0, 5);
        float h0 = H * Range(rng, 0.26f, 0.34f);
        float y = h0;
        int whorl = 0;
        while (y < H * 0.97f)
        {
            float rel = (y - h0) / (H - h0);
            int count = 4 + rng.Next(3);
            float az = R(rng) * 360f;
            Vector3 start = PointAt(trunk, y / H, out _);
            for (int i = 0; i < count; i++)
            {
                float a = az + i * 360f / count + Range(rng, -15f, 15f);
                float elev = Mathf.Lerp(100f, 70f, rel) + Range(rng, -6f, 6f); // lower ones droop
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * (Quaternion.Euler(elev, 0f, 0f) * Vector3.up);
                float len = Mathf.Pow(1f - rel, 0.85f) * H * 0.27f + 0.5f;
                PineBranch(m, rng, start, dir, len, Mathf.Lerp(0.075f, 0.02f, rel));
            }
            y += Range(rng, 0.75f, 1.0f) * Mathf.Lerp(1f, 0.7f, rel);
            whorl++;
        }
        // leader at the top
        var apex = PointAt(trunk, 1f, out _);
        for (int i = 0; i < 4; i++)
            m.cards.Add(new Card { pos = apex - Vector3.up * (0.2f + i * 0.45f), up = (Vector3.up * 1.2f + RandDir(rng) * 0.6f).normalized, side = Vector3.Cross(Vector3.up, RandDir(rng)).normalized, size = 1.1f, cell = rng.Next(4), tint = LeafTint(rng) });
        // dead stubs on the bare lower trunk
        for (int i = 0; i < 6; i++)
        {
            float t = Range(rng, 0.12f, h0 / H);
            Vector3 s = PointAt(trunk, t, out _);
            Vector3 d = Quaternion.Euler(0f, R(rng) * 360f, 0f) * (Quaternion.Euler(Range(rng, 80f, 110f), 0f, 0f) * Vector3.up);
            AddBranch(m, new[] { s, s + d * Range(rng, 0.4f, 0.9f) }, new[] { 0.03f, 0.008f }, 3);
        }
        m.crownCentre = new Vector3(lean.x, H * 0.62f, lean.z);
        m.crownScale = new Vector3(H * 0.2f, H * 0.4f, H * 0.2f);
        m.lod1Keep = 4; // many needle cards: thin them out more at a distance
    }

    static void PineBranch(Model m, System.Random rng, Vector3 start, Vector3 dir, float len, float rad)
    {
        int segs = 4;
        var pts = new List<Vector3> { start };
        var rads = new List<float> { rad };
        Vector3 p = start, d = dir;
        for (int i = 1; i <= segs; i++)
        {
            float t = i / (float)segs;
            d = (d + Vector3.down * 0.06f + (t > 0.7f ? Vector3.up * 0.12f : Vector3.zero) + RandDir(rng) * 0.06f).normalized;
            p += d * len / segs;
            pts.Add(p); rads.Add(Mathf.Lerp(rad, rad * 0.2f, t));
        }
        AddBranch(m, pts.ToArray(), rads.ToArray(), 1);
        var flatSide = Vector3.Cross(Vector3.up, dir).normalized;
        if (flatSide.sqrMagnitude < 0.1f) flatSide = Vector3.right;
        // side twigs
        int twigs = len > 1.5f ? 2 + rng.Next(2) : 1;
        for (int k = 0; k < twigs; k++)
        {
            float t = Range(rng, 0.35f, 0.8f);
            Vector3 s = Along(pts, t);
            Vector3 td = (dir + flatSide * (k % 2 == 0 ? 1f : -1f) * 0.9f).normalized;
            AddBranch(m, new[] { s, s + td * len * 0.35f }, new[] { rad * 0.35f, 0.006f }, 2);
            AddCard(m, rng, s + td * len * 0.12f, td, flatSide, Range(rng, 1.8f, 2.3f), 0.25f);
        }
        // needle sprays along the branch, flat (seen from above and below) with every other one tilted
        int cards = Mathf.Max(3, Mathf.CeilToInt(len / 0.55f));
        for (int k = 0; k < cards; k++)
        {
            float t = Mathf.Lerp(0.15f, 0.95f, k / (float)Mathf.Max(1, cards - 1));
            Vector3 s = Along(pts, t);
            AddCard(m, rng, s - dir * 0.1f, dir, flatSide, Range(rng, 2.0f, 2.6f), 0.2f);
            AddCard(m, rng, s - dir * 0.05f, dir, (flatSide + Vector3.up * (k % 2 == 0 ? 1.1f : -1.1f)).normalized, Range(rng, 1.7f, 2.2f), 0.2f);
        }
    }

    // Trunk from the ground up with a root flare; returns the branch.
    static Branch Trunk(Model m, float length, float r0, float r1, Vector3 lean, System.Random rng, int segs, float wiggle)
    {
        var b = new Branch { depth = 0 };
        float wx = R(rng) * 6f, wz = R(rng) * 6f;
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            var p = new Vector3(0f, -0.35f + (length + 0.35f) * t, 0f) + lean * t * t
                    + new Vector3(Mathf.Sin(t * 4f + wx), 0f, Mathf.Sin(t * 3.3f + wz)) * wiggle * t;
            float y = Mathf.Max(0f, p.y);
            float flare = 1f + 0.75f * Mathf.Exp(-y / 0.45f);
            b.pts.Add(p);
            b.radii.Add(Mathf.Lerp(r0, r1, Mathf.Pow(t, 0.85f)) * flare);
        }
        m.branches.Add(b);
        return b;
    }

    static void Roots(Model m, System.Random rng, float r0, int count)
    {
        float az = R(rng) * 360f;
        for (int i = 0; i < count; i++)
        {
            var d = Quaternion.Euler(0f, az + i * 360f / count + Range(rng, -15f, 15f), 0f) * Vector3.forward;
            var a = d * r0 * 0.4f + Vector3.up * 0.45f;
            var b = d * r0 * 1.6f + Vector3.up * 0.08f;
            var c = d * r0 * 2.8f - Vector3.up * 0.25f;
            AddBranch(m, new[] { a, b, c }, new[] { r0 * 0.45f, r0 * 0.25f, r0 * 0.06f }, 1);
        }
    }

    // Recursive limb: bends a little each segment, children branch off along it, leaf sprays near the ends.
    static void Grow(Model m, System.Random rng, Vector3 start, Vector3 dir, float len, float rad, int depth, int maxDepth, float upBias, float cardMin, float cardMax, int leafKind)
    {
        int segs = depth == 1 ? 6 : depth == 2 ? 4 : 3;
        var pts = new List<Vector3> { start };
        var rads = new List<float> { rad };
        Vector3 p = start, d = dir;
        for (int i = 1; i <= segs; i++)
        {
            float t = i / (float)segs;
            d = (d + Vector3.up * upBias + RandDir(rng) * 0.22f + (depth >= 2 ? Vector3.down * 0.05f * t : Vector3.zero)).normalized;
            p += d * len / segs;
            pts.Add(p); rads.Add(Mathf.Lerp(rad, rad * 0.32f, t));
        }
        AddBranch(m, pts.ToArray(), rads.ToArray(), depth);
        if (depth < maxDepth)
        {
            int kids = depth == 1 ? 4 + rng.Next(2) : 3 + rng.Next(2);
            for (int k = 0; k < kids; k++)
            {
                float t = Mathf.Lerp(0.3f, 0.95f, (k + R(rng) * 0.6f) / kids);
                Vector3 s = Along(pts, t);
                Vector3 pd = Tangent(pts, t);
                var axis = Vector3.Cross(pd, RandDir(rng)).normalized;
                Vector3 cd = (Quaternion.AngleAxis(Range(rng, 32f, 55f), axis) * pd + Vector3.up * 0.12f).normalized;
                float cl = len * (depth == 1 ? 0.55f : 0.5f) * (1f - 0.35f * t) + 0.3f;
                Grow(m, rng, s, cd, cl, Mathf.Max(0.012f, Mathf.Lerp(rad, rad * 0.32f, t) * 0.62f), depth + 1, maxDepth, upBias * 0.6f, cardMin, cardMax, leafKind);
            }
        }
        if (depth >= maxDepth - 1)
        {
            int cards = depth == maxDepth ? 6 : 4;
            for (int k = 0; k < cards; k++)
            {
                float t = Mathf.Lerp(0.3f, 1f, (k + R(rng)) / cards);
                Vector3 s = Along(pts, t) + RandDir(rng) * 0.15f;
                AddCard(m, rng, s, Tangent(pts, t), Vector3.zero, Range(rng, cardMin, cardMax), 0.55f);
            }
        }
    }

    static void AddBranch(Model m, Vector3[] pts, float[] radii, int depth)
    {
        var b = new Branch { depth = depth };
        b.pts.AddRange(pts); b.radii.AddRange(radii);
        m.branches.Add(b);
    }

    // A leaf spray card: grows out of the twig at pos along dir, turned outwards; side = zero picks a random one.
    static void AddCard(Model m, System.Random rng, Vector3 pos, Vector3 dir, Vector3 side, float size, float randomness)
    {
        var up = (dir + RandDir(rng) * randomness + Vector3.up * 0.15f).normalized;
        if (side == Vector3.zero) side = Vector3.Cross(up, RandDir(rng)).normalized;
        side = (side - up * Vector3.Dot(side, up)).normalized;
        if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(up, Vector3.right).normalized;
        m.cards.Add(new Card { pos = pos, up = up, side = side, size = size, cell = rng.Next(4), tint = LeafTint(rng) });
    }

    static Color LeafTint(System.Random rng)
    {
        float k = Range(rng, 0.85f, 1.08f), y = Range(rng, -0.04f, 0.08f);
        return new Color(k + y, k + y * 0.4f, k * 0.95f, 1f);
    }

    static Vector3 Along(List<Vector3> pts, float t)
    {
        float f = Mathf.Clamp01(t) * (pts.Count - 1);
        int i = Mathf.Min(pts.Count - 2, Mathf.FloorToInt(f));
        return Vector3.Lerp(pts[i], pts[i + 1], f - i);
    }

    static Vector3 Tangent(List<Vector3> pts, float t)
    {
        float f = Mathf.Clamp01(t) * (pts.Count - 1);
        int i = Mathf.Min(pts.Count - 2, Mathf.FloorToInt(f));
        return (pts[i + 1] - pts[i]).normalized;
    }

    static Vector3 PointAt(Branch b, float t, out Vector3 tangent) { tangent = Tangent(b.pts, t); return Along(b.pts, t); }

    static float RadiusAt(Branch b, float t)
    {
        float f = Mathf.Clamp01(t) * (b.radii.Count - 1);
        int i = Mathf.Min(b.radii.Count - 2, Mathf.FloorToInt(f));
        return Mathf.Lerp(b.radii[i], b.radii[i + 1], f - i);
    }

    // a stable random order for the cards: LODs keep every n-th
    static void Rank(Model m, System.Random rng)
    {
        var order = new List<int>();
        for (int i = 0; i < m.cards.Count; i++) order.Add(i);
        for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
        for (int i = 0; i < order.Count; i++) m.cards[order[i]].rank = i;
    }

    // ---- shrubs ------------------------------------------------------------------------------------------------

    /// <summary>LOD 0 and 1 of a shrub about 1.5–2.3 m tall.</summary>
    public static Mesh[] Bush(Shrub kind, int seed)
    {
        var rng = new System.Random(seed * 104729 + (int)kind * 17);
        var m = new Model();
        float w = kind == Shrub.Juniper ? Range(rng, 1.3f, 1.7f) : Range(rng, 1.9f, 2.6f);
        float h = kind == Shrub.Juniper ? Range(rng, 1.9f, 2.5f) : Range(rng, 1.3f, 1.8f);
        int stems = 6 + rng.Next(3);
        for (int i = 0; i < stems; i++)
        {
            var d = Quaternion.Euler(0f, i * 360f / stems + Range(rng, -20f, 20f), 0f) * (Quaternion.Euler(Range(rng, 15f, kind == Shrub.Juniper ? 30f : 55f), 0f, 0f) * Vector3.up);
            var a = new Vector3(Range(rng, -0.1f, 0.1f), -0.05f, Range(rng, -0.1f, 0.1f));
            var mid = a + d * h * 0.45f;
            var end = mid + (d + Vector3.up * 0.4f).normalized * h * 0.4f;
            AddBranch(m, new[] { a, mid, end }, new[] { 0.035f, 0.022f, 0.008f }, 1);
        }
        m.crownCentre = new Vector3(0f, h * (kind == Shrub.Juniper ? 0.5f : 0.45f), 0f);
        m.crownScale = new Vector3(w * 0.5f, h * 0.5f, w * 0.5f);
        int cards = kind == Shrub.Juniper ? 170 : 150;
        for (int i = 0; i < cards; i++)
        {
            var d = RandDir(rng);
            if (d.y < -0.25f) d.y = -d.y * 0.4f;
            float shell = Mathf.Sqrt(Range(rng, 0.15f, 1f));
            var scale = m.crownScale;
            if (kind == Shrub.Juniper) scale = new Vector3(scale.x * Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(d.y * 0.5f + 0.5f)), scale.y, scale.z * Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(d.y * 0.5f + 0.5f)));
            var pos = m.crownCentre + Vector3.Scale(d, scale) * shell;
            pos.y = Mathf.Max(0.12f, pos.y);
            var up = (d + Vector3.up * 0.35f).normalized;
            m.cards.Add(new Card { pos = pos - up * 0.25f, up = up, side = Vector3.Cross(up, RandDir(rng)).normalized, size = kind == Shrub.Juniper ? Range(rng, 0.75f, 1.05f) : Range(rng, 0.8f, 1.15f), cell = rng.Next(4), tint = LeafTint(rng) });
        }
        Rank(m, rng);
        m.barkTile = 0.3f;
        return new[] { Build(m, 0, "Shrub_" + kind + "_" + seed + "_LOD0"), Build(m, 1, "Shrub_" + kind + "_" + seed + "_LOD1") };
    }

    // ---- mesh building -----------------------------------------------------------------------------------------

    class Buffers
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<int>[] tris;
        public Buffers(int subs) { tris = new List<int>[subs]; for (int i = 0; i < subs; i++) tris[i] = new List<int>(); }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetColors(c);
            mesh.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    static Mesh Build(Model m, int lod, string name)
    {
        var b = new Buffers(2);
        foreach (var br in m.branches)
        {
            int maxDepth = lod == 0 ? 9 : lod == 1 ? 1 : 0;
            if (br.depth > maxDepth) continue;
            int sides = br.depth == 0 ? (lod == 0 ? 14 : lod == 1 ? 9 : 6) : br.depth == 1 ? (lod == 0 ? 8 : 5) : br.depth == 2 ? 5 : 4;
            Tube(b, br, sides, m.barkTile);
        }
        int keep = lod == 0 ? 1 : lod == 1 ? m.lod1Keep : m.lod1Keep * 2 + 1;
        float grow = lod == 0 ? 1f : Mathf.Sqrt(keep) * 1.02f;
        foreach (var card in m.cards)
        {
            if (card.rank % keep != 0) continue;
            AddQuad(b, m, card, card.size * grow);
        }
        return b.ToMesh(name);
    }

    // Tapering tube along the branch with rotation-minimising frames; bark UVs keep the texture's proportions.
    static void Tube(Buffers b, Branch br, int sides, float barkTile)
    {
        int rings = br.pts.Count;
        int start = b.v.Count;
        Vector3 prevT = (br.pts[1] - br.pts[0]).normalized;
        Vector3 normal = Vector3.Cross(prevT, Mathf.Abs(prevT.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        float circ = 2f * Mathf.PI * br.radii[0];
        float uTiles = Mathf.Max(1f, Mathf.Round(circ / barkTile));
        float vLen = 0f;
        for (int i = 0; i < rings; i++)
        {
            Vector3 t = i < rings - 1 ? (br.pts[i + 1] - br.pts[i]).normalized : prevT;
            if (i > 0)
            {
                Vector3 tAvg = (prevT + t).normalized;
                normal = (normal - tAvg * Vector3.Dot(normal, tAvg)).normalized; // parallel transport
                vLen += (br.pts[i] - br.pts[i - 1]).magnitude;
            }
            prevT = t;
            Vector3 binormal = Vector3.Cross(t, normal);
            float r = br.radii[i];
            float y = br.pts[i].y;
            float ao = br.depth == 0 ? Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(y / 2.5f)) : 0.92f;
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                Vector3 dir = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
                b.v.Add(br.pts[i] + dir * r);
                b.n.Add(dir);
                b.uv.Add(new Vector2(s / (float)sides * uTiles, vLen / (barkTile * 2f)));
                b.c.Add(new Color(ao, ao, ao, 1f));
            }
        }
        for (int i = 0; i < rings - 1; i++)
        for (int s = 0; s < sides; s++)
        {
            int a0 = start + i * (sides + 1) + s, a1 = a0 + 1, b0 = a0 + sides + 1, b1 = b0 + 1;
            b.tris[0].Add(a0); b.tris[0].Add(b0); b.tris[0].Add(a1);
            b.tris[0].Add(a1); b.tris[0].Add(b0); b.tris[0].Add(b1);
        }
    }

    // Leaf card: bottom edge centred on the twig, extending along up. Normal mostly out of the crown.
    static void AddQuad(Buffers b, Model m, Card card, float size)
    {
        int i0 = b.v.Count;
        Vector3 half = card.side * size * 0.5f, up = card.up * size;
        Vector3 basePos = card.pos - card.up * size * 0.08f;
        Vector3 centre = basePos + up * 0.5f;
        Vector3 rel = centre - m.crownCentre;
        Vector3 local = new Vector3(rel.x / Mathf.Max(0.1f, m.crownScale.x), rel.y / Mathf.Max(0.1f, m.crownScale.y), rel.z / Mathf.Max(0.1f, m.crownScale.z));
        Vector3 outward = rel.sqrMagnitude > 1e-4f ? rel.normalized : Vector3.up;
        Vector3 cardN = Vector3.Cross(card.side, card.up).normalized;
        if (Vector3.Dot(cardN, outward) < 0f) cardN = -cardN;
        Vector3 nrm = Vector3.Lerp(cardN, outward, 0.75f).normalized;
        float depthIn = Mathf.Clamp01(local.magnitude);
        float ao = Mathf.Lerp(0.45f, 1f, Mathf.Pow(depthIn, 0.8f)) * Mathf.Lerp(0.85f, 1.08f, Mathf.Clamp01(local.y * 0.5f + 0.5f));
        var col = card.tint * ao; col.a = 1f;
        int cx = card.cell % 2, cy = card.cell / 2;
        float u0 = cx * 0.5f + 0.004f, u1 = cx * 0.5f + 0.496f, v0 = cy * 0.5f + 0.004f, v1 = cy * 0.5f + 0.496f;
        b.v.Add(basePos - half); b.uv.Add(new Vector2(u0, v0));
        b.v.Add(basePos + half); b.uv.Add(new Vector2(u1, v0));
        b.v.Add(basePos - half + up + card.up * 0f); b.uv.Add(new Vector2(u0, v1));
        b.v.Add(basePos + half + up); b.uv.Add(new Vector2(u1, v1));
        for (int k = 0; k < 4; k++) { b.n.Add(nrm); b.c.Add(col); }
        // slight fold along the middle for volume: lift the top corners towards the normal
        b.v[i0 + 2] += nrm * size * 0.08f; b.v[i0 + 3] += nrm * size * 0.08f;
        b.tris[1].Add(i0); b.tris[1].Add(i0 + 2); b.tris[1].Add(i0 + 1);
        b.tris[1].Add(i0 + 1); b.tris[1].Add(i0 + 2); b.tris[1].Add(i0 + 3);
    }

    // ---- flowers -----------------------------------------------------------------------------------------------

    /// <summary>A wild flower about 0.4–0.55 m tall: 0 aster (purple, branched), 1 daisy, 2 poppy.
    /// Submeshes: 0 stem and leaves (FlowerLeaf texture), 1 heads (FlowerAtlas), 2 centres (vertex colour).</summary>
    public static Mesh Flower(int kind, int seed)
    {
        var rng = new System.Random(seed * 31 + kind * 1013);
        var b = new Buffers(3);
        // a small clump: several stems from one root
        int stems = kind == 2 ? 2 : 3;
        for (int i = 0; i < stems; i++)
        {
            var off = i == 0 ? Vector3.zero : Quaternion.Euler(0f, R(rng) * 360f, 0f) * Vector3.forward * Range(rng, 0.03f, 0.07f);
            FlowerStem(b, kind, rng, off, i == 0 ? 1f : Range(rng, 0.75f, 0.95f), i == 0);
        }
        return b.ToMesh("Flower_" + kind + "_" + seed);
    }

    static void FlowerStem(Buffers b, int kind, System.Random rng, Vector3 offset, float heightScale, bool leavesAtBase)
    {
        int seed = rng.Next(1000);
        float h = (kind == 2 ? Range(rng, 0.45f, 0.58f) : kind == 0 ? Range(rng, 0.38f, 0.5f) : Range(rng, 0.32f, 0.42f)) * heightScale;
        var lean = new Vector3(Range(rng, -0.06f, 0.06f), 0f, Range(rng, -0.06f, 0.06f));
        var stem = new List<Vector3>();
        for (int i = 0; i <= 5; i++) { float t = i / 5f; stem.Add(offset + new Vector3(0f, h * t, 0f) + lean * t * t + new Vector3(Mathf.Sin(t * 3f + seed), 0f, Mathf.Cos(t * 2.5f + seed)) * 0.012f * t); }
        FlowerTube(b, stem, 0.0045f, 0.003f);
        // basal leaves, arching outwards
        int leaves = leavesAtBase ? (kind == 2 ? 4 : 5) : 0;
        float az = R(rng) * 360f;
        for (int i = 0; i < leaves; i++)
        {
            var d = Quaternion.Euler(0f, az + i * 360f / leaves + Range(rng, -20f, 20f), 0f) * Vector3.forward;
            float len = Range(rng, 0.14f, 0.22f) * (kind == 1 ? 0.85f : 1f);
            Blade(b, offset + new Vector3(0f, 0.01f, 0f), d, len, kind == 2 ? 0.045f : 0.034f, Range(rng, 0.5f, 0.8f), rng);
        }
        // a couple of stem leaves
        for (int i = 0; i < 2; i++)
        {
            float t = Range(rng, 0.25f, 0.55f);
            var p = Along(stem, t);
            var d = Quaternion.Euler(0f, R(rng) * 360f, 0f) * Vector3.forward;
            Blade(b, p, d, Range(rng, 0.08f, 0.12f), 0.024f, 0.9f, rng);
        }
        var top = stem[stem.Count - 1];
        if (kind == 0)
        {
            // aster: three heads on short branches
            Head(b, top, 0.046f, 0, 0.15f, rng, new Color(0.95f, 0.75f, 0.25f));
            for (int i = 0; i < 2; i++)
            {
                var s = Along(stem, Range(rng, 0.7f, 0.85f));
                var d = (Quaternion.Euler(0f, az + 90f + i * 160f, 0f) * Vector3.forward + Vector3.up * 1.4f).normalized;
                var e = s + d * Range(rng, 0.07f, 0.11f);
                FlowerTube(b, new List<Vector3> { s, (s + e) * 0.5f + Vector3.up * 0.01f, e }, 0.003f, 0.0022f);
                Head(b, e, 0.038f, 0, 0.15f, rng, new Color(0.95f, 0.75f, 0.25f));
            }
        }
        else if (kind == 1) Head(b, top, 0.05f, 1, 0.12f, rng, new Color(0.98f, 0.78f, 0.15f));
        else Head(b, top, 0.064f, 2, 0.55f, rng, new Color(0.25f, 0.3f, 0.2f));
    }

    static void FlowerTube(Buffers b, List<Vector3> pts, float r0, float r1)
    {
        var br = new Branch { depth = 3 };
        br.pts.AddRange(pts);
        for (int i = 0; i < pts.Count; i++) br.radii.Add(Mathf.Lerp(r0, r1, i / (float)(pts.Count - 1)));
        int start = b.v.Count, before = b.tris[0].Count;
        Tube(b, br, 4, 1f);
        // stems sample the opaque midrib of the leaf texture, darker at the bottom
        for (int i = start; i < b.v.Count; i++) { b.uv[i] = new Vector2(0.5f, 0.5f); float k = Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(b.v[i].y / 0.3f)); b.c[i] = new Color(k, k, k, 1f); }
    }

    // An arching leaf made of two quads (rising, then drooping).
    static void Blade(Buffers b, Vector3 basePos, Vector3 dir, float len, float width, float rise, System.Random rng)
    {
        var side = Vector3.Cross(Vector3.up, dir).normalized * width * 0.5f;
        var mid = basePos + dir * len * 0.5f + Vector3.up * len * rise * 0.5f;
        var tip = basePos + dir * len + Vector3.up * len * (rise * 0.35f);
        var n = Vector3.Cross(dir, side).normalized; if (n.y < 0f) n = -n;
        int i0 = b.v.Count;
        Vector3[] pts = { basePos - side * 0.5f, basePos + side * 0.5f, mid - side, mid + side, tip - side * 0.15f, tip + side * 0.15f };
        float[] vs = { 0f, 0f, 0.5f, 0.5f, 1f, 1f };
        for (int k = 0; k < 6; k++)
        {
            b.v.Add(pts[k]); b.n.Add((n + Vector3.up * 0.5f).normalized);
            b.uv.Add(new Vector2(k % 2 == 0 ? 0.1f : 0.9f, vs[k] * 0.96f + 0.02f));
            float g = Mathf.Lerp(0.75f, 1.05f, vs[k]); b.c.Add(new Color(g, g, g, 1f));
        }
        int[] t = { 0, 2, 1, 1, 2, 3, 2, 4, 3, 3, 4, 5 };
        foreach (int k in t) b.tris[0].Add(i0 + k);
    }

    // Flower head: a cupped disc textured with the atlas cell, tilted a little, plus a domed centre.
    static void Head(Buffers b, Vector3 at, float radius, int cell, float cup, System.Random rng, Color centre)
    {
        var tilt = Quaternion.Euler(Range(rng, 8f, 30f), R(rng) * 360f, 0f);
        Vector3 up = tilt * Vector3.up;
        var rot = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, R(rng) * 360f, 0f);
        int cx = cell % 2, cy = cell / 2;
        Vector2 uvC = new Vector2(cx * 0.5f + 0.25f, cy * 0.5f + 0.25f);
        const int Seg = 14;
        int i0 = b.v.Count;
        b.v.Add(at + up * 0.004f); b.n.Add(up); b.uv.Add(uvC); b.c.Add(Color.white);
        for (int ring = 1; ring <= 2; ring++)
        {
            float rr = radius * ring / 2f;
            float lift = cup * radius * (ring / 2f) * (ring / 2f);
            for (int s = 0; s < Seg; s++)
            {
                float a = s / (float)Seg * Mathf.PI * 2f;
                var local = new Vector3(Mathf.Cos(a) * rr, lift, Mathf.Sin(a) * rr);
                b.v.Add(at + rot * local);
                b.n.Add((up * 1.5f + rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.3f).normalized);
                b.uv.Add(uvC + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.24f * ring / 2f);
                b.c.Add(Color.white);
            }
        }
        for (int s = 0; s < Seg; s++)
        {
            int a = i0 + 1 + s, c = i0 + 1 + (s + 1) % Seg;
            b.tris[1].Add(i0); b.tris[1].Add(c); b.tris[1].Add(a);
            int o0 = a + Seg, o1 = c + Seg;
            b.tris[1].Add(a); b.tris[1].Add(c); b.tris[1].Add(o0);
            b.tris[1].Add(c); b.tris[1].Add(o1); b.tris[1].Add(o0);
        }
        // domed centre
        float cr = radius * (cell == 2 ? 0.22f : 0.2f);
        int c0 = b.v.Count;
        b.v.Add(at + up * cr * 0.9f); b.n.Add(up); b.uv.Add(Vector2.zero); b.c.Add(centre);
        for (int s = 0; s < 8; s++)
        {
            float a = s / 8f * Mathf.PI * 2f;
            var d = rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            b.v.Add(at + d * cr + up * 0.002f); b.n.Add((d + up).normalized); b.uv.Add(Vector2.zero); b.c.Add(centre * 0.8f);
        }
        for (int s = 0; s < 8; s++) { b.tris[2].Add(c0); b.tris[2].Add(c0 + 1 + (s + 1) % 8); b.tris[2].Add(c0 + 1 + s); }
    }
}

/// <summary>
/// Builds and caches the realistic plant meshes (two variants of each tree species and shrub kind, with LODs)
/// and their <c>Custom/WindPlant</c> materials (bark, alpha-cutout leaves, flower heads) once per session.
/// </summary>
public static class NatureAssets
{
    public const int TreeVariants = 6;    // oak ×2, pine ×2, birch ×2
    public const int ShrubVariants = 6;   // leafy ×2, blossom ×2, juniper ×2
    public static Mesh[][] Trees;         // [variant][lod 0..2]
    public static Material[] TreeBark, TreeLeaves; // per variant
    public static Mesh[][] Shrubs;        // [variant][lod 0..1]
    public static Material[] ShrubBark, ShrubLeaves;
    public static Mesh[] Flowers;         // aster, daisy, poppy
    public static Material FlowerStem, FlowerHead, FlowerCentre;
    static bool built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { built = false; }

    public static NatureMeshes.Species SpeciesOf(int variant) => (NatureMeshes.Species)(variant / 2);

    public static void Ensure()
    {
        if (built) return;
        built = true;
        var shader = Shader.Find("Custom/WindPlant");
        Material Mat(Texture tex, Color col, float bend, float wind, float cutoff, float translucency, float smooth)
        {
            var m = new Material(shader) { enableInstancing = true };
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", col);
            m.SetFloat("_BendHeight", bend); m.SetFloat("_WindStrength", wind);
            m.SetFloat("_Cutoff", cutoff); m.SetFloat("_Translucency", translucency); m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_BackfaceNormal", 0f);
            m.SetFloat("_Lite", 1f); // cheap foliage lighting (thousands of overlapping cards)
            return m;
        }
        var bark = NatureTextures.Bark(false);
        var birchBark = NatureTextures.Bark(true);

        Trees = new Mesh[TreeVariants][];
        TreeBark = new Material[TreeVariants]; TreeLeaves = new Material[TreeVariants];
        var oakBark = Mat(bark, Color.white, 16f, 0.02f, 0f, 0f, 0.05f);
        var pineBark = Mat(bark, new Color(0.9f, 0.82f, 0.78f), 21f, 0.015f, 0f, 0f, 0.05f);
        var birchBarkMat = Mat(birchBark, Color.white, 16f, 0.03f, 0f, 0f, 0.1f);
        var oakLeaves = Mat(NatureTextures.LeafAtlas(NatureTextures.Leaf.Broad), Color.white, 16f, 0.035f, 0.5f, 0.38f, 0.18f);
        var pineLeaves = Mat(NatureTextures.LeafAtlas(NatureTextures.Leaf.Needle), Color.white, 21f, 0.025f, 0.5f, 0.2f, 0.12f);
        var birchLeaves = Mat(NatureTextures.LeafAtlas(NatureTextures.Leaf.Birch), Color.white, 16f, 0.05f, 0.5f, 0.45f, 0.2f);
        for (int v = 0; v < TreeVariants; v++)
        {
            var sp = SpeciesOf(v);
            Trees[v] = NatureMeshes.Tree(sp, 11 + v * 37);
            TreeBark[v] = sp == NatureMeshes.Species.Oak ? oakBark : sp == NatureMeshes.Species.Pine ? pineBark : birchBarkMat;
            TreeLeaves[v] = sp == NatureMeshes.Species.Oak ? oakLeaves : sp == NatureMeshes.Species.Pine ? pineLeaves : birchLeaves;
        }

        Shrubs = new Mesh[ShrubVariants][];
        ShrubBark = new Material[ShrubVariants]; ShrubLeaves = new Material[ShrubVariants];
        var shrubBark = Mat(bark, new Color(0.8f, 0.75f, 0.7f), 2f, 0.05f, 0f, 0f, 0.05f);
        var leafy = Mat(NatureTextures.LeafAtlas(NatureTextures.Leaf.Bush), Color.white, 2f, 0.08f, 0.5f, 0.35f, 0.2f);
        var blossom = Mat(NatureTextures.LeafAtlas(NatureTextures.Leaf.Blossom), Color.white, 2f, 0.08f, 0.5f, 0.35f, 0.2f);
        var juniper = Mat(NatureTextures.LeafAtlas(NatureTextures.Leaf.Juniper), Color.white, 2.4f, 0.05f, 0.5f, 0.2f, 0.1f);
        for (int v = 0; v < ShrubVariants; v++)
        {
            var kind = (NatureMeshes.Shrub)(v / 2);
            Shrubs[v] = NatureMeshes.Bush(kind, 5 + v * 13);
            ShrubBark[v] = shrubBark;
            ShrubLeaves[v] = kind == NatureMeshes.Shrub.Leafy ? leafy : kind == NatureMeshes.Shrub.Blossom ? blossom : juniper;
        }

        Flowers = new[] { NatureMeshes.Flower(0, 3), NatureMeshes.Flower(1, 4), NatureMeshes.Flower(2, 5) };
        FlowerStem = Mat(NatureTextures.FlowerLeaf(), Color.white, 0.5f, 0.14f, 0.45f, 0.3f, 0.2f);
        FlowerHead = Mat(NatureTextures.FlowerAtlas(), Color.white, 0.5f, 0.14f, 0.45f, 0.45f, 0.3f);
        FlowerCentre = Mat(Texture2D.whiteTexture, Color.white, 0.5f, 0.14f, 0f, 0.1f, 0.3f);
    }
}

/// <summary>
/// Instanced draw lists for the realistic plants, sorted by variant and distance bucket (each bucket has its own
/// LOD and shadow setting). Fill with <see cref="Add"/>, then <see cref="Draw"/> every frame.
/// </summary>
public class PlantBatch
{
    readonly List<Matrix4x4>[,] lists;
    readonly int[] bucketLod;
    readonly bool[] bucketShadow;
    public int Count { get; private set; }

    public PlantBatch(int variants, int[] bucketLod, bool[] bucketShadow)
    {
        this.bucketLod = bucketLod; this.bucketShadow = bucketShadow;
        lists = new List<Matrix4x4>[variants, bucketLod.Length];
        for (int v = 0; v < variants; v++) for (int b = 0; b < bucketLod.Length; b++) lists[v, b] = new List<Matrix4x4>();
    }

    public void Clear()
    {
        foreach (var l in lists) l.Clear();
        Count = 0;
    }

    public void Add(int variant, int bucket, Matrix4x4 m) { lists[variant, bucket].Add(m); Count++; }

    public void Draw(Mesh[][] meshes, Material[] bark, Material[] leaves, Bounds bounds)
    {
        for (int v = 0; v < lists.GetLength(0); v++)
        for (int b = 0; b < bucketLod.Length; b++)
        {
            var list = lists[v, b];
            if (list.Count == 0) continue;
            var mesh = meshes[v][Mathf.Min(bucketLod[b], meshes[v].Length - 1)];
            DrawList(mesh, 0, bark[v], list, bucketShadow[b], bounds);
            DrawList(mesh, 1, leaves[v], list, bucketShadow[b], bounds);
        }
    }

    static void DrawList(Mesh mesh, int sub, Material mat, List<Matrix4x4> list, bool shadows, Bounds bounds)
    {
        if (mesh == null || mat == null || sub >= mesh.subMeshCount) return;
        var rp = new UnityEngine.RenderParams(mat)
        {
            worldBounds = bounds,
            shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off,
            receiveShadows = true,
        };
        for (int start = 0; start < list.Count; start += 1023)
            Graphics.RenderMeshInstanced(rp, mesh, sub, list, Mathf.Min(1023, list.Count - start), start);
    }

    /// <summary>Distance buckets for trees (world units): LOD0 with shadows, LOD1 with shadows, LOD1, LOD2.</summary>
    public static int TreeBucket(float d) => d < 9f ? 0 : d < 24f ? 1 : d < 55f ? 2 : 3;
    public static PlantBatch ForTrees() => new PlantBatch(NatureAssets.TreeVariants, new[] { 0, 1, 1, 2 }, new[] { true, true, false, false });
    /// <summary>Shrubs: LOD0 with shadows close by, LOD1 further out (-1 = too far to draw).</summary>
    public static int ShrubBucket(float d) => d < 10f ? 0 : d < 22f ? 1 : d < 44f ? 2 : -1;
    public static PlantBatch ForShrubs() => new PlantBatch(NatureAssets.ShrubVariants, new[] { 0, 0, 1 }, new[] { true, false, false });
}
