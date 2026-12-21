using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Shuttle interior furniture from the Meshy models (storage locker, suit locker, holo nav table, life support
/// console, survival pod):
/// - a prefab for each in Assets/Prefabs/Interior (model scaled to its real size for the astronaut, front = local +z,
///   pivot on the floor, solid box collider); the storage locker also gets a 3×3 <see cref="Inventory"/> + <see cref="StorageLocker"/>;
/// - the "Depolama Dolabı" item (Item_storage_locker, placeable: right-click > Place) and its guide recipe;
/// - the furniture placed along the walls of "ShuttleInterior" (child "Furniture"; replaced on each run).
/// Menu: Tools > World > Furnish Shuttle Interior. Run it after Tools > World > Build Shuttle Interior.
/// </summary>
public static class InteriorFurnitureBuilder
{
    const string M = "Assets/MeshyImports/";
    const string PrefabFolder = "Assets/Prefabs/Interior";
    public const string StorageLockerPrefab = PrefabFolder + "/StorageLocker.prefab";

    struct Spec
    {
        public string name, fbx;
        public float heightMeters, yaw; // yaw turns the model so its front ends up at +z
        public Spec(string name, string fbx, float heightMeters, float yaw = 0f) { this.name = name; this.fbx = fbx; this.heightMeters = heightMeters; this.yaw = yaw; }
    }

    static readonly Spec[] Specs =
    {
        new Spec("StorageLocker", M + "Spaceship_Locker_Remesh_10k_20261208_161917/Meshy_AI_Spaceship_Locker_Remesh_10k_20261208_texture_remesh_tri.fbx", 2.4f),
        new Spec("SuitLocker", M + "Astro_Locker_Remesh_10k_20261208_160123/Meshy_AI_Astro_Locker_Remesh_10k_20261208_texture_remesh_tri.fbx", 2.4f),
        new Spec("HoloNavTable", M + "Holo_Nav_Table_Remesh_10k_20261208_155918/Meshy_AI_Holo_Nav_Table_Remesh_10k_20261208_texture_remesh_tri.fbx", 2.0f),
        new Spec("LifeSupportConsole", M + "Life_Support_Console_Remesh_10k_20261208_160901/Meshy_AI_Life_Support_Console_Remesh_10k_20261208_texture_remesh_tri.fbx", 2.0f),
        new Spec("SurvivalPod", M + "Survival_Pod_Remesh_10k_20261208_162936/Meshy_AI_Survival_Pod_Remesh_10k_20261208_texture_remesh_tri.fbx", 2.3f),
    };

    // Heights (metres) were raised on 2026-12-11: the room is large, at true size the pieces looked tiny.
    // Layout in kit metres from the room's middle: x east, z north. Walls stand at ±9 m; the entrance (south, x≈0)
    // and the middle of each wall (bed east, wall console north, pipes west) stay free.
    struct Spot { public string prefab; public float x, z; public string wall; public Spot(string p, float x, float z, string wall) { prefab = p; this.x = x; this.z = z; this.wall = wall; } }
    static readonly Spot[] Layout =
    {
        new Spot("HoloNavTable", 0f, 1f, null),
        new Spot("LifeSupportConsole", -5.2f, 0f, "N"),
        new Spot("StorageLocker", 5.5f, 0f, "N"),
        new Spot("StorageLocker", 0f, 5.5f, "W"),
        new Spot("StorageLocker", 0f, -5.5f, "W"),
        new Spot("SurvivalPod", 0f, 5.6f, "E"),
        new Spot("SurvivalPod", 0f, -5.6f, "E"),
        new Spot("SuitLocker", -4.4f, 0f, "S"),
        new Spot("SuitLocker", -5.8f, 0f, "S"),
        new Spot("SuitLocker", 4.4f, 0f, "S"),
        new Spot("SuitLocker", 5.8f, 0f, "S"),
    };
    const float WallInner = 9f;     // kit metres from the middle to the wall's lower ledge
    const float WallGap = 0.05f;

    [MenuItem("Tools/World/Furnish Shuttle Interior")]
    public static void Build()
    {
        var player = Object.FindAnyObjectByType<AstronautController>();
        var interior = GameObject.Find("ShuttleInterior");
        if (player == null || interior == null) { Debug.LogError("[Furniture] Open SampleScene and run Tools > World > Build Shuttle Interior first."); return; }
        var cc = player.GetComponent<CharacterController>();
        float m = cc.height * player.transform.lossyScale.y / player.characterHeightMeters; // world units per metre

        if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/Prefabs", "Interior");
        foreach (var s in Specs) MakePrefab(s, m);

        MakeLockerItem();

        // ---- place ----
        var old = interior.transform.Find("Furniture");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var root = new GameObject("Furniture");
        Undo.RegisterCreatedObjectUndo(root, "Furnish shuttle interior");
        root.transform.SetParent(interior.transform, false);

        Vector3 o = interior.transform.position;
        float floorY = o.y;
        if (Physics.Raycast(o + Vector3.up * 0.6f, Vector3.down, out var fh, 2f, ~0, QueryTriggerInteraction.Ignore)) floorY = fh.point.y;
        Vector3 center = new Vector3(o.x, floorY, o.z);

        int n = 0;
        foreach (var spot in Layout)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + spot.prefab + ".prefab");
            var box = prefab.GetComponent<BoxCollider>();
            float halfDepth = box.size.z * 0.5f - box.center.z; // pivot to back face
            Vector3 local; Quaternion rot;
            float d = WallInner * m - WallGap * m - halfDepth;
            switch (spot.wall)
            {
                case "N": local = new Vector3(spot.x * m, 0f, d); rot = Quaternion.LookRotation(Vector3.back); break;
                case "S": local = new Vector3(spot.x * m, 0f, -d); rot = Quaternion.LookRotation(Vector3.forward); break;
                case "E": local = new Vector3(d, 0f, spot.z * m); rot = Quaternion.LookRotation(Vector3.left); break;
                case "W": local = new Vector3(-d, 0f, spot.z * m); rot = Quaternion.LookRotation(Vector3.right); break;
                default: local = new Vector3(spot.x * m, 0f, spot.z * m); rot = Quaternion.LookRotation(Vector3.back); break; // faces the entrance
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            go.name = spot.prefab + "_" + (++n);
            go.transform.SetPositionAndRotation(center + local, rot);
        }

        EditorSceneManager.MarkSceneDirty(interior.scene);
        Debug.Log($"[Furniture] {n} pieces placed in ShuttleInterior (scale {m:0.000} units/m)");
    }

    static void MakePrefab(Spec s, float m)
    {
        OrePrefabBuilder.FixMaterial(s.fbx);
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(s.fbx);
        if (src == null) { Debug.LogError("[Furniture] Missing model " + s.fbx); return; }

        var root = new GameObject(s.name);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(src);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localRotation = Quaternion.Euler(0f, s.yaw, 0f) * model.transform.localRotation;

        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = Bounds(rs);
        model.transform.localScale *= s.heightMeters * m / b.size.y;
        b = Bounds(rs);
        model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = Bounds(rs);
        foreach (var r in rs) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }

        var box = root.AddComponent<BoxCollider>();
        box.center = b.center; box.size = b.size;

        if (s.name == "StorageLocker")
        {
            var inv = root.AddComponent<Inventory>();
            inv.size = 9;
            root.AddComponent<StorageLocker>();
        }
        // the holo table and the life support console open the terraforming control centre (E)
        if (s.name == "HoloNavTable" || s.name == "LifeSupportConsole") root.AddComponent<TerraformConsole>();

        PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/" + s.name + ".prefab");
        Object.DestroyImmediate(root);
    }

    /// <summary>The craftable, placeable "Depolama Dolabı" item and its recipe in the guide.</summary>
    static void MakeLockerItem()
    {
        var spec = Specs.First(x => x.name == "StorageLocker");
        var item = ItemsBuilder.MakeSupply("storage_locker", "item.storage_locker", spec.fbx, ItemDefinition.Category.Furniture, 2, 0.12f, false,
            ItemDefinition.UseEffect.None, 0f);
        item.placePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StorageLockerPrefab);
        EditorUtility.SetDirty(item);
        AssetDatabase.SaveAssets();
        GuideBuilder.CreateExampleEntries(); // adds/updates Recipe_StorageLocker
    }

    static Bounds Bounds(Renderer[] rs)
    {
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
