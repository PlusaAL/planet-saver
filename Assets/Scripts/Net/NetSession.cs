using System;
using System.Collections;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Online co-op for up to <see cref="MaxPlayers"/> players (listen server: the host's game is the authority).
/// The host opens a session with a short invite code (Multiplayer Services session over Relay, so nobody has to
/// open ports); friends join with that code. The session's default network handler starts Netcode for
/// GameObjects on the NetworkManager from <c>Resources/Net/NetworkManager</c> (built by Tools > Network >
/// Build Network Prefabs); never call StartHost / StartClient yourself.
/// Scene management is off: everybody loads the game scene on their own and then hosts or joins from inside it,
/// so spawned network objects always land in the game scene.
/// Lives on a DontDestroyOnLoad object ("[Net]") made on first use.
/// </summary>
public class NetSession : MonoBehaviour
{
    public const int MaxPlayers = 4;

    public static NetSession Instance { get; private set; }

    /// <summary>A session is running and netcode is listening.</summary>
    public static bool Online => Instance != null && Instance.session != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    /// <summary>This game is the host of the running session (the world authority).</summary>
    public static bool IsHost => Online && NetworkManager.Singleton.IsServer;
    /// <summary>This game joined someone else's world.</summary>
    public static bool IsGuest => Online && !NetworkManager.Singleton.IsServer;
    /// <summary>A guest, or about to join as one (the game scene is loading for a join): the world comes from the host.</summary>
    public static bool JoiningOrGuest => IsGuest || joining || !string.IsNullOrEmpty(PendingJoinCode);
    static bool joining;
    /// <summary>Screens may stop time only when playing alone: online the world keeps running for everybody.</summary>
    public static bool CanPause => !Online;
    /// <summary>Create / join in progress.</summary>
    public static bool Busy { get; private set; }
    public static string Code => Instance != null && Instance.session != null ? Instance.session.Code : null;
    public static int PlayerCount => Instance != null && Instance.session != null ? Instance.session.PlayerCount : 0;
    /// <summary>Last connection error in the player's words (shown by the main menu after a failed join).</summary>
    public static string LastError { get; set; }

    /// <summary>Set by the main menu before loading the game scene: host as soon as the scene runs.</summary>
    public static bool PendingHost;
    /// <summary>Set by the main menu before loading the game scene: join this code as soon as the scene runs.</summary>
    public static string PendingJoinCode;

    /// <summary>Raised when the session starts, ends, or the player count changes.</summary>
    public static event Action Changed;

    ISession session;
    bool leaving;
    bool wasGuest; // joined someone else's world (a dropped connection sends us back to the menu)
    static bool servicesReady;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null; Busy = false; joining = false; LastError = null; PendingHost = false; PendingJoinCode = null; Changed = null; servicesReady = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single || scene.name != SceneNames.Game) return;
        if (!PendingHost && string.IsNullOrEmpty(PendingJoinCode)) return;
        Ensure().StartCoroutine(Instance.AfterGameSceneLoaded());
    }

    IEnumerator AfterGameSceneLoaded()
    {
        // let the scene start (spawner, save apply one frame later in PauseMenu) before going online
        yield return new WaitForSecondsRealtime(1f);
        if (PendingHost)
        {
            PendingHost = false;
            HostFromGame();
        }
        else if (!string.IsNullOrEmpty(PendingJoinCode))
        {
            string code = PendingJoinCode;
            PendingJoinCode = null;
            JoinFromGame(code);
        }
    }

    static NetSession Ensure()
    {
        if (Instance != null) return Instance;
        var prefab = Resources.Load<GameObject>("Net/NetworkManager");
        GameObject go;
        if (prefab != null) go = Instantiate(prefab);
        else
        {
            Debug.LogError("[NetSession] Resources/Net/NetworkManager is missing (Tools > Network > Build Network Prefabs).");
            go = new GameObject();
        }
        go.name = "[Net]";
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<NetSession>();
        go.AddComponent<NetWorld>();
        return Instance;
    }

    void Awake()
    {
        var nm = GetComponent<NetworkManager>();
        if (nm != null)
        {
            nm.OnClientStopped += OnNetworkStopped;
            nm.OnServerStopped += OnNetworkStopped;
        }
        BuildHud();
    }

    void OnApplicationQuit() => Leave();

    // ---- create / join ---------------------------------------------------------------------------------------

    /// <summary>Opens this world to friends. Shows the invite code (or the error) as a notice.</summary>
    public static async void HostFromGame()
    {
        ScreenNotice.Show(L10n.Get("mp.hosting"), ScreenNotice.Kind.Info);
        bool ok = await HostAsync();
        if (ok) ScreenNotice.Show(string.Format(L10n.Get("mp.host_ok"), Code), ScreenNotice.Kind.Success);
        else ScreenNotice.Show(LastError, ScreenNotice.Kind.Error);
    }

    static async void JoinFromGame(string code)
    {
        ScreenNotice.Show(L10n.Get("mp.connecting"), ScreenNotice.Kind.Info);
        bool ok = await JoinAsync(code);
        if (ok) ScreenNotice.Show(string.Format(L10n.Get("mp.join_ok"), PlayerCount, MaxPlayers), ScreenNotice.Kind.Success);
        else
        {
            ScreenNotice.Show(LastError, ScreenNotice.Kind.Error);
            await Task.Delay(2500);
            if (Application.isPlaying && !Online) GameSession.ReturnToMainMenu();
        }
    }

    public static async Task<bool> HostAsync()
    {
        var me = Ensure();
        if (Online) return true;
        if (Busy) return false;
        Busy = true; LastError = null; Changed?.Invoke();
        try
        {
            await SignInAsync();
            var options = new SessionOptions
            {
                MaxPlayers = MaxPlayers,
                IsPrivate = true, // not listed anywhere: joined by its code only
                Name = PlayerProfile.Name,
            }.WithRelayNetwork();
            me.session = await MultiplayerService.Instance.CreateSessionAsync(options);
            me.Watch();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NetSession] Host failed: " + e);
            LastError = Friendly(e);
            me.session = null;
            return false;
        }
        finally { Busy = false; Changed?.Invoke(); }
    }

    public static async Task<bool> JoinAsync(string code)
    {
        var me = Ensure();
        if (Online) return true;
        if (Busy) return false;
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) { LastError = L10n.Get("mp.need_code"); return false; }
        Busy = true; LastError = null; joining = true; Changed?.Invoke();
        try
        {
            await SignInAsync();
            me.session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            me.wasGuest = true;
            me.Watch();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NetSession] Join failed: " + e);
            LastError = Friendly(e);
            me.session = null;
            return false;
        }
        finally { Busy = false; joining = false; Changed?.Invoke(); }
    }

    /// <summary>Leaves the session (the host's leaving ends it for everybody). Safe to call when offline.</summary>
    public static void Leave()
    {
        if (Instance == null) return;
        var s = Instance.session;
        if (s == null) return;
        NetWorld.BeforeLeave(); // a guest's things go into the host's save
        Instance.session = null;
        Instance.leaving = true;
        Instance.wasGuest = false;
        LeaveQuietly(s);
        Changed?.Invoke();
    }

    static async void LeaveQuietly(ISession s)
    {
        try { await s.LeaveAsync(); }
        catch (Exception e) { Debug.LogWarning("[NetSession] Leave: " + e.Message); }
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening && !nm.ShutdownInProgress) nm.Shutdown();
        if (Instance != null) Instance.leaving = false;
    }

    static async Task SignInAsync()
    {
        if (!servicesReady)
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                // A separate sign-in profile per running game, so two copies on one computer are two players.
                var options = new InitializationOptions();
                options.SetProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 12));
                await UnityServices.InitializeAsync(options);
            }
            servicesReady = true;
        }
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    void Watch()
    {
        if (session == null) return;
        session.PlayerJoined += _ => Changed?.Invoke();
        session.PlayerHasLeft += _ => Changed?.Invoke();
        session.RemovedFromSession += OnSessionLost;
        session.Deleted += OnSessionLost;
    }

    void OnSessionLost()
    {
        if (leaving || session == null) return;
        session = null;
        Lost();
    }

    void OnNetworkStopped(bool _)
    {
        if (leaving || session == null) return;
        var s = session;
        session = null;
        LeaveQuietly(s);
        Lost();
    }

    // The connection dropped without the player asking: guests go back to the menu, a host keeps playing alone.
    void Lost()
    {
        Changed?.Invoke();
        if (wasGuest)
        {
            wasGuest = false;
            LastError = L10n.Get("mp.lost");
            ScreenNotice.Show(LastError, ScreenNotice.Kind.Error);
            StartCoroutine(BackToMenu());
        }
        else ScreenNotice.Show(L10n.Get("mp.closed"), ScreenNotice.Kind.Warning);
    }

    IEnumerator BackToMenu()
    {
        yield return new WaitForSecondsRealtime(2.5f);
        if (SceneManager.GetActiveScene().name == SceneNames.Game) GameSession.ReturnToMainMenu();
    }

    static string Friendly(Exception e)
    {
        var se = e as SessionException ?? e.InnerException as SessionException;
        string msg = (e.Message + " " + e.InnerException?.Message).ToLowerInvariant();
        if (se != null)
        {
            switch (se.Error)
            {
                case SessionError.SessionNotFound:
                case SessionError.InvalidSessionIdentifier:
                case SessionError.SessionDeleted:
                    return L10n.Get("mp.err_not_found");
            }
        }
        if (msg.Contains("full")) return L10n.Get("mp.err_full");
        if (msg.Contains("not found") || msg.Contains("notfound") || msg.Contains("invalid join code") || msg.Contains("join code"))
            return L10n.Get("mp.err_not_found");
        if (e is RequestFailedException || e is AuthenticationException || msg.Contains("network") || msg.Contains("connect") || msg.Contains("timeout"))
            return L10n.Get("mp.err_network");
        return string.Format(L10n.Get("mp.err_generic"), e.Message);
    }

    // ---- HUD tag: "● Çevrimiçi · Kod ABC123 · 2/4" under the FPS counter ---------------------------------------

    GameObject hud;
    TextMeshProUGUI hudText;
    float nextHud;

    void BuildHud()
    {
        hud = new GameObject("[NetHud]", typeof(RectTransform));
        hud.transform.SetParent(transform, false);
        var canvas = hud.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 99;
        var scaler = hud.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var box = new GameObject("Tag", typeof(RectTransform));
        var rt = (RectTransform)box.transform;
        rt.SetParent(hud.transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.sizeDelta = new Vector2(300f, 20f);
        rt.anchoredPosition = new Vector2(-8f, -28f);
        var bg = box.AddComponent<Image>();
        bg.color = new Color(0.02f, 0.05f, 0.08f, 0.35f);
        bg.raycastTarget = false;

        var textGo = new GameObject("Text", typeof(RectTransform));
        var trt = (RectTransform)textGo.transform;
        trt.SetParent(rt, false);
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(8f, 0f); trt.offsetMax = new Vector2(-8f, 0f);
        hudText = textGo.AddComponent<TextMeshProUGUI>();
        hudText.fontSize = 13f;
        hudText.alignment = TextAlignmentOptions.MidlineRight;
        hudText.color = new Color(0.55f, 0.95f, 0.75f, 0.95f);
        hudText.raycastTarget = false;
        hudText.textWrappingMode = TextWrappingModes.NoWrap;
        hud.SetActive(false);
    }

    void Update()
    {
        bool show = Online && SceneManager.GetActiveScene().name == SceneNames.Game;
        if (hud.activeSelf != show) hud.SetActive(show);
        if (!show || Time.unscaledTime < nextHud) return;
        nextHud = Time.unscaledTime + 0.5f;
        hudText.text = IsHost
            ? string.Format(L10n.Get("mp.hud_host"), Code, PlayerCount, MaxPlayers)
            : string.Format(L10n.Get("mp.hud_guest"), PlayerCount, MaxPlayers);
    }
}
