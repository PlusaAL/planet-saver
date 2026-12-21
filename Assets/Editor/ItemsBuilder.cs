using System.Linq;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Turns the ore prefabs into collectable items:
/// - an <see cref="ItemDefinition"/> per ore type in Assets/Items (name from the "resource.&lt;id&gt;" key),
/// - an inventory icon rendered from the model (Assets/UI/Items),
/// - a small "dropped on the ground" prefab (Assets/Prefabs/World/Drops),
/// - <see cref="Harvestable"/> on the ore prefabs and a 5-slot <see cref="ChestContainer"/> with ore loot on the chest prefab,
/// - <see cref="PlayerInteractor"/> on the player (E to collect / open / pick up).
/// Menu: Tools > Items > Build Ore Items. Safe to run again.
/// </summary>
public static class ItemsBuilder
{
    const string ItemFolder = "Assets/Items";
    const string IconFolder = "Assets/UI/Items";
    const string DropFolder = "Assets/Prefabs/World/Drops";
    const string PrefabFolder = "Assets/Prefabs/World";

    static readonly HashSet<string> OreVariants = new HashSet<string> { "Ore_IceCrystal", "Ore_CrystalCluster" };

    [MenuItem("Tools/Items/Build Ore Items")]
    public static void Build()
    {
        EnsureFolder("Assets", "Items");
        EnsureFolder("Assets/UI", "Items");
        EnsureFolder(PrefabFolder, "Drops");

        var items = new Dictionary<string, ItemDefinition>();
        // Second looks of an ore (MachineBuilder's crystal clusters) come last, so the ore's own prefab makes its item,
        // icon and drop; they only get that item.
        var orePaths = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }).Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(p => OreVariants.Contains(System.IO.Path.GetFileNameWithoutExtension(p)) ? 1 : 0).ToList();
        foreach (var path in orePaths)
        {
            if (path.StartsWith(DropFolder)) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            var node = root.GetComponent<ResourceNode>();
            if (node == null) { PrefabUtility.UnloadPrefabContents(root); continue; }

            if (node.kind == ResourceNode.Kind.Ore && items.TryGetValue(node.resourceId, out var same))
            {
                // a second look of an ore that already has its item (e.g. Ore_IceCrystal gives ice): keep its own yield
                node.item = same;
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            else if (node.kind == ResourceNode.Kind.Ore)
            {
                var item = MakeItem(node.resourceId, root);
                items[node.resourceId] = item;
                node.item = item;
                node.yield = new Vector2Int(1, 3);
                if (root.GetComponent<Harvestable>() == null) root.AddComponent<Harvestable>();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log($"[ItemsBuilder] {path}: collectable as {item.name}");
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        // Supplies (chest loot, shuttle storage): oxygen tank, food, water, circuit board.
        const string M = "Assets/MeshyImports/";
        // shelf life in game minutes: how long until the item spoils and can't be used any more
        items["oxygen_tank"] = MakeSupply("oxygen_tank", "item.oxygen_tank", M + "meshy_model_20261202_173151/Meshy_AI_I_want_a_model_of_a_scifi_nuclear_fuel_20261202_texture_remesh_tri.fbx", ItemDefinition.Category.Equipment, 3, 0.15f, false, ItemDefinition.UseEffect.RestoreOxygen, 75f);
        items["food"] = MakeSupply("food", "item.food", M + "meshy_model_20261202_173310/Meshy_AI_Soft_flexible_vacuum_sealed_sci_fi_food_20261202_texture_remesh_tri.fbx", ItemDefinition.Category.Food, 5, 0.09f, true, ItemDefinition.UseEffect.RestoreHunger, 40f);
        items["water"] = MakeSupply("water", "item.water", M + "meshy_model_20261202_173319/Meshy_AI_Slim_futuristic_water_pouch_made_from_20261202_texture_remesh_tri.fbx", ItemDefinition.Category.Water, 5, 0.09f, true, ItemDefinition.UseEffect.RestoreThirst, 50f);
        items["circuit_board"] = MakeSupply("circuit_board", "item.circuit_board", M + "meshy_model_20261202_174321/Meshy_AI_random_circuit_board_with_chips_and_smd_20261202_texture_remesh_tri.fbx", ItemDefinition.Category.Misc, 5, 0.09f, true, ItemDefinition.UseEffect.None, 110f);
        // Seed packs: for the coming terraforming (vegetation) steps; they don't spoil and have no use action yet.
        items["seed_grass"] = MakeSupply("seed_grass", "item.seed_grass", M + "Tweed_Wizard_Magic_Pack/Meshy_AI_Tweed_Wizard_Magic_Pack_20261203_texture_remesh_tri.fbx", ItemDefinition.Category.Seed, 5, 0.09f, true, ItemDefinition.UseEffect.None, 0f);
        items["seed_flower"] = MakeSupply("seed_flower", "item.seed_flower", M + "Zesty_Garden_Northern_Spark/Meshy_AI_Zesty_Garden_Northern_Spark_20261203_texture_remesh_tri.fbx", ItemDefinition.Category.Seed, 5, 0.09f, true, ItemDefinition.UseEffect.None, 0f);

        // Chests: 5 slots with random ores and supplies.
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith(DropFolder)) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            var node = root.GetComponent<ResourceNode>();
            if (node != null && node.kind == ResourceNode.Kind.Chest)
            {
                var inv = root.GetComponent<Inventory>() ?? root.AddComponent<Inventory>();
                inv.size = 5;
                var chest = root.GetComponent<ChestContainer>() ?? root.AddComponent<ChestContainer>();
                chest.filledSlots = new Vector2Int(2, 5);
                var loot = new List<ChestContainer.Loot>();
                void Add(string id, float w, int min, int max) { if (items.TryGetValue(id, out var it)) loot.Add(new ChestContainer.Loot { item = it, weight = w, amount = new Vector2Int(min, max) }); }
                Add("stone", 3f, 2, 5); Add("ice", 2f, 1, 5); Add("copper", 2f, 1, 4); Add("crystal", 1f, 1, 3);
                Add("coal", 2f, 1, 4); Add("geode", 1f, 1, 3);
                Add("turquoise", 1.5f, 1, 3); Add("gold", 0.6f, 1, 2); Add("olivine", 1.5f, 1, 4); Add("meteorite", 0.8f, 1, 2);
                Add("seed_grass", 0.8f, 1, 2); Add("seed_flower", 0.6f, 1, 1);
                Add("oxygen_tank", 1f, 1, 1); Add("food", 1.5f, 1, 2); Add("water", 1.5f, 1, 2); Add("circuit_board", 1f, 1, 2);
                chest.loot = loot.ToArray();
                RenderIcon(root, IconFolder + "/chest.png");
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log($"[ItemsBuilder] {path}: chest with {loot.Count} loot types");
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        // Player: E to interact.
        var mover = Object.FindAnyObjectByType<AstronautController>();
        if (mover != null && mover.GetComponent<PlayerInteractor>() == null)
        {
            if (mover.GetComponent<Inventory>() == null) Undo.AddComponent<Inventory>(mover.gameObject);
            Undo.AddComponent<PlayerInteractor>(mover.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(mover.gameObject.scene);
        }
        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// A non-ore item made straight from a model: icon (model upright), a small ground model
    /// (<paramref name="dropSize"/> = longest side; <paramref name="layFlat"/> lays packs and boards down) and the item asset.
    /// </summary>
    internal static ItemDefinition MakeSupply(string id, string nameKey, string fbx, ItemDefinition.Category category, int maxStack, float dropSize, bool layFlat,
        ItemDefinition.UseEffect useEffect, float shelfLifeMinutes)
    {
        OrePrefabBuilder.FixMaterial(fbx);
        var root = new GameObject("tmp_" + id);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        var icon = RenderIcon(root, IconFolder + "/" + id + ".png");

        if (layFlat) model.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * model.transform.localRotation;
        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        model.transform.localScale *= dropSize / Mathf.Max(b.size.x, b.size.y, b.size.z);
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        var col = root.AddComponent<SphereCollider>();
        col.isTrigger = true;
        col.center = b.center;
        col.radius = Mathf.Max(b.extents.x, b.extents.z) * 1.3f;
        root.AddComponent<WorldItem>();
        root.name = "Drop_" + id;
        var drop = PrefabUtility.SaveAsPrefabAsset(root, DropFolder + "/Drop_" + id + ".prefab").GetComponent<WorldItem>();
        Object.DestroyImmediate(root);

        string path = ItemFolder + "/Item_" + id + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
        if (item == null) { item = ScriptableObject.CreateInstance<ItemDefinition>(); AssetDatabase.CreateAsset(item, path); }
        item.id = id;
        item.nameKey = nameKey;
        item.descriptionKey = "desc." + id;
        item.category = category;
        item.maxStack = maxStack;
        item.useEffect = useEffect;
        item.shelfLifeMinutes = shelfLifeMinutes;
        item.icon = icon;
        item.worldPrefab = drop;
        EditorUtility.SetDirty(item);
        Debug.Log($"[ItemsBuilder] {path}: stack {maxStack}");
        return item;
    }

    static ItemDefinition MakeItem(string id, GameObject orePrefabRoot)
    {
        string name = "Ore_" + char.ToUpperInvariant(id[0]) + id.Substring(1);
        string path = ItemFolder + "/" + name + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemDefinition>();
            AssetDatabase.CreateAsset(item, path);
        }
        item.id = id;
        item.nameKey = "resource." + id;
        item.descriptionKey = "desc." + id;
        item.useEffect = ItemDefinition.UseEffect.None;
        item.shelfLifeMinutes = 0f;
        item.category = ItemDefinition.Category.Resource;
        item.maxStack = 5; // ores stack up to 5 per slot
        item.icon = RenderIcon(orePrefabRoot, IconFolder + "/" + id + ".png");
        item.worldPrefab = MakeDrop(id, orePrefabRoot);
        EditorUtility.SetDirty(item);
        return item;
    }

    // Small copy of the ore model lying on the ground, picked up with E.
    static WorldItem MakeDrop(string id, GameObject orePrefabRoot)
    {
        var model = orePrefabRoot.transform.Find("Model");
        var root = new GameObject("Drop_" + id);
        if (model != null)
        {
            var copy = Object.Instantiate(model.gameObject, root.transform, false);
            copy.name = "Model";
            copy.transform.localPosition = model.localPosition * 0.6f;
            copy.transform.localScale = model.localScale * 0.6f;
        }
        var rs = root.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.zero, Vector3.one * 0.1f);
        foreach (var r in rs) b.Encapsulate(r.bounds);
        var col = root.AddComponent<SphereCollider>();
        col.isTrigger = true; // the player walks through it and picks it up with E
        col.center = b.center;
        col.radius = Mathf.Max(b.extents.x, b.extents.z) * 1.2f;
        root.AddComponent<WorldItem>();
        string path = DropFolder + "/Drop_" + id + ".prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<WorldItem>();
    }

    /// <summary>Renders the model (transparent background, three-quarter view from above) into a sprite.</summary>
    internal static Sprite RenderIcon(GameObject source, string pngPath)
    {
        const int size = 256;
        int layer = LayerMask.NameToLayer("CharacterPreview");
        if (layer < 0) layer = 31;
        var holder = new GameObject("IconRender") { hideFlags = HideFlags.HideAndDontSave };
        holder.transform.position = new Vector3(0f, 5000f, 0f);
        var model = source.transform.Find("Model");
        var copy = Object.Instantiate(model != null ? model.gameObject : source, holder.transform, false);
        copy.transform.localPosition = Vector3.zero;
        foreach (var t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        foreach (var r in copy.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var rs = copy.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);

        var camGo = new GameObject("IconCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = camGo.AddComponent<Camera>();
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None; data.renderShadows = false;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.cullingMask = 1 << layer;
        cam.allowHDR = false;
        cam.fieldOfView = 20f;
        float radius = b.extents.magnitude;
        float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
        Vector3 dir = Quaternion.Euler(28f, -35f, 0f) * Vector3.back;
        cam.transform.position = b.center + dir * dist;
        cam.transform.LookAt(b.center);
        cam.nearClipPlane = dist * 0.05f; cam.farClipPlane = dist * 3f;

        var lightGo = new GameObject("IconLight") { hideFlags = HideFlags.HideAndDontSave };
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f; light.color = new Color(1f, 0.95f, 0.9f);
        light.cullingMask = 1 << layer;
        lightGo.transform.rotation = Quaternion.Euler(40f, -60f, 0f);

        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(pngPath, tex.EncodeToPNG());

        Object.DestroyImmediate(tex); Object.DestroyImmediate(rt);
        Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo); Object.DestroyImmediate(holder);

        AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(pngPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(pngPath);
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }
}
