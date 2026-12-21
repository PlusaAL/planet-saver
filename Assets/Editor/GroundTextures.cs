using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > World > Build Mars Ground: paints the tiling ground textures used by <c>Custom/MarsGround</c> in code and
/// makes the material <c>Assets/Resources/Ground/MarsGround.mat</c> (the map's own colour and normal map are put in
/// at runtime by <see cref="GroundDetail"/>). Three layers, each an albedo (alpha = height, for height blending)
/// and a normal map, all seamless: fine wind-rippled sand, gravel with pebbles, layered rock with cracks; plus a
/// macro map (R gravel patches, G rock patches, B colour variation, A dune tint) that decides where each layer goes.
/// Delete a PNG to paint it again.
/// </summary>
public static class GroundTextures
{
    const string Folder = "Assets/Resources/Ground";
    const int Size = 1024;

    [MenuItem("Tools/World/Build Mars Ground")]
    public static void Build()
    {
        Directory.CreateDirectory(Folder);
        Layer("Sand", Sand);
        Layer("Gravel", Gravel);
        Layer("Rock", Rock);
        if (!File.Exists(Folder + "/Ground_Macro.png")) Save(Folder + "/Ground_Macro.png", Macro(512), 512);
        AssetDatabase.Refresh();
        Import(Folder + "/Ground_Macro.png", false, false);
        foreach (var n in new[] { "Sand", "Gravel", "Rock" })
        {
            Import(Folder + "/Ground_" + n + "_A.png", false, true);
            Import(Folder + "/Ground_" + n + "_N.png", true, false);
        }
        MakeMaterial();
        Debug.Log("[GroundTextures] Mars ground textures and material built in " + Folder);
    }

    // ---- layers -------------------------------------------------------------------------------------------------

    delegate void Painter(int x, int y, out Color albedo, out float height);

