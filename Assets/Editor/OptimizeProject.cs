using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Project clean-up and performance pass (safe to run again):
/// - removes the copies of Meshy models that the Bridge drops at the world origin of the open scenes
///   (root prefab instances of a model with nothing on them; 25 of them were in SampleScene, ~420k triangles);
/// - turns on Unity 6 mesh LODs for the Meshy models (not the character and the map), so the thousands of ores
///   and the machines draw far fewer triangles in the distance;
/// - lowers the textures of small things (ores, chest, dropped items) to 1024 px;
/// - makes SSAO cheap (half resolution, normals from depth: the old DepthNormals source drew the whole scene with its
///   ~3400 ores a second time; GPU 14.4 → 8.2 ms outside) and caps the main shadow map at 2048 px / 2 cascades;
/// - trims the shuttle interior's kit lamps (<see cref="TuneInteriorLights"/>): inside the shuttle they cost 26 → 74 FPS.
/// Menu: Tools > Optimize > Optimize Project (in SampleScene; MainMenu is checked too).
/// </summary>
public static class OptimizeProject
{
    const string Meshy = "Assets/MeshyImports";
    static readonly string[] Scenes = { "Assets/Scenes/SampleScene.unity", "Assets/Scenes/MainMenu.unity" };
    // the character (skinned, animated) and the terrain (its mesh is also the ground collider) keep their meshes
    static readonly string[] KeepFullMesh = { "Astronaut_Remeshed", "Desert_Crater_Basin" };
    const int SmallTextureSize = 1024;

