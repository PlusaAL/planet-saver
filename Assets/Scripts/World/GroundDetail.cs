using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Gives the Mars map its detailed ground in every scene. Since 2026-12-20 the map's own material is swapped for
/// <c>Custom/MarsGround</c> (template <c>Resources/Ground/MarsGround</c>, built by Tools > World > Build Mars Ground):
/// tiling sand / gravel / rock layers with normal maps, tinted by the map's colour and lit with the map's normal map
/// (which keep the names <c>_BaseMap</c> / <c>_BumpMap</c>, so RegionGreenery still finds them). Without that
/// material it falls back to the older overlay (<c>Custom/GroundDetail</c> drawn over the map). Runs after each
/// scene load.
/// </summary>
public static class GroundDetail
{
    static Material overlay, template;
    static readonly Dictionary<Material, Material> swapped = new Dictionary<Material, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        OnLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    static void OnLoaded(Scene scene, LoadSceneMode mode)
    {
        if (template == null) template = Resources.Load<Material>("Ground/MarsGround");
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!root.name.StartsWith("Basic Map")) continue;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (mr.name == "Region Green Cover" || mr.name == "Ground Detail") continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var src = mr.sharedMaterial;
                if (src == null || src.shader.name == "Custom/MarsGround") continue;
                if (template != null && template.shader != null && template.shader.isSupported) { mr.sharedMaterial = Ground(src); continue; }
                AddOverlay(mr, mf);
            }
        }
    }

    // one ground material per map material (both scenes share the map's material asset)
    static Material Ground(Material src)
    {
        if (swapped.TryGetValue(src, out var m) && m != null) return m;
        m = new Material(template) { name = "MarsGround (" + src.name + ")" };
        if (src.HasProperty("_BaseMap"))
        {
            m.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
            m.SetTextureScale("_BaseMap", src.GetTextureScale("_BaseMap"));
            m.SetTextureOffset("_BaseMap", src.GetTextureOffset("_BaseMap"));
        }
        if (src.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
        swapped[src] = m;
        return m;
    }

    static void AddOverlay(MeshRenderer mr, MeshFilter mf)
    {
        if (mr.transform.Find("Ground Detail") != null) return;
        if (overlay == null)
        {
            var shader = Shader.Find("Custom/GroundDetail");
            if (shader == null) return;
            overlay = new Material(shader) { name = "GroundDetail" };
        }
        var go = new GameObject("Ground Detail");
        go.transform.SetParent(mr.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = overlay;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.layer = mr.gameObject.layer;
    }
}
