using System;
using System.Collections.Generic;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

/// <summary>
/// Small wrapper around the Localization package for text that is built in code
/// (labels on components are bound with LocalizeStringEvent instead).
/// All UI strings live in the "UI" string table (Window > Asset Management > Localization Tables).
/// </summary>
public static class L10n
{
    public const string Table = "UI";

    /// <summary>Localized text for a key in the current language.</summary>
    public static string Get(string key) => LocalizationSettings.StringDatabase.GetLocalizedString(Table, key);

    /// <summary>Raised when the player switches language.</summary>
    public static event Action LanguageChanged
    {
        add => LocalizationSettings.SelectedLocaleChanged += Wrap(value);
        remove { if (wrappers.TryGetValue(value, out var w)) { LocalizationSettings.SelectedLocaleChanged -= w; wrappers.Remove(value); } }
    }

    static readonly Dictionary<Action, Action<Locale>> wrappers = new Dictionary<Action, Action<Locale>>();

    static Action<Locale> Wrap(Action a)
    {
        Action<Locale> w = _ => a();
        wrappers[a] = w;
        return w;
    }

    /// <summary>Languages offered in the settings, in display order.</summary>
    public static IReadOnlyList<Locale> Languages => LocalizationSettings.AvailableLocales.Locales;

    public static Locale Current => LocalizationSettings.SelectedLocale;

    /// <summary>PlayerPrefs key read by the start-up locale selector (see LocalizationSettings).</summary>
    public const string LanguagePrefKey = "settings.language";

    /// <summary>Switches the language and remembers it for the next start.</summary>
    public static void SetLanguage(Locale locale)
    {
        if (locale == null) return;
        LocalizationSettings.SelectedLocale = locale;
        // Write the choice right away (the package's own selector saves it a frame later, which a quick quit can miss).
        UnityEngine.PlayerPrefs.SetString(LanguagePrefKey, locale.Identifier.Code);
        UnityEngine.PlayerPrefs.Save();
    }

    /// <summary>The language's name written in that language ("Türkçe", "English", …).</summary>
    public static string NativeName(Locale locale)
    {
        switch (locale.Identifier.Code)
        {
            case "tr": return "Türkçe";
            case "en": return "English";
            case "es": return "Español";
            case "fr": return "Français";
            case "pt": return "Português";
            case "ru": return "Русский";
            default: return locale.Identifier.CultureInfo != null ? locale.Identifier.CultureInfo.NativeName : locale.Identifier.Code;
        }
    }
}
