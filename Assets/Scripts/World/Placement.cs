using UnityEngine;

/// <summary>
/// Puts a piece of furniture (an item's <see cref="ItemDefinition.placePrefab"/>) on the ground in front of the player,
/// facing them. The prefab's root BoxCollider is its footprint; its front is local +z (see InteriorFurnitureBuilder).
/// </summary>
public static class Placement
{
    static readonly System.Collections.Generic.List<ResourceNode> clearedOres = new System.Collections.Generic.List<ResourceNode>();
    static Collider terrain;

    /// <summary>The map's ground collider (from the resource spawner).</summary>
    static Collider Terrain
    {
        get
        {
            if (terrain == null) { var sp = Object.FindAnyObjectByType<ResourceSpawner>(); if (sp != null) terrain = sp.ground; }
            return terrain;
        }
    }

    /// <summary>
    /// Places a copy of <paramref name="prefab"/> in front of <paramref name="player"/>. False if there is no room.
    /// The copy gets a <see cref="PlacedObject"/> with <paramref name="itemId"/> so saves can rebuild it.
    /// </summary>
    public enum Failure { None, NoRoom, NeedsOxygen, TreeNeedsOxygen }
    /// <summary>Why the last <see cref="TryPlace"/> failed (for the message shown to the player).</summary>
    public static Failure LastFailure { get; private set; }

    public static bool TryPlace(GameObject prefab, Transform player, string itemId = null, float gap = 0.06f)
    {
        LastFailure = Failure.NoRoom;
        if (prefab == null || player == null) return false;
        var piece = prefab.GetComponent<BuildPiece>();
        if (piece != null) return BuildPlacement.TryPlace(prefab, piece, player, itemId); // panels snap to the building grid
        var box = prefab.GetComponent<BoxCollider>();
        Vector3 size = box != null ? Vector3.Scale(box.size, prefab.transform.localScale) : Vector3.one * 0.3f;
        Vector3 center = box != null ? Vector3.Scale(box.center, prefab.transform.localScale) : Vector3.up * 0.15f;

        Vector3 fwd = player.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();
        float radius = 0.08f;
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) radius = cc.radius * player.lossyScale.x;
        Quaternion rot = Quaternion.LookRotation(-fwd); // front (+z) towards the player
        Vector3 spot = player.position + fwd * (radius + gap + size.z * 0.5f - center.z);

        // ground under the spot (not the player, not triggers): the highest surface about at the player's feet,
        // so big machines don't end up on top of the shuttle or another machine
        float step = cc != null ? cc.height * player.lossyScale.y * 0.6f : 0.25f;
        bool grounded = false;
        Vector3 ground = spot;
        foreach (var hit in Physics.RaycastAll(spot + Vector3.up * size.y, Vector3.down, size.y * 3f + 1f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(player)) continue;
            if (hit.point.y > player.position.y + step) continue;
            if (!grounded || hit.point.y > ground.y) { ground = hit.point; grounded = true; }
        }
        if (!grounded || player.position.y - ground.y > step) return false;
        // living things (bee hive, butterfly garden, larva incubator, silkworm farm) need air: only inside an oxygen area
        if (prefab.GetComponent<InsectColony>() != null && !OxygenZone.Covers(ground)) { LastFailure = Failure.NeedsOxygen; return false; }
        // trees grow outside the oxygen circles only once the planet's oxygen has risen (TreeClimate)
        if (prefab.GetComponent<TreeGrowth>() != null && !TreeClimate.CanGrowAt(ground)) { LastFailure = Failure.TreeNeedsOxygen; return false; }

        // nothing in the way (lifted a little so the floor itself doesn't count; slopes get a small allowance)
        float lift = Mathf.Max(0.02f, size.y * 0.12f);
        Vector3 half = new Vector3(size.x * 0.48f, Mathf.Max(0.01f, size.y * 0.5f - lift), size.z * 0.48f);
        Vector3 checkCenter = ground + rot * new Vector3(center.x, 0f, center.z) + Vector3.up * (half.y + lift);
        // The terrain itself never blocks (on slopes it always cuts into the box) and loose ore rocks under the
        // footprint are cleared away; anything else (machines, furniture, the shuttle) does block.
        clearedOres.Clear();
        foreach (var c in Physics.OverlapBox(checkCenter, half, rot, ~0, QueryTriggerInteraction.Ignore))
        {
            if (c.transform.IsChildOf(player) || c == Terrain) continue;
            var ore = c.GetComponentInParent<ResourceNode>();
            if (ore != null) { clearedOres.Add(ore); continue; }
            return false;
        }
        foreach (var ore in clearedOres) if (ore != null) { NetWorld.NodeGone(ore); Object.Destroy(ore.gameObject); }

        var placedGo = Spawn(prefab, itemId, ground, rot);
        SpawnPop.Play(placedGo); // grows out of a dust puff with a thud
        NetWorld.Placed(placedGo);
        LastFailure = Failure.None;
        return true;
    }

    /// <summary>Creates a placed piece of furniture (also used when loading a save).</summary>
    public static GameObject Spawn(GameObject prefab, string itemId, Vector3 position, Quaternion rotation)
    {
        var go = Object.Instantiate(prefab, position, rotation);
        go.name = prefab.name + " (yerleştirilen)";
        var placed = go.GetComponent<PlacedObject>() ?? go.AddComponent<PlacedObject>();
        placed.itemId = itemId;
        return go;
    }
}
