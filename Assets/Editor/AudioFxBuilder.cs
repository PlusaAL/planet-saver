using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools &gt; Audio &gt; Build Sounds and Effects: synthesizes every sound effect of the game in code (no outside
/// recordings) into <c>Assets/Audio/Generated/*.wav</c>, collects them in <c>Resources/Audio/SoundLibrary</c> and
/// makes the soft particle material <c>Resources/FX/SoftParticle</c> used by machine effects. Rerunning overwrites
/// the generated files only; clips added to the library by hand are kept.
/// </summary>
public static class AudioFxBuilder
{
    const int SR = 44100;
    /// <summary>Scales every library volume (the user asked twice for quieter sounds: 0.45 of the table values).</summary>
    const float Master = 0.45f;
    const string Folder = "Assets/Audio/Generated";
    static System.Random rng;

    [MenuItem("Tools/Audio/Build Sounds and Effects")]
    public static void Build()
    {
        rng = new System.Random(4242);
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory("Assets/Resources/Audio");
        Directory.CreateDirectory("Assets/Resources/FX");

        // Volumes are kept low on purpose and every clip is muffled by its cutoff (Hz): Mars' thin air carries little
        // treble, so the soundscape is soft and distant rather than sharp.
        var sounds = new List<(string id, float volume, float cutoff, Func<int, float[]> make, int variants)>
        {
            ("wind_loop",     0.30f, 1500f, _ => Wind(), 1),
            ("step_sand",     0.28f, 1000f, v => StepSand(v), 4),
            ("step_metal",    0.25f, 1600f, v => StepMetal(v), 3),
            ("land",          0.35f,  650f, _ => Land(), 1),
            ("hum_loop",      0.35f,  550f, _ => Hum(), 1),
            ("softhum_loop",  0.30f,  450f, _ => SoftHum(), 1),
            ("buzz_loop",     0.28f,  800f, _ => Buzz(), 1),
            ("drill_loop",    0.35f,  650f, _ => Drill(), 1),
            ("steam_loop",    0.25f, 1800f, _ => Steam(), 1),
            ("bubble_loop",   0.30f, 1200f, _ => BubbleLoop(), 1),
            ("place",         0.50f,  850f, _ => Place(), 1),
            ("pickup",        0.32f, 2200f, _ => Pickup(), 1),
            ("drop",          0.35f,  900f, _ => Drop(), 1),
            ("harvest",       0.40f, 1500f, v => Harvest(v), 3),
            ("harvest_break", 0.45f, 1200f, _ => HarvestBreak(), 1),
            ("craft",         0.35f, 2800f, _ => Craft(), 1),
            ("error",         0.25f, 1400f, _ => Error(), 1),
            ("research_done", 0.35f, 2800f, _ => ResearchDone(), 1),
            ("achievement",   0.38f, 3200f, _ => Achievement(), 1),
            ("ui_click",      0.22f, 2200f, _ => UiClick(), 1),
            ("ui_open",       0.20f, 1800f, _ => UiSweep(true), 1),
            ("ui_close",      0.18f, 1600f, _ => UiSweep(false), 1),
            ("teleport",      0.32f, 2200f, _ => Teleport(), 1),
            ("produce",       0.30f, 2200f, _ => Produce(), 1),
            ("grown",         0.30f, 3000f, _ => Grown(), 1),
            ("open",          0.32f, 1600f, _ => Open(), 1),
            ("consume",       0.30f, 1100f, _ => Consume(), 1),
            ("rain_loop",     0.40f, 2600f, _ => RainLoop(), 1),
            ("fire_loop",     0.35f,  900f, _ => FireLoop(), 1),
        };

        var paths = new List<(string id, float volume, List<string> files)>();
        foreach (var s in sounds)
        {
            var files = new List<string>();
            for (int v = 0; v < s.variants; v++)
            {
                string path = $"{Folder}/{s.id}{(s.variants > 1 ? "_" + (v + 1) : "")}.wav";
                WriteWav(path, Soften(s.make(v), s.cutoff, s.id.EndsWith("_loop")));
                files.Add(path);
            }
            paths.Add((s.id, s.volume, files));
        }
        AssetDatabase.Refresh();

        foreach (var p in paths)
            foreach (var f in p.files)
            {
                var imp = (AudioImporter)AssetImporter.GetAtPath(f);
                if (imp == null) continue;
                bool loop = p.id.EndsWith("_loop");
                var st = imp.defaultSampleSettings;
                st.loadType = AudioClipLoadType.DecompressOnLoad;
                st.compressionFormat = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
                st.quality = 0.7f;
                imp.defaultSampleSettings = st;
                imp.forceToMono = true;
                imp.SaveAndReimport();
            }

        const string libPath = "Assets/Resources/Audio/SoundLibrary.asset";
        var lib = AssetDatabase.LoadAssetAtPath<SoundLibrary>(libPath);
        if (lib == null) { lib = ScriptableObject.CreateInstance<SoundLibrary>(); AssetDatabase.CreateAsset(lib, libPath); }
        var entries = new List<SoundLibrary.Entry>(lib.entries ?? new SoundLibrary.Entry[0]);
        foreach (var p in paths)
        {
            var e = entries.Find(x => x != null && x.id == p.id);
            if (e == null) { e = new SoundLibrary.Entry { id = p.id }; entries.Add(e); }
            e.volume = p.volume * Master;
            var clips = new List<AudioClip>();
            if (e.clips != null) foreach (var c in e.clips) if (c != null && !AssetDatabase.GetAssetPath(c).StartsWith(Folder)) clips.Add(c); // hand-added
            foreach (var f in p.files) clips.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(f));
            e.clips = clips.ToArray();
        }
        lib.entries = entries.ToArray();
        EditorUtility.SetDirty(lib);

        BuildParticleMaterial();
        AssetDatabase.SaveAssets();
        Debug.Log($"[AudioFxBuilder] {paths.Count} sounds written to {Folder}, library and particle material updated.");
    }

    // ---- particle material -----------------------------------------------------------------------------------

    static void BuildParticleMaterial()
    {
        const string texPath = "Assets/Resources/FX/SoftParticle.png";
        var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
        {
            float dx = (x + 0.5f) / 32f - 1f, dy = (y + 0.5f) / 32f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath);
        var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
        ti.textureType = TextureImporterType.Default; ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp;
        ti.mipmapEnabled = true; ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();

        const string matPath = "Assets/Resources/FX/SoftParticle.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
        mat.shader = shader;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.SetOverrideTag("RenderType", "Transparent");
        EditorUtility.SetDirty(mat);

        // additive twin for glowing particles (embers, spores)
        const string addPath = "Assets/Resources/FX/SoftParticleAdd.mat";
        var add = AssetDatabase.LoadAssetAtPath<Material>(addPath);
        if (add == null) { add = new Material(shader); AssetDatabase.CreateAsset(add, addPath); }
        add.CopyPropertiesFromMaterial(mat);
        add.shader = shader;
        add.SetFloat("_Blend", 2f);
        add.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        add.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        add.SetFloat("_ZWrite", 0f);
        add.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        add.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(add);
    }

    // ---- wav -------------------------------------------------------------------------------------------------

    static void WriteWav(string path, float[] data)
    {
        using var fs = new FileStream(path, FileMode.Create);
        using var w = new BinaryWriter(fs);
        int bytes = data.Length * 2;
        w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E' });
        w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
        w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
        foreach (var f in data) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(f, -1f, 1f) * 32767f));
    }

    // ---- building blocks -------------------------------------------------------------------------------------

    static float[] Buf(float seconds) => new float[Mathf.CeilToInt(seconds * SR)];
    static float N() => (float)(rng.NextDouble() * 2.0 - 1.0);
    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    const float TwoPi = Mathf.PI * 2f;

    static float Env(float t, float attack, float decay) => t < 0f ? 0f : t < attack ? t / attack : Mathf.Exp(-(t - attack) / decay);

    static void LowPass(float[] x, float cutoff)
    {
        float a = 1f - Mathf.Exp(-TwoPi * cutoff / SR), y = 0f;
        for (int i = 0; i < x.Length; i++) { y += a * (x[i] - y); x[i] = y; }
    }

    static void HighPass(float[] x, float cutoff)
    {
        var low = (float[])x.Clone();
        LowPass(low, cutoff);
        for (int i = 0; i < x.Length; i++) x[i] -= low[i];
    }

    // Muffles a clip (two gentle low-pass stages, like sound through thin air or a helmet) and rounds off the attack.
    static float[] Soften(float[] x, float cutoff, bool loop)
    {
        if (loop)
        {
            // filter three copies in a row and keep the middle one, so the loop seam stays seamless
            var tri = new float[x.Length * 3];
            for (int k = 0; k < 3; k++) Array.Copy(x, 0, tri, k * x.Length, x.Length);
            LowPass(tri, cutoff); LowPass(tri, cutoff * 1.5f);
            var o = new float[x.Length];
            Array.Copy(tri, x.Length, o, 0, x.Length);
            return o;
        }
        LowPass(x, cutoff); LowPass(x, cutoff * 1.5f);
        int f = Mathf.Min(SR / 250, x.Length / 4); // 4 ms fade-in: no hard clicks
        for (int i = 0; i < f; i++) x[i] *= i / (float)f;
        return x;
    }

    static float[] Noise(float seconds) { var b = Buf(seconds); for (int i = 0; i < b.Length; i++) b[i] = N(); return b; }

    static void Normalize(float[] x, float peak)
    {
        float max = 1e-6f;
        foreach (var v in x) max = Mathf.Max(max, Mathf.Abs(v));
        for (int i = 0; i < x.Length; i++) x[i] *= peak / max;
        // tiny fades so nothing clicks
        int f = Mathf.Min(64, x.Length / 4);
        for (int i = 0; i < f; i++) { x[i] *= i / (float)f; x[x.Length - 1 - i] *= i / (float)f; }
    }

    // Crossfades the last `fade` seconds into the start so the clip loops without a seam.
    static float[] Loop(float[] x, float fade)
    {
        int f = Mathf.CeilToInt(fade * SR), len = x.Length - f;
        var o = new float[len];
        for (int i = 0; i < len; i++)
        {
            if (i < f) { float w = i / (float)f; o[i] = x[i] * w + x[len + i] * (1f - w); }
            else o[i] = x[i];
        }
        return o;
    }

    static void Mix(float[] into, float[] add, float at, float gain)
    {
        int o = Mathf.RoundToInt(at * SR);
        for (int i = 0; i < add.Length && o + i < into.Length; i++) if (o + i >= 0) into[o + i] += add[i] * gain;
    }

    static float[] Bell(float freq, float seconds, float decay)
    {
        var b = Buf(seconds);
        float[] ratio = { 1f, 2.0f, 3.01f, 4.2f, 5.43f }, amp = { 1f, 0.25f, 0.08f, 0.03f, 0.01f }; // mostly the pure tone
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR, v = 0f;
            for (int k = 0; k < ratio.Length; k++) v += Mathf.Sin(TwoPi * freq * ratio[k] * t) * amp[k] * Mathf.Exp(-t * (1f + k * 0.8f) / decay);
            b[i] = v * Mathf.Min(1f, t / 0.006f);
        }
        return b;
    }

    static float[] Thump(float seconds, float f0, float f1, float attack, float decay)
    {
        var b = Buf(seconds); float ph = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            float f = f1 + (f0 - f1) * Mathf.Exp(-t / 0.04f);
            ph += TwoPi * f / SR;
            b[i] = Mathf.Sin(ph) * Env(t, attack, decay);
        }
        return b;
    }

    static float[] Shaped(float[] noise, float attack, float decay, float delay = 0f)
    {
        for (int i = 0; i < noise.Length; i++) noise[i] *= Env(i / (float)SR - delay, attack, decay);
        return noise;
    }

    // ---- ambience and loops ----------------------------------------------------------------------------------

    static float[] Wind()
    {
        float len = 22f;
        var low = Noise(len); var high = Noise(len);
        // cutoff and loudness drift with slow gusts
        float yl = 0f, yh = 0f;
        for (int i = 0; i < low.Length; i++)
        {
            float t = i / (float)SR;
            float gust = 0.55f + 0.25f * Mathf.Sin(TwoPi * t / 7.3f) + 0.2f * Mathf.Sin(TwoPi * t / 3.1f + 1f) * Mathf.Sin(TwoPi * t / 11f);
            float cl = 1f - Mathf.Exp(-TwoPi * (140f + 260f * gust) / SR);
            float ch = 1f - Mathf.Exp(-TwoPi * (700f + 900f * gust) / SR);
            yl += cl * (low[i] - yl); yh += ch * (high[i] - yh);
            low[i] = yl * (0.7f + 0.5f * gust) + yh * 0.18f * gust * gust;
        }
        HighPass(low, 40f);
        Normalize(low, 0.7f);
        return Loop(low, 2f);
    }

    static float[] Hum()
    {
        var b = Buf(4.5f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            float v = Mathf.Sin(TwoPi * 55f * t) * 0.5f + Mathf.Sin(TwoPi * 110f * t) * 0.32f + Mathf.Sin(TwoPi * 165f * t) * 0.16f + Mathf.Sin(TwoPi * 220f * t) * 0.07f;
            b[i] = v * (1f + 0.12f * Mathf.Sin(TwoPi * 0.5f * t));
        }
        var n = Noise(4.5f); LowPass(n, 380f); Mix(b, n, 0f, 0.6f);
        Normalize(b, 0.55f);
        return Loop(b, 0.5f);
    }

    static float[] SoftHum()
    {
        var b = Buf(4.5f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            b[i] = (Mathf.Sin(TwoPi * 82f * t) * 0.4f + Mathf.Sin(TwoPi * 164f * t) * 0.12f + Mathf.Sin(TwoPi * 328f * t) * 0.03f) * (1f + 0.2f * Mathf.Sin(TwoPi * 0.25f * t));
        }
        var n = Noise(4.5f); LowPass(n, 260f); Mix(b, n, 0f, 0.9f);
        Normalize(b, 0.45f);
        return Loop(b, 0.5f);
    }

    static float[] Buzz()
    {
        var b = Buf(4f);
        for (int bee = 0; bee < 4; bee++)
        {
            float f0 = R(185f, 255f), vib = R(5f, 9f), depth = R(0.02f, 0.05f), ap = R(0.5f, 1.6f), aph = R(0f, 6f), ph = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SR;
                ph += f0 * (1f + depth * Mathf.Sin(TwoPi * vib * t)) / SR;
                float saw = 2f * (ph - Mathf.Floor(ph + 0.5f));
                b[i] += saw * (0.55f + 0.45f * Mathf.Sin(TwoPi * t / ap + aph));
            }
        }
        LowPass(b, 700f); LowPass(b, 1000f); HighPass(b, 120f);
        Normalize(b, 0.5f);
        return Loop(b, 0.5f);
    }

    static float[] Drill()
    {
        var b = Noise(3f); LowPass(b, 650f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            b[i] = b[i] * (0.55f + 0.45f * Mathf.Abs(Mathf.Sin(TwoPi * 6f * t))) * 2.2f
                 + Mathf.Sin(TwoPi * 45f * t) * 0.25f + Mathf.Sin(TwoPi * 90f * t) * 0.15f;
        }
        LowPass(b, 1800f);
        Normalize(b, 0.6f);
        return Loop(b, 0.5f);
    }

    static float[] Steam()
    {
        var b = Noise(4.5f); HighPass(b, 1400f); LowPass(b, 6500f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            b[i] *= 0.7f + 0.2f * Mathf.Sin(TwoPi * 0.4f * t) + 0.1f * Mathf.Sin(TwoPi * 2.3f * t);
        }
        Normalize(b, 0.35f);
        return Loop(b, 0.5f);
    }

    static float[] BubbleLoop()
    {
        var b = SoftHum();
        for (int i = 0; i < b.Length; i++) b[i] *= 0.35f;
        float t = 0.05f, len = b.Length / (float)SR - 0.1f;
        while (t < len)
        {
            float f0 = R(300f, 520f), dur = R(0.04f, 0.08f);
            var bub = Buf(dur + 0.06f); float ph = 0f;
            for (int i = 0; i < bub.Length; i++)
            {
                float u = i / (float)SR;
                ph += TwoPi * f0 * (1f + 1.6f * Mathf.Min(1f, u / dur)) / SR;
                bub[i] = Mathf.Sin(ph) * Env(u, 0.003f, 0.025f);
            }
            Mix(b, bub, t, R(0.15f, 0.35f));
            t += R(0.09f, 0.3f);
        }
        Normalize(b, 0.5f);
        return b; // already loops: the hum under it does, bubbles are short
    }

    static float[] RainLoop()
    {
        // soft hiss of many far drops plus a few closer patters
        var b = Noise(8.5f); HighPass(b, 500f); LowPass(b, 3000f);
        for (int i = 0; i < b.Length; i++) { float t = i / (float)SR; b[i] *= 0.8f + 0.2f * Mathf.Sin(TwoPi * t / 4.25f); }
        float tt = 0.02f;
        while (tt < 8.3f)
        {
            var drop = Shaped(Noise(0.05f), 0.001f, 0.006f); LowPass(drop, R(1500f, 3500f));
            Mix(b, drop, tt, R(0.4f, 1.2f));
            tt += R(0.01f, 0.06f);
        }
        Normalize(b, 0.5f);
        return Loop(b, 0.5f);
    }

    static float[] FireLoop()
    {
        // heater: a warm low roar with soft crackles
        var b = Noise(4.5f); LowPass(b, 350f);
        for (int i = 0; i < b.Length; i++) { float t = i / (float)SR; b[i] = b[i] * 2.5f * (0.8f + 0.2f * Mathf.Sin(TwoPi * 0.7f * t)) + Mathf.Sin(TwoPi * 60f * t) * 0.08f; }
        float tt = 0.05f;
        while (tt < 4.3f)
        {
            var c = Shaped(Noise(0.03f), 0.0005f, 0.004f); LowPass(c, R(1200f, 2600f));
            Mix(b, c, tt, R(0.2f, 0.7f));
            tt += R(0.04f, 0.35f);
        }
        Normalize(b, 0.5f);
        return Loop(b, 0.5f);
    }

    // ---- player ----------------------------------------------------------------------------------------------

    static float[] StepSand(int v)
    {
        var b = Shaped(Noise(0.2f), 0.002f, R(0.02f, 0.035f));
        LowPass(b, R(1400f, 2300f));
        var grain = Shaped(Noise(0.2f), 0.002f, 0.02f, R(0.03f, 0.05f)); LowPass(grain, 900f);
        Mix(b, grain, 0f, 0.6f);
        Mix(b, Thump(0.1f, 95f, 70f, 0.003f, 0.025f), 0f, 0.5f);
        Normalize(b, 0.7f);
        return b;
    }

    static float[] StepMetal(int v)
    {
        var b = Thump(0.32f, 130f, 100f, 0.002f, 0.03f);
        float[] f = { 520f, 1310f, 2470f }, a = { 0.3f, 0.2f, 0.1f };
        for (int k = 0; k < 3; k++)
        {
            float fr = f[k] * R(0.93f, 1.07f);
            for (int i = 0; i < b.Length; i++) { float t = i / (float)SR; b[i] += Mathf.Sin(TwoPi * fr * t) * a[k] * Mathf.Exp(-t / 0.06f); }
        }
        var click = Shaped(Noise(0.32f), 0.001f, 0.008f); LowPass(click, 4000f); Mix(b, click, 0f, 0.5f);
        Normalize(b, 0.6f);
        return b;
    }

    static float[] Land()
    {
        var b = Shaped(Noise(0.4f), 0.004f, 0.08f); LowPass(b, 700f);
        Mix(b, Thump(0.4f, 80f, 50f, 0.005f, 0.07f), 0f, 0.9f);
        Normalize(b, 0.75f);
        return b;
    }

    // ---- world -----------------------------------------------------------------------------------------------

    static float[] Place()
    {
        var b = Thump(0.65f, 95f, 38f, 0.003f, 0.12f);
        var n = Shaped(Noise(0.65f), 0.002f, 0.07f); LowPass(n, 900f); Mix(b, n, 0f, 0.5f);
        var clank = Buf(0.3f);
        for (int i = 0; i < clank.Length; i++) { float t = i / (float)SR; clank[i] = (Mathf.Sin(TwoPi * 700f * t) + 0.6f * Mathf.Sin(TwoPi * 1650f * t)) * Env(t, 0.001f, 0.05f); }
        Mix(b, clank, 0.01f, 0.05f);
        Normalize(b, 0.85f);
        return b;
    }

    static float[] Pickup()
    {
        var b = Buf(0.24f); float ph = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            ph += TwoPi * (480f + 360f * Mathf.Min(1f, t / 0.09f)) / SR;
            b[i] = (Mathf.Sin(ph) + 0.1f * Mathf.Sin(ph * 2f)) * Env(t, 0.008f, 0.06f);
        }
        Normalize(b, 0.5f);
        return b;
    }

    static float[] Drop()
    {
        var b = Thump(0.28f, 140f, 110f, 0.002f, 0.04f);
        var n = Shaped(Noise(0.28f), 0.001f, 0.03f); LowPass(n, 1200f); Mix(b, n, 0f, 0.6f);
        Normalize(b, 0.6f);
        return b;
    }

    static float[] Harvest(int v)
    {
        var b = Shaped(Noise(0.32f), 0.002f, 0.025f); HighPass(b, 400f); LowPass(b, 1800f);
        float[] f = { 620f, 1150f, 1900f }, a = { 0.4f, 0.18f, 0.06f };
        for (int k = 0; k < 3; k++)
        {
            float fr = f[k] * R(0.85f, 1.15f);
            for (int i = 0; i < b.Length; i++) { float t = i / (float)SR; b[i] += Mathf.Sin(TwoPi * fr * t) * a[k] * Mathf.Exp(-t / 0.045f); }
        }
        Mix(b, Thump(0.2f, 110f, 80f, 0.002f, 0.03f), 0f, 0.5f);
        Normalize(b, 0.75f);
        return b;
    }

    static float[] HarvestBreak()
    {
        var b = Shaped(Noise(0.75f), 0.01f, 0.2f); LowPass(b, 400f);
        for (int k = 0; k < 7; k++) Mix(b, Harvest(k), R(0f, 0.42f), R(0.25f, 0.6f));
        Mix(b, Thump(0.5f, 90f, 45f, 0.003f, 0.1f), 0f, 0.8f);
        Normalize(b, 0.8f);
        return b;
    }

    static float[] Produce()
    {
        var b = Buf(0.4f); float ph = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            ph += TwoPi * (260f + 260f * Mathf.Min(1f, t / 0.08f)) / SR;
            b[i] = Mathf.Sin(ph) * Env(t, 0.004f, 0.07f);
        }
        Mix(b, Bell(1318.5f, 0.3f, 0.15f), 0.06f, 0.12f);
        Normalize(b, 0.5f);
        return b;
    }

    static float[] Grown()
    {
        var b = Buf(1.6f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            b[i] = (Mathf.Sin(TwoPi * 523f * t) + Mathf.Sin(TwoPi * 659f * t) * 0.7f + Mathf.Sin(TwoPi * 784f * t) * 0.5f) * Env(t, 0.25f, 0.5f) * 0.25f;
        }
        for (int k = 0; k < 5; k++) Mix(b, Bell(R(1000f, 2000f), 0.8f, 0.25f), 0.05f + k * R(0.1f, 0.16f), 0.2f);
        Normalize(b, 0.5f);
        return b;
    }

    static float[] Open()
    {
        var b = Shaped(Noise(0.55f), 0.002f, 0.006f); HighPass(b, 800f);
        for (int i = 0; i < b.Length; i++) b[i] *= 0.3f;
        var slide = Shaped(Noise(0.55f), 0.05f, 0.15f, 0.03f); LowPass(slide, 2500f); HighPass(slide, 300f);
        Mix(b, slide, 0f, 0.5f);
        Mix(b, Thump(0.2f, 170f, 140f, 0.002f, 0.04f), 0.32f, 0.5f);
        Normalize(b, 0.55f);
        return b;
    }

    static float[] Consume()
    {
        var b = Buf(0.5f);
        for (int g = 0; g < 2; g++)
        {
            var gulp = Buf(0.2f); float ph = 0f;
            for (int i = 0; i < gulp.Length; i++)
            {
                float t = i / (float)SR;
                ph += TwoPi * (180f + 140f * Mathf.Min(1f, t / 0.07f)) / SR;
                gulp[i] = Mathf.Sin(ph) * Env(t, 0.005f, 0.05f);
            }
            Mix(b, gulp, g * 0.2f, 1f);
        }
        Normalize(b, 0.5f);
        return b;
    }

    static float[] Teleport()
    {
        var b = Buf(1.5f);
        float[] det = { 1f, 1.007f, 0.993f, 2.003f }, ph = new float[4];
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            float f = 180f * Mathf.Pow(1400f / 180f, Mathf.Min(1f, t / 1.1f));
            float v = 0f;
            for (int k = 0; k < 4; k++) { ph[k] += TwoPi * f * det[k] / SR; v += Mathf.Sin(ph[k]) * (k == 3 ? 0.3f : 1f); }
            float env = t < 0.6f ? t / 0.6f : Mathf.Exp(-(t - 0.6f) / 0.3f);
            b[i] = v * env * (0.75f + 0.25f * Mathf.Sin(TwoPi * 18f * t));
        }
        var n = Noise(1.5f); HighPass(n, 2000f);
        for (int i = 0; i < n.Length; i++) { float t = i / (float)SR; n[i] *= Mathf.Min(1f, t / 0.9f) * Mathf.Exp(-Mathf.Max(0f, t - 0.9f) / 0.2f); }
        Mix(b, n, 0f, 0.25f);
        Normalize(b, 0.55f);
        return b;
    }

    // ---- interface -------------------------------------------------------------------------------------------

    static float[] Craft()
    {
        var b = Buf(1.0f);
        var w = Noise(1.0f); float y = 0f;
        for (int i = 0; i < w.Length; i++)
        {
            float t = i / (float)SR;
            float c = 1f - Mathf.Exp(-TwoPi * (300f + 2700f * Mathf.Min(1f, t / 0.35f)) / SR);
            y += c * (w[i] - y);
            w[i] = y * (t < 0.25f ? t / 0.25f : Mathf.Exp(-(t - 0.25f) / 0.1f));
        }
        Mix(b, w, 0f, 0.25f);
        Mix(b, Bell(659.3f, 0.7f, 0.35f), 0.28f, 0.6f);
        Mix(b, Bell(987.8f, 0.6f, 0.35f), 0.4f, 0.45f);
        Normalize(b, 0.6f);
        return b;
    }

    static float[] Error()
    {
        // two soft falling notes ("hmm-mm"), not a harsh buzzer
        var b = Buf(0.42f);
        Mix(b, Tone(392f, 0.18f), 0f, 1f);
        Mix(b, Tone(311f, 0.24f), 0.15f, 1f);
        Normalize(b, 0.4f);
        return b;
    }

    static float[] Tone(float freq, float seconds)
    {
        var b = Buf(seconds);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR;
            b[i] = (Mathf.Sin(TwoPi * freq * t) + 0.15f * Mathf.Sin(TwoPi * freq * 2f * t)) * Mathf.Min(1f, t / 0.015f) * Mathf.Exp(-t / (seconds * 0.4f));
        }
        return b;
    }

    static float[] ResearchDone()
    {
        var b = Buf(1.7f);
        float[] notes = { 523.3f, 659.3f, 784f, 1046.5f };
        for (int k = 0; k < notes.Length; k++) Mix(b, Bell(notes[k], 1.2f, 0.6f), k * 0.12f, 0.6f);
        Normalize(b, 0.6f);
        return b;
    }

    // quest / achievement done: a quick rising arpeggio and a bright chord that rings out
    static float[] Achievement()
    {
        var b = Buf(2.4f);
        float[] run = { 392f, 523.3f, 659.3f, 784f };
        for (int k = 0; k < run.Length; k++) Mix(b, Bell(run[k], 0.7f, 0.35f), k * 0.09f, 0.45f);
        float[] chord = { 523.3f, 659.3f, 784f, 1046.5f };
        foreach (var f in chord) Mix(b, Bell(f, 1.9f, 0.9f), 0.42f, 0.35f);
        Mix(b, Bell(1568f, 1.4f, 0.5f), 0.5f, 0.12f); // sparkle on top
        Normalize(b, 0.62f);
        return b;
    }

    static float[] UiClick()
    {
        var b = Buf(0.06f);
        for (int i = 0; i < b.Length; i++) { float t = i / (float)SR; b[i] = Mathf.Sin(TwoPi * 1100f * t) * Env(t, 0.002f, 0.012f); }
        Normalize(b, 0.3f);
        return b;
    }

    static float[] UiSweep(bool up)
    {
        var b = Noise(0.24f); float y = 0f, ph = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SR, u = Mathf.Min(1f, t / 0.2f);
            if (!up) u = 1f - u;
            float c = 1f - Mathf.Exp(-TwoPi * (500f + 2000f * u) / SR);
            y += c * (b[i] - y);
            ph += TwoPi * (400f + 300f * u) / SR;
            float env = Mathf.Sin(Mathf.PI * Mathf.Min(1f, t / 0.22f));
            b[i] = (y * 0.5f + Mathf.Sin(ph) * 0.3f) * env;
        }
        Normalize(b, up ? 0.35f : 0.3f);
        return b;
    }
}
