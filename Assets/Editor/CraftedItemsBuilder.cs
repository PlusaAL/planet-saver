using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Items that only come from crafting (flashlight, drill, panels, generator, solar panel, battery).
/// There are no Meshy models for them yet, so each gets a small model built from primitives with plain URP
/// materials: that model is rendered into the inventory icon (Assets/UI/Items) and used as the dropped item
/// (Assets/Prefabs/World/Drops). Swap in a real model later by replacing the drop prefab and re-rendering the icon.
/// Menu: Tools > Items > Build Crafted Items (also run by Tools > Guide > Create Example Entries' callers).
/// </summary>
public static class CraftedItemsBuilder
{
    const string ItemFolder = "Assets/Items";
    const string IconFolder = "Assets/UI/Items";
    const string DropFolder = "Assets/Prefabs/World/Drops";
    const string MaterialFolder = "Assets/Items/Materials";

    delegate void Shape(Transform model);

    [MenuItem("Tools/Items/Build Crafted Items")]
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder(ItemFolder, "Materials");

        Make("flashlight", ItemDefinition.Category.Tool, 1, m =>
        {
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0f), new Vector3(0.28f, 0.55f, 0.28f), Mat("Dark", new Color(0.18f, 0.18f, 0.2f), 0.6f, 0.5f), Quaternion.Euler(90f, 0f, 0f));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.62f), new Vector3(0.42f, 0.1f, 0.42f), Mat("Aluminium", new Color(0.78f, 0.8f, 0.83f), 0.9f, 0.7f), Quaternion.Euler(90f, 0f, 0f));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.72f), new Vector3(0.34f, 0.02f, 0.34f), Glow("Lens", new Color(1f, 0.92f, 0.6f)), Quaternion.Euler(90f, 0f, 0f));
        }, faceCamera: true);
        Make("advanced_drill", ItemDefinition.Category.Tool, 1, m =>
        {
            Prim(m, PrimitiveType.Cube, new Vector3(0f, 0.1f, 0f), new Vector3(0.36f, 0.42f, 0.8f), Mat("Orange", new Color(0.95f, 0.5f, 0.15f), 0.1f, 0.45f));
            Prim(m, PrimitiveType.Cube, new Vector3(0f, -0.35f, -0.2f), new Vector3(0.24f, 0.55f, 0.26f), Mat("Dark", new Color(0.18f, 0.18f, 0.2f), 0.6f, 0.5f), Quaternion.Euler(-15f, 0f, 0f));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.12f, 0.62f), new Vector3(0.14f, 0.3f, 0.14f), Mat("Titanium", new Color(0.62f, 0.66f, 0.72f), 1f, 0.8f), Quaternion.Euler(90f, 0f, 0f));
        }, faceCamera: true);
        Make("floor_panel", ItemDefinition.Category.Part, 10, m =>
        {
            Prim(m, PrimitiveType.Cube, Vector3.zero, new Vector3(1f, 0.08f, 1f), Mat("Iron", new Color(0.45f, 0.36f, 0.32f), 0.8f, 0.35f));
            Prim(m, PrimitiveType.Cube, new Vector3(0f, 0.045f, 0f), new Vector3(0.8f, 0.02f, 0.8f), Mat("Dark", new Color(0.18f, 0.18f, 0.2f), 0.6f, 0.5f));
        });
        Make("wall_panel", ItemDefinition.Category.Part, 10, m =>
        {
            Prim(m, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f), new Vector3(0.8f, 1f, 0.08f), Mat("Iron", new Color(0.45f, 0.36f, 0.32f), 0.8f, 0.35f));
            Prim(m, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0.045f), new Vector3(0.88f, 1.06f, 0.02f), Mat("Aluminium", new Color(0.78f, 0.8f, 0.83f), 0.9f, 0.7f));
            Prim(m, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0.06f), new Vector3(0.7f, 0.9f, 0.02f), Mat("Iron", new Color(0.45f, 0.36f, 0.32f), 0.8f, 0.35f));
        });
        // coal_generator and solar_panel are placeable machines now: MachineBuilder.Energy.cs builds their models and items
        Make("battery_pack", ItemDefinition.Category.Part, 5, m =>
        {
            Prim(m, PrimitiveType.Cube, new Vector3(0f, 0.25f, 0f), new Vector3(0.7f, 0.5f, 0.45f), Mat("Battery", new Color(0.2f, 0.55f, 0.35f), 0.3f, 0.55f));
            Prim(m, PrimitiveType.Cube, new Vector3(0f, 0.25f, 0.231f), new Vector3(0.5f, 0.12f, 0.01f), Glow("Charge", new Color(0.4f, 1f, 0.55f)));
            Prim(m, PrimitiveType.Cylinder, new Vector3(-0.18f, 0.54f, 0f), new Vector3(0.1f, 0.04f, 0.1f), Mat("Nickel", new Color(0.7f, 0.72f, 0.7f), 1f, 0.7f));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0.18f, 0.54f, 0f), new Vector3(0.1f, 0.04f, 0.1f), Mat("Copper", new Color(0.85f, 0.45f, 0.25f), 1f, 0.6f));
        }, faceCamera: true);
        // insects (Fauna research): larvae start the insect machines, honey is food that never spoils, silk is a material
        Make("insect_larva", ItemDefinition.Category.Seed, 20, m =>
        {
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(0.9f, 0.08f, 0.9f), Mat("Jar", new Color(0.55f, 0.75f, 0.8f), 0.1f, 0.95f));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.17f, 0f), new Vector3(0.8f, 0.02f, 0.8f), Mat("Soil", new Color(0.24f, 0.15f, 0.1f), 0f, 0.1f));
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.25f;
                Prim(m, PrimitiveType.Capsule, new Vector3(Mathf.Cos(a) * 0.22f, 0.22f, Mathf.Sin(a) * 0.22f), new Vector3(0.11f, 0.13f, 0.11f), Mat("Larva", new Color(0.96f, 0.9f, 0.74f), 0f, 0.5f), Quaternion.Euler(90f, i * 40f, 0f));
            }
        });
        Make("honey", ItemDefinition.Category.Food, 10, m =>
        {
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.3f, 0f), new Vector3(0.5f, 0.3f, 0.5f), Glow("HoneyJar", new Color(1f, 0.66f, 0.08f)));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.63f, 0f), new Vector3(0.54f, 0.05f, 0.54f), Mat("HoneyLid", new Color(0.6f, 0.38f, 0.16f), 0.2f, 0.4f));
        });
        Make("silk", ItemDefinition.Category.Part, 20, m =>
        {
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.25f, 0f), new Vector3(0.6f, 0.25f, 0.6f), Mat("SilkSpool", new Color(0.97f, 0.96f, 0.92f), 0f, 0.7f));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.25f, 0f), new Vector3(0.7f, 0.02f, 0.7f), Mat("Wood", new Color(0.78f, 0.56f, 0.3f), 0f, 0.25f));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(0.75f, 0.02f, 0.75f), Mat("Wood", new Color(0.78f, 0.56f, 0.3f), 0f, 0.25f));
            Prim(m, PrimitiveType.Cylinder, new Vector3(0f, 0.5f, 0f), new Vector3(0.75f, 0.02f, 0.75f), Mat("Wood", new Color(0.78f, 0.56f, 0.3f), 0f, 0.25f));
        });
        var honey = AssetDatabase.LoadAssetAtPath<ItemDefinition>(ItemFolder + "/Item_honey.asset");
        if (honey != null) { honey.useEffect = ItemDefinition.UseEffect.RestoreHunger; EditorUtility.SetDirty(honey); } // honey never spoils
        var flashlight = AssetDatabase.LoadAssetAtPath<ItemDefinition>(ItemFolder + "/Item_flashlight.asset");
        if (flashlight != null) { flashlight.useEffect = ItemDefinition.UseEffect.ToggleLight; EditorUtility.SetDirty(flashlight); } // Use = on / off
        AssetDatabase.SaveAssets();
        ItemDatabaseBuilder.Build();
    }

    static void Make(string id, ItemDefinition.Category category, int maxStack, Shape shape, bool faceCamera = false)
    {
        var root = new GameObject("Drop_" + id);
        var model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        shape(model);
        if (faceCamera) model.localRotation = Quaternion.Euler(0f, 180f, 0f); // detail is on +z, the icon camera looks from -z

        var icon = ItemsBuilder.RenderIcon(root, IconFolder + "/" + id + ".png");

        // dropped on the ground: about the size of the other drops
        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        model.localScale *= 0.12f / Mathf.Max(b.size.x, b.size.y, b.size.z);
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        model.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        var col = root.AddComponent<SphereCollider>();
        col.isTrigger = true;
        col.center = b.center;
        col.radius = Mathf.Max(b.extents.x, b.extents.z) * 1.3f;
        root.AddComponent<WorldItem>();
        var drop = PrefabUtility.SaveAsPrefabAsset(root, DropFolder + "/Drop_" + id + ".prefab").GetComponent<WorldItem>();
        Object.DestroyImmediate(root);

        string path = ItemFolder + "/Item_" + id + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
        if (item == null) { item = ScriptableObject.CreateInstance<ItemDefinition>(); AssetDatabase.CreateAsset(item, path); }
        item.id = id;
        item.nameKey = "item." + id;
        item.descriptionKey = "desc." + id;
        item.category = category;
        item.maxStack = maxStack;
        item.useEffect = ItemDefinition.UseEffect.None;
        item.shelfLifeMinutes = 0f;
        item.icon = icon;
        item.worldPrefab = drop;
        EditorUtility.SetDirty(item);
    }

    static void Prim(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = scale;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
    }


    static Material Mat(string name, Color color, float metallic, float smoothness)
    {
        string path = MaterialFolder + "/Crafted_" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Glow(string name, Color color)
    {
        var m = Mat(name, color, 0f, 0.8f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", color * 2f);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(m);
        return m;
    }
}
