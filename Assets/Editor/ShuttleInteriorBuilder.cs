using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds the shuttle interior in the open scene (SampleScene):
/// - "ShuttleInterior": the Creepy Cat "Simple_Room_01" room, scaled to the astronaut (the kit is made for 1.8 m people,
///   our world is smaller), placed far outside the map, with its own realtime lights (the kit's lamps are trimmed for performance, see OptimizeProject),
///   an <see cref="OxygenZone"/> (air inside) and a teleport pad back outside;
/// - "ShuttleEntrance": a teleport pad on the ground behind the shuttle's rear, leading inside.
/// Also converts the kit's leftover Built-in materials (effects in Materials/Others) to URP.
/// Menu: Tools > World > Build Shuttle Interior. Safe to run again (replaces both objects).
/// Run it again after rebuilding the shuttle (Tools > World > Place Shuttle) so the entrance follows the ship.
/// </summary>
public static class ShuttleInteriorBuilder
{
    const string KitRoot = "Assets/Creepy_Cat/3D Scifi Kit Starter Kit_HD";
    const string RoomPrefab = KitRoot + "/Your_Hown_Prefabs/Simple_Room_01.prefab";
    static readonly Vector3 RoomCenterLocal = new Vector3(9f, 0f, 9f); // middle of the room in the prefab (kit metres)
    static readonly Color PadColor = new Color(0.72f, 0.5f, 1f, 0.9f);

