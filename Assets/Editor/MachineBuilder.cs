using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Puts the 2026-12-11 Meshy models into the game:
/// - terraforming machines (oxygen generator, heater, gas releaser, microbe unit, ice melter) and utility buildings
///   (planetary drill, weather station, satellite station): prefabs in Assets/Prefabs/Machines (front = local +z,
///   pivot on the ground, root BoxCollider) + placeable items (category Machine, right-click > Place).
///   They are big on purpose: <see cref="MachineScale"/> × the real-size heights in the calls below;
/// - lab furniture (workbench, BioCore server, DSU-1 detector, sterilization chamber, cryogenic tank): prefabs in
///   Assets/Prefabs/Interior/Lab_* + placeable, craftable items (category Furniture); the lab workbench opens the guide (E);
/// - lab wall / floor / ceiling panel items (craftable parts; the old floor/wall panels stay as they were);
/// - Ore_IceCrystal (blue cluster, gives ice) and Ore_CrystalCluster (purple cluster, gives silicon): rarer looks
///   of those ores in the resource spawner;
/// - <see cref="PlanetSystem"/> on the GuideProgress object, then the guide entries and the item database.
/// Menu: Tools > World > Build Machines and Lab. Run in SampleScene. Safe to run again.
/// </summary>
public static partial class MachineBuilder
{
    const string M = "Assets/MeshyImports/";
    const string MachineFolder = "Assets/Prefabs/Machines";
    const string InteriorFolder = "Assets/Prefabs/Interior";
    const string TechRoot = "Assets/Resources/Guide/Terraforming/";
    /// <summary>How much bigger than real size the outdoor machines are (asked for 2-3×).</summary>
    const float MachineScale = 2.5f;

    static readonly string OxygenGen = M + "oxygen_generator_remesh_20261211_190430/Meshy_AI_oxygen_generator_remesh_20261211_texture_remesh_tri.fbx";
    static readonly string Heater = M + "space_heater_remesh_30k_20261211_183428/Meshy_AI_space_heater_remesh_30k_20261211_texture_remesh_tri.fbx";
    static readonly string GasReleaser = M + "oxygen_generator_remesh_30k_20261211_185931/Meshy_AI_oxygen_generator_remesh_30k_20261211_texture_remesh_tri.fbx";
    static readonly string Biomass = M + "mars_biomass_generator_3d_20261211_190902/Meshy_AI_mars_biomass_generator_3d_20261211_texture.fbx";
    static readonly string WaterCollector = M + "mars_water_collector_3d_20261211_190316/Meshy_AI_mars_water_collector_3d_20261211_texture.fbx";
    static readonly string Drill = M + "planetary_drill_remesh_100k_20261211_184028/Meshy_AI_planetary_drill_remesh_100k_20261211_texture_remesh_tri.fbx";
    static readonly string WeatherTower = M + "mars_weather_tower_3d_20261211_190635/Meshy_AI_mars_weather_tower_3d_20261211_texture.fbx";
    static readonly string Satcom = M + "mars_satcom_station_3d_20261211_191108/Meshy_AI_mars_satcom_station_3d_20261211_texture.fbx";
    static readonly string Workbench = M + "Futuristic_Laboratory_Workbench_20261211_182525/Meshy_AI_Futuristic_Laboratory_Workbench_20261211_texture_remesh_tri.fbx";
    static readonly string Server = M + "LIFE_BioCore_Server/Meshy_AI_LIFE_BioCore_Server_20261211_texture_remesh_tri.fbx";
    static readonly string Detector = M + "LIFE_DSU-1_Detector_Module_20261211_182427/Meshy_AI_LIFE_DSU_1_Detector_Module_20261211_texture_remesh_tri.fbx";
    static readonly string Sterilizer = M + "Sterilization_Chamber/Meshy_AI_Sterilization_Chamber_20261211_texture_remesh_tri.fbx";
    static readonly string CryoTank = M + "Liquid_Nitrogen_Cryogenic_Tank/Meshy_AI_Liquid_Nitrogen_Cryogenic_Tank_20261211_texture_remesh_tri.fbx";
    static readonly string WallPanel = M + "02_laborlinks_20261211_182805/Meshy_AI_02_laborlinks_20261211_texture_remesh_tri.fbx";
    static readonly string FloorPanel = M + "meshy_model_20261211_182005/Meshy_AI_mitte_labor_20261013_texture.fbx";
    static readonly string CeilingPanel = M + "meshy_model_20261211_181945/Meshy_AI_mitte_labor_oben_20261013_texture.fbx";
    static readonly string IceCrystal = M + "meshy_model_20261211_173340/Meshy_AI_model_20261003_texture.fbx";
    static readonly string CrystalCluster = M + "Crystal_Cluster/Meshy_AI_Crystal_Cluster_20261211_texture_remesh_tri.fbx";

