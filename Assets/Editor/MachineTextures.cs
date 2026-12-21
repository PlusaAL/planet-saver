using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tileable surface textures generated in code for the hand-built machines (MachineBuilder): wood planks, painted
/// wood, soil, terracotta, brushed metal, stone and mulch, each with a matching normal map made from its height.
/// Saved under Assets/Items/Textures and reused when they already exist (delete one to regenerate it).
/// </summary>
public static class MachineTextures
{
    const string Folder = "Assets/Items/Textures";
    const int Size = 256;

    public static Texture2D Albedo(string kind) { Ensure(kind); return AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{kind}.png"); }
    public static Texture2D Normal(string kind) { Ensure(kind); return AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{kind}_N.png"); }

    static void Ensure(string kind)
    {
        string path = $"{Folder}/{kind}.png";
        if (File.Exists(path) && File.Exists($"{Folder}/{kind}_N.png")) return;
        Directory.CreateDirectory(Folder);
        var col = new Color[Size * Size];
        var h = new float[Size * Size];
        Generate(kind, col, h);
        Write(path, col, false);
        // normal map from the height field (tileable differences)
        var n = new Color[Size * Size];
        float strength = kind == "Metal" ? 1.2f : kind == "Wood" || kind == "PaintedWood" ? 2.5f : 4f;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float dx = (h[Idx(x + 1, y)] - h[Idx(x - 1, y)]) * strength;
            float dy = (h[Idx(x, y + 1)] - h[Idx(x, y - 1)]) * strength;
            var v = new Vector3(-dx, -dy, 1f).normalized;
            n[y * Size + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f, 1f);
        }
        Write($"{Folder}/{kind}_N.png", n, true);
    }

    static int Idx(int x, int y) => ((y % Size + Size) % Size) * Size + ((x % Size + Size) % Size);

    static void Write(string path, Color[] pixels, bool normal)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
        tex.SetPixels(pixels); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.mipmapEnabled = true;
        imp.anisoLevel = 4;
        imp.sRGBTexture = !normal;
        imp.SaveAndReimport();
    }

    // ---- tileable noise ----------------------------------------------------------------------------------------

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 2147483647;
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }

    // value noise that wraps every `period` cells
    static float Noise(float x, float y, int period, int seed)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float a = Hash(Mod(x0, period), Mod(y0, period), seed), b = Hash(Mod(x0 + 1, period), Mod(y0, period), seed);
        float c = Hash(Mod(x0, period), Mod(y0 + 1, period), seed), d = Hash(Mod(x0 + 1, period), Mod(y0 + 1, period), seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    static int Mod(int a, int m) => ((a % m) + m) % m;

    // fractal noise over the texture (u, v in 0..1), base frequency `freq` cells across
    static float Fbm(float u, float v, int freq, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            int f = freq << o;
            sum += Noise(u * f, v * f, f, seed + o * 17) * amp;
            norm += amp; amp *= 0.5f;
        }
        return sum / norm;
    }

    // ---- surfaces --------------------------------------------------------------------------------------------

    static void Generate(string kind, Color[] col, float[] h)
    {
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float u = x / (float)Size, v = y / (float)Size;
            Color c; float height;
            switch (kind)
            {
                case "Wood":
                case "PaintedWood":
                {
                    // 4 planks across v, grain along u, a few knots
                    int plank = Mathf.FloorToInt(v * 4f);
                    float pv = v * 4f - plank;
                    float grain = Fbm(u * 0.5f + plank * 0.37f, v * 6f, 4, 4, 11 + plank);
                    float rings = Mathf.Sin((v * 4f + grain * 2.2f + Fbm(u, v, 2, 2, 5) * 1.5f) * Mathf.PI * 9f) * 0.5f + 0.5f;
                    float knot = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, pv), new Vector2(0.3f + 0.4f * Hash(plank, 1, 3), 0.5f)) * 9f);
                    float gap = Mathf.SmoothStep(0f, 1f, Mathf.Min(pv, 1f - pv) / 0.04f);
                    float tone = (0.85f + 0.15f * Hash(plank, 7, 9)) * Mathf.Lerp(0.78f, 1f, rings) * (1f - knot * 0.45f);
                    if (kind == "Wood") c = new Color(0.72f, 0.52f, 0.33f) * tone;
                    else c = Color.Lerp(new Color(0.93f, 0.92f, 0.9f), new Color(0.75f, 0.68f, 0.6f), (1f - rings) * 0.15f + Fbm(u, v, 8, 3, 21) * 0.15f); // paint over grain
                    c *= Mathf.Lerp(0.45f, 1f, gap);
                    height = gap * (0.6f + 0.4f * rings) - knot * 0.2f;
                    break;
                }
                case "Soil":
                {
                    float big = Fbm(u, v, 4, 4, 31), small = Fbm(u, v, 32, 2, 37);
                    float pebble = Mathf.Clamp01((Fbm(u, v, 24, 1, 41) - 0.72f) * 8f);
                    c = Color.Lerp(new Color(0.18f, 0.11f, 0.07f), new Color(0.36f, 0.24f, 0.15f), big * 0.7f + small * 0.5f - 0.1f);
                    c = Color.Lerp(c, new Color(0.55f, 0.48f, 0.4f), pebble * 0.8f);
                    height = big * 0.6f + small * 0.4f + pebble * 0.6f;
                    break;
                }
                case "Mulch":
                {
                    float chips = Fbm(u * 3f, v, 16, 3, 51);
                    c = Color.Lerp(new Color(0.25f, 0.15f, 0.08f), new Color(0.55f, 0.36f, 0.2f), chips);
                    height = chips;
                    break;
                }
                case "Terracotta":
                {
                    float speck = Fbm(u, v, 64, 1, 61);
                    float lines = Mathf.Sin(v * Mathf.PI * 8f + Fbm(u, v, 4, 2, 63) * 3f) * 0.5f + 0.5f; // faint throwing rings
                    float stain = Fbm(u, v, 4, 3, 67);
                    c = new Color(0.74f, 0.4f, 0.25f) * (0.93f + 0.08f * speck - 0.03f * lines) * Mathf.Lerp(0.85f, 1.05f, stain);
                    height = lines * 0.12f + speck * 0.15f;
                    break;
                }
                case "Metal":
                {
                    float brush = Fbm(u * 0.1f, v * 8f, 32, 3, 71);
                    float wear = Mathf.Clamp01((Fbm(u, v, 6, 4, 73) - 0.62f) * 4f);
                    c = Color.Lerp(new Color(0.9f, 0.9f, 0.9f), new Color(0.75f, 0.73f, 0.7f), brush * 0.4f + wear * 0.5f);
                    height = brush * 0.3f + wear * 0.2f;
                    break;
                }
                default: // Stone
                {
                    float big = Fbm(u, v, 3, 5, 81), grain = Fbm(u, v, 48, 2, 83);
                    c = Color.Lerp(new Color(0.42f, 0.4f, 0.38f), new Color(0.72f, 0.69f, 0.64f), big * 0.8f + grain * 0.3f);
                    height = big * 0.7f + grain * 0.3f;
                    break;
                }
            }
            c.a = 1f;
            col[y * Size + x] = c;
            h[y * Size + x] = height;
        }
    }
}