    [MenuItem("Tools/Optimize/Optimize Project")]
    public static void Run()
    {
        int strays = 0;
        foreach (var path in Scenes) strays += RemoveStrays(path);
        int lods = EnableMeshLods();
        int textures = ShrinkSmallTextures();
        TuneRenderers();
        var interior = GameObject.Find("ShuttleInterior");
        if (interior != null) { TuneInteriorLights(interior); EditorSceneManager.SaveScene(interior.scene); }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Optimize] removed {strays} stray models, mesh LODs on {lods} models, {textures} textures set to {SmallTextureSize}px");
    }

    // Root objects that are just an imported Meshy model (no scripts, no colliders) are leftovers of the Bridge.
    static int RemoveStrays(string scenePath)
    {
        var open = EditorSceneManager.GetSceneByPath(scenePath);
        bool wasLoaded = open.IsValid() && open.isLoaded;
        var scene = wasLoaded ? open : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
        int removed = 0;
        foreach (var go in scene.GetRootGameObjects())
        {
            var src = PrefabUtility.GetCorrespondingObjectFromSource(go);
            string p = src != null ? AssetDatabase.GetAssetPath(src) : "";
            if (!p.StartsWith(Meshy) || KeepFullMesh.Any(p.Contains)) continue; // the map and the characters stay
            bool onlyModel = go.GetComponentsInChildren<Component>(true).All(c => c is Transform || c is Renderer || c is MeshFilter || c is Animator);
            if (!onlyModel) continue;
            Debug.Log($"[Optimize] {scene.name}: removed stray '{go.name}' ({p})");
            Undo.DestroyObjectImmediate(go);
            removed++;
        }
        if (removed > 0) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
        if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
        return removed;
    }

    static int EnableMeshLods()
    {
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Meshy }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (KeepFullMesh.Any(path.Contains)) continue;
            if (!(AssetImporter.GetAtPath(path) is ModelImporter imp) || imp.generateMeshLods) continue;
            imp.generateMeshLods = true;
            imp.SaveAndReimport();
            n++;
        }
        return n;
    }

    // Textures used by ore / chest / dropped-item prefabs (they are small on screen; there are thousands of ores).
    static int ShrinkSmallTextures()
    {
        var prefabs = new List<string>();
        prefabs.AddRange(AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/World" }).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => !p.Contains("/Drops/") && !p.EndsWith("Shuttle.prefab")));
        // dropped items that only ever appear small (supplies, seeds, ores); machine / furniture drops share their big models
        foreach (var id in new[] { "food", "water", "oxygen_tank", "circuit_board", "seed_grass", "seed_flower" })
            prefabs.Add("Assets/Prefabs/World/Drops/Drop_" + id + ".prefab");

        var textures = new HashSet<string>();
        foreach (var dep in AssetDatabase.GetDependencies(prefabs.ToArray(), true))
            if (dep.StartsWith(Meshy) && AssetImporter.GetAtPath(dep) is TextureImporter) textures.Add(dep);

        int n = 0;
        foreach (var t in textures)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(t);
            if (ti.maxTextureSize <= SmallTextureSize) continue;
            ti.maxTextureSize = SmallTextureSize;
            ti.SaveAndReimport();
            n++;
        }
        return n;
    }

    /// <summary>
    /// The Creepy Cat kit's lamps are "Baked" lights, but nothing is baked in this project, so Unity draws all 79 of
    /// them in real time, 24 with soft shadows (each shadowed point light renders the room 6 more times: 3.4M
    /// triangles, ~26 FPS inside the shuttle). Keeps the look with far fewer lights: no shadows, the big white lamps
    /// off (the 4 white ceiling lights of ShuttleInteriorBuilder replace them), of each warm Up/Down strip pair only
    /// the Down one, a bit stronger. Safe to run again.
    /// </summary>
    public static void TuneInteriorLights(GameObject interior)
    {
        var lights = interior.GetComponentsInChildren<Light>(true).Where(l => l.lightmapBakeType == LightmapBakeType.Baked).ToList();
        bool firstTime = lights.Any(l => l.name.EndsWith("_Up") && l.enabled); // the Down boost must not add up on reruns
        int off = 0;
        foreach (var l in lights)
        {
            Undo.RecordObject(l, "Tune interior lights");
            l.shadows = LightShadows.None;
            if (l.name.EndsWith("_Up")) { if (l.enabled) off++; l.enabled = false; }
            else if (l.name.EndsWith("_Down")) { if (firstTime) { l.intensity *= 1.35f; l.range *= 1.25f; } }
            else if (l.range >= 1.9f) { if (l.enabled) off++; l.enabled = false; } // the kit's big white lamps
        }
        foreach (var l in interior.GetComponentsInChildren<Light>(true))
            if (l.name.StartsWith("Light_") && l.lightmapBakeType == LightmapBakeType.Realtime)
            {
                Undo.RecordObject(l, "Tune interior lights");
                var mover = Object.FindAnyObjectByType<AstronautController>();
                var cc = mover != null ? mover.GetComponent<CharacterController>() : null;
                float m = cc != null ? cc.height * mover.transform.lossyScale.y / mover.characterHeightMeters : 0.211f;
                l.intensity = 1.7f; l.range = 17f * m;
            }
        EditorSceneManager.MarkSceneDirty(interior.scene);
        Debug.Log($"[Optimize] shuttle interior: {lights.Count} kit lamps without shadows, {off} turned off");
    }

    /// <summary>SSAO on every URP renderer: half resolution, depth source, low normal samples and blur; main light shadows 2048 / 2 cascades.</summary>
    public static void TuneRenderers()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
        {
            var urp = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (urp == null) continue;
            if (urp.mainLightShadowmapResolution > 2048) urp.mainLightShadowmapResolution = 2048;
            if (urp.shadowCascadeCount > 2) urp.shadowCascadeCount = 2;
            // nothing samples the camera depth / opaque textures (soft particles are off, post effects request their own);
            // with MSAA these copies cost ~3 ms of GPU per frame over the green regions
            urp.supportsCameraDepthTexture = false;
            urp.supportsCameraOpaqueTexture = false;
            EditorUtility.SetDirty(urp);
        }
        foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
        {
            var data = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.ScriptableRendererData>(AssetDatabase.GUIDToAssetPath(guid));
            if (data == null) continue;
            foreach (var f in data.rendererFeatures)
            {
                if (f == null || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                var so = new SerializedObject(f);
                so.FindProperty("m_Settings.Downsample").boolValue = true;
                SetEnum(so, "m_Settings.Source", "Depth");
                SetEnum(so, "m_Settings.NormalSamples", "Low");
                SetEnum(so, "m_Settings.BlurQuality", "Low");
                so.ApplyModifiedProperties();
                // SSAO off: at the cheap settings it left grainy dark speckles ("mud") on machines and panels up close,
                // and at clean settings it cost several ms of GPU for a barely visible effect at intensity 0.4
                f.SetActive(false);
                EditorUtility.SetDirty(f);
            }
        }
        AssetDatabase.SaveAssets();
    }

    static void SetEnum(SerializedObject so, string path, string value)
    {
        var p = so.FindProperty(path);
        if (p == null) return;
        int i = System.Array.IndexOf(p.enumNames, value);
        if (i >= 0) p.enumValueIndex = i;
    }
}