    static void Layer(string name, Painter paint)
    {
        string a = Folder + "/Ground_" + name + "_A.png", n = Folder + "/Ground_" + name + "_N.png";
        if (File.Exists(a) && File.Exists(n)) return;
        var col = new Color[Size * Size];
        var h = new float[Size * Size];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            paint(x, y, out var c, out float hh);
            int i = y * Size + x;
            h[i] = Mathf.Clamp01(hh);
            c.a = h[i];
            col[i] = c;
        }
        Save(a, col, Size);
        Save(n, NormalFromHeight(h, name == "Sand" ? 5f : name == "Gravel" ? 9f : 7f), Size);
    }

    // fine sand: wind ripples bent by noise, grain, a few dark and light grains (tile ≈ 2.4 m)
    static void Sand(int x, int y, out Color c, out float h)
    {
        float u = x / (float)Size, v = y / (float)Size;
        float warp = Fbm(u, v, 4, 4, 0.5f, 11) * 1.4f;
        float ph = Frac(v * 7f + u * 1f + warp);
        float ripple = Mathf.Pow(Mathf.Sin(ph * Mathf.PI), 1.6f);          // round troughs, sharper crests
        float ripple2 = Mathf.Pow(Mathf.Sin(Frac(v * 13f - u * 2f + warp * 1.7f) * Mathf.PI), 2f) * 0.35f;
        float grain = Fbm(u, v, 64, 3, 0.55f, 23);
        float lumps = Fbm(u, v, 8, 4, 0.5f, 37);
        h = 0.42f * ripple * (0.7f + 0.3f * lumps) + 0.12f * ripple2 + 0.3f * lumps + 0.16f * grain;
        float speck = Hash(x, y, 5);
        float shade = 0.86f + 0.22f * h + 0.08f * (Fbm(u, v, 16, 3, 0.5f, 41) - 0.5f);
        c = new Color(0.78f, 0.47f, 0.30f) * shade;
        if (speck > 0.985f) c *= 0.55f;                  // dark basalt grains
        else if (speck < 0.012f) c = Color.Lerp(c, new Color(0.93f, 0.78f, 0.62f), 0.6f); // pale grains
    }

    // gravel: two sizes of rounded pebbles (varied colours) lying in sand (tile ≈ 3.8 m)
    static void Gravel(int x, int y, out Color c, out float h)
    {
        float u = x / (float)Size, v = y / (float)Size;
        float sand = 0.25f * Fbm(u, v, 16, 4, 0.5f, 51) + 0.08f * Fbm(u, v, 96, 2, 0.5f, 53);
        c = new Color(0.72f, 0.43f, 0.28f) * (0.85f + 0.3f * sand);
        h = sand * 0.6f;
        Pebbles(u, v, 9, 0.55f, 61, ref c, ref h, 1f);
        Pebbles(u, v, 22, 0.5f, 71, ref c, ref h, 0.6f);
        Pebbles(u, v, 48, 0.45f, 81, ref c, ref h, 0.35f);
    }

    static void Pebbles(float u, float v, int cells, float fill, int seed, ref Color c, ref float h, float tall)
    {
        float px = u * cells, py = v * cells;
        int cx = Mathf.FloorToInt(px), cy = Mathf.FloorToInt(py);
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int gx = cx + dx, gy = cy + dy;
            int wx = Mod(gx, cells), wy = Mod(gy, cells);
            if (Hash(wx, wy, seed) > fill) continue;
            float ox = gx + 0.2f + 0.6f * Hash(wx, wy, seed + 1), oy = gy + 0.2f + 0.6f * Hash(wx, wy, seed + 2);
            float r = 0.28f + 0.22f * Hash(wx, wy, seed + 3);
            float ang = Hash(wx, wy, seed + 4) * Mathf.PI;
            float sx = px - ox, sy = py - oy;
            float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
            float ex = (sx * ca + sy * sa) / (r * 1.25f), ey = (-sx * sa + sy * ca) / r; // a little oval
            float d2 = ex * ex + ey * ey;
            if (d2 >= 1f) continue;
            float dome = Mathf.Sqrt(1f - d2) * tall;
            float ph = 0.35f + dome * 0.65f;
            if (ph <= h) continue;
            h = ph;
            float t = Hash(wx, wy, seed + 5);
            Color pc = t < 0.4f ? new Color(0.42f, 0.24f, 0.17f) : t < 0.7f ? new Color(0.5f, 0.42f, 0.38f) : t < 0.9f ? new Color(0.62f, 0.38f, 0.22f) : new Color(0.25f, 0.2f, 0.19f);
            float spot = 0.85f + 0.3f * Noise(px * 3f, py * 3f, cells * 3, seed + 6);
            c = pc * spot * (0.8f + 0.35f * dome);
        }
    }

    // rock: sedimentary layers (each its own tone and hardness), bent a little, worn by noise, a few thin cracks
    // (tile ≈ 9.5 m; v runs up the slope on walls, so the layers lie flat)
    static void Rock(int x, int y, out Color c, out float h)
    {
        float u = x / (float)Size, v = y / (float)Size;
        float f = Fbm(u, v, 4, 6, 0.55f, 91);
        float bend = Fbm(u, v, 2, 3, 0.5f, 93) * 1.2f;
        float lay = v * 14f + bend + f * 0.6f;
        int layer = Mod(Mathf.FloorToInt(lay), 14);
        float inLayer = Frac(lay);
        float hard = 0.35f + 0.65f * Hash(layer, 0, 95);                  // hard layers stick out, soft ones are worn back
        float ledge = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(inLayer * 4f)) * Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((inLayer - 0.75f) * 4f));
        float fine = Fbm(u, v, 32, 4, 0.5f, 99);
        float ridge = 1f - Mathf.Abs(Fbm(u, v, 6, 4, 0.5f, 97) * 2f - 1f);
        float crack = Mathf.Clamp01((ridge - 0.94f) * 18f) * (0.4f + 0.6f * hard);
        h = 0.3f * hard * ledge + 0.35f * f + 0.25f * fine + 0.1f * hard - 0.25f * crack;
        float t = Hash(layer, 1, 101);
        Color tone = t < 0.35f ? new Color(0.66f, 0.42f, 0.28f) : t < 0.6f ? new Color(0.58f, 0.36f, 0.24f) : t < 0.85f ? new Color(0.72f, 0.52f, 0.37f) : new Color(0.5f, 0.32f, 0.23f);
        c = tone * (0.88f + 0.22f * fine + 0.1f * (f - 0.5f)) * (0.92f + 0.12f * ledge);
        c *= 1f - crack * 0.35f;
    }

    // macro: where gravel and rock patches lie, plus colour variation (tile ≈ 300 m)
    static Color[] Macro(int size)
    {
        var col = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = x / (float)size, v = y / (float)size;
            col[y * size + x] = new Color(Fbm(u, v, 4, 5, 0.55f, 201), Fbm(u, v, 3, 5, 0.55f, 211), Fbm(u, v, 6, 4, 0.5f, 221), Fbm(u, v, 2, 4, 0.5f, 231));
        }
        return col;
    }

    // ---- material -------------------------------------------------------------------------------------------------

    static void MakeMaterial()
    {
        string path = Folder + "/MarsGround.mat";
        var shader = Shader.Find("Custom/MarsGround");
        if (shader == null) { Debug.LogError("[GroundTextures] Custom/MarsGround shader not found"); return; }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = shader;
        T(mat, "_SandAlb", "Ground_Sand_A"); T(mat, "_SandNrm", "Ground_Sand_N");
        T(mat, "_GravelAlb", "Ground_Gravel_A"); T(mat, "_GravelNrm", "Ground_Gravel_N");
        T(mat, "_RockAlb", "Ground_Rock_A"); T(mat, "_RockNrm", "Ground_Rock_N");
        T(mat, "_Macro", "Ground_Macro");
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
    }

    static void T(Material m, string prop, string file) => m.SetTexture(prop, AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/" + file + ".png"));

    // ---- helpers --------------------------------------------------------------------------------------------------

    static void Save(string path, Color[] px, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    static void Import(string path, bool normal, bool srgb)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) return;
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = srgb;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.mipmapEnabled = true;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 8;
        ti.maxTextureSize = 1024;
        ti.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = false;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.SaveAndReimport();
    }

    static Color[] NormalFromHeight(float[] h, float strength)
    {
        var n = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float l = h[y * Size + Mod(x - 1, Size)], r = h[y * Size + Mod(x + 1, Size)];
            float d = h[Mod(y - 1, Size) * Size + x], u = h[Mod(y + 1, Size) * Size + x];
            var v = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
            n[y * Size + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f, 1f);
        }
        return n;
    }

    static float Frac(float v) => v - Mathf.Floor(v);
    static int Mod(int a, int m) => ((a % m) + m) % m;

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xffffff) / 16777216f;
        }
    }

    // periodic gradient noise (period cells across the tile), 0..1
    static float Noise(float x, float y, int period, int seed)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        float G(int ix, int iy, float dx, float dy)
        {
            float a = Hash(Mod(ix, period), Mod(iy, period), seed) * Mathf.PI * 2f;
            return Mathf.Cos(a) * dx + Mathf.Sin(a) * dy;
        }
        float ux = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f), uy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
        float a00 = G(x0, y0, fx, fy), a10 = G(x0 + 1, y0, fx - 1, fy), a01 = G(x0, y0 + 1, fx, fy - 1), a11 = G(x0 + 1, y0 + 1, fx - 1, fy - 1);
        return Mathf.Lerp(Mathf.Lerp(a00, a10, ux), Mathf.Lerp(a01, a11, ux), uy) * 0.7071f + 0.5f;
    }

    // fractal noise over the tile (u, v in 0..1), base frequency = period, each octave doubles it
    static float Fbm(float u, float v, int period, int octaves, float gain, int seed)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        int p = period;
        for (int o = 0; o < octaves; o++)
        {
            sum += Noise(u * p, v * p, p, seed + o * 17) * amp;
            norm += amp; amp *= gain; p *= 2;
        }
        return sum / norm;
    }
}
