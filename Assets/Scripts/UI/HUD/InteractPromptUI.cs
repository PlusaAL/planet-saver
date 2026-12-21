using TMPro;
using UnityEngine.InputSystem;
using UnityEngine;

/// <summary>Shows "[E] Collect: Copper" (or Open / Pick up) under the crosshair area for what the player can use.</summary>
public class InteractPromptUI : MonoBehaviour
{
    public PlayerInteractor interactor;
    public CanvasGroup group;
    public TMP_Text label;

    TMP_Text keyCap; // the "E" in the key box: follows Settings > Keys

    void Start()
    {
        if (interactor == null) interactor = FindAnyObjectByType<PlayerInteractor>();
        group.alpha = 0f;
        foreach (var t in GetComponentsInChildren<TMP_Text>(true))
            if (t.transform.parent != null && t.transform.parent.name == "Key") { keyCap = t; break; } // InteractPrompt/Back/Key/Text
        UpdateKeyCap();
        GameSettings.Changed += UpdateKeyCap;
    }

    void OnDestroy() => GameSettings.Changed -= UpdateKeyCap;

    void UpdateKeyCap()
    {
        if (keyCap == null) return;
        var a = UnityEngine.InputSystem.InputSystem.actions.FindAction("Player/Interact", false);
        string s = a != null ? a.GetBindingDisplayString(UnityEngine.InputSystem.InputBinding.MaskByGroup("Keyboard&Mouse")) : "";
        s = s.Replace("[", "").Replace("]", "").Trim();
        keyCap.text = string.IsNullOrEmpty(s) ? "E" : s.ToUpperInvariant();
    }

    IInteractable shownTarget;
    float nextText;

    void Update()
    {
        var it = interactor != null && !GameplayInput.Blocked ? interactor.Current : null;
        bool show = it != null && (it as Object) != null && it.CanInteract;
        // Building the text looks up translations and allocates: only when the target changes, else a few times a second
        // (a dropped stack's count can change while it is targeted).
        if (show && (it != shownTarget || Time.unscaledTime >= nextText))
        {
            shownTarget = it;
            nextText = Time.unscaledTime + 0.25f;
            label.text = $"{L10n.Get(it.VerbKey)}: <b>{it.DisplayName}</b>";
        }
        if (!show) shownTarget = null;
        group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 8f);
    }
}
