using UnityEngine;

/// <summary>
/// The crafted flashlight: "Use" on it in the inventory turns a spot light on / off. The light sits on the camera,
/// so it points where the player looks (works in both views). It goes out when no flashlight is left in the inventory.
/// Added to the player the first time a flashlight is used (see <see cref="ItemActions"/>).
/// </summary>
public class PlayerFlashlight : MonoBehaviour
{
    const string ItemId = "flashlight";
    const float RangeMeters = 28f, Angle = 55f, Intensity = 4f;

    Light spot;
    Inventory inventory;
    float nextCheck;

    public bool On => spot != null && spot.enabled;

    /// <summary>Turns the player's flashlight on or off. Returns whether it is on now.</summary>
    public static bool Toggle(GameObject player)
    {
        var f = player.GetComponent<PlayerFlashlight>() ?? player.AddComponent<PlayerFlashlight>();
        f.Set(!f.On);
        return f.On;
    }

    void Awake() => inventory = GetComponent<Inventory>();

    void Set(bool on)
    {
        if (on && spot == null) Create();
        if (spot != null) spot.enabled = on;
    }

    void Create()
    {
        var cam = Camera.main;
        var go = new GameObject("Flashlight");
        go.transform.SetParent(cam != null ? cam.transform : transform, false);
        go.transform.localPosition = new Vector3(0f, -0.02f, 0.05f);
        spot = go.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.spotAngle = Angle;
        spot.innerSpotAngle = Angle * 0.55f;
        spot.color = new Color(1f, 0.95f, 0.85f);
        spot.intensity = Intensity;
        spot.shadows = LightShadows.None;
        // world units per metre, from the player's size (the map is scaled, see AstronautController)
        var cc = GetComponent<CharacterController>();
        var mover = GetComponent<AstronautController>();
        float m = cc != null && mover != null ? cc.height * transform.lossyScale.y / mover.characterHeightMeters : 1f;
        spot.range = RangeMeters * m;
    }

    void Update()
    {
        if (!On || inventory == null || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.5f;
        for (int i = 0; i < inventory.SlotCount; i++)
        {
            var s = inventory.Get(i);
            if (!s.IsEmpty && s.item.id == ItemId) return;
        }
        Set(false); // dropped or stored away
    }
}
