using UnityEngine;

/// <summary>
/// A lab device you use with E: it opens <see cref="LabDeviceUI"/> with the device's own page.
/// Workbench: crafting (technology guide) and research tree. BioCore server: research data processing
/// (+35% research speed each, see ResearchManager.LabBonuses) and the running research's status.
/// DSU-1 detector: scans the surroundings for ores and chests and marks the kinds you pick on the screen.
/// </summary>
public class LabDevice : MonoBehaviour, IInteractable
{
    public enum Kind { Workbench, Server, Detector }
    public Kind kind;

    public bool CanInteract => !LabDeviceUI.IsOpen;
    public string VerbKey => "interact.use";
    public int Priority => 1;
    public string DisplayName { get { var item = Item; return item != null ? item.DisplayName : name; } }

    public ItemDefinition Item
    {
        get
        {
            var placed = GetComponent<PlacedObject>();
            string id = placed != null && !string.IsNullOrEmpty(placed.itemId) ? placed.itemId
                : kind == Kind.Workbench ? "lab_workbench" : kind == Kind.Server ? "lab_server" : "lab_detector";
            return ItemDatabase.Find(id);
        }
    }

    public void Interact(PlayerInteractor player)
    {
        Sfx.Play(Sfx.UiOpen, transform.position, 0.7f);
        LabDeviceUI.Open(this);
    }
}
