using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Places the shuttle (Meshy "scout transport freighter") in the game scene:
/// - Assets/Prefabs/World/Shuttle.prefab: the model with a collider, a 3×3 <see cref="ShuttleStorage"/> at one cargo
///   hatch on the ship's side (small trigger + pulsing ground ring; E to open, only there) and an <see cref="OxygenZone"/> circle,
/// - puts it on flat ground near the start, and the player right next to it (never inside it),
/// - turns on oxygen draining outside the zone.
/// Menu: Tools > World > Place Shuttle (replaces the "Shuttle" object).
/// </summary>
public static class ShuttleBuilder
{
    const string ModelPath = "Assets/MeshyImports/meshy_model_20261202_142743/Meshy_AI_scout_transport_freighter_20261009_image-to-3d-texture.fbx";
    const string PrefabPath = "Assets/Prefabs/World/Shuttle.prefab";
    const string ZoneMaterialPath = "Assets/UI/HUD/OxygenZone.mat";

    const float ShuttleLength = 4f; // longest horizontal size (scene units; the character is 0.38)
    const float ZoneRadius = 4.6f;

    [MenuItem("Tools/World/Place Shuttle")]
    public static void Build() => Build(new Vector3(90.0f, 0f, 477.15f), 30f); // the spot on the 2.5× map (MapScaler); was (74.7, 435.66) at scale 40000

    public static void Build(Vector3 centerXZ, float yaw)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var player = Object.FindAnyObjectByType<AstronautController>();
        var spawner = Object.FindAnyObjectByType<ResourceSpawner>();
        if (player == null || spawner == null || spawner.ground == null)
        {
            EditorUtility.DisplayDialog("Shuttle", "Oyun sahnesini açın (oyuncu ve Resource Spawner gerekli).", "Tamam");
            return;
        }
        var ground = spawner.ground;
        LocalizationSetup.Run();

        // ---- prefab ----
        var root = new GameObject("Shuttle");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = Measure(rs);
        float k = ShuttleLength / Mathf.Max(b.size.x, b.size.z);
        model.transform.localScale *= k;
        b = Measure(rs);
        model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = Measure(rs);
        foreach (var r in rs)
        {
            var mc = r.gameObject.AddComponent<MeshCollider>(); // solid: the player walks around it
            mc.sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
        }

        // Storage is opened at one cargo hatch only (placed on the hull after the ship is in the scene, see PlaceHatch).
        var storage = new GameObject("Storage");
        storage.transform.SetParent(root.transform, false);
        var trigger = storage.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(0.4f, 0.9f, 0.3f); // a narrow "door" from the ground up
        BuildMarker(storage.transform);
        var inv = storage.AddComponent<Inventory>();
        inv.size = 9;
        var shuttleStorage = storage.AddComponent<ShuttleStorage>();
        shuttleStorage.startingItems = StartingItems();

