using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Gives the lab furniture and the building panels their jobs (Tools > World > Activate Lab Devices and Panels;
/// also called by MachineBuilder when it rebuilds the lab prefabs):
/// workbench / BioCore server / DSU-1 detector get a <see cref="LabDevice"/> (E opens its page), the
/// sterilization chamber a 5-slot <see cref="LabStorage"/> that makes food fresh again, the liquid nitrogen tank
/// a 9-slot one that keeps everything from spoiling. The floor / wall panels and lab floor / wall / ceiling
/// panels become placeable <see cref="BuildPiece"/>s (3 m grid) built from simple shapes in Assets/Prefabs/Building.
/// </summary>
public static class LabFunctionsBuilder
{
    const string InteriorFolder = "Assets/Prefabs/Interior", BuildFolder = "Assets/Prefabs/Building", MatFolder = "Assets/Items/Materials";

    [MenuItem("Tools/World/Activate Lab Devices and Panels")]
    public static void Run()
    {
        foreach (var (id, prefab) in new[] { ("lab_workbench", "Lab_Workbench"), ("lab_server", "Lab_BioCoreServer"), ("lab_detector", "Lab_DetectorModule"),
                                             ("lab_sterilizer", "Lab_SterilizationChamber"), ("lab_cryo_tank", "Lab_CryoTank") })
        {
            string path = InteriorFolder + "/" + prefab + ".prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { Debug.LogWarning("[Lab] missing " + path); continue; }
            var root = PrefabUtility.LoadPrefabContents(path);
            AddFunction(root, id);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
        BuildPanels();
        AssetDatabase.SaveAssets();
        Debug.Log("[Lab] Laboratuvar cihazları ve paneller etkinleştirildi.");
    }

    /// <summary>Adds the device's working parts to a lab prefab root (removes the old guide terminal).</summary>
    public static void AddFunction(GameObject root, string id)
    {
        foreach (var t in root.GetComponents<LabDevice>()) Object.DestroyImmediate(t, true);
        foreach (var t in root.GetComponents<LabStorage>()) Object.DestroyImmediate(t, true);
        switch (id)
        {
            case "lab_workbench": root.AddComponent<LabDevice>().kind = LabDevice.Kind.Workbench; break;
            case "lab_server": root.AddComponent<LabDevice>().kind = LabDevice.Kind.Server; break;
            case "lab_detector": root.AddComponent<LabDevice>().kind = LabDevice.Kind.Detector; break;
            case "lab_sterilizer": Storage(root, 5, LabStorage.Mode.Sterilize); break;
            case "lab_cryo_tank": Storage(root, 9, LabStorage.Mode.Freeze); break;
        }
    }

    static void Storage(GameObject root, int slots, LabStorage.Mode mode)
    {
        var inv = root.GetComponent<Inventory>() ?? root.AddComponent<Inventory>();
        inv.size = slots;
        root.AddComponent<LabStorage>().mode = mode;
    }

    // ---- building panels ---------------------------------------------------------------------------------------

    public static void BuildPanels()
    {
        if (!AssetDatabase.IsValidFolder(BuildFolder)) AssetDatabase.CreateFolder("Assets/Prefabs", "Building");
        float m = UnitsPerMeter();
        var iron = Mat("Build_Iron", new Color(0.42f, 0.34f, 0.3f), 0.75f, 0.35f);
        var ironDark = Mat("Build_IronDark", new Color(0.2f, 0.19f, 0.2f), 0.6f, 0.4f);
        var alu = Mat("Build_Aluminium", new Color(0.76f, 0.78f, 0.81f), 0.85f, 0.65f);
        var concrete = Mat("Build_Foundation", new Color(0.36f, 0.32f, 0.3f), 0f, 0.1f);
        var white = Mat("Build_LabWhite", new Color(0.9f, 0.92f, 0.94f), 0.05f, 0.55f);
        var grey = Mat("Build_LabGrey", new Color(0.45f, 0.48f, 0.52f), 0.3f, 0.5f);
        var seam = Mat("Build_LabSeam", new Color(0.25f, 0.27f, 0.3f), 0.2f, 0.4f);
        var cyan = Glow("Build_LabGlow", new Color(0.3f, 0.85f, 1f), 2.2f);
        var lamp = Glow("Build_LabLamp", new Color(1f, 0.96f, 0.88f), 2.6f);
        var glass = Glow("Build_LabGlass", new Color(0.12f, 0.25f, 0.35f), 0.6f);

        // plain iron floor and wall
        Piece("Floor_Iron", "floor_panel", BuildPiece.Kind.Floor, false, m, t =>
        {
            Box(t, new Vector3(0f, -0.1f, 0f), new Vector3(3f, 0.2f, 3f), iron);
            Box(t, new Vector3(0f, 0.005f, 0f), new Vector3(2.6f, 0.02f, 2.6f), ironDark);
            for (int i = -1; i <= 1; i += 2) Box(t, new Vector3(i * 0.75f, 0.018f, 0f), new Vector3(0.08f, 0.02f, 2.6f), iron);
            Box(t, new Vector3(0f, -0.75f, 0f), new Vector3(2.9f, 1.1f, 2.9f), concrete, false);
        });
        Piece("Wall_Iron", "wall_panel", BuildPiece.Kind.Wall, false, m, t =>
        {
            Box(t, new Vector3(0f, 1.5f, 0f), new Vector3(3f, 3f, 0.18f), iron);
            Frame(t, alu);
            for (int i = 1; i <= 2; i++) Box(t, new Vector3(0f, i * 1f, 0f), new Vector3(2.7f, 0.1f, 0.24f), ironDark);
        });
        // lab floor, wall and ceiling
        Piece("Floor_Lab", "lab_floor_panel", BuildPiece.Kind.Floor, true, m, t =>
        {
            Box(t, new Vector3(0f, -0.1f, 0f), new Vector3(3f, 0.2f, 3f), grey);
            Box(t, new Vector3(0f, 0.004f, 0f), new Vector3(2.92f, 0.02f, 2.92f), white);
            for (int i = -1; i <= 1; i++)
            {
                Box(t, new Vector3(i * 0.975f + 0.4875f * 0f, 0.012f, 0f), new Vector3(0.025f, 0.02f, 2.92f), seam, false);
                Box(t, new Vector3(0f, 0.012f, i * 0.975f), new Vector3(2.92f, 0.02f, 0.025f), seam, false);
            }
            Box(t, new Vector3(0f, 0.012f, 1.42f), new Vector3(2.7f, 0.02f, 0.05f), cyan, false);
            Box(t, new Vector3(0f, -0.75f, 0f), new Vector3(2.9f, 1.1f, 2.9f), concrete, false);
        });
        Piece("Wall_Lab", "lab_wall_panel", BuildPiece.Kind.Wall, true, m, t =>
        {
            Box(t, new Vector3(0f, 1.5f, 0f), new Vector3(3f, 3f, 0.18f), white);
            Frame(t, grey);
            Box(t, new Vector3(0f, 0.35f, 0f), new Vector3(2.7f, 0.55f, 0.22f), grey);
            Box(t, new Vector3(0f, 1.2f, 0f), new Vector3(2.7f, 0.05f, 0.22f), cyan, false);
            Box(t, new Vector3(0f, 2.05f, 0f), new Vector3(1.7f, 0.85f, 0.21f), glass, false);
            Box(t, new Vector3(0f, 2.05f, 0f), new Vector3(1.8f, 0.95f, 0.2f), seam, false);
        });
        Piece("Ceiling_Lab", "lab_ceiling_panel", BuildPiece.Kind.Ceiling, true, m, t =>
        {
            Box(t, new Vector3(0f, 0.06f, 0f), new Vector3(3f, 0.12f, 3f), white);
            Box(t, new Vector3(0f, 0.14f, 0f), new Vector3(2.9f, 0.04f, 2.9f), grey, false);
            Box(t, new Vector3(0f, -0.005f, 0f), new Vector3(1.5f, 0.02f, 1.5f), lamp, false);
            var light = new GameObject("Lamp").AddComponent<Light>();
            light.transform.SetParent(t, false);
            light.transform.localPosition = new Vector3(0f, -0.35f, 0f);
            light.type = LightType.Point;
            light.range = 7f; // in model metres, scaled with the panel below
            light.intensity = 1.6f;
            light.color = new Color(1f, 0.95f, 0.86f);
            light.shadows = LightShadows.None;
        });
    }

    delegate void Shape(Transform model);

    static void Piece(string name, string itemId, BuildPiece.Kind kind, bool lab, float m, Shape shape)
    {
        var root = new GameObject(name);
        var model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        model.localScale = Vector3.one * m; // built in metres
        shape(model);
        foreach (var l in model.GetComponentsInChildren<Light>()) l.range *= m;
        var piece = root.AddComponent<BuildPiece>();
        piece.kind = kind; piece.lab = lab;
        var box = root.AddComponent<BoxCollider>();
        switch (kind)
        {
            case BuildPiece.Kind.Floor: box.center = new Vector3(0f, -0.1f, 0f) * m; box.size = new Vector3(3f, 0.2f, 3f) * m; break;
            case BuildPiece.Kind.Wall: box.center = new Vector3(0f, 1.5f, 0f) * m; box.size = new Vector3(3f, 3f, 0.2f) * m; break;
            default: box.center = new Vector3(0f, 0.08f, 0f) * m; box.size = new Vector3(3f, 0.16f, 3f) * m; break;
        }
        string path = BuildFolder + "/" + name + ".prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);

        var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Items/Item_" + itemId + ".asset");
        if (item == null) { Debug.LogWarning("[Lab] no item " + itemId); return; }
        item.placePrefab = prefab;
        EditorUtility.SetDirty(item);
    }

    static void Frame(Transform t, Material mat)
    {
        Box(t, new Vector3(0f, 0.075f, 0f), new Vector3(3f, 0.15f, 0.24f), mat);
        Box(t, new Vector3(0f, 2.925f, 0f), new Vector3(3f, 0.15f, 0.24f), mat);
        Box(t, new Vector3(-1.425f, 1.5f, 0f), new Vector3(0.15f, 3f, 0.24f), mat);
        Box(t, new Vector3(1.425f, 1.5f, 0f), new Vector3(0.15f, 3f, 0.24f), mat);
    }

    static void Box(Transform parent, Vector3 pos, Vector3 size, Material mat, bool shadows = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
    }

    static Material Mat(string name, Color color, float metallic, float smoothness)
    {
        string path = MatFolder + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Glow(string name, Color color, float strength)
    {
        var mat = Mat(name, color, 0f, 0.8f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", color * strength);
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // world units per metre: the player's height over its real height (as MachineBuilder does)
    static float UnitsPerMeter()
    {
        var mover = Object.FindAnyObjectByType<AstronautController>();
        var cc = mover != null ? mover.GetComponent<CharacterController>() : null;
        return cc != null ? cc.height * mover.transform.lossyScale.y / mover.characterHeightMeters : 0.211f;
    }
}
