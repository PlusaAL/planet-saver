using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hard-surface meshes built in code (units = metres), used by the editor's MachineBuilder instead of Unity's
/// plain primitives: lathe shapes (pots, dishes, funnels, lamp shades), boxes with rounded edges (planks, cases,
/// panels), bent pipes, rings, a gabled roof and a furrowed soil bed. All have smooth normals and UVs in metres,
/// so tiling textures (wood, soil, terracotta, metal) keep the same scale on every part.
/// </summary>
public static class ShapeFactory
{
    class B
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();
        public int Add(Vector3 p, Vector3 normal, Vector2 tex) { v.Add(p); n.Add(normal.normalized); uv.Add(tex); return v.Count - 1; }
        public void Quad(int a, int b, int c, int d) { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
        public Mesh Build(string name, bool recalcNormals = false)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            if (recalcNormals) m.RecalculateNormals();
            m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }
    }

    /// <summary>
    /// Revolves a profile of (radius, height) points around the Y axis. Points go from bottom to top; a profile that
    /// starts or ends at radius 0 closes the shape. <paramref name="sharp"/> lists profile indices where the surface
    /// creases (a lip, a rim) instead of being smoothed.
    /// </summary>
    public static Mesh Lathe(string name, Vector2[] profile, int segments = 32, params int[] sharp)
    {
        var b = new B();
        // arc length along the profile for V
        var len = new float[profile.Length];
        for (int i = 1; i < profile.Length; i++) len[i] = len[i - 1] + Vector2.Distance(profile[i], profile[i - 1]);
        var crease = new HashSet<int>(sharp);
        // each profile point gets one ring (two at a crease, with the normals of its two sides)
        var rings = new List<(Vector2 p, Vector2 nrm, float v)>();
        for (int i = 0; i < profile.Length; i++)
        {
            Vector2 prev = i > 0 ? profile[i] - profile[i - 1] : Vector2.zero;
            Vector2 next = i < profile.Length - 1 ? profile[i + 1] - profile[i] : Vector2.zero;
            Vector2 nPrev = prev.sqrMagnitude > 0f ? new Vector2(prev.y, -prev.x).normalized : Vector2.zero;
            Vector2 nNext = next.sqrMagnitude > 0f ? new Vector2(next.y, -next.x).normalized : Vector2.zero;
            if (crease.Contains(i) && i > 0 && i < profile.Length - 1)
            {
                rings.Add((profile[i], nPrev, len[i]));
                rings.Add((profile[i], nNext, len[i]));
            }
            else rings.Add((profile[i], (nPrev + nNext).sqrMagnitude > 0f ? (nPrev + nNext).normalized : Vector2.up, len[i]));
        }
        int stride = segments + 1;
        for (int r = 0; r < rings.Count; r++)
        {
            var (p, nrm, vv) = rings[r];
            for (int s = 0; s <= segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2f;
                float c = Mathf.Cos(a), si = Mathf.Sin(a);
                b.Add(new Vector3(c * p.x, p.y, si * p.x), new Vector3(c * nrm.x, nrm.y, si * nrm.x),
                      new Vector2(s / (float)segments * Mathf.PI * 2f * Mathf.Max(0.05f, p.x), vv));
            }
        }
        for (int r = 0; r < rings.Count - 1; r++)
        {
            if (rings[r].p == rings[r + 1].p) continue; // the two rings of a crease
            for (int s = 0; s < segments; s++)
            {
                int a0 = r * stride + s, a1 = a0 + 1, b0 = (r + 1) * stride + s, b1 = b0 + 1;
                b.Quad(a0, b0, b1, a1);
            }
        }
        var mesh = b.Build(name);
        FixWinding(mesh); // faces follow the profile normals whichever way the profile runs
        return mesh;
    }

    /// <summary>A box of <paramref name="size"/> centred on the origin with edges rounded by <paramref name="radius"/>.</summary>
    public static Mesh RoundedBox(string name, Vector3 size, float radius, int roundSegments = 3)
    {
        var b = new B();
        Vector3 half = size * 0.5f;
        radius = Mathf.Min(radius, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.98f);
        Vector3 inner = half - Vector3.one * radius;
        int rs = Mathf.Max(1, roundSegments);
        int n = rs * 2 + 1; // grid cells per face side: rs on each rounded edge, one across the flat middle
        Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (var f in normals)
        {
            Vector3 u = Mathf.Abs(f.y) > 0.5f ? Vector3.right : Vector3.up;
            Vector3 w = Vector3.Cross(f, u);
            float[] cu = Coords(Abs(u, half), Abs(u, inner), radius, rs), cw = Coords(Abs(w, half), Abs(w, inner), radius, rs);
            float hf = Abs(f, half);
            int start = b.v.Count;
            for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                Vector3 onCube = f * hf + u * cu[i] + w * cw[j];
                Vector3 clamped = new Vector3(Mathf.Clamp(onCube.x, -inner.x, inner.x), Mathf.Clamp(onCube.y, -inner.y, inner.y), Mathf.Clamp(onCube.z, -inner.z, inner.z));
                Vector3 dir = onCube - clamped;
                if (dir.sqrMagnitude < 1e-10f) dir = f;
                dir.Normalize();
                Vector3 p = clamped + dir * radius;
                b.Add(p, dir, new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, w))); // UVs in metres
            }
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = start + j * (n + 1) + i;
                b.Quad(a, a + n + 1, a + n + 2, a + 1);
            }
        }
        var mesh = b.Build(name);
        FixWinding(mesh);
        return mesh;
    }

    static float Abs(Vector3 axis, Vector3 v) => Mathf.Abs(Vector3.Dot(axis, v));

    // Positions along one axis of a face: rounded zone at each end (cosine spaced), one flat span between.
    static float[] Coords(float half, float inner, float radius, int rs)
    {
        var c = new float[rs * 2 + 2];
        for (int k = 0; k <= rs; k++)
        {
            float d = inner + radius * Mathf.Cos(k / (float)rs * Mathf.PI * 0.5f);
            c[k] = -d; c[c.Length - 1 - k] = d;
        }
        return c;
    }

    // Flips any triangle whose winding disagrees with its vertex normals (keeps the box builder simple).
    static void FixWinding(Mesh m)
    {
        var v = m.vertices; var nn = m.normals; var t = m.triangles;
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
            if (Vector3.Dot(fn, nn[t[i]] + nn[t[i + 1]] + nn[t[i + 2]]) < 0f) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
        }
        m.triangles = t;
        m.RecalculateTangents();
    }

    /// <summary>A round pipe along a path (with optional end caps).</summary>
    public static Mesh Pipe(string name, Vector3[] path, float radius, int sides = 12, bool caps = true, float endRadius = -1f)
    {
        var b = new B();
        if (endRadius < 0f) endRadius = radius;
        float along = 0f;
        Vector3 prevA = Vector3.zero;
        int prevStart = -1;
        for (int i = 0; i < path.Length; i++)
        {
            Vector3 dir = i == 0 ? path[1] - path[0] : i == path.Length - 1 ? path[i] - path[i - 1] : (path[i + 1] - path[i - 1]);
            dir.Normalize();
            // parallel transport of the frame keeps the pipe from twisting
            Vector3 a = i == 0 ? Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.95f ? Vector3.up : Vector3.right).normalized
                               : Vector3.Cross(Vector3.Cross(dir, prevA), dir).normalized;
            if (a.sqrMagnitude < 0.5f) a = Vector3.Cross(dir, Vector3.right).normalized;
            prevA = a;
            Vector3 c = Vector3.Cross(dir, a);
            if (i > 0) along += Vector3.Distance(path[i], path[i - 1]);
            float r = Mathf.Lerp(radius, endRadius, i / (float)(path.Length - 1));
            int start = b.v.Count;
            for (int s = 0; s <= sides; s++)
            {
                float ang = s * Mathf.PI * 2f / sides;
                Vector3 off = a * Mathf.Cos(ang) + c * Mathf.Sin(ang);
                b.Add(path[i] + off * r, off, new Vector2(s / (float)sides * Mathf.PI * 2f * r, along));
            }
            if (prevStart >= 0)
                for (int s = 0; s < sides; s++) b.Quad(prevStart + s, start + s, start + s + 1, prevStart + s + 1);
            prevStart = start;
        }
        if (caps)
        {
            Cap(b, path[0], (path[0] - path[1]).normalized, radius, sides);
            Cap(b, path[path.Length - 1], (path[path.Length - 1] - path[path.Length - 2]).normalized, endRadius, sides);
        }
        var mesh = b.Build(name);
        FixWinding(mesh);
        return mesh;
    }

    static void Cap(B b, Vector3 centre, Vector3 normal, float r, int sides)
    {
        Vector3 a = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
        Vector3 c = Vector3.Cross(normal, a);
        int mid = b.Add(centre, normal, new Vector2(0.5f, 0.5f));
        int first = b.v.Count;
        for (int s = 0; s <= sides; s++)
        {
            float ang = s * Mathf.PI * 2f / sides;
            b.Add(centre + (a * Mathf.Cos(ang) + c * Mathf.Sin(ang)) * r, normal, new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r));
        }
        for (int s = 0; s < sides; s++) { b.t.Add(mid); b.t.Add(first + s); b.t.Add(first + s + 1); }
    }

    /// <summary>Points on a circular arc (for bent pipes and arches): from <paramref name="from"/> over the top to <paramref name="to"/>.</summary>
    public static Vector3[] Arch(Vector3 from, Vector3 to, float height, int steps = 16)
    {
        var p = new Vector3[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            p[i] = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * height;
        }
        return p;
    }

    /// <summary>A ring (torus) lying flat: major radius <paramref name="r"/>, tube radius <paramref name="tube"/>.</summary>
    public static Mesh Ring(string name, float r, float tube, int segments = 40, int sides = 10)
    {
        var path = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++) { float a = i / (float)segments * Mathf.PI * 2f; path[i] = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); }
        return Pipe(name, path, tube, sides, false);
    }

    /// <summary>A gabled roof: <paramref name="size"/> x = width (slopes), z = depth, y = ridge height; thickness of the slabs.</summary>
    public static Mesh GableRoof(string name, Vector3 size, float thickness)
    {
        var b = new B();
        float hw = size.x * 0.5f, hd = size.z * 0.5f, h = size.y;
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 eave = new Vector3(side * hw, 0f, 0f), ridge = new Vector3(0f, h, 0f);
            Vector3 slope = (ridge - eave).normalized;
            Vector3 nrm = Vector3.Cross(slope, Vector3.forward * side).normalized;
            if (nrm.y < 0f) nrm = -nrm;
            Vector3 off = -nrm * thickness;
            // top
            int a = b.Add(eave + Vector3.back * hd, nrm, new Vector2(0, 0)); int c = b.Add(eave + Vector3.forward * hd, nrm, new Vector2(0, size.z));
            int d = b.Add(ridge + Vector3.forward * hd, nrm, new Vector2(hw * 1.2f, size.z)); int e = b.Add(ridge + Vector3.back * hd, nrm, new Vector2(hw * 1.2f, 0));
            b.Quad(a, c, d, e);
            // underside
            int a2 = b.Add(eave + off + Vector3.back * hd, -nrm, new Vector2(0, 0)); int c2 = b.Add(eave + off + Vector3.forward * hd, -nrm, new Vector2(0, size.z));
            int d2 = b.Add(ridge + off + Vector3.forward * hd, -nrm, new Vector2(hw, size.z)); int e2 = b.Add(ridge + off + Vector3.back * hd, -nrm, new Vector2(hw, 0));
            b.Quad(a2, e2, d2, c2);
            // eave edge
            int f1 = b.Add(eave + Vector3.back * hd, Vector3.right * side + Vector3.down, Vector2.zero); int f2 = b.Add(eave + Vector3.forward * hd, Vector3.right * side + Vector3.down, new Vector2(size.z, 0));
            int f3 = b.Add(eave + off + Vector3.forward * hd, Vector3.right * side + Vector3.down, new Vector2(size.z, thickness)); int f4 = b.Add(eave + off + Vector3.back * hd, Vector3.right * side + Vector3.down, new Vector2(0, thickness));
            b.Quad(f1, f4, f3, f2);
            // gable ends (front and back) of this slab
            for (int end = -1; end <= 1; end += 2)
            {
                Vector3 en = Vector3.forward * end;
                int g1 = b.Add(eave + en * hd, en, Vector2.zero); int g2 = b.Add(ridge + en * hd, en, new Vector2(0, h));
                int g3 = b.Add(ridge + off + en * hd, en, new Vector2(thickness, h)); int g4 = b.Add(eave + off + en * hd, en, new Vector2(thickness, 0));
                b.Quad(g1, g2, g3, g4);
            }
        }
        var mesh = b.Build(name);
        FixWinding(mesh);
        return mesh;
    }

    /// <summary>
    /// A soil bed <paramref name="width"/> × <paramref name="depth"/> with <paramref name="rows"/> raised furrows along x
    /// and a little lumpy noise; top surface only (sits inside a frame), base at y = 0.
    /// </summary>
    public static Mesh SoilBed(string name, float width, float depth, int rows, float mound, int seed, bool round = false)
    {
        var b = new B();
        var rng = new System.Random(seed);
        float ox = (float)rng.NextDouble() * 50f, oz = (float)rng.NextDouble() * 50f;
        int nx = Mathf.Max(8, Mathf.RoundToInt(width / 0.05f)), nz = Mathf.Max(8, Mathf.RoundToInt(depth / 0.05f));
        int start = b.v.Count;
        for (int j = 0; j <= nz; j++)
        for (int i = 0; i <= nx; i++)
        {
            float x = (i / (float)nx - 0.5f) * width, z = (j / (float)nz - 0.5f) * depth;
            if (round)
            {
                // squash the square grid into a disc of diameter = width
                float u = i / (float)nx * 2f - 1f, w = j / (float)nz * 2f - 1f;
                x = u * Mathf.Sqrt(1f - w * w * 0.5f) * width * 0.5f;
                z = w * Mathf.Sqrt(1f - u * u * 0.5f) * width * 0.5f;
            }
            float zr = depth > 0f ? (z / depth + 0.5f) : 0.5f;
            float furrow = rows > 0 ? Mathf.Pow(Mathf.Abs(Mathf.Sin(zr * rows * Mathf.PI)), 0.8f) : 0.5f;
            float lumps = (Mathf.PerlinNoise(ox + x * 9f, oz + z * 9f) - 0.5f) * 0.35f + (Mathf.PerlinNoise(ox + x * 31f, oz + z * 31f) - 0.5f) * 0.15f;
            float edge = round ? Mathf.Clamp01((width * 0.5f - new Vector2(x, z).magnitude) / 0.08f)
                               : Mathf.Clamp01(Mathf.Min(width * 0.5f - Mathf.Abs(x), depth * 0.5f - Mathf.Abs(z)) / 0.06f);
            float y = mound * (furrow * 0.8f + lumps) * edge;
            b.Add(new Vector3(x, y, z), Vector3.up, new Vector2(x, z));
        }
        for (int j = 0; j < nz; j++)
        for (int i = 0; i < nx; i++)
        {
            int a = start + j * (nx + 1) + i;
            b.Quad(a, a + nx + 1, a + nx + 2, a + 1);
        }
        var mesh = b.Build(name, recalcNormals: true);
        FixWinding(mesh);
        return mesh;
    }

    /// <summary>An ellipsoid (cocoons, larvae, stones, honey drops) with radii <paramref name="r"/>.</summary>
    public static Mesh Ellipsoid(string name, Vector3 r, int segments = 16, int rings = 10, float lumpiness = 0f, int seed = 0)
    {
        var b = new B();
        var rng = new System.Random(seed);
        float ox = (float)rng.NextDouble() * 100f;
        for (int j = 0; j <= rings; j++)
        {
            float phi = j / (float)rings * Mathf.PI;
            for (int i = 0; i <= segments; i++)
            {
                float th = i / (float)segments * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                float k = 1f + (lumpiness > 0f ? (Mathf.PerlinNoise(ox + d.x * 2f + d.y * 3f, d.z * 2f + 7f) - 0.5f) * lumpiness : 0f);
                Vector3 p = Vector3.Scale(d, r) * k;
                Vector3 nrm = new Vector3(d.x / r.x, d.y / r.y, d.z / r.z);
                b.Add(p, nrm, new Vector2(i / (float)segments * 2f, j / (float)rings));
            }
        }
        for (int j = 0; j < rings; j++)
        for (int i = 0; i < segments; i++)
        {
            int a = j * (segments + 1) + i;
            b.Quad(a, a + 1, a + segments + 2, a + segments + 1);
        }
        var mesh = b.Build(name);
        FixWinding(mesh);                        // outward winding from the analytic normals first
        if (lumpiness > 0f) mesh.RecalculateNormals(); // then normals that follow the lumps
        return mesh;
    }
}
