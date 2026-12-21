using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Makes ore prefabs (Assets/Prefabs/World/Ore_*.prefab) from Meshy models, in the same shape as the existing ones:
/// root with BoxCollider + <see cref="ResourceNode"/> + LODGroup + <see cref="Harvestable"/>, and a "Model" child
/// scaled to <c>size</c> and resting on the ground. Also fixes the model's material, adds the ores to the
/// <see cref="ResourceSpawner"/> in the open scene and then runs <see cref="ItemsBuilder.Build"/> (items, icons,
/// drops, chest loot). Menu: Tools > Items > Build New Ores. Safe to run again.
/// </summary>
public static class OrePrefabBuilder
{
    const string M = "Assets/MeshyImports/";

    struct OreSpec
    {
        public string id, fbx; public float size, weight;
        public OreSpec(string id, string fbx, float size, float weight) { this.id = id; this.fbx = fbx; this.size = size; this.weight = weight; }
    }

    // weight = how often the spawner picks it (stone 3, copper 2, crystal 1, ...)
    static readonly OreSpec[] NewOres =
    {
        new OreSpec("turquoise", M + "Turquoise_Copper_Ore_20261203_152013/Meshy_AI_Turquoise_Copper_Ore_20261203_texture_remesh_tri.fbx", 0.20f, 1.5f),
        new OreSpec("gold", M + "meshy_model_20261203_152142/Meshy_AI_Gold_game_style_minerai_gisement_20261203_texture_remesh_tri.fbx", 0.19f, 0.6f),
        new OreSpec("olivine", M + "meshy_model_20261203_152623/Meshy_AI_underwater_rock_formation_20261203_texture_remesh_tri.fbx", 0.21f, 1.5f),
        new OreSpec("meteorite", M + "Midnight_Meteorite/Meshy_AI_Midnight_Meteorite_20261203_texture_remesh_tri.fbx", 0.20f, 0.8f),
    };

    [MenuItem("Tools/Items/Build New Ores")]
    public static void Build()
    {
        foreach (var o in NewOres) MakeOre(o);
        AssetDatabase.SaveAssets();
        ItemsBuilder.Build();
        AddToSpawner();
    }

    static void MakeOre(OreSpec o)
    {
        FixMaterial(o.fbx);
        string path = "Assets/Prefabs/World/Ore_" + char.ToUpperInvariant(o.id[0]) + o.id.Substring(1) + ".prefab";

        var root = new GameObject(Path.GetFileNameWithoutExtension(path));
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(o.fbx));
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);

        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = Encapsulate(rs);
        model.transform.localScale *= o.size / Mathf.Max(b.size.x, b.size.y, b.size.z);
        b = Encapsulate(rs);
        model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = Encapsulate(rs);

        var box = root.AddComponent<BoxCollider>();
        box.center = b.center; box.size = b.size;

        var node = root.AddComponent<ResourceNode>();
        node.kind = ResourceNode.Kind.Ore;
        node.resourceId = o.id;
        node.yield = new Vector2Int(1, 3);
        node.footprintRadius = Mathf.Max(b.extents.x, b.extents.z) * 1.1f;

        // Same as the other ores: one LOD, culled when tiny on screen (thousands of ores on the map).
        var lod = root.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(0.005f, rs) });
        lod.localReferencePoint = b.center;
        lod.size = Mathf.Max(b.size.x, b.size.y, b.size.z);

        root.AddComponent<Harvestable>();
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        Debug.Log($"[OrePrefabBuilder] {path}");
    }

    /// <summary>
    /// Meshy models come either from the Bridge (folder has Material.001.mat) or from a zip (textures only).
    /// Points the FBX's embedded material at a proper URP material so it doesn't render white.
    /// </summary>
    public static void FixMaterial(string fbx)
    {
        string dir = Path.GetDirectoryName(fbx).Replace('\\', '/');
        string matPath = dir + "/Material.001.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            string baseName = Path.GetFileNameWithoutExtension(fbx);
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + baseName + ".png");
            string normalPath = dir + "/" + baseName + "_normal.png";
            if (AssetImporter.GetAtPath(normalPath) is TextureImporter ni && ni.textureType != TextureImporterType.NormalMap)
            {
                ni.textureType = TextureImporterType.NormalMap;
                ni.SaveAndReimport();
            }
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);

            matPath = dir + "/" + new DirectoryInfo(dir).Name.Replace("_", "") + ".mat";
            mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_MainTex", albedo);
            if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.EnableKeyword("_NORMALMAP"); }
            mat.SetFloat("_Metallic", 0.2f);
            mat.SetFloat("_Smoothness", 0.5f);
            EditorUtility.SetDirty(mat);
        }

        var imp = (ModelImporter)AssetImporter.GetAtPath(fbx);
        bool changed = false;
        foreach (var m in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>())
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name);
            if (!imp.GetExternalObjectMap().TryGetValue(id, out var cur) || cur != mat) { imp.AddRemap(id, mat); changed = true; }
        }
        if (changed) imp.SaveAndReimport();
    }

    static void AddToSpawner()
    {
        var spawner = Object.FindAnyObjectByType<ResourceSpawner>();
        if (spawner == null) { Debug.LogWarning("[OrePrefabBuilder] No ResourceSpawner in the open scene; add the new ores to it by hand."); return; }
        Undo.RecordObject(spawner, "Add new ores");
        var list = spawner.ores.ToList();
        foreach (var o in NewOres)
        {
            string path = "Assets/Prefabs/World/Ore_" + char.ToUpperInvariant(o.id[0]) + o.id.Substring(1) + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<ResourceNode>(path);
            if (prefab == null) continue;
            int i = list.FindIndex(e => e.prefab == prefab);
            var entry = i >= 0 ? list[i] : new ResourceSpawner.Entry { prefab = prefab, scaleRange = new Vector2(0.85f, 1.2f) };
            entry.weight = o.weight;
            if (i >= 0) list[i] = entry; else list.Add(entry);
        }
        spawner.ores = list.ToArray();
        EditorUtility.SetDirty(spawner);
        EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
    }

    static Bounds Encapsulate(Renderer[] rs)
    {
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
