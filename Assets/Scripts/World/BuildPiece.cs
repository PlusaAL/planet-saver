using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A building panel (floor, wall or ceiling; plain iron or lab panels) placed on a world grid of
/// <see cref="CellMeters"/> so panels line up into floors, rooms and roofs. Floors next to existing floors keep
/// their height (a flat platform on uneven ground), walls stand on the edge of a cell facing the player, ceilings
/// rest on top of the walls. One piece per slot. Lab panels also speed research up (see ResearchManager).
/// The prefab root's pivot: floor = top surface centre, wall = bottom edge centre, ceiling = bottom surface centre.
/// </summary>
public class BuildPiece : MonoBehaviour
{
    public enum Kind { Floor, Wall, Ceiling }
    public Kind kind;
    public bool lab;

    public const float CellMeters = 3f, WallMeters = 3f;
    public static readonly List<BuildPiece> All = new List<BuildPiece>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => All.Clear();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public static float Grid => CellMeters * Sfx.UnitsPerMeter;
    public static Vector2Int CellOf(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / Grid), Mathf.FloorToInt(p.z / Grid));
    public static Vector3 CellCentre(Vector2Int c, float y) => new Vector3((c.x + 0.5f) * Grid, y, (c.y + 0.5f) * Grid);
}

/// <summary>Grid placement of <see cref="BuildPiece"/> panels (called by <see cref="Placement.TryPlace"/>).</summary>
public static class BuildPlacement
{
    public static bool TryPlace(GameObject prefab, BuildPiece piece, Transform player, string itemId)
    {
        float g = BuildPiece.Grid, m = Sfx.UnitsPerMeter;
        Vector3 fwd = player.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();
        var here = BuildPiece.CellOf(player.position);
        var target = BuildPiece.CellOf(player.position + fwd * g * 0.9f);
        if (target == here) target = BuildPiece.CellOf(player.position + fwd * g * 1.4f);

        Vector3 pos; Quaternion rot = Quaternion.identity;
        switch (piece.kind)
        {
            case BuildPiece.Kind.Floor:
            {
                float y = FloorHeight(target, out bool known, player);
                if (!known) y = GroundTop(BuildPiece.CellCentre(target, player.position.y), g * 0.5f, player) + 0.04f * m;
                pos = BuildPiece.CellCentre(target, y);
                break;
            }
            case BuildPiece.Kind.Wall:
            {
                // the cell edge between the player's cell and the one in front, across the main facing axis
                bool alongX = Mathf.Abs(fwd.x) > Mathf.Abs(fwd.z);
                Vector3 axis = alongX ? new Vector3(Mathf.Sign(fwd.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(fwd.z));
                var cell = BuildPiece.CellOf(player.position);
                Vector3 c = BuildPiece.CellCentre(cell, 0f) + axis * g * 0.5f;
                float y = FloorHeight(cell, out bool known, player);
                if (!known) { y = FloorHeight(BuildPiece.CellOf(c + axis * g * 0.25f), out known, player); }
                if (!known) y = GroundTop(c, g * 0.1f, player);
                pos = new Vector3(c.x, y, c.z);
                rot = Quaternion.LookRotation(-axis); // the panel's front faces the player
                break;
            }
            default:
            {
                float y = FloorHeight(target, out bool known, player);
                if (!known) y = GroundTop(BuildPiece.CellCentre(target, player.position.y), g * 0.5f, player);
                pos = BuildPiece.CellCentre(target, y + BuildPiece.WallMeters * m);
                break;
            }
        }

        // one piece per slot
        foreach (var p in BuildPiece.All)
            if (p != null && p.kind == piece.kind && (p.transform.position - pos).sqrMagnitude < (g * 0.2f) * (g * 0.2f)) return false;

        // nothing else (machines, furniture, the shuttle) in the way; ground, panels and ores don't count
        var box = prefab.GetComponent<BoxCollider>();
        if (box != null)
        {
            Vector3 size = Vector3.Scale(box.size, prefab.transform.localScale) * 0.9f;
            Vector3 centre = pos + rot * Vector3.Scale(box.center, prefab.transform.localScale);
            foreach (var c in Physics.OverlapBox(centre, size * 0.5f, rot, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(player) || c.GetComponentInParent<BuildPiece>() != null || c.GetComponentInParent<ResourceNode>() != null) continue;
                if (IsGround(c)) continue;
                return false;
            }
        }
        var placedGo = Placement.Spawn(prefab, itemId, pos, rot);
        SpawnPop.Play(placedGo);
        NetWorld.Placed(placedGo);
        return true;
    }

    static Collider ground;
    static bool IsGround(Collider c)
    {
        if (ground == null) { var sp = Object.FindAnyObjectByType<ResourceSpawner>(); if (sp != null) ground = sp.ground; }
        return c == ground;
    }

    // Height of an existing floor in this cell or next to it (top surface), so new floors join it level.
    static float FloorHeight(Vector2Int cell, out bool known, Transform player)
    {
        known = false; float best = 0f; int bestDist = 99;
        foreach (var p in BuildPiece.All)
        {
            if (p == null || p.kind != BuildPiece.Kind.Floor) continue;
            var c = BuildPiece.CellOf(p.transform.position);
            int d = Mathf.Max(Mathf.Abs(c.x - cell.x), Mathf.Abs(c.y - cell.y));
            if (d > 1 || d >= bestDist) continue;
            if (Mathf.Abs(p.transform.position.y - player.position.y) > BuildPiece.WallMeters * Sfx.UnitsPerMeter) continue; // another storey
            bestDist = d; best = p.transform.position.y; known = true;
        }
        return best;
    }

    // Highest ground under a square of half-size r around p (so a floor never sinks into a bump).
    static float GroundTop(Vector3 p, float r, Transform player)
    {
        if (ground == null) { var sp = Object.FindAnyObjectByType<ResourceSpawner>(); if (sp != null) ground = sp.ground; }
        float best = float.MinValue;
        for (int i = -1; i <= 1; i++)
        for (int j = -1; j <= 1; j++)
        {
            var o = new Vector3(p.x + i * r * 0.9f, player.position.y + 5f, p.z + j * r * 0.9f);
            if (ground != null && ground.Raycast(new Ray(o, Vector3.down), out var hit, 40f)) best = Mathf.Max(best, hit.point.y);
        }
        return best > float.MinValue ? best : player.position.y;
    }
}