    [MenuItem("Tools/World/Build Shuttle Interior")]
    public static void Build()
    {
        FixKitMaterials();

        var player = Object.FindAnyObjectByType<AstronautController>();
        var shuttle = GameObject.Find("Shuttle");
        var map = Object.FindAnyObjectByType<ResourceSpawner>();
        if (player == null || shuttle == null) { Debug.LogError("[ShuttleInterior] Open SampleScene first (needs Main Char and Shuttle)."); return; }

        foreach (var n in new[] { "ShuttleInterior", "ShuttleEntrance" })
        {
            var old = GameObject.Find(n);
            if (old != null) Undo.DestroyObjectImmediate(old);
        }

        // Kit metres -> world units, using the astronaut (1.8 m tall).
        var cc = player.GetComponent<CharacterController>();
        float m = cc.height * player.transform.lossyScale.y / player.characterHeightMeters;

        // Far away from the map, so nothing of the outside can be seen or reached from in there.
        Bounds world = new Bounds(shuttle.transform.position, Vector3.one);
        foreach (var c in Object.FindObjectsByType<MeshCollider>()) if (c.gameObject.name.StartsWith("Basic Map")) world.Encapsulate(c.bounds);
        Vector3 origin = new Vector3(world.max.x + 300f, shuttle.transform.position.y, world.center.z);

        // ---- interior ----
        var interior = new GameObject("ShuttleInterior");
        Undo.RegisterCreatedObjectUndo(interior, "Build shuttle interior");
        interior.transform.position = origin;

        var room = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RoomPrefab), interior.transform);
        room.name = "Room";
        room.transform.localScale = Vector3.one * m;
        room.transform.localPosition = -RoomCenterLocal * m;

        // The kit room has a doorway in the middle of each wall that opens onto nothing: put solid walls there,
        // with a console ahead (north), a bunk and pipes on the sides; the entrance side (south) stays plain so the
        // camera behind the arriving player isn't blocked (the decorations have no colliders).
        PrefabUtility.UnpackPrefabInstance(room, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        int side = 0;
        foreach (var door in room.GetComponentsInChildren<Transform>(true).Where(t => t.parent == room.transform && t.name.StartsWith("Wall_Simple_05")).ToList())
        {
            Vector3 lp = door.localPosition; Quaternion lr = door.localRotation;
            Object.DestroyImmediate(door.gameObject);
            Place(KitRoot + "/Prefabs/Walls/Wall_Simple_04_Long.prefab", room.transform, lp, lr, "Wall_Solid_" + side);
            string deco = lp.z > 15f ? "Wall_Console_01_Large" : lp.x > 15f ? "Wall_Bed_01" : lp.x < 3f ? "Wall_Pipes_01_Large" : null;
            if (deco != null) Place(KitRoot + "/Prefabs/Walls/" + deco + ".prefab", room.transform, lp, lr, deco);
            side++;
        }
        Physics.SyncTransforms();

        float floorY = origin.y;
        if (Physics.Raycast(origin + Vector3.up * 3f * m, Vector3.down, out var fh, 10f * m)) floorY = fh.point.y;
        Vector3 center = new Vector3(origin.x, floorY, origin.z);

        // How far the south wall (-z) is from the middle, at chest height.
        float wall = 8f * m;
        if (Physics.Raycast(center + Vector3.up * 1.2f * m, Vector3.back, out var wh, 20f * m, ~0, QueryTriggerInteraction.Ignore)) wall = wh.distance;

        // Lights: a few realtime white ones under the ceiling; the kit's own lamps are trimmed by OptimizeProject.TuneInteriorLights.
        float ceiling = 3.6f * m;
        int i = 0;
        foreach (var off in new[] { new Vector2(-4.5f, -4.5f), new Vector2(4.5f, -4.5f), new Vector2(-4.5f, 4.5f), new Vector2(4.5f, 4.5f) })
        {
            var lg = new GameObject("Light_" + (++i));
            lg.transform.SetParent(interior.transform, false);
            lg.transform.position = center + new Vector3(off.x * m, ceiling, off.y * m);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 17f * m;
            l.intensity = 1.7f; // brighter since the kit's big white lamps are off (performance)
            l.color = new Color(0.86f, 0.92f, 1f);
            l.shadows = LightShadows.None;
            l.lightmapBakeType = LightmapBakeType.Realtime;
        }

        // Breathable air inside (no ground circle: no material).
        var air = interior.AddComponent<OxygenZone>();
        air.radius = 16f * m;
        air.material = null;

        var insideArrival = new GameObject("InsideArrival").transform;
        insideArrival.SetParent(interior.transform, false);
        insideArrival.position = center + Vector3.back * (wall - 4.5f * m);
        insideArrival.rotation = Quaternion.LookRotation(Vector3.forward); // facing into the room

        var exitPad = MakePad("ExitPad", interior.transform, center + Vector3.back * (wall - 2.0f * m), Quaternion.identity);

        // The kit is bright (emissive panels + the scene's bloom): tone it down inside only.
        var fx = new GameObject("InteriorPostFX");
        fx.transform.SetParent(interior.transform, false);
        fx.transform.position = center + Vector3.up * 2f * m;
        var fxBox = fx.AddComponent<BoxCollider>();
        fxBox.isTrigger = true;
        fxBox.size = new Vector3(24f, 6f, 24f) * m;
        var vol = fx.AddComponent<Volume>();
        vol.isGlobal = false;
        vol.priority = 10f;
        vol.sharedProfile = InteriorProfile();

        // ---- entrance behind the shuttle's rear (local -x; the nose is +x) ----
        Transform st = shuttle.transform;
        float rearX = -2f;
        bool found = false;
        for (float h = 0.03f; h <= 1.2f; h += 0.03f)
            for (float z = -0.6f; z <= 0.6f; z += 0.2f)
            {
                Vector3 o = st.TransformPoint(new Vector3(-6f, h, z));
                foreach (var hit in Physics.RaycastAll(o, st.right, 8f).OrderBy(x => x.distance))
                {
                    if (!(hit.collider is MeshCollider) || !hit.collider.transform.IsChildOf(st)) continue;
                    float x = st.InverseTransformPoint(hit.point).x;
                    if (!found || x < rearX) rearX = x;
                    found = true;
                    break;
                }
            }

        Vector3 GroundAt(Vector3 p)
        {
            foreach (var hit in Physics.RaycastAll(p + Vector3.up * 5f, Vector3.down, 20f).OrderBy(x => x.distance))
                if (!hit.collider.transform.IsChildOf(st) && !hit.collider.isTrigger) return hit.point;
            return p;
        }

        var entrance = new GameObject("ShuttleEntrance");
        Undo.RegisterCreatedObjectUndo(entrance, "Build shuttle entrance");
        Vector3 back = -st.right; back.y = 0f; back.Normalize();
        Vector3 padPos = GroundAt(st.TransformPoint(new Vector3(rearX, 0f, 0f)) + back * 0.35f);
        entrance.transform.position = padPos;
        var enterPad = MakePad("EnterPad", entrance.transform, padPos, Quaternion.LookRotation(back));

        var outsideArrival = new GameObject("OutsideArrival").transform;
        outsideArrival.SetParent(entrance.transform, false);
        outsideArrival.position = GroundAt(padPos + back * 0.4f) + Vector3.up * 0.01f;
        outsideArrival.rotation = Quaternion.LookRotation(back); // walking out, away from the ship

        var enter = enterPad.GetComponent<Teleporter>();
        enter.destination = insideArrival; enter.entersInterior = true; enter.nameKey = "teleport.inside";
        var exit = exitPad.GetComponent<Teleporter>();
        exit.destination = outsideArrival; exit.entersInterior = false; exit.nameKey = "teleport.outside";

        OptimizeProject.TuneInteriorLights(interior);
        EditorSceneManager.MarkSceneDirty(interior.scene);
        Debug.Log($"[ShuttleInterior] Room at {origin} (scale {m:0.000}), entrance at {padPos} (rear x={rearX:0.00})");
    }

    static VolumeProfile InteriorProfile()
    {
        const string path = "Assets/Settings/ShuttleInteriorProfile.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
        if (!profile.TryGet<ColorAdjustments>(out var ca)) ca = profile.Add<ColorAdjustments>(true);
        ca.postExposure.Override(-0.9f);
        ca.saturation.Override(-10f);
        if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.25f);
        bloom.threshold.Override(1.2f);
        foreach (var c in profile.components) if (!AssetDatabase.Contains(c)) AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    static void Place(string prefabPath, Transform parent, Vector3 localPos, Quaternion localRot, string name)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (src == null) { Debug.LogWarning("[ShuttleInterior] Missing " + prefabPath); return; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        go.name = name;
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = Vector3.one;
    }

    // Pulsing purple ring on the floor with a small light and a trigger you press E on.
    static GameObject MakePad(string name, Transform parent, Vector3 position, Quaternion rotation)
    {
        var pad = new GameObject(name);
        pad.transform.SetParent(parent, false);
        pad.transform.SetPositionAndRotation(position, rotation);
        var box = pad.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(0.34f, 0.3f, 0.34f);
        box.center = new Vector3(0f, 0.15f, 0f);
        pad.AddComponent<Teleporter>();

        var marker = new GameObject("Marker");
        marker.transform.SetParent(pad.transform, false);
        marker.transform.localPosition = new Vector3(0f, 0.012f, 0f);
        var ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
        ring.name = "Ring";
        Object.DestroyImmediate(ring.GetComponent<Collider>());
        ring.transform.SetParent(marker.transform, false);
        ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        ring.transform.localScale = Vector3.one * 0.42f;
        var mr = ring.GetComponent<MeshRenderer>();
        mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/UI/HUD/HatchMarker.mat");
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(marker.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.12f, 0f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point; light.range = 0.7f; light.intensity = 0.8f;
        light.color = PadColor; light.shadows = LightShadows.None;
        var hm = marker.AddComponent<HatchMarker>();
        hm.ring = mr; hm.glow = light; hm.color = PadColor; hm.lightIntensity = 0.8f;
        return pad;
    }

    /// <summary>The kit's URP package converts most materials; these effect materials still use Built-in shaders (pink in URP).</summary>
    [MenuItem("Tools/World/Fix Sci-Fi Kit Materials")]
    public static void FixKitMaterials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        int n = 0;
        foreach (var path in AssetDatabase.FindAssets("t:Material", new[] { KitRoot }).Select(AssetDatabase.GUIDToAssetPath).Distinct())
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null) continue;
            string s = mat.shader.name;
            if (s.StartsWith("Universal Render Pipeline") || s.StartsWith("Skybox")) continue;

            Texture tex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
            Vector2 tile = mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one;
            Vector2 offs = mat.HasProperty("_MainTex") ? mat.GetTextureOffset("_MainTex") : Vector2.zero;
            Color color = mat.HasProperty("_TintColor") ? mat.GetColor("_TintColor") * 2f : mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
            Texture bump = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
            Texture emisTex = mat.HasProperty("_EmissionMap") ? mat.GetTexture("_EmissionMap") : null;
            Color emis = mat.HasProperty("_EmissionColor") && mat.IsKeywordEnabled("_EMISSION") ? mat.GetColor("_EmissionColor") : Color.black;
            float gloss = mat.HasProperty("_Glossiness") ? mat.GetFloat("_Glossiness") : mat.HasProperty("_Shininess") ? mat.GetFloat("_Shininess") : 0.3f;
            bool selfIllum = s.Contains("Self-Illumin");
            bool transparent = s.Contains("Transparent");

            if (s.Contains("Particles"))
            {
                mat.shader = particles;
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 2f); // additive
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.One);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            else if (s.StartsWith("Mobile/Unlit"))
            {
                mat.shader = unlit;
            }
            else
            {
                mat.shader = lit;
                mat.SetFloat("_Smoothness", gloss);
                if (bump != null) { mat.SetTexture("_BumpMap", bump); mat.EnableKeyword("_NORMALMAP"); }
                if (selfIllum) { emis = Color.white; emisTex = tex; }
                if (emis.maxColorComponent > 0f)
                {
                    mat.SetColor("_EmissionColor", emis);
                    mat.SetTexture("_EmissionMap", emisTex);
                    mat.EnableKeyword("_EMISSION");
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                if (transparent)
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
            }
            mat.SetTexture("_BaseMap", tex);
            mat.SetTextureScale("_BaseMap", tile);
            mat.SetTextureOffset("_BaseMap", offs);
            mat.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(mat);
            n++;
            Debug.Log($"[ShuttleInterior] {path}: {s} -> {mat.shader.name}");
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[ShuttleInterior] Converted {n} kit materials to URP.");
    }
}
