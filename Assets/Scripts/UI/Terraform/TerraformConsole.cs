using UnityEngine;

/// <summary>E on the shuttle's holo table or life support console opens the terraforming control centre.</summary>
public class TerraformConsole : MonoBehaviour, IInteractable
{
    public bool CanInteract => !TerraformConsoleUI.IsOpen;
    public string VerbKey => "interact.open";
    public int Priority => 1;
    public string DisplayName => MachineText.Get("console.terraform", "Dünyalaştırma Kontrol Merkezi");
    public void Interact(PlayerInteractor player) => TerraformConsoleUI.Open();
}
