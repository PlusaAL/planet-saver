using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The in-game graphics settings (<see cref="GameSettings"/>) change URP assets and quality settings at runtime.
/// In the Editor those changes would outlive Play mode and could end up saved into the project.
///
/// When Play mode ends (and whenever the Editor reloads scripts outside Play mode) this guard compares the
/// values in memory with the files on disk and puts the saved values back. It only touches assets that have no
/// unsaved edits of your own (EditorUtility.IsDirty == false), and it does not depend on event order, so it also
/// works when scripts recompile during Play mode.
/// </summary>
[InitializeOnLoad]
static class GraphicsPlayModeGuard
{
    static GraphicsPlayModeGuard()
    {
        EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredEditMode) pending = true;
        };
        // Scripts reloaded (e.g. a recompile that happened while leaving Play mode): check once the Editor settles.
        pending = true;
        EditorApplication.update += OnEditorUpdate;
    }

    static bool pending;

    // Runs the check once, on the first Editor tick where nothing is playing, compiling or importing.
    static void OnEditorUpdate()
    {
        if (!pending) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        pending = false;
        RestoreFromDisk();
    }

    [MenuItem("Tools/Main Menu/Restore Graphics Settings From Disk")]
    static void RestoreFromDisk()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (asset == null || EditorUtility.IsDirty(asset)) continue;
            string text = File.ReadAllText(path);
            bool changed = false;
            if (TryFloat(text, "m_RenderScale", out float scale) && !Mathf.Approximately(asset.renderScale, scale)) { asset.renderScale = scale; changed = true; }
            if (TryFloat(text, "m_ShadowDistance", out float dist) && !Mathf.Approximately(asset.shadowDistance, dist)) { asset.shadowDistance = dist; changed = true; }
            if (TryInt(text, "m_MainLightShadowmapResolution", out int res) && asset.mainLightShadowmapResolution != res) { asset.mainLightShadowmapResolution = res; changed = true; }
            if (TryInt(text, "m_ShadowCascadeCount", out int cascades) && asset.shadowCascadeCount != cascades) { asset.shadowCascadeCount = cascades; changed = true; }
            if (changed) Debug.Log($"[GraphicsPlayModeGuard] Restored saved values of {path} after Play mode (in-game graphics settings had changed them).");
        }

        // Quality settings of the active level.
        string qPath = "ProjectSettings/QualitySettings.asset";
        if (!File.Exists(qPath)) return;
        string q = File.ReadAllText(qPath);
        string levelName = QualitySettings.names[QualitySettings.GetQualityLevel()];
        var block = Regex.Match(q, @"name: " + Regex.Escape(levelName) + @"\n(.*?)(?=\n  - serializedVersion|\n  m_PerPlatformDefaultQuality|\z)", RegexOptions.Singleline);
        if (!block.Success) return;
        string b = block.Groups[1].Value;
        if (TryInt(b, "globalTextureMipmapLimit", out int mip)) QualitySettings.globalTextureMipmapLimit = mip;
        if (TryInt(b, "anisotropicTextures", out int aniso)) QualitySettings.anisotropicFiltering = (AnisotropicFiltering)aniso;
        if (TryInt(b, "vSyncCount", out int vsync)) QualitySettings.vSyncCount = vsync;
        Application.targetFrameRate = -1;
    }

    static bool TryFloat(string text, string key, out float value)
    {
        value = 0f;
        var m = Regex.Match(text, @"\b" + key + @":\s*([-0-9.eE]+)");
        return m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    static bool TryInt(string text, string key, out int value)
    {
        value = 0;
        var m = Regex.Match(text, @"\b" + key + @":\s*(-?\d+)");
        return m.Success && int.TryParse(m.Groups[1].Value, out value);
    }
}
