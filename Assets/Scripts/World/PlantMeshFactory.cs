using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds plant meshes in code (units = metres, ground at y = 0): flowers of four kinds (daisy, tulip, star, bell)
/// with leaves, grass tufts, seedlings, rosette plants, leafy bushes, vines along a path, flat leaf layers and young
/// trees. Leaves have a folded midrib (a real crease, not a flat card) and a vertex-colour gradient (darker at the
/// base, lighter at the tip) that the <c>Custom/WindPlant</c> shader multiplies in; the same shader bends them in
/// the wind by height. Used by <see cref="VegetationSystem"/> at runtime and by the editor's MachineBuilder (saved
/// as mesh assets in Assets/Items/Meshes). Draw with a two-sided material.
/// </summary>
public static class PlantMeshFactory
{
    public enum FlowerKind { Star, Daisy, Tulip, Bell }

    class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<int>[] subs;
        public Builder(int submeshes) { subs = new List<int>[submeshes]; for (int i = 0; i < submeshes; i++) subs[i] = new List<int>(); }

        public int Add(Vector3 p, Vector3 normal, Vector2 t, float shade = 1f)
        { v.Add(p); n.Add(normal.normalized); uv.Add(t); c.Add(new Color(shade, shade, shade, 1f)); return v.Count - 1; }
        public void Tri(int sub, int a, int b, int d) { subs[sub].Add(a); subs[sub].Add(b); subs[sub].Add(d); }
        public int Add(Vector3 p, Vector3 normal, Vector2 t, Color col)
        { v.Add(p); n.Add(normal.normalized); uv.Add(t); c.Add(col); return v.Count - 1; }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name, subMeshCount = subs.Length };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c);
            for (int i = 0; i < subs.Length; i++) m.SetTriangles(subs[i], i);
            m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>
    /// A leaf / petal / blade from base to tip, curved (bend) along its length, folded along the midrib (fold &gt; 0
    /// lifts the middle). <paramref name="roundTip"/> 0 = pointed (leaf, blade), 1 = rounded (petal).
    /// Shade runs from <paramref name="baseShade"/> at the base to 1 at the tip.
    /// </summary>
    static void Leaf(Builder b, int sub, Vector3 basePos, Vector3 dir, Vector3 side, float length, float width, float bend,
                     Vector3 normalHint, float fold = 0.25f, float roundTip = 0f, int seg = 5, float baseShade = 0.75f, float twist = 0f)
    {
        dir.Normalize(); side.Normalize();
        Vector3 up = Vector3.Cross(dir, side).normalized;
        if (Vector3.Dot(up, normalHint) < 0f) up = -up;
        int prevL = -1, prevM = -1, prevR = -1;
        int baseIdx = b.Add(basePos, up + normalHint * 0.5f, new Vector2(0.5f, 0f), baseShade);
        for (int i = 1; i <= seg; i++)
        {
            float t = i / (float)seg;
            float shade = Mathf.Lerp(baseShade, 1.05f, t);
            // width profile: pointed (sin) or rounded-spatulate (petal)
            float pointed = Mathf.Sin(Mathf.PI * Mathf.Lerp(0.1f, 1f, t));
            float rounded = Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Lerp(0.05f, 1f, Mathf.Pow(t, 0.7f)))));
            float w = width * 0.5f * Mathf.Lerp(pointed, rounded, roundTip);
            Vector3 sd = Quaternion.AngleAxis(twist * t, dir) * side;
            Vector3 lu = Vector3.Cross(dir, sd).normalized; if (Vector3.Dot(lu, up) < 0f) lu = -lu;
            Vector3 c = basePos + dir * length * t - lu * bend * length * t * t;
            if (i == seg && roundTip < 0.5f)
            {
                int tip = b.Add(c, lu + normalHint * 0.5f, new Vector2(0.5f, 1f), shade);
                b.Tri(sub, prevL, tip, prevM); b.Tri(sub, prevM, tip, prevR);
                break;
            }
            Vector3 mid = c + lu * fold * w;          // the midrib stands a little above the edges
            Vector3 nl = (lu - sd * fold).normalized, nr = (lu + sd * fold).normalized;
            int l = b.Add(c - sd * w, nl + normalHint * 0.3f, new Vector2(0f, t), shade * 0.97f);
            int m = b.Add(mid, lu + normalHint * 0.3f, new Vector2(0.5f, t), shade);
            int r = b.Add(c + sd * w, nr + normalHint * 0.3f, new Vector2(1f, t), shade * 0.97f);
            if (i == 1) { b.Tri(sub, baseIdx, l, m); b.Tri(sub, baseIdx, m, r); }
            else { b.Tri(sub, prevL, l, m); b.Tri(sub, prevL, m, prevM); b.Tri(sub, prevM, m, r); b.Tri(sub, prevM, r, prevR); }
            prevL = l; prevM = m; prevR = r;
        }
    }

    // A tapered tube along a polyline (stems, trunks, branches).
    static void Tube(Builder b, int sub, Vector3[] path, float r0, float r1, int sides, float shade0 = 0.8f, float shade1 = 1f)
    {
        int prevStart = -1;
        Vector3 prevA = Vector3.zero;
        for (int i = 0; i < path.Length; i++)
        {
            float t = i / (float)(path.Length - 1);
            Vector3 dir = i < path.Length - 1 ? path[i + 1] - path[i] : path[i] - path[i - 1];
            dir.Normalize();
            Vector3 a = i == 0 ? Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.95f ? Vector3.up : Vector3.right).normalized
                               : Vector3.Cross(Vector3.Cross(dir, prevA), dir).normalized;
            if (a.sqrMagnitude < 0.5f) a = Vector3.Cross(dir, Vector3.right).normalized;
            prevA = a;
            Vector3 c = Vector3.Cross(dir, a);
            float r = Mathf.Lerp(r0, r1, t);
            int start = b.v.Count;
            for (int s = 0; s <= sides; s++)
            {
                float ang = s * Mathf.PI * 2f / sides;
                Vector3 off = a * Mathf.Cos(ang) + c * Mathf.Sin(ang);
                b.Add(path[i] + off * r, off, new Vector2(s / (float)sides, t * 3f), Mathf.Lerp(shade0, shade1, t));
            }
            if (prevStart >= 0)
                for (int s = 0; s < sides; s++)
                {
                    b.Tri(sub, prevStart + s, start + s, start + s + 1);
                    b.Tri(sub, prevStart + s, start + s + 1, prevStart + s + 1);
                }
            prevStart = start;
        }
    }

    static Vector3[] Curve(Vector3 from, Vector3 to, Vector3 bow, int steps)
    {
        var p = new Vector3[steps + 1];
        for (int i = 0; i <= steps; i++) { float t = i / (float)steps; p[i] = Vector3.Lerp(from, to, t) + bow * Mathf.Sin(t * Mathf.PI) + bow * t * t * 0.3f; }
        return p;
    }

    static void Dome(Builder b, int sub, Vector3 centre, Vector3 axis, float radius, float height, int ring = 10, float shade = 1f)
    {
        Vector3 a = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
        Vector3 c = Vector3.Cross(axis, a);
        int top = b.Add(centre + axis * height, axis, new Vector2(0.5f, 0.5f), shade);
        int mid0 = b.v.Count;
        for (int i = 0; i < ring; i++)
        {
            float ang = i * Mathf.PI * 2f / ring;
            Vector3 o = a * Mathf.Cos(ang) + c * Mathf.Sin(ang);
            b.Add(centre + o * radius * 0.75f + axis * height * 0.7f, o + axis * 1.2f, Vector2.zero, shade);
        }
        int rim0 = b.v.Count;
        for (int i = 0; i < ring; i++)
        {
            float ang = i * Mathf.PI * 2f / ring;
            Vector3 o = a * Mathf.Cos(ang) + c * Mathf.Sin(ang);
            b.Add(centre + o * radius, o + axis * 0.3f, Vector2.zero, shade * 0.85f);
        }
        for (int i = 0; i < ring; i++)
        {
            int i1 = (i + 1) % ring;
            b.Tri(sub, top, mid0 + i1, mid0 + i);
            b.Tri(sub, mid0 + i, mid0 + i1, rim0 + i1); b.Tri(sub, mid0 + i, rim0 + i1, rim0 + i);
        }
    }

    /// <summary>
    /// A flower about <paramref name="height"/> m tall: a gently curved stem with leaves (submesh 0), petals
    /// (submesh 1) and the centre (submesh 2). The older signature makes a star flower.
    /// </summary>
    public static Mesh Flower(int seed, int petals = 6, float height = 0.38f, float petalLength = 0.075f, float cup = 0.35f)
        => Flower(seed, FlowerKind.Star, height, petalLength, petals, cup);

    public static Mesh Flower(int seed, FlowerKind kind, float height, float petalLength, int petals = 0, float cup = -1f)
    {
        var rng = new System.Random(seed);
        float R() => (float)rng.NextDouble();
        var b = new Builder(3);
        Vector3 lean = new Vector3(R() - 0.5f, 0f, R() - 0.5f) * 0.14f;
        var path = new Vector3[7];
        for (int i = 0; i < 7; i++) { float t = i / 6f; path[i] = new Vector3(0f, height * t, 0f) + lean * t * t; }
        if (kind == FlowerKind.Bell) path[6] = path[5] + (path[5] - path[4]).normalized * height * 0.05f + lean.normalized * height * 0.08f; // nodding
        Tube(b, 0, path, 0.0055f, 0.0035f, 5, 0.7f, 1f);

        // leaves: a small basal rosette plus two along the stem
        int basal = kind == FlowerKind.Tulip ? 2 : 3;
        for (int l = 0; l < basal; l++)
        {
            float a = R() * 40f + l * 360f / basal;
            Vector3 out_ = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            float len = (kind == FlowerKind.Tulip ? 0.2f : 0.11f) * (0.8f + 0.4f * R()) * height / 0.4f;
            Leaf(b, 0, Vector3.zero, out_ + Vector3.up * (kind == FlowerKind.Tulip ? 1.6f : 0.6f), Vector3.Cross(Vector3.up, out_), len,
                 len * (kind == FlowerKind.Tulip ? 0.32f : 0.38f), 0.45f, Vector3.up, 0.3f, 0f, 5, 0.65f, 15f);
        }
        for (int l = 0; l < 2; l++)
        {
            float a = R() * 360f + l * 180f, y = height * (0.3f + 0.2f * l);
            Vector3 out_ = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            Vector3 basePos = new Vector3(0f, y, 0f) + lean * (y / height) * (y / height);
            Leaf(b, 0, basePos, out_ + Vector3.up * 0.8f, Vector3.Cross(Vector3.up, out_), 0.08f * height / 0.4f, 0.03f * height / 0.4f, 0.4f, Vector3.up, 0.3f, 0f, 4, 0.75f);
        }

        Vector3 head = path[6];
        Vector3 axis = (path[6] - path[5]).normalized;
        Vector3 ref_ = Vector3.Cross(axis, Mathf.Abs(axis.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
        float spin = R() * 360f;
        switch (kind)
        {
            case FlowerKind.Daisy:
            {
                int count = petals > 0 ? petals : 16;
                for (int p = 0; p < count; p++)
                {
                    Vector3 out_ = Quaternion.AngleAxis(spin + p * 360f / count + (R() - 0.5f) * 8f, axis) * ref_;
                    Vector3 dir = (out_ + axis * (cup >= 0f ? cup : 0.12f)).normalized;
                    Leaf(b, 1, head + axis * 0.004f, dir, Vector3.Cross(axis, out_), petalLength * (0.9f + 0.2f * R()), petalLength * 0.28f, -0.1f, axis, 0.1f, 1f, 4, 0.9f);
                }
                Dome(b, 2, head + axis * 0.004f, axis, petalLength * 0.38f, petalLength * 0.22f, 12);
                break;
            }
            case FlowerKind.Tulip:
            {
                int count = petals > 0 ? petals : 6;
                for (int p = 0; p < count; p++)
                {
                    Vector3 out_ = Quaternion.AngleAxis(spin + p * 360f / count, axis) * ref_;
                    float inner = p % 2 == 0 ? 1f : 0.85f;
                    Vector3 dir = (axis * 1.6f + out_ * 0.55f).normalized;
                    // cupped: bends inwards at the top (negative bend towards the axis)
                    Leaf(b, 1, head - axis * 0.004f + out_ * 0.006f * inner, dir, Vector3.Cross(axis, out_), petalLength * 1.5f * inner, petalLength * 0.95f, 0.35f, -out_, 0.45f, 1f, 6, 0.8f);
                }
                Dome(b, 2, head + axis * 0.01f, axis, petalLength * 0.18f, petalLength * 0.4f, 6);
                break;
            }
            case FlowerKind.Bell:
            {
                int count = petals > 0 ? petals : 5;
                Vector3 down = (axis + Vector3.down * 1.4f).normalized;
                for (int p = 0; p < count; p++)
                {
                    Vector3 out_ = Quaternion.AngleAxis(spin + p * 360f / count, down) * Vector3.Cross(down, Vector3.right).normalized;
                    Vector3 dir = (down * 1.5f + out_ * 0.6f).normalized;
                    Leaf(b, 1, head, dir, Vector3.Cross(down, out_), petalLength * 1.3f, petalLength * 0.85f, -0.35f, out_, 0.3f, 1f, 5, 0.8f);
                }
                Dome(b, 2, head, -down, petalLength * 0.2f, petalLength * 0.15f, 6);
                break;
            }
            default:
            {
                int count = petals > 0 ? petals : 6;
                float cp = cup >= 0f ? cup : 0.35f;
                for (int p = 0; p < count; p++)
                {
                    Vector3 out_ = Quaternion.AngleAxis(spin + p * 360f / count, axis) * ref_;
                    Vector3 dir = (out_ + axis * cp).normalized;
                    Leaf(b, 1, head + axis * 0.004f, dir, Vector3.Cross(axis, out_), petalLength, petalLength * 0.62f, -0.15f, axis, 0.2f, 0.7f, 5, 0.8f);
                }
                Dome(b, 2, head + axis * 0.004f, axis, petalLength * 0.3f, petalLength * 0.2f, 10);
                break;
            }
        }
        return b.Build("Flower_" + kind + "_" + seed);
    }

    /// <summary>A grass tuft: <paramref name="blades"/> curved, folded blades on a patch of the given radius (one submesh).</summary>
    public static Mesh Grass(int seed, int blades = 18, float radius = 0.12f, float minH = 0.18f, float maxH = 0.34f)
    {
        var rng = new System.Random(seed);
        float R() => (float)rng.NextDouble();
        var b = new Builder(1);
        for (int i = 0; i < blades; i++)
        {
            float a = R() * Mathf.PI * 2f, off = radius * Mathf.Pow(R(), 0.7f);
            Vector3 basePos = new Vector3(Mathf.Cos(a) * off, 0f, Mathf.Sin(a) * off);
            Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            float h = Mathf.Lerp(minH, maxH, Mathf.Pow(R(), 0.8f));
            float tone = 0.85f + 0.3f * R(); // some blades lighter / darker
            Leaf(b, 0, basePos, Vector3.up + outward * (0.12f + 0.35f * R()), Quaternion.Euler(0f, R() * 180f, 0f) * Vector3.right,
                 h, 0.014f + 0.01f * R(), 0.2f + 0.45f * R(), Vector3.up, 0.35f, 0f, 5, 0.45f * tone, (R() - 0.5f) * 60f);
            // tint the whole blade
            for (int k = b.c.Count - 1; k >= 0 && k >= b.c.Count - 14; k--) { var col = b.c[k]; col.r *= tone; col.g *= tone; col.b *= tone; b.c[k] = col; }
        }
        return b.Build("Grass_" + seed);
    }

    /// <summary>
    /// A soft meadow clump (in metres): many short, flat, tapering blades rooted over a small disc; inner blades stand
    /// taller and straighter, outer ones lean out and droop, so the clump is a low dome rather than a spiky fountain.
    /// Blades are dark at the root (ground shade) and light at the tip, a few are yellowish or bluish for variety.
    /// Cheap: <paramref name="seg"/> segments → 2·seg − 1 triangles per blade (two-sided via the shader).
    /// </summary>
    public static Mesh Meadow(int seed, int blades, float radius, float minH, float maxH, int seg)
    {
        var rng = new System.Random(seed);
        float R() => (float)rng.NextDouble();
        var b = new Builder(1);
        for (int i = 0; i < blades; i++)
        {
            float a = R() * Mathf.PI * 2f, k = Mathf.Sqrt(R());
            Vector3 basePos = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * k;
            float oa = a + (R() - 0.5f) * 0.9f;
            Vector3 outward = new Vector3(Mathf.Cos(oa), 0f, Mathf.Sin(oa));
            float h = Mathf.Lerp(minH, maxH, (1f - 0.5f * k) * (0.5f + 0.5f * R()));
            float lean = 0.12f + 0.65f * k + 0.2f * R();
            Vector3 dir = (Vector3.up + outward * lean).normalized;
            Vector3 side = Quaternion.AngleAxis((R() - 0.5f) * 50f, Vector3.up) * Vector3.Cross(Vector3.up, outward);
            side.Normalize();
            float width = (0.02f + 0.016f * R()) * Mathf.Lerp(1f, 0.75f, k);
            float droop = (0.1f + 0.4f * R()) * (0.4f + k);
            float tone = 0.82f + 0.3f * R();
            float pick = R();
            Color tint = pick < 0.1f ? new Color(1.2f, 1.02f, 0.62f) : pick < 0.3f ? new Color(0.88f, 1f, 0.9f) : Color.white;
            Vector3 nrm = (Vector3.up + outward * 0.35f).normalized;
            int prevL = -1, prevR = -1;
            for (int sIdx = 0; sIdx <= seg; sIdx++)
            {
                float t = sIdx / (float)seg;
                Vector3 p = basePos + dir * h * t + (outward * 0.6f - Vector3.up) * droop * h * t * t;
                float w = width * 0.5f * Mathf.Pow(1f - t, 0.8f);
                float shade = Mathf.Lerp(0.36f, 1f, Mathf.Pow(t, 0.75f)) * tone;
                Color col = new Color(tint.r * shade, tint.g * shade, tint.b * shade, 1f);
                if (sIdx == seg)
                {
                    int tip = b.Add(p, nrm, new Vector2(0.5f, 1f), col);
                    b.Tri(0, prevL, tip, prevR);
                    break;
                }
                int l = b.Add(p - side * w, nrm, new Vector2(0f, t), col);
                int r = b.Add(p + side * w, nrm, new Vector2(1f, t), col);
                if (sIdx > 0) { b.Tri(0, prevL, l, r); b.Tri(0, prevL, r, prevR); }
                prevL = l; prevR = r;
            }
        }
        return b.Build("Meadow_" + seed);
    }

    /// <summary>A seedling: a curved stem with two round seed leaves and two small true leaves (one submesh).</summary>
    public static Mesh Seedling(int seed, float height = 0.12f)
    {
        var rng = new System.Random(seed);
        float R() => (float)rng.NextDouble();
        var b = new Builder(1);
        Vector3 lean = new Vector3(R() - 0.5f, 0f, R() - 0.5f) * 0.04f;
        Vector3 top = new Vector3(0f, height, 0f) + lean;
        Tube(b, 0, new[] { Vector3.zero, new Vector3(0f, height * 0.35f, 0f) + lean * 0.2f, new Vector3(0f, height * 0.7f, 0f) + lean * 0.6f, top }, 0.0035f, 0.0028f, 5, 0.75f, 1f);
        float a = R() * 360f;
        for (int i = 0; i < 2; i++)
        {
            Vector3 out_ = Quaternion.Euler(0f, a + i * 180f, 0f) * Vector3.forward;
            Leaf(b, 0, top, out_ + Vector3.up * 0.3f, Vector3.Cross(Vector3.up, out_), 0.045f, 0.035f, 0.12f, Vector3.up, 0.2f, 1f, 4, 0.85f);
        }
        for (int i = 0; i < 2; i++)
        {
            Vector3 out_ = Quaternion.Euler(0f, a + 90f + i * 180f, 0f) * Vector3.forward;
            Leaf(b, 0, top + Vector3.up * 0.004f, Vector3.up * 1.2f + out_ * 0.5f, Vector3.Cross(Vector3.up, out_), 0.04f, 0.022f, 0.1f, Vector3.up, 0.35f, 0f, 4, 0.8f);
        }
        return b.Build("Seedling_" + seed);
    }

    /// <summary>A rosette plant (lettuce / hosta like): <paramref name="leaves"/> broad folded leaves arching out from the centre.</summary>
    public static Mesh Rosette(int seed, float size = 0.25f, int leaves = 9)
    {
        var rng = new System.Random(seed);
        float R() => (float)rng.NextDouble();
        var b = new Builder(1);
        for (int i = 0; i < leaves; i++)
        {
            float a = i * 137.5f + R() * 10f;
            float k = 1f - i / (float)leaves * 0.45f; // inner leaves smaller and more upright
            Vector3 out_ = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            Leaf(b, 0, out_ * 0.01f, out_ + Vector3.up * (0.6f + (1f - k) * 1.6f), Vector3.Cross(Vector3.up, out_), size * k, size * 0.45f * k,
                 0.55f, Vector3.up, 0.35f, 0.6f, 6, 0.7f, (R() - 0.5f) * 20f);
        }
        return b.Build("Rosette_" + seed);
    }

    // Leaves spread over an ellipsoid (centre c, radii r), facing outwards.
    static void LeafCloud(Builder b, int sub, System.Random rng, Vector3 c, Vector3 r, int count, float leafSize)
    {
        for (int i = 0; i < count; i++)
        {
            float k = (i + 0.5f) / count;
            float phi = Mathf.Acos(1f - 2f * k), theta = Mathf.PI * (1f + Mathf.Sqrt(5f)) * i;
            Vector3 dir = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
            if (dir.y < -0.65f) continue; // no leaves on the underside
            float depth = 0.65f + 0.35f * (float)rng.NextDouble();
            Vector3 p = c + Vector3.Scale(dir, r) * depth;
            Vector3 jitter = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f);
            Vector3 leafDir = (dir + jitter * 0.9f + Vector3.down * 0.25f).normalized;
            Vector3 side = Vector3.Cross(leafDir, dir + jitter).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            float s = leafSize * (0.75f + 0.5f * (float)rng.NextDouble());
            // leaves deep inside the crown are in shade
            float shade = Mathf.Lerp(0.6f, 0.95f, depth) * Mathf.Lerp(0.85f, 1.05f, (dir.y + 1f) * 0.5f);
            Leaf(b, sub, p - leafDir * s * 0.3f, leafDir, side, s, s * 0.58f, 0.18f, dir, 0.25f, 0.2f, 4, shade * 0.85f);
        }
    }

    /// <summary>A leafy bush (one submesh): leaves over an ellipsoid of <paramref name="size"/>, base at y = 0.</summary>
    public static Mesh Bush(int seed, Vector3 size, int leaves = 120, float leafSize = 0.11f)
    {
        var rng = new System.Random(seed);
        var b = new Builder(1);
        LeafCloud(b, 0, rng, new Vector3(0f, size.y * 0.5f, 0f), size * 0.5f, leaves, leafSize);
        // a second, smaller inner layer fills the gaps
        LeafCloud(b, 0, rng, new Vector3(0f, size.y * 0.45f, 0f), size * 0.32f, leaves / 2, leafSize * 0.9f);
        return b.Build("Bush_" + seed);
    }

    /// <summary>Leaves along a path (a vine climbing an arch): small leaves alternating on both sides (one submesh).</summary>
    public static Mesh Vine(int seed, Vector3[] path, float leafSize = 0.06f, float spacing = 0.07f)
    {
        var rng = new System.Random(seed);
        var b = new Builder(1);
        Tube(b, 0, path, 0.006f, 0.004f, 4, 0.7f, 0.9f);
        float carry = 0f; int k = 0;
        for (int i = 1; i < path.Length; i++)
        {
            Vector3 seg = path[i] - path[i - 1];
            float len = seg.magnitude; Vector3 dir = seg / Mathf.Max(1e-5f, len);
            for (carry += len; carry >= spacing; carry -= spacing, k++)
            {
                Vector3 p = path[i] - dir * (carry - spacing);
                Vector3 side = Vector3.Cross(dir, Vector3.up); if (side.sqrMagnitude < 0.01f) side = Vector3.right;
                side.Normalize();
                Vector3 leafDir = (side * (k % 2 == 0 ? 1f : -1f) + dir * 0.4f + Vector3.down * 0.4f + new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * 0.5f).normalized;
                float s = leafSize * (0.7f + 0.6f * (float)rng.NextDouble());
                Leaf(b, 0, p, leafDir, Vector3.Cross(leafDir, Vector3.up).sqrMagnitude > 0.01f ? Vector3.Cross(leafDir, Vector3.up) : Vector3.right, s, s * 0.7f, 0.15f, Vector3.up, 0.25f, 0.4f, 4, 0.75f);
            }
        }
        return b.Build("Vine_" + seed);
    }

    /// <summary>Leaves lying almost flat on a tray (one submesh), centred at the origin, <paramref name="width"/> × <paramref name="depth"/>.</summary>
    public static Mesh LeafLayer(int seed, float width, float depth, int leaves = 40, float leafSize = 0.09f)
    {
        var rng = new System.Random(seed);
        var b = new Builder(1);
        for (int i = 0; i < leaves; i++)
        {
            Vector3 p = new Vector3(((float)rng.NextDouble() - 0.5f) * width, 0.005f + 0.025f * (float)rng.NextDouble(), ((float)rng.NextDouble() - 0.5f) * depth);
            float a = (float)rng.NextDouble() * 360f;
            Vector3 dir = Quaternion.Euler(-8f - 14f * (float)rng.NextDouble(), a, 0f) * Vector3.forward;
            float s = leafSize * (0.7f + 0.6f * (float)rng.NextDouble());
            // broad, heart-ish mulberry leaves
            Leaf(b, 0, p - dir * s * 0.5f, dir, Quaternion.Euler(0f, a, 0f) * Vector3.right, s, s * 0.8f, -0.05f, Vector3.up, 0.3f, 0.45f, 5, 0.8f);
        }
        return b.Build("LeafLayer_" + seed);
    }

    /// <summary>
    /// A young tree about <paramref name="height"/> m tall: a curved, tapering trunk with branches and twigs
    /// (submesh 0, bark) and a full crown of leaf clusters (submesh 1).
    /// </summary>
    public static Mesh Tree(int seed, float height = 5f)
    {
        var rng = new System.Random(seed);
        float R() => (float)rng.NextDouble();
        float s = height / 5f;
        var b = new Builder(2);
        float trunkTop = height * 0.5f;
        Vector3 lean = new Vector3(R() - 0.5f, 0f, R() - 0.5f) * 0.45f * s;
        var trunk = new Vector3[8];
        for (int i = 0; i < 8; i++) { float t = i / 7f; trunk[i] = new Vector3(0f, trunkTop * t, 0f) + lean * t * t + new Vector3(Mathf.Sin(t * 5f) * 0.04f, 0f, Mathf.Cos(t * 4f) * 0.03f) * s; }
        Tube(b, 0, trunk, 0.15f * s, 0.075f * s, 9, 0.75f, 1f);
        // root flare: a few roots spreading into the ground
        for (int r = 0; r < 5; r++)
        {
            Vector3 d = Quaternion.Euler(0f, r * 72f + R() * 30f, 0f) * Vector3.forward;
            Tube(b, 0, new[] { new Vector3(0f, 0.35f * s, 0f), d * 0.18f * s + Vector3.up * 0.08f * s, d * 0.42f * s - Vector3.up * 0.06f * s }, 0.08f * s, 0.02f * s, 5, 0.7f, 0.8f);
        }
        Vector3 top = trunk[7];
        LeafCloud(b, 1, rng, top + new Vector3(0f, height * 0.22f, 0f), new Vector3(1.35f, 1.1f, 1.35f) * s, 220, 0.36f * s);
        float a0 = R() * 360f;
        int branches = 5;
        for (int i = 0; i < branches; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, a0 + i * 360f / branches + R() * 25f, 0f) * Vector3.forward;
            Vector3 start = Vector3.Lerp(trunk[4], trunk[7], R());
            Vector3 end = start + (dir * (0.9f + 0.5f * R()) + Vector3.up * (0.7f + 0.6f * R())) * s;
            var path = Curve(start, end, Vector3.up * 0.12f * s, 4);
            Tube(b, 0, path, 0.055f * s, 0.02f * s, 6, 0.8f, 1f);
            // twigs
            for (int t = 0; t < 2; t++)
            {
                Vector3 ts = Vector3.Lerp(start, end, 0.5f + 0.3f * t);
                Vector3 te = ts + (Quaternion.Euler(0f, (t == 0 ? 50f : -50f), 0f) * dir * 0.4f + Vector3.up * 0.35f) * s;
                Tube(b, 0, new[] { ts, te }, 0.02f * s, 0.008f * s, 4, 0.85f, 1f);
                LeafCloud(b, 1, rng, te + Vector3.up * 0.1f * s, new Vector3(0.45f, 0.38f, 0.45f) * s, 26, 0.3f * s);
            }
            LeafCloud(b, 1, rng, end + Vector3.up * 0.22f * s, new Vector3(0.8f, 0.65f, 0.8f) * s, 60, 0.34f * s);
        }
        return b.Build("Tree_" + seed);
    }
}
