using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Scales the map in both scenes around its pivot (2026-12-19: ×2.5, 40000 → 100000) and keeps everything that stands
/// on it in place on the same terrain feature: the shuttle (lowest ground under its footprint), its entrance pad,
/// the player and camera (game scene), the menu astronaut, its atmosphere and the menu camera (menu scene). The shuttle
/// interior is moved east again so it stays 300 units beyond the (bigger) map. Saves both scenes.
/// Old saves are converted when loaded (<see cref="SaveSystem"/>, <c>SaveData.mapScale</c>).
/// </summary>
public static class MapScaler
{
    public const float TargetScale = 100000f;

    [MenuItem("Tools/World/Scale Map To Target")]
    public static void ScaleToTarget()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        ScaleGame("Assets/Scenes/SampleScene.unity");
        ScaleMenu("Assets/Scenes/MainMenu.unity");
    }

    static float Factor(Transform map, out bool already)
    {
        float k = TargetScale / map.localScale.x;
        already = Mathf.Abs(k - 1f) < 0.001f;
        return k;
    }

    static Vector3 ScaleXZ(Vector3 p, Vector3 pivot, float k) => new Vector3(pivot.x + (p.x - pivot.x) * k, p.y, pivot.z + (p.z - pivot.z) * k);

    static bool GroundY(Collider ground, float x, float z, out float y)
    {
        y = 0f;
        if (!ground.Raycast(new Ray(new Vector3(x, 5000f, z), Vector3.down), out var hit, 10000f)) return false;
        y = hit.point.y;
        return true;
    }

    static void ScaleGame(string path)
    {
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        var map = GameObject.Find("Basic Map (Oyun)").transform;
        float k = Factor(map, out bool already);
        if (already) { Debug.Log("[MapScaler] game map already at target"); return; }
        var ground = map.GetComponentInChildren<MeshCollider>();
        Vector3 pivot = map.position;

        map.localScale = Vector3.one * TargetScale;
        Physics.SyncTransforms();

        // shuttle: same terrain spot, lowest ground under its footprint so no leg floats
        var shuttle = GameObject.Find("Shuttle").transform;
        Vector3 oldShuttle = shuttle.position;
        Vector3 s = ScaleXZ(oldShuttle, pivot, k);
        GroundY(ground, s.x, s.z, out float y);
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f;
            if (GroundY(ground, s.x + Mathf.Cos(a) * 2f, s.z + Mathf.Sin(a) * 2f, out float yy)) y = Mathf.Min(y, yy);
        }
        shuttle.position = new Vector3(s.x, y, s.z);
        PrefabUtility.RecordPrefabInstancePropertyModifications(shuttle);
        Vector3 delta = shuttle.position - oldShuttle;
        Physics.SyncTransforms();

        // things near the shuttle move with it and are put back on the ground
        void Ground(Transform t, float lift)
        {
            if (t == null) return;
            if (GroundY(ground, t.position.x, t.position.z, out float gy)) t.position = new Vector3(t.position.x, gy + lift, t.position.z);
        }
        var entrance = GameObject.Find("ShuttleEntrance").transform;
        entrance.position += delta;
        foreach (Transform c in entrance.GetComponentsInChildren<Transform>()) if (c != entrance && c.parent == entrance) Ground(c, c.name == "OutsideArrival" ? 0.01f : 0f);

        var player = Object.FindAnyObjectByType<AstronautController>().transform;
        player.position += delta; Ground(player, 0.02f);
        var cam = Camera.main.transform;
        cam.position += delta;

        // the interior stays far beyond the map
        var interior = GameObject.Find("ShuttleInterior").transform;
        float maxX = ground.bounds.max.x;
        float want = maxX + 300f;
        if (interior.position.x < want) interior.position += new Vector3(want - interior.position.x, 0f, 0f);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[MapScaler] game ×{k}: map {ground.bounds.size}, shuttle {shuttle.position}, player {player.position}, interior {interior.position}");
    }

    static void ScaleMenu(string path)
    {
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        var map = GameObject.Find("Basic Map (Menü)").transform;
        float k = Factor(map, out bool already);
        if (already) { Debug.Log("[MapScaler] menu map already at target"); return; }
        var ground = map.GetComponentInChildren<MeshCollider>();
        Vector3 pivot = map.position;
        map.localScale = Vector3.one * TargetScale;
        Physics.SyncTransforms();

        var astro = GameObject.Find("Menu Astronaut").transform;
        Vector3 old = astro.position;
        Vector3 s = ScaleXZ(old, pivot, k);
        float y = old.y;
        if (ground != null && GroundY(ground, s.x, s.z, out float gy)) y = gy; // it stood on the ground; keep it standing on it
        astro.position = new Vector3(s.x, y, s.z);
        Vector3 delta = astro.position - old;
        var atmo = GameObject.Find("MenuAtmosphere");
        if (atmo != null) atmo.transform.position += delta;
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include).Where(c => c.gameObject.scene == scene))
        {
            cam.transform.position += delta;
            cam.farClipPlane *= k; // the crater walls are k times farther away now
            var drift = cam.GetComponent<MenuCameraDrift>();
            if (drift != null) { drift.focusPoint += delta; EditorUtility.SetDirty(drift); }
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[MapScaler] menu ×{k}: astronaut {astro.position}");
    }
}