    // Lab furniture: item id, prefab, model, height in metres.
    struct Lab { public string id, prefab, fbx; public float height; public Lab(string i, string p, string f, float h) { id = i; prefab = p; fbx = f; height = h; } }
    static readonly Lab[] Labs =
    {
        new Lab("lab_workbench", "Lab_Workbench", Workbench, 1.15f),
        new Lab("lab_server", "Lab_BioCoreServer", Server, 2.2f),
        new Lab("lab_detector", "Lab_DetectorModule", Detector, 1.3f),
        new Lab("lab_sterilizer", "Lab_SterilizationChamber", Sterilizer, 2.0f),
        new Lab("lab_cryo_tank", "Lab_CryoTank", CryoTank, 1.6f),
    };

    [MenuItem("Tools/World/Build Machines and Lab")]
    public static void Build()
    {
        var player = Object.FindAnyObjectByType<AstronautController>();
        var progress = Object.FindAnyObjectByType<GuideProgress>();
        if (player == null || progress == null) { Debug.LogError("[Machines] Open SampleScene (with the player and GuideProgress) first."); return; }
        var cc = player.GetComponent<CharacterController>();
        float m = cc.height * player.transform.lossyScale.y / player.characterHeightMeters; // world units per metre

        if (!AssetDatabase.IsValidFolder(MachineFolder)) AssetDatabase.CreateFolder("Assets/Prefabs", "Machines");

        ItemDefinition I(string file) => AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Items/" + file + ".asset");
        TerraformingTech T(string file) => AssetDatabase.LoadAssetAtPath<TerraformingTech>(TechRoot + file + ".asset");
        var food = I("Item_food"); var water = I("Item_water");

        // ---- terraforming machines ----
        Machine("oxygen_generator", OxygenGen, 2.2f * MachineScale, m, T("Tech_OxygenGenerator"), go =>
        {
            Info(go, MachineInfo.Kind.Machine, "item.oxygen_generator");
            var zoneGo = new GameObject("OxygenZone");
            zoneGo.transform.SetParent(go.transform, false);
            var zone = zoneGo.AddComponent<OxygenZone>();
            zone.radius = 16f * m; // ~16 m of breathable air around it
            zone.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/UI/HUD/OxygenZone.mat");
        });
        Machine("heater", Heater, 1.5f * MachineScale, m, T("Tech_Heater"), go => Info(go, MachineInfo.Kind.Machine, "item.heater"));
        Machine("gas_releaser", GasReleaser, 1.9f * MachineScale, m, T("Tech_GasReleaser"), go => Info(go, MachineInfo.Kind.Machine, "item.gas_releaser"));
        Machine("microbe_unit", Biomass, 1.9f * MachineScale, m, T("Tech_MicrobeUnit"), go => Producer(go, 5, "item.microbe_unit", 300f, new[] { food }, null));
        Machine("ice_melter", WaterCollector, 2.0f * MachineScale, m, T("Tech_IceMelter"), go => Producer(go, 5, "item.ice_melter", 240f, new[] { water }, null));

        // ---- utility buildings ----
        var ores = new[] { I("Ore_Stone"), I("Ore_Copper"), I("Ore_Coal"), I("Ore_Ice"), I("Ore_Crystal"), I("Ore_Turquoise"), I("Ore_Olivine"), I("Ore_Geode") };
        Machine("planetary_drill", Drill, 2.6f * MachineScale, m, null, go => Producer(go, 9, "item.planetary_drill", 150f, ores, new[] { 3f, 2f, 2f, 2f, 1f, 1.5f, 1.2f, 0.8f }));
        Machine("weather_station", WeatherTower, 3.0f * MachineScale, m, null, go => Info(go, MachineInfo.Kind.Weather, "item.weather_station"));
        Machine("satcom_station", Satcom, 2.3f * MachineScale, m, null, go => Info(go, MachineInfo.Kind.Uplink, "item.satcom_station"));

        // ---- terraforming machines without Meshy models: simple primitive models ----
        // vegetation machines spread grass around them (VegetationSystem); the pot and the field also grow seeds
        var grassSeed = I("Item_seed_grass"); var flowerSeed = I("Item_seed_flower");
        PrimitiveMachine("seed_pot", 1.1f * MachineScale, m, T("Tech_SeedPot"), SeedPot, go =>
        {
            Producer(go, 5, "item.seed_pot", 360f, new[] { grassSeed }, null);
            Emitter(go, 0.6f, false);
        });
        PrimitiveMachine("seed_spreader", 2.6f * MachineScale, m, T("Tech_SeedSpreader"), SeedSpreader, go =>
        {
            Info(go, MachineInfo.Kind.Machine, "item.seed_spreader");
            Emitter(go, 1.5f, false);
        });
        PrimitiveMachine("flower_field", 0.8f * MachineScale, m, T("Tech_FlowerField"), FlowerField, go =>
        {
            Producer(go, 5, "item.flower_field", 480f, new[] { flowerSeed }, null);
            Emitter(go, 1f, true);
        });
        // tree sapling: real size (not MachineScale), grows on its own once the planet is warm and wet (TreeGrowth)
        PrimitiveMachine("tree_sapling", 6f, m, null, TreeShape, go =>
        {
            var e = go.AddComponent<VegetationEmitter>(); e.strength = 0.5f; e.active = false;
            var tree = go.AddComponent<TreeGrowth>();
            tree.model = go.transform.Find("Model");
            var box = go.GetComponent<BoxCollider>(); // only the trunk blocks the way
            box.center = new Vector3(0f, box.size.y * 0.5f, 0f); box.size = new Vector3(0.6f * m, box.size.y, 0.6f * m);
        }, ItemDefinition.Category.Seed);
        // ---- insects (Fauna research): they work only while the planet meets their needs (InsectColony) ----
        CraftedItemsBuilder.Build(); // larva, honey and silk items
        var larva = I("Item_insect_larva"); var honey = I("Item_honey"); var silk = I("Item_silk");
        PrimitiveMachine("larva_incubator", 1.0f * MachineScale, m, T("Tech_LarvaIncubator"), LarvaIncubator, go =>
        {
            Producer(go, 5, "item.larva_incubator", 300f, new[] { larva }, null);
            Colony(go, InsectColony.Kind.Larva, 0f, 0f, 0f, 0.05f, 0f, 0, 0f);
        });
        PrimitiveMachine("bee_hive", 1.1f * MachineScale, m, T("Tech_BeeHive"), BeeHive, go =>
        {
            Producer(go, 5, "item.bee_hive", 420f, new[] { honey }, null);
            Colony(go, InsectColony.Kind.Bee, 40f, 0f, 0f, 0.05f, 0.15f, 18, 7f);
        });
        PrimitiveMachine("butterfly_garden", 1.6f * MachineScale, m, T("Tech_ButterflyGarden"), ButterflyGarden, go =>
        {
            Producer(go, 5, "item.butterfly_garden", 600f, new[] { larva }, null); // butterflies lay eggs: more larvae
            Colony(go, InsectColony.Kind.Butterfly, 60f, 30f, 0f, 0.08f, 0.1f, 14, 9f);
            Emitter(go, 0.8f, true);
        });
        PrimitiveMachine("silkworm_farm", 1.2f * MachineScale, m, T("Tech_SilkwormFarm"), SilkwormFarm, go =>
        {
            Producer(go, 5, "item.silkworm_farm", 360f, new[] { silk }, null);
            Colony(go, InsectColony.Kind.Silkworm, 100f, 0f, 10f, 0.2f, 0f, 6, 4f);
        });

        PrimitiveMachine("orbital_mirror", 3.2f * MachineScale, m, T("Tech_OrbitalMirror"), OrbitalMirror, go => Info(go, MachineInfo.Kind.Machine, "item.orbital_mirror"));
        BuildEnergy(m); // placeable coal generator and solar panel (MachineBuilder.Energy.cs)

        // ---- lab panels (crafted parts) ----
        ItemsBuilder.MakeSupply("lab_wall_panel", "item.lab_wall_panel", WallPanel, ItemDefinition.Category.Part, 10, 0.15f, false, ItemDefinition.UseEffect.None, 0f);
        ItemsBuilder.MakeSupply("lab_floor_panel", "item.lab_floor_panel", FloorPanel, ItemDefinition.Category.Part, 10, 0.15f, false, ItemDefinition.UseEffect.None, 0f);
        ItemsBuilder.MakeSupply("lab_ceiling_panel", "item.lab_ceiling_panel", CeilingPanel, ItemDefinition.Category.Part, 10, 0.15f, false, ItemDefinition.UseEffect.None, 0f);

        // ---- lab furniture (craftable, placeable) ----
        foreach (var lab in Labs) LabItem(lab, m);
        LabFunctionsBuilder.BuildPanels(); // floor / wall / ceiling panels become placeable building pieces
        Cleanup();

        // ---- crystal ores ----
        CrystalOre("Ore_IceCrystal", IceCrystal, "Ore_Ice", "ice", 0.22f, 0.6f);
        CrystalOre("Ore_CrystalCluster", CrystalCluster, "Ore_Crystal", "crystal", 0.22f, 0.5f);

        // ---- planet values ----
        if (progress.GetComponent<PlanetSystem>() == null) Undo.AddComponent<PlanetSystem>(progress.gameObject);

        // stray model the Bridge dropped at the world origin
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(IceCrystal);
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include))
            if (go != null && go.transform.parent == null && PrefabUtility.GetCorrespondingObjectFromSource(go) == src) Undo.DestroyObjectImmediate(go);

        AssetDatabase.SaveAssets();
        CraftedItemsBuilder.Build();         // the original floor / wall panels
        GuideBuilder.CreateExampleEntries(); // machine items on the techs + recipes for machines, lab furniture, panels
        ItemsBuilder.Build();                // crystal ores get their item
        ItemDatabaseBuilder.Build();
        EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        Debug.Log("[Machines] Machines, lab furniture, lab panels and crystal ores built.");
    }

    // ---- machines ----------------------------------------------------------------------------------------------

    static void Machine(string id, string fbx, float heightMeters, float m, TerraformingTech tech, System.Action<GameObject> setup)
    {
        var root = ModelRoot(id, fbx, heightMeters * m, out _);
        if (tech != null) root.AddComponent<TerraformMachine>().tech = tech;
        setup(root);
        string path = MachineFolder + "/" + Pascal(id) + ".prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);

        var item = ItemsBuilder.MakeSupply(id, "item." + id, fbx, ItemDefinition.Category.Machine, 1, 0.14f, false, ItemDefinition.UseEffect.None, 0f);
        item.placePrefab = prefab;
        EditorUtility.SetDirty(item);
    }

    // ---- primitive machines -------------------------------------------------------------------------------------

    // Same shape as Machine(), but the model is built from Unity primitives (units ≈ metres, ground at y = 0).
    static void Emitter(GameObject go, float strength, bool flowers)
    {
        var e = go.AddComponent<VegetationEmitter>();
        e.strength = strength; e.flowers = flowers;
    }

    internal static void PrimitiveMachine(string id, float height, float m, TerraformingTech tech, System.Action<Transform> shape, System.Action<GameObject> setup,
                                          ItemDefinition.Category category = ItemDefinition.Category.Machine)
    {
        var root = new GameObject(id);
        var model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        shape(model);
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = Bounds(rs);
        model.localScale *= height * m / b.size.y; // height is in metres
        b = Bounds(rs);
        model.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = Bounds(rs);
        var box = root.AddComponent<BoxCollider>();
        box.center = b.center; box.size = b.size;
        if (tech != null) root.AddComponent<TerraformMachine>().tech = tech;
        setup?.Invoke(root);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, MachineFolder + "/" + Pascal(id) + ".prefab");

        // item: icon from the model, a small copy of it as the dropped item
        var icon = ItemsBuilder.RenderIcon(root, "Assets/UI/Items/" + id + ".png");
        var drop = new GameObject("Drop_" + id);
        var copy = Object.Instantiate(model.gameObject, drop.transform, false);
        copy.name = "Model";
        copy.transform.localScale = model.localScale * (0.14f / Mathf.Max(b.size.x, b.size.y, b.size.z));
        copy.transform.localPosition = model.localPosition * (0.14f / Mathf.Max(b.size.x, b.size.y, b.size.z));
        var drs = copy.GetComponentsInChildren<Renderer>(); Bounds db = Bounds(drs);
        var sc = drop.AddComponent<SphereCollider>(); sc.isTrigger = true; sc.center = db.center; sc.radius = Mathf.Max(db.extents.x, db.extents.z) * 1.3f;
        drop.AddComponent<WorldItem>();
        var dropPrefab = PrefabUtility.SaveAsPrefabAsset(drop, "Assets/Prefabs/World/Drops/Drop_" + id + ".prefab").GetComponent<WorldItem>();
        Object.DestroyImmediate(drop);
        Object.DestroyImmediate(root);

        string path = "Assets/Items/Item_" + id + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
        if (item == null) { item = ScriptableObject.CreateInstance<ItemDefinition>(); AssetDatabase.CreateAsset(item, path); }
        item.id = id; item.nameKey = "item." + id; item.descriptionKey = "desc." + id;
        item.category = category; item.maxStack = 1;
        item.useEffect = ItemDefinition.UseEffect.None; item.shelfLifeMinutes = 0f;
        item.icon = icon; item.worldPrefab = dropPrefab; item.placePrefab = prefab;
        EditorUtility.SetDirty(item);
    }

    internal static Transform Prim(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
    {
        var t = GameObject.CreatePrimitive(type).transform;
        t.SetParent(parent, false);
        t.localPosition = pos; t.localScale = scale; t.localRotation = Quaternion.Euler(euler);
        var r = t.GetComponent<Renderer>();
        r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.On;
        return t;
    }

    static Transform Pivot(Transform parent, string name, Vector3 pos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        return t;
    }

    internal static Material Mat(string name, Color color, float metallic, float smoothness, Color emission = default)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Items/Materials")) AssetDatabase.CreateFolder("Assets/Items", "Materials");
        string path = "Assets/Items/Materials/Machine_" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", color); mat.SetFloat("_Metallic", metallic); mat.SetFloat("_Smoothness", smoothness);
        if (emission.maxColorComponent > 0f) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", emission); }
        else mat.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    internal static Material Steel => Mat("Steel", new Color(0.32f, 0.33f, 0.36f), 0.8f, 0.45f);
    internal static Material Dark => Mat("Dark", new Color(0.12f, 0.12f, 0.14f), 0.6f, 0.4f);
    internal static Material Orange => Mat("Orange", new Color(0.95f, 0.48f, 0.14f), 0.2f, 0.45f);
    internal static Material Soil => Mat("Soil", new Color(0.24f, 0.15f, 0.1f), 0f, 0.1f);
    internal static Material Leaf => Mat("Leaf", new Color(0.22f, 0.62f, 0.2f), 0f, 0.35f);

    // ---- plants (meshes from PlantMeshFactory, saved once as assets so prefabs can reference them) ----

    const string MeshFolder = "Assets/Items/Meshes";

    static Mesh PlantMesh(string name, System.Func<Mesh> make)
    {
        if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/Items", "Meshes");
        string path = MeshFolder + "/" + name + ".asset";
        var fresh = make();
        fresh.name = name;
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null) { AssetDatabase.CreateAsset(fresh, path); return fresh; }
        EditorUtility.CopySerialized(fresh, existing); // keep the asset (and the references to it)
        Object.DestroyImmediate(fresh);
        return existing;
    }

    static Transform Plant(Transform parent, Mesh mesh, Vector3 pos, float scale, float yaw, params Material[] mats)
    {
        var go = new GameObject(mesh.name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); go.transform.localScale = Vector3.one * scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        // only trees and bushes cast shadows: hundreds of thin leaf / petal / blade shadows smeared the soil into dark blotches
        bool big = mesh.name.Contains("Tree") || mesh.name.Contains("Bush");
        r.shadowCastingMode = big ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go.transform;
    }


    static void Colony(GameObject go, InsectColony.Kind kind, float plants, float oxygen, float heat, float biomass, float pollination, int swarm, float radius)
    {
        var c = go.AddComponent<InsectColony>();
        c.kind = kind; c.needPlants = plants; c.needOxygen = oxygen; c.needHeat = heat;
        c.biomassPerSecond = biomass; c.pollination = pollination; c.swarm = swarm; c.radiusMeters = radius;
    }

    static void Info(GameObject go, MachineInfo.Kind kind, string nameKey)
    {
        var info = go.AddComponent<MachineInfo>();
        info.kind = kind; info.nameKey = nameKey;
    }

    static void Producer(GameObject go, int slots, string nameKey, float interval, ItemDefinition[] outputs, float[] weights)
    {
        go.AddComponent<Inventory>().size = slots;
        go.AddComponent<StorageLocker>().nameKey = nameKey;
        var p = go.AddComponent<MachineProducer>();
        p.outputs = outputs.Where(o => o != null).ToArray();
        p.weights = weights;
        p.interval = interval;
    }

    // Root with a "Model" child scaled to the height, standing on the pivot, front = +z, and a box collider around it.
    static GameObject ModelRoot(string name, string fbx, float height, out GameObject model)
    {
        OrePrefabBuilder.FixMaterial(fbx);
        var root = new GameObject(name);
        model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = Bounds(rs);
        model.transform.localScale *= height / b.size.y;
        b = Bounds(rs);
        model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = Bounds(rs);
        foreach (var r in rs) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }
        var box = root.AddComponent<BoxCollider>();
        box.center = b.center; box.size = b.size;
        return root;
    }

    // ---- lab furniture -------------------------------------------------------------------------------------------

    static void LabItem(Lab lab, float m)
    {
        var root = ModelRoot(lab.prefab, lab.fbx, lab.height * m, out _);
        LabFunctionsBuilder.AddFunction(root, lab.id); // E: device page / sterilizing or freezing storage
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, InteriorFolder + "/" + lab.prefab + ".prefab");
        Object.DestroyImmediate(root);

        var item = ItemsBuilder.MakeSupply(lab.id, "item." + lab.id, lab.fbx, ItemDefinition.Category.Furniture, 1, 0.12f, false, ItemDefinition.UseEffect.None, 0f);
        item.placePrefab = prefab;
        EditorUtility.SetDirty(item);
    }

    // Leftovers of the first version: lab devices as hidden station looks in the shuttle, and the lab panels
    // replacing the floor / wall panel models (with a ceiling_panel item).
    static void Cleanup()
    {
        var interior = GameObject.Find("ShuttleInterior");
        var old = interior != null ? interior.transform.Find("LabStations") : null;
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        foreach (var path in new[] { InteriorFolder + "/Lab_AdvancedWorkbench.prefab", "Assets/Items/Item_ceiling_panel.asset", "Assets/UI/Items/ceiling_panel.png",
                                     "Assets/Prefabs/World/Drops/Drop_ceiling_panel.prefab", "Assets/Resources/Guide/Recipes/Recipe_CeilingPanel.asset" })
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
    }

    // ---- crystal ores ------------------------------------------------------------------------------------------

    // A second look of an existing ore (same item, more per harvest, rarer), added to the resource spawner.
    static void CrystalOre(string name, string fbx, string itemFile, string resourceId, float size, float weight)
    {
        OrePrefabBuilder.FixMaterial(fbx);
        string path = "Assets/Prefabs/World/" + name + ".prefab";
        var root = new GameObject(name);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = Bounds(rs);
        model.transform.localScale *= size / Mathf.Max(b.size.x, b.size.y, b.size.z);
        b = Bounds(rs);
        model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = Bounds(rs);
        var box = root.AddComponent<BoxCollider>();
        box.center = b.center; box.size = b.size;
        var node = root.AddComponent<ResourceNode>();
        node.kind = ResourceNode.Kind.Ore;
        node.resourceId = resourceId;
        node.item = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Items/" + itemFile + ".asset");
        node.yield = new Vector2Int(2, 4); // a crystal cluster gives more than a rock
        node.footprintRadius = Mathf.Max(b.extents.x, b.extents.z) * 1.1f;
        var lod = root.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(0.005f, rs) });
        lod.localReferencePoint = b.center;
        lod.size = Mathf.Max(b.size.x, b.size.y, b.size.z);
        root.AddComponent<Harvestable>();
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<ResourceNode>();
        Object.DestroyImmediate(root);

        var spawner = Object.FindAnyObjectByType<ResourceSpawner>();
        if (spawner == null) return;
        Undo.RecordObject(spawner, "Crystal ore");
        var list = spawner.ores.ToList();
        if (!list.Any(e => e.prefab == prefab)) list.Add(new ResourceSpawner.Entry { prefab = prefab, weight = weight, scaleRange = new Vector2(0.85f, 1.25f) });
        spawner.ores = list.ToArray();
        EditorUtility.SetDirty(spawner);
    }

    internal static string Pascal(string id) => string.Concat(id.Split('_').Select(p => char.ToUpperInvariant(p[0]) + p.Substring(1)));

    internal static Bounds Bounds(Renderer[] rs)
    {
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
