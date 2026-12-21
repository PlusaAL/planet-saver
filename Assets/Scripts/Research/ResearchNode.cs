using UnityEngine;

/// <summary>The rows of the research tree, top to bottom.</summary>
public enum ResearchBranch { Construction, Energy, Survival, Mining, Terraforming, Biology, Fauna }

/// <summary>
/// A lasting bonus a research gives once it is done (upgrades). Values of every finished node with the same effect
/// add up (see <see cref="ResearchManager.Bonus"/>). Increases: x = +x×100%; reductions: x = −x×100%; HarvestYield: +x items.
/// </summary>
public enum ResearchEffect
{
    None,
    HarvestYield,   // + items each time an ore is collected
    MachineSpeed,   // producer machines (drill, ice melter, microbe unit) work faster
    ResearchSpeed,  // research goes faster
    ShelfLife,      // food / water / tanks spoil later
    TerraformPower, // terraforming machines raise the planet faster
    OxygenDrain,    // less oxygen used outside
    StaminaCost,    // running / jumping costs less stamina
    HungerRate,     // hunger drops slower
    ThirstRate,     // thirst drops slower
}

/// <summary>
/// One node of the research tree (R). Researching it costs materials from the player's inventory and some play
/// time; when it finishes, the guide entries in <see cref="unlocks"/> open (recipes, stations, terraforming
/// technologies, which also count as researched). A guide entry listed by a node stays locked until that node is
/// done (see <see cref="ResearchManager"/>). Loaded from any Resources/Research folder.
/// Create with Assets > Create > Research > Node, or Tools > Research > Create Research Tree.
/// </summary>
[CreateAssetMenu(menuName = "Research/Node", fileName = "Research_New")]
public class ResearchNode : ScriptableObject
{
    [Tooltip("Kalıcı kimlik (kayıtlarda saklanır, değiştirme).")]
    public string id;
    public string displayName;
    [TextArea(2, 5)] public string description;
    [Tooltip("İsteğe bağlı çeviri anahtarları (boşsa yukarıdaki Türkçe metin).")]
    public string nameKey, descriptionKey;
    public Sprite icon;

    [Header("Ağaçtaki yeri")]
    public ResearchBranch branch;
    [Tooltip("Sütun (soldan sağa, 0 = başlangıç).")]
    [Min(0)] public int tier;

    [Header("Koşullar")]
    public ResearchNode[] prerequisites;
    [Tooltip("Başlatırken envanterden düşülen malzemeler.")]
    public Ingredient[] cost;
    [Tooltip("Araştırma süresi (oyun saniyesi, hız çarpanından önce).")]
    [Min(1f)] public float seconds = 60f;
    [Tooltip("Başlatmak için yerleştirilmiş bir Uydu İstasyonu gerekir.")]
    public bool needsUplink;
    [Tooltip("Oyun başında tamamlanmış sayılır.")]
    public bool startsResearched;

    [Header("Açtıkları")]
    public GuideEntry[] unlocks;

    [Header("Kalıcı geliştirme (isteğe bağlı)")]
    public ResearchEffect effect;
    [Tooltip("Etki miktarı: 0.25 = %25 (HarvestYield için adet).")]
    public float effectValue;

    /// <summary>True for upgrade nodes (a lasting bonus instead of new recipes).</summary>
    public bool IsUpgrade => effect != ResearchEffect.None;

    public string Id => string.IsNullOrEmpty(id) ? name : id;
    public string Name => Localized(nameKey, displayName);
    public string Description => Localized(descriptionKey, description);

    /// <summary>The node's picture: its own icon, else the first unlocked recipe's / machine's.</summary>
    public Sprite DisplayIcon
    {
        get
        {
            if (icon != null) return icon;
            if (unlocks == null) return null;
            foreach (var u in unlocks) // the first thing it unlocks that has a picture (stations only have category glyphs)
            {
                if (u is TerraformingTech t && t.machineItem != null && t.machineItem.icon != null) return t.machineItem.icon;
                if (u is Recipe && u.DisplayIcon != null) return u.DisplayIcon;
            }
            return null;
        }
    }

    static string Localized(string key, string fallback)
    {
        if (string.IsNullOrEmpty(key)) return fallback;
        var s = MachineText.Get(key, null);
        return string.IsNullOrEmpty(s) ? fallback : s;
    }
}