        var zoneGo = new GameObject("OxygenZone");
        zoneGo.transform.SetParent(root.transform, false);
        var zone = zoneGo.AddComponent<OxygenZone>();
        zone.radius = ZoneRadius;
        zone.material = ZoneMaterial();

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);

        // ---- place in the scene ----
        var old = GameObject.Find("Shuttle");
        if (old != null) Object.DestroyImmediate(old);
        var shuttle = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        // Find the hatch while the ship still sits at the prefab's own origin (re-saving the prefab resets un-recorded instance changes).
        Physics.SyncTransforms();
        PlaceHatch(shuttle.transform);
        float y = GroundY(ground, centerXZ.x, centerXZ.z, out _);
        // lowest ground under the footprint, so no landing leg floats
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f;
            y = Mathf.Min(y, GroundY(ground, centerXZ.x + Mathf.Cos(a) * ShuttleLength * 0.5f, centerXZ.z + Mathf.Sin(a) * ShuttleLength * 0.5f, out _));
        }
        shuttle.transform.SetPositionAndRotation(new Vector3(centerXZ.x, y, centerXZ.z), Quaternion.Euler(0f, yaw, 0f));
        PrefabUtility.RecordPrefabInstancePropertyModifications(shuttle.transform);
        var sceneZone = shuttle.GetComponentInChildren<OxygenZone>();
        sceneZone.ground = ground;
        PrefabUtility.RecordPrefabInstancePropertyModifications(sceneZone);
        Undo.RegisterCreatedObjectUndo(shuttle, "Place Shuttle");
        Physics.SyncTransforms();

        // ---- player next to the ship (outside it, inside the oxygen circle) ----
        var shipRenderers = shuttle.transform.Find("Model").GetComponentsInChildren<Renderer>();
        Bounds wb = Measure(shipRenderers);
        var cc = player.GetComponent<CharacterController>();
        float h = cc.height * player.transform.lossyScale.y;
        float rad = cc.radius * player.transform.lossyScale.x;
        Vector3 side = shuttle.transform.forward; // beside the ship's long side (the model is longest along its x axis)
        Vector3 placed = Vector3.zero;
        for (float extra = 0.5f; extra < ZoneRadius - 0.3f; extra += 0.1f)
        {
            Vector3 p = shuttle.transform.position + side * (HalfWidthAlong(wb, shuttle.transform.position, side) + extra);
            p.y = GroundY(ground, p.x, p.z, out _) + 0.02f;
            Vector3 bottom = p + Vector3.up * (rad + 0.01f), top = p + Vector3.up * (h - rad);
            if (!Physics.CheckCapsule(bottom, top, rad * 1.2f, ~0, QueryTriggerInteraction.Ignore) || OnlyGround(bottom, top, rad * 1.2f, ground))
            {
                placed = p;
                break;
            }
        }
        Undo.RecordObject(player.transform, "Move player to shuttle");
        player.transform.position = placed;
        // look diagonally past the ship, so it is in view (front-right) when the game starts
        player.transform.rotation = Quaternion.LookRotation((shuttle.transform.right - shuttle.transform.forward).normalized, Vector3.up);
        var cam = Object.FindAnyObjectByType<ThirdPersonCameraFollow>();
        if (cam != null)
        {
            Undo.RecordObject(cam.transform, "Camera");
            cam.transform.position = placed - player.transform.forward * 1f + Vector3.up * 0.5f;
            cam.transform.LookAt(placed + Vector3.up * 0.25f);
        }

        var vitals = player.GetComponent<PlayerVitals>();
        Undo.RecordObject(vitals, "Oxygen drain");
        vitals.drainOxygen = true;

        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[ShuttleBuilder] Shuttle at {shuttle.transform.position}, size {wb.size}, player at {placed}, zone r={ZoneRadius}");
    }

    // Cargo hatch: on the side with the cargo containers (local +z), a bit towards the nose (local +x).
    const float HatchX = 0.4f, HatchHalfHeight = 0.45f;

    /// <summary>
    /// Finds how far the hull sticks out on the cargo side at the hatch (scanning from the ground up) and puts the
    /// storage trigger and its ground ring just outside it, so it can be reached from the open side. Saved into the prefab.
    /// </summary>
    static void PlaceHatch(Transform shuttle)
    {
        float outer = 1.3f;
        bool found = false;
        for (float h = 0.03f; h <= 1.2f; h += 0.03f)
        {
            Vector3 origin = shuttle.TransformPoint(new Vector3(HatchX, h, 4f));
            foreach (var hit in Physics.RaycastAll(origin, -shuttle.forward, 8f).OrderBy(x => x.distance))
            {
                if (!(hit.collider is MeshCollider) || !hit.collider.transform.IsChildOf(shuttle)) continue;
                float z = shuttle.InverseTransformPoint(hit.point).z;
                if (!found || z > outer) outer = z;
                found = true;
                break;
            }
        }

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        var storage = root.transform.Find("Storage");
        storage.localPosition = new Vector3(HatchX, HatchHalfHeight, outer + 0.15f);
        storage.Find("Marker").localPosition = new Vector3(0f, -HatchHalfHeight + 0.012f, 0.22f); // ring on the ground in front
        Vector3 placedAt = storage.localPosition;
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        Debug.Log($"[ShuttleBuilder] Cargo hatch at local {placedAt} (hull reaches z={outer:0.00} there)");
    }

    // Pulsing light-blue ring on the ground plus a small light, so the hatch is easy to find.
    static void BuildMarker(Transform parent)
    {
        var marker = new GameObject("Marker");
        marker.transform.SetParent(parent, false);
        var ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
        ring.name = "Ring";
        Object.DestroyImmediate(ring.GetComponent<Collider>());
        ring.transform.SetParent(marker.transform, false);
        ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        ring.transform.localScale = Vector3.one * 0.42f;
        var mr = ring.GetComponent<MeshRenderer>();
        mr.sharedMaterial = MarkerMaterial();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(marker.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.12f, 0f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point; light.range = 0.7f; light.intensity = 0.6f;
        light.color = new Color(0.45f, 0.85f, 1f); light.shadows = LightShadows.None;
        var hm = marker.AddComponent<HatchMarker>();
        hm.ring = mr; hm.glow = light;
    }

    static Material MarkerMaterial()
    {
        const string path = "Assets/UI/HUD/HatchMarker.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "HatchMarker" };
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var ringTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/HUD/FloorRing.png");
        mat.SetTexture("_BaseMap", ringTex);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 0f);
        mat.SetColor("_BaseColor", new Color(0.45f, 0.85f, 1f, 0.9f));
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // One oxygen tank, one food ration and one water pouch (made by Tools > Items > Build Ore Items).
    public static ItemStack[] StartingItems()
    {
        // testers ran out of food too soon: 8 rations and 8 water pouches (stacks of 5 + 3), two oxygen tanks
        var list = new System.Collections.Generic.List<ItemStack>();
        foreach (var (id, count) in new[] { ("oxygen_tank", 2), ("food", 5), ("food", 3), ("water", 5), ("water", 3), ("seed_grass", 1), ("seed_flower", 1) })
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Items/Item_" + id + ".asset");
            if (item != null) list.Add(new ItemStack(item, count));
        }
        return list.ToArray();
    }

    static bool OnlyGround(Vector3 a, Vector3 b, float r, Collider ground)
    {
        foreach (var c in Physics.OverlapCapsule(a, b, r, ~0, QueryTriggerInteraction.Ignore))
            if (c != ground && c.GetComponentInParent<AstronautController>() == null) return false;
        return true;
    }

    // Half the ship's size along a horizontal direction from its centre (bounding box, conservative).
    static float HalfWidthAlong(Bounds wb, Vector3 center, Vector3 dir)
    {
        dir.y = 0f; dir.Normalize();
        Vector3 e = wb.extents;
        float fromBox = Mathf.Abs(dir.x) * e.x + Mathf.Abs(dir.z) * e.z;
        Vector3 off = wb.center - center; off.y = 0f;
        return fromBox + Vector3.Dot(off, dir);
    }

    static float GroundY(Collider ground, float x, float z, out Vector3 normal)
    {
        normal = Vector3.up;
        if (ground.Raycast(new Ray(new Vector3(x, 500f, z), Vector3.down), out var hit, 2000f)) { normal = hit.normal; return hit.point.y; }
        return 0f;
    }

    static Bounds Measure(Renderer[] rs)
    {
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // Transparent, unlit, uses vertex colours (the circle's fade is in the mesh colours).
    static Material ZoneMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(ZoneMaterialPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "OxygenZone" };
            AssetDatabase.CreateAsset(mat, ZoneMaterialPath);
        }
        mat.shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 0f);
        mat.SetColor("_BaseColor", Color.white);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
