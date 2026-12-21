using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// "‹  value  ›" selector: arrow buttons (or left/right on keyboard/gamepad while selected) cycle through options.
/// </summary>
public class OptionSelector : UnityEngine.UI.Selectable
{
    [SerializeField] TMP_Text valueText;
    [SerializeField] UnityEngine.UI.Button previousButton;
    [SerializeField] UnityEngine.UI.Button nextButton;

    readonly List<string> options = new List<string>();
    int cycleCount = -1; // how many options the arrows cycle through; the rest can only be shown

    public int Index { get; private set; }

    /// <summary>Raised with the new index when the player changes the value.</summary>
    public event Action<int> ValueChanged;

    protected override void Awake()
    {
        base.Awake();
        if (previousButton != null) previousButton.onClick.AddListener(() => Step(-1));
        if (nextButton != null) nextButton.onClick.AddListener(() => Step(1));
    }

    public void SetOptions(IList<string> values, int index)
    {
        options.Clear();
        options.AddRange(values);
        Index = Mathf.Clamp(index, 0, Mathf.Max(0, options.Count - 1));
        Refresh();
    }

    /// <summary>Only the first <paramref name="count"/> options are reachable with the arrows (e.g. presets, not "Custom").</summary>
    public void SetCycleCount(int count) => cycleCount = count;

    void Step(int direction)
    {
        if (options.Count == 0 || !IsInteractable()) return;
        int n = cycleCount > 0 ? Mathf.Min(cycleCount, options.Count) : options.Count;
        if (Index >= n) Index = direction > 0 ? 0 : n - 1;
        else Index = (Index + direction + n) % n;
        Refresh();
        ValueChanged?.Invoke(Index);
    }

    void Refresh()
    {
        if (valueText != null) valueText.text = options.Count > 0 ? options[Index] : "-";
    }

    void Update()
    {
        // Dim the value and arrows while disabled.
        float a = IsInteractable() ? 1f : 0.35f;
        if (valueText != null && !Mathf.Approximately(valueText.alpha, a)) valueText.alpha = a;
        if (previousButton != null) previousButton.interactable = IsInteractable();
        if (nextButton != null) nextButton.interactable = IsInteractable();
    }

    public override void OnMove(AxisEventData eventData)
    {
        if (eventData.moveDir == MoveDirection.Left) { Step(-1); eventData.Use(); return; }
        if (eventData.moveDir == MoveDirection.Right) { Step(1); eventData.Use(); return; }
        base.OnMove(eventData);
    }
}
