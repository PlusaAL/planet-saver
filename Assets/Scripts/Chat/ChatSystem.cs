using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Chat messages and slash commands. The game has no multiplayer yet, so messages stay on this machine;
/// a network layer can later send <see cref="Submit"/>ted text to others and call <see cref="Post"/> for theirs.
///
/// Text starting with "/" is a command (e.g. /noclip). Commands are registered with <see cref="Register"/>;
/// admin-only commands need <see cref="LocalPlayerIsAdmin"/>: true in the Unity Editor and in a build started with the
/// "-admin" command-line argument, false for everyone else (players don't see admin commands at all: they are left
/// out of /help and answered like unknown commands).
/// </summary>
public class ChatSystem : MonoBehaviour
{
    public enum Kind { Player, System, Error }

    public struct Message
    {
        public Kind kind;
        public string sender;
        public string text;
        public float time;
    }

    public class Command
    {
        public string name;
        public string descriptionKey;
        public bool adminOnly;
        public Action<string[]> run;
        public int order; // registration order: the first name of a command is listed, its aliases are not
    }

    [Tooltip("Hafızada tutulacak en fazla mesaj.")]
    public int maxMessages = 80;
    [Tooltip("Bir mesajın en fazla uzunluğu.")]
    public int maxLength = 120;

    public static ChatSystem Instance { get; private set; }

    /// <summary>Admin rights: the Editor, or a build launched with "-admin". Multiplayer will decide this per player.</summary>
    public bool LocalPlayerIsAdmin { get; set; } = AdminAllowed;

    /// <summary>True in the Unity Editor and when the game was started with the "-admin" command-line argument.</summary>
    public static bool AdminAllowed
    {
        get
        {
            if (Application.isEditor) return true;
            foreach (var a in Environment.GetCommandLineArgs())
                if (string.Equals(a, "-admin", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    public IReadOnlyList<Message> Messages => messages;
    public IEnumerable<Command> Commands => commands.Values;
    public event Action<Message> MessageAdded;

    readonly List<Message> messages = new List<Message>();
    readonly SortedDictionary<string, Command> commands = new SortedDictionary<string, Command>();

    void Awake()
    {
        Instance = this;
        Register("help", "cmd.help", false, _ => ShowHelp());
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        PostSystem(string.Format(L10n.Get("chat.joined"), PlayerProfile.Name));
    }

    public void Register(string name, string descriptionKey, bool adminOnly, Action<string[]> run)
    {
        commands[name.ToLowerInvariant()] = new Command { name = name.ToLowerInvariant(), descriptionKey = descriptionKey, adminOnly = adminOnly, run = run, order = commands.Count };
    }

    /// <summary>Text typed by the local player: a command if it starts with "/", otherwise a chat message.</summary>
    public void Submit(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) return;
        if (text.Length > maxLength) text = text.Substring(0, maxLength);

        if (text[0] == '/')
        {
            RunCommand(text.Substring(1));
            return;
        }
        if (NetPlayer.TrySendChat(text)) return; // online: the host sends it back to everybody, us included
        Post(Kind.Player, PlayerProfile.Name, text);
    }

    public void Post(Kind kind, string sender, string text)
    {
        var m = new Message { kind = kind, sender = sender, text = text, time = Time.unscaledTime };
        messages.Add(m);
        if (messages.Count > maxMessages) messages.RemoveAt(0);
        MessageAdded?.Invoke(m);
    }

    public void PostSystem(string text) => Post(Kind.System, null, text);
    public void PostError(string text) => Post(Kind.Error, null, text);

    void RunCommand(string line)
    {
        var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) { ShowHelp(); return; }
        string name = parts[0].ToLowerInvariant();
        // admin commands don't exist for players: same answer as a typo, so nobody learns they are there
        if (!commands.TryGetValue(name, out var cmd) || (cmd.adminOnly && !LocalPlayerIsAdmin))
        {
            PostError(string.Format(L10n.Get("chat.unknown_command"), "/" + name));
            return;
        }
        var args = new string[parts.Length - 1];
        Array.Copy(parts, 1, args, 0, args.Length);
        try { cmd.run(args); }
        catch (Exception e)
        {
            Debug.LogException(e);
            PostError("/" + name + ": " + e.Message);
        }
    }

    void ShowHelp()
    {
        // one line per command, sorted, "/name - what it does (usage)"; aliases (/speed, /hız) share one line
        var list = new List<Command>();
        var shown = new HashSet<string>();
        var all = new List<Command>(commands.Values);
        all.Sort((a, b) => a.order.CompareTo(b.order));
        foreach (var c in all)
        {
            if (c.adminOnly && !LocalPlayerIsAdmin) continue;
            if (!shown.Add(c.descriptionKey)) continue;
            list.Add(c);
        }
        list.Sort((a, b) => a.name == "help" ? -1 : b.name == "help" ? 1 : string.CompareOrdinal(a.name, b.name));
        var sb = new System.Text.StringBuilder(MachineText.Get("chat.help_header", "Kullanılabilir komutlar:"));
        foreach (var c in list)
            sb.Append("\n  <b>/").Append(c.name).Append("</b>  ").Append(MachineText.Get(c.descriptionKey, ""));
        PostSystem(sb.ToString());
    }
}
