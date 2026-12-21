using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Finds the nearest usable thing next to the player (ore, chest, dropped item) and uses it with E (Player/Interact).
/// Things in front of the character are preferred. The HUD shows a prompt for <see cref="Current"/>.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class PlayerInteractor : MonoBehaviour
{
    [Tooltip("Etkileşim mesafesi: karakter boyunun katı olarak (1 = bir boy).")]
    public float reachInHeights = 1.1f;

    public Inventory Inventory { get; private set; }
    public IInteractable Current { get; private set; }
    public event Action<IInteractable> CurrentChanged;

    InputAction interactAction;
    CharacterController controller;
    readonly Collider[] buffer = new Collider[32];

    float Height => controller != null ? controller.height * transform.lossyScale.y : 0.38f;
    Vector3 Center => controller != null ? transform.TransformPoint(controller.center) : transform.position + Vector3.up * 0.19f;

    void Awake()
    {
        Inventory = GetComponent<Inventory>();
        controller = GetComponent<CharacterController>();
        interactAction = InputSystem.actions.FindAction("Player/Interact", false);
    }

    void OnEnable() => interactAction?.Enable();

    void Update()
    {
        var best = GameplayInput.Blocked ? null : FindBest();
        if (!ReferenceEquals(best, Current))
        {
            Current = best;
            CurrentChanged?.Invoke(Current);
        }
        if (Current != null && interactAction != null && interactAction.WasPressedThisFrame())
            Current.Interact(this);
    }

    static readonly System.Collections.Generic.List<IInteractable> found = new System.Collections.Generic.List<IInteractable>();

    IInteractable FindBest()
    {
        float reach = Height * reachInHeights;
        Vector3 center = Center;
        int n = Physics.OverlapSphereNonAlloc(center, reach, buffer, ~0, QueryTriggerInteraction.Collide);
        IInteractable best = null;
        float bestScore = float.MaxValue;
        int bestPriority = int.MinValue;
        Vector3 forward = transform.forward; forward.y = 0f; forward.Normalize();
        for (int i = 0; i < n; i++)
        {
            var col = buffer[i];
            if (col.transform.IsChildOf(transform)) continue;
            // an object can carry several interactables (e.g. a generator: storage + power status): take the first usable one
            col.GetComponentsInParent(false, found);
            IInteractable it = null;
            foreach (var f in found) if (f != null && f.CanInteract) { it = f; break; }
            if (it == null) continue;
            Vector3 closest = col.ClosestPoint(center);
            Vector3 to = closest - center;
            float dist = to.magnitude;
            if (dist > reach) continue;
            to.y = 0f;
            float facing = to.sqrMagnitude > 1e-6f ? Vector3.Dot(forward, to.normalized) : 1f;
            float score = dist - facing * reach * 0.35f; // prefer what we look at
            int priority = it.Priority;
            if (priority > bestPriority || (priority == bestPriority && score < bestScore))
            {
                bestPriority = priority; bestScore = score; best = it;
            }
        }
        return best;
    }
}
