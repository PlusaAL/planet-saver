using UnityEngine;

/// <summary>
/// An item lying on the ground (dropped from an inventory). Shows the item's model and can be picked up with E.
/// Dropped models are shown 1.5× bigger than their prefab and turn slowly, so they stand out on sand and in grass
/// (testers thought drops were invisible: they landed right behind the astronaut's body as seen from the camera).
/// </summary>
public class WorldItem : MonoBehaviour, IInteractable
{
    public ItemStack stack;
    /// <summary>Online co-op id (the same on every player's game); 0 until shared.</summary>
    [System.NonSerialized] public int netId;

    const float ShowScale = 1.5f, SpinDegreesPerSecond = 35f;

    void Awake() => transform.localScale *= ShowScale;

    void Update() => transform.Rotate(0f, SpinDegreesPerSecond * Time.deltaTime, 0f, Space.World);

    public bool CanInteract => !stack.IsEmpty;
    public string VerbKey => "interact.pickup";
    public int Priority => 2; // something you just dropped always wins over the ship or a chest
    public string DisplayName => stack.IsEmpty ? "" :
        (stack.count > 1 ? $"{stack.item.DisplayName} x{stack.count}" : stack.item.DisplayName) +
        (stack.IsSpoiled ? " (" + L10n.Get("item.spoiled_short") + ")" : "");

    public void Interact(PlayerInteractor player)
    {
        int left = player.Inventory.TryAdd(stack); // keeps how fresh it is
        if (left == stack.count) { ScreenNotice.Show(L10n.Get("inventory.full"), ScreenNotice.Kind.Warning); return; }
        stack.count = left;
        NetWorld.PickedUp(this, left);
        Sfx.Play(Sfx.Pickup, transform.position, 0.9f);
        if (left <= 0) Destroy(gameObject);
        else ScreenNotice.Show(L10n.Get("inventory.full"), ScreenNotice.Kind.Warning);
    }

    /// <summary>
    /// Drops a stack on the ground in front of <paramref name="dropper"/> and a little to the right as seen from the camera,
    /// so the astronaut's body doesn't hide it (with some jitter, so drops don't stack up).
    /// Uses the item's <see cref="ItemDefinition.worldPrefab"/>, or a small box if it has none.
    /// </summary>
    public static WorldItem Spawn(ItemStack stack, Transform dropper, float distance)
    {
        if (stack.IsEmpty || dropper == null) return null;
        Vector2 jitter = Random.insideUnitCircle * distance * 0.25f;
        var cam = Camera.main;
        Vector3 forward = cam != null ? cam.transform.forward : dropper.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-4f) forward = dropper.forward;
        forward.y = 0f; forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 pos = dropper.position + forward * (distance * 0.9f) + right * (distance * 0.6f) + right * jitter.x + forward * jitter.y;

        // Put it on the ground (ignore the player and other dropped items).
        float y = dropper.position.y;
        var hits = Physics.RaycastAll(pos + Vector3.up * distance * 6f, Vector3.down, distance * 20f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(dropper) || h.collider.GetComponentInParent<WorldItem>() != null) continue;
            if (h.point.y > best) best = h.point.y;
        }
        if (!float.IsNegativeInfinity(best)) y = best;
        pos.y = y;

        WorldItem wi;
        if (stack.item.worldPrefab != null)
            wi = Instantiate(stack.item.worldPrefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        else
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetPositionAndRotation(pos + Vector3.up * distance * 0.1f, Quaternion.identity);
            go.transform.localScale = Vector3.one * distance * 0.2f;
            go.GetComponent<Collider>().isTrigger = true;
            wi = go.AddComponent<WorldItem>();
        }
        wi.name = "Dropped " + stack.item.DisplayName;
        wi.stack = stack;
        Sfx.Play(Sfx.Drop, wi.transform.position, 0.8f);
        NetWorld.Dropped(wi);
        return wi;
    }
}
