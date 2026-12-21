using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lets screens stop parts of the player's control while they are open, and keeps the mouse cursor in step:
/// - <see cref="Block"/>: no moving, looking around or gameplay keys (inventory, chat while typing).
/// - <see cref="BlockLook"/>: the player can still walk, but the mouse is free for clicking (e.g. the /items panel).
/// The cursor is free while anything blocks looking, and locked again when the last screen closes.
/// Each screen blocks with itself as the key, so two open screens don't unblock each other.
/// </summary>
public static class GameplayInput
{
    static readonly HashSet<object> blockers = new HashSet<object>();
    static readonly HashSet<object> lookBlockers = new HashSet<object>();

    /// <summary>True while any screen blocks movement, camera look and gameplay keys.</summary>
    public static bool Blocked => blockers.Count > 0;

    /// <summary>True while the mouse should not turn the camera (and the cursor is free).</summary>
    public static bool LookBlocked => blockers.Count > 0 || lookBlockers.Count > 0;

    /// <summary>True while a text field (chat) has the keyboard: single-letter shortcuts must not fire.</summary>
    public static bool Typing { get; set; }

    // screens (inventory, guide, research, pause, chat) make a soft whoosh when they open and close; a teleport doesn't
    public static void Block(object by) { if (blockers.Add(by) && !(by is Teleporter)) Sfx.Play2D(Sfx.UiOpen, 0.7f); UpdateCursor(); }
    public static void Unblock(object by) { if (blockers.Remove(by)) { if (!(by is Teleporter)) Sfx.Play2D(Sfx.UiClose, 0.6f); UpdateCursor(); } }
    public static void BlockLook(object by) { lookBlockers.Add(by); UpdateCursor(); }
    public static void UnblockLook(object by) { if (lookBlockers.Remove(by)) UpdateCursor(); }

    static void UpdateCursor()
    {
        bool free = LookBlocked;
        Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = free;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() // Editor without domain reload: start each Play clean
    {
        blockers.Clear();
        lookBlockers.Clear();
        Typing = false;
    }
}
