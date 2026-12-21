using System.Collections.Generic;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// One per connected player (NGO player object, prefab <c>Resources/Net/NetPlayer</c>). The local player keeps
/// playing with the scene's own <c>Main Char</c>; its NetPlayer only mirrors that character's position, heading
/// and animation into network state (owner-written, <see cref="NetworkTransform"/> in Owner mode) and stays
/// invisible. Every other player's NetPlayer shows the astronaut model, drives its Animator from the mirrored
/// values and carries a name tag. Chat lines travel through it (client → host → everybody).
/// </summary>
public class NetPlayer : NetworkBehaviour
{
    public static readonly List<NetPlayer> All = new List<NetPlayer>();
    public static NetPlayer Local { get; private set; }

    [SerializeField] Animator animator;
    [SerializeField] GameObject model;

    readonly NetworkVariable<FixedString64Bytes> playerName = new NetworkVariable<FixedString64Bytes>(default,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<float> speed = new NetworkVariable<float>(0f,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<float> verticalSpeed = new NetworkVariable<float>(0f,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<bool> grounded = new NetworkVariable<bool>(true,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<bool> inside = new NetworkVariable<bool>(false,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    static readonly int SpeedParam = Animator.StringToHash("Speed");
    static readonly int GroundedParam = Animator.StringToHash("Grounded");
    static readonly int VerticalSpeedParam = Animator.StringToHash("VerticalSpeed");

    public string PlayerName => playerName.Value.ToString();
    public bool Inside => inside.Value;
    public bool IsHostPlayer => OwnerClientId == NetworkManager.ServerClientId;

    AstronautController source;
    Animator sourceAnimator;
    TextMeshPro nameTag;
    bool announced;
    float spawnedAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); Local = null; }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        spawnedAt = Time.unscaledTime;
        if (IsOwner)
        {
            Local = this;
            playerName.Value = new FixedString64Bytes(PlayerProfile.Name);
            source = FindAnyObjectByType<AstronautController>();
            if (source != null) sourceAnimator = source.GetComponentInChildren<Animator>();
            if (model != null) model.SetActive(false);
            Mirror();
        }
        else
        {
            BuildNameTag();
            playerName.OnValueChanged += (_, __) => Announce();
            Announce();
        }
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        if (Local == this) Local = null;
        // a player leaving (not our own shutdown)
        if (!IsOwner && announced && NetworkManager != null && NetworkManager.IsListening && !NetworkManager.ShutdownInProgress)
            ScreenNotice.Show(string.Format(L10n.Get("mp.player_left"), PlayerName), ScreenNotice.Kind.Info);
    }

    void Announce()
    {
        if (announced || playerName.Value.Length == 0) return;
        announced = true;
        if (nameTag != null) nameTag.text = PlayerName;
        // players already there when we arrived are not news
        var local = Local;
        if (local != null && spawnedAt - local.spawnedAt > 2f)
        {
            ScreenNotice.Show(string.Format(L10n.Get("mp.player_joined"), PlayerName), ScreenNotice.Kind.Success);
            ChatSystem.Instance?.PostSystem(string.Format(L10n.Get("mp.player_joined"), PlayerName));
        }
    }

    void LateUpdate()
    {
        if (!IsSpawned) return;
        if (IsOwner) { Mirror(); return; }

        float dt = Time.deltaTime;
        if (animator != null)
        {
            animator.SetFloat(SpeedParam, speed.Value, 0.1f, dt);
            animator.SetBool(GroundedParam, grounded.Value);
            animator.SetFloat(VerticalSpeedParam, verticalSpeed.Value);
        }
        UpdateNameTag();
    }

    // Copies the local character into the network state (only changed values are sent).
    void Mirror()
    {
        if (source == null) return;
        var t = source.transform;
        transform.SetPositionAndRotation(t.position, Quaternion.Euler(0f, t.eulerAngles.y, 0f));
        if (sourceAnimator != null)
        {
            float s = Mathf.Round(sourceAnimator.GetFloat(SpeedParam) * 20f) / 20f;
            if (!Mathf.Approximately(speed.Value, s)) speed.Value = s;
            bool g = sourceAnimator.GetBool(GroundedParam);
            if (grounded.Value != g) grounded.Value = g;
            float v = g ? 0f : Mathf.Round(sourceAnimator.GetFloat(VerticalSpeedParam) * 4f) / 4f;
            if (!Mathf.Approximately(verticalSpeed.Value, v)) verticalSpeed.Value = v;
        }
        bool inShuttle = InteriorEnvironment.Inside;
        if (inside.Value != inShuttle) inside.Value = inShuttle;
    }

    // ---- name tag ---------------------------------------------------------------------------------------------

    void BuildNameTag()
    {
        var go = new GameObject("NameTag");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 2.15f * Sfx.UnitsPerMeter, 0f);
        nameTag = go.AddComponent<TextMeshPro>();
        nameTag.text = PlayerName;
        nameTag.fontSize = 10f;
        nameTag.alignment = TextAlignmentOptions.Center;
        nameTag.color = new Color(0.75f, 1f, 0.85f, 0.95f);
        nameTag.outlineWidth = 0.2f;
        nameTag.outlineColor = new Color(0f, 0f, 0f, 0.8f);
        nameTag.textWrappingMode = TextWrappingModes.NoWrap;
        nameTag.rectTransform.sizeDelta = new Vector2(20f, 2f);
    }

    void UpdateNameTag()
    {
        if (nameTag == null) return;
        var cam = Camera.main;
        if (cam == null) return;
        var tagT = nameTag.transform;
        Vector3 toCam = tagT.position - cam.transform.position;
        float d = toCam.magnitude;
        bool visible = d < 120f;
        if (nameTag.enabled != visible) nameTag.enabled = visible;
        if (!visible) return;
        tagT.rotation = Quaternion.LookRotation(toCam, Vector3.up);
        float s = Mathf.Clamp(d * 0.028f, 0.05f, 3f); // keeps a readable size on screen
        tagT.localScale = new Vector3(s, s, s);
    }

    // ---- chat --------------------------------------------------------------------------------------------------

    /// <summary>Sends a chat line to everybody in the session. False when playing alone.</summary>
    public static bool TrySendChat(string text)
    {
        if (Local == null || !NetSession.Online || string.IsNullOrEmpty(text)) return false;
        Local.ChatToServerRpc(new FixedString512Bytes(Clip(text, 480)));
        return true;
    }

    [Rpc(SendTo.Server)]
    void ChatToServerRpc(FixedString512Bytes text)
    {
        ChatToEveryoneRpc(playerName.Value, text);
    }

    [Rpc(SendTo.ClientsAndHost)]
    void ChatToEveryoneRpc(FixedString64Bytes from, FixedString512Bytes text)
    {
        ChatSystem.Instance?.Post(ChatSystem.Kind.Player, from.ToString(), text.ToString());
    }

    // FixedString512Bytes holds ~509 UTF-8 bytes; Turkish letters take two.
    static string Clip(string s, int maxBytes)
    {
        while (System.Text.Encoding.UTF8.GetByteCount(s) > maxBytes) s = s.Substring(0, s.Length - 1);
        return s;
    }
}
