using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Makes the playable game for other people (Tools > Build > ...): sets the game's name, icon and window
/// settings, makes sure the shaders that are only found by name at runtime are in the build, builds the
/// localization (Addressables) content, then builds Windows (Planet Saver.exe) and / or macOS (Planet Saver.app)
/// players into Builds/ next to the project. Zip the folders to send them.
/// </summary>
public static class GameBuilder
{
    public const string GameName = "Planet Saver";
    const string BuildRoot = "Builds";
    const string IconPath = "Assets/UI/AppIcon.png";

    // shaders created with Shader.Find at runtime: not referenced by any asset, so the build would drop them
    static readonly string[] RuntimeShaders = { "Custom/WindPlant", "Custom/GroundCover", "Custom/GroundDetail", "Custom/Beacon", "Custom/Stars" };

    [MenuItem("Tools/Build/Build Game (Windows + Mac)")]
    public static void BuildAll()
    {
        Prepare();
        Build(BuildTarget.StandaloneWindows64);
        Build(BuildTarget.StandaloneOSX);
    }

    [MenuItem("Tools/Build/Build Game (Windows)")]
    public static void BuildWindows() { Prepare(); Build(BuildTarget.StandaloneWindows64); }

    [MenuItem("Tools/Build/Build Game (Mac)")]
    public static void BuildMac() { Prepare(); Build(BuildTarget.StandaloneOSX); }

    /// <summary>Player settings, icon, always-included shaders and the localization content.</summary>
    public static void Prepare()
    {
        PlayerSettings.productName = GameName;
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.planetsaver.game");
        PlayerSettings.bundleVersion = "1.4.1";
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.runInBackground = true;       // online co-op: a host in another window must keep the world running
        PlayerSettings.visibleInBackground = false;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

        var icon = MakeIcon();
        if (icon != null) PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);

        AlwaysInclude(RuntimeShaders);

        // the localization tables are Addressables: build their content so the player finds its texts
        AddressableAssetSettings.CleanPlayerContent();
        AddressableAssetSettings.BuildPlayerContent(out var addr);
        if (!string.IsNullOrEmpty(addr.Error)) Debug.LogError("[Build] Addressables: " + addr.Error);
        AssetDatabase.SaveAssets();
    }

    public static BuildReport Build(BuildTarget target)
    {
        bool windows = target == BuildTarget.StandaloneWindows64;
        string folder = Path.Combine(BuildRoot, windows ? "PlanetSaver-Windows" : "PlanetSaver-Mac");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, GameName + (windows ? ".exe" : ".app"));

        var scenes = new List<string>();
        foreach (var s in EditorBuildSettings.scenes) if (s.enabled) scenes.Add(s.path);
        var options = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = path,
            target = target,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        var sum = report.summary;
        Debug.Log($"[Build] {target}: {sum.result}, {sum.totalSize / 1048576} MB, {sum.totalErrors} errors, {sum.totalWarnings} warnings, {sum.totalTime:mm\\:ss} → {path}");
        return report;
    }

    static void AlwaysInclude(string[] names)
    {
        var settings = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(settings);
        var list = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (var n in names)
        {
            var shader = Shader.Find(n);
            if (shader == null) { Debug.LogWarning("[Build] shader not found: " + n); continue; }
            bool present = false;
            for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) present = true;
            if (present) continue;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
        }
        so.ApplyModifiedProperties();
    }

    // A simple app icon drawn in code: half red Mars, half green, with a soft blue atmosphere.
    static Texture2D MakeIcon()
    {
        if (!File.Exists(IconPath))
        {
            const int S = 512;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color[S * S];
            float r = S * 0.4f, c = S * 0.5f;
            var light = new Vector3(-0.5f, 0.6f, 0.65f).normalized;
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f - c) / r, dy = (y + 0.5f - c) / r, d = Mathf.Sqrt(dx * dx + dy * dy);
                Color col = new Color(0.05f, 0.06f, 0.12f, 1f); // night sky
                float glow = Mathf.Clamp01(1f - Mathf.Abs(d - 1.03f) / 0.08f);
                col = Color.Lerp(col, new Color(0.45f, 0.75f, 1f), glow * 0.8f);
                if (d < 1f)
                {
                    var n = new Vector3(dx, dy, Mathf.Sqrt(1f - d * d));
                    float shade = Mathf.Clamp01(Vector3.Dot(n, light) * 0.85f + 0.25f);
                    float noise = Mathf.PerlinNoise(x * 0.02f, y * 0.02f) * 0.6f + Mathf.PerlinNoise(x * 0.07f, y * 0.07f) * 0.4f;
                    // the green spreads from the lower left over the red planet
                    bool green = (dx + dy) + (noise - 0.5f) * 0.8f < -0.05f;
                    var land = green ? Color.Lerp(new Color(0.18f, 0.45f, 0.16f), new Color(0.4f, 0.68f, 0.26f), noise)
                                     : Color.Lerp(new Color(0.55f, 0.2f, 0.1f), new Color(0.86f, 0.45f, 0.24f), noise);
                    col = land * shade;
                    col = Color.Lerp(col, new Color(0.5f, 0.8f, 1f), Mathf.Pow(d, 6f) * 0.5f); // thin atmosphere at the rim
                    col.a = Mathf.Clamp01((1f - d) * r);
                    col = Color.Lerp(new Color(0.05f, 0.06f, 0.12f, 1f), new Color(col.r, col.g, col.b, 1f), col.a);
                }
                px[y * S + x] = col;
            }
            tex.SetPixels(px); tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
            File.WriteAllBytes(IconPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(IconPath);
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
    }
}
