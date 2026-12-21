using UnityEngine;

/// <summary>
/// Display names and colours for map objects, used by the /items panel and the map highlights.
/// Names come from the "UI" localization table: "category.&lt;kind&gt;" (e.g. category.ore) and
/// "resource.&lt;resourceId&gt;" (e.g. resource.copper). A new kind or resource id works without code changes:
/// it shows up under its own category, with its id as the name until a translation is added.
/// </summary>
public static class ResourceCatalog
{
    public static string CategoryKey(ResourceNode.Kind kind) => "category." + kind.ToString().ToLowerInvariant();
    public static string ResourceKey(string id) => "resource." + (id ?? "").ToLowerInvariant();

    public static string CategoryName(ResourceNode.Kind kind) => Localized(CategoryKey(kind), kind.ToString());
    public static string ResourceName(string id) => Localized(ResourceKey(id), Pretty(id));

    /// <summary>Highlight colour for a resource id (fixed for known ids, otherwise derived from the id).</summary>
    public static Color ColorFor(string id)
    {
        switch ((id ?? "").ToLowerInvariant())
        {
            case "stone": return new Color(0.85f, 0.85f, 0.88f);
            case "ice": return new Color(0.55f, 0.85f, 1f);
            case "copper": return new Color(1f, 0.55f, 0.25f);
            case "crystal": return new Color(0.8f, 0.5f, 1f);
            case "chest": return new Color(1f, 0.84f, 0.3f);
            case "coal": return new Color(0.55f, 0.55f, 0.62f);
            case "geode": return new Color(1f, 0.45f, 0.85f);
            case "turquoise": return new Color(0.3f, 0.9f, 0.8f);
            case "gold": return new Color(1f, 0.8f, 0.2f);
            case "olivine": return new Color(0.55f, 0.85f, 0.35f);
            case "meteorite": return new Color(0.6f, 0.68f, 0.85f);
        }
        float hue = Mathf.Abs((id ?? "").GetHashCode() % 1000) / 1000f;
        return Color.HSVToRGB(hue, 0.6f, 1f);
    }

    static string Localized(string key, string fallback)
    {
        try
        {
            string s = L10n.Get(key);
            if (!string.IsNullOrEmpty(s) && !s.StartsWith("No translation found")) return s;
        }
        catch (System.Exception) { }
        return fallback;
    }

    static string Pretty(string id)
    {
        if (string.IsNullOrEmpty(id)) return "?";
        id = id.Replace('_', ' ');
        return char.ToUpperInvariant(id[0]) + id.Substring(1);
    }
}
