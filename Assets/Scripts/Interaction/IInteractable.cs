using UnityEngine;

/// <summary>Something the player can use with the interact key (E) when standing next to it.</summary>
public interface IInteractable
{
    /// <summary>False hides the prompt (e.g. nothing left to take).</summary>
    bool CanInteract { get; }

    /// <summary>Localization key of the action word ("interact.collect", "interact.open", …).</summary>
    string VerbKey { get; }

    /// <summary>
    /// When several things are in reach, the higher priority wins (dropped items 2, ores and chests 1,
    /// big things like the shuttle storage 0), then the closest one in front of the player.
    /// </summary>
    int Priority { get; }

    /// <summary>What is shown after the verb (e.g. "Copper x3").</summary>
    string DisplayName { get; }

    Transform transform { get; }

    void Interact(PlayerInteractor player);
}
