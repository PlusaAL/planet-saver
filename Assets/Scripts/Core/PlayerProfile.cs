using System.Text;
using UnityEngine;

/// <summary>
/// The player's chosen name (picked in the main menu when starting a new game, shown in chat).
/// Stored in PlayerPrefs so the menu can suggest it next time; this is not a save game.
/// </summary>
public static class PlayerProfile
{
    const string Key = "player.name";
    public const int MinLength = 2;
    public const int MaxLength = 16;
    public const string DefaultName = "Astronot";

    /// <summary>The chosen name, or <see cref="DefaultName"/> if none was chosen (e.g. game scene started directly).</summary>
    public static string Name
    {
        get { string n = Clean(PlayerPrefs.GetString(Key, "")); return IsValid(n) ? n : DefaultName; }
        set
        {
            string n = Clean(value);
            if (!IsValid(n)) return;
            PlayerPrefs.SetString(Key, n);
            PlayerPrefs.Save();
        }
    }

    /// <summary>The last chosen name, or empty if there is none.</summary>
    public static string SavedName => IsValid(Clean(PlayerPrefs.GetString(Key, ""))) ? Clean(PlayerPrefs.GetString(Key, "")) : "";

    /// <summary>Trims and collapses repeated spaces.</summary>
    public static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        bool space = false;
        foreach (char c in s.Trim())
        {
            if (char.IsWhiteSpace(c)) { if (!space) sb.Append(' '); space = true; }
            else { sb.Append(c); space = false; }
        }
        return sb.ToString();
    }

    /// <summary>2–16 characters: letters (any language), digits, spaces, _ or -.</summary>
    public static bool IsValid(string s)
    {
        s = Clean(s);
        if (s.Length < MinLength || s.Length > MaxLength) return false;
        foreach (char c in s)
            if (!(char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-')) return false;
        return true;
    }
}
