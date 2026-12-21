using System;
using UnityEngine;

/// <summary>Planet values a terraforming system can report later (nothing measures them yet).</summary>
public enum PlanetStat { Oxygen, Heat, Pressure, Biomass, Water, Plants, TerraformIndex }

/// <summary>One material line of a recipe / build cost: an existing item and how many are needed.</summary>
[Serializable]
public struct Ingredient
{
    public ItemDefinition item;
    [Min(1)] public int amount;
}

/// <summary>
/// One condition for unlocking an entry. An entry with several requirements unlocks when all are met.
/// They are checked by <see cref="GuideProgress"/>, which later systems feed (tech level, planet values, unlocks).
/// </summary>
[Serializable]
public class UnlockRequirement
{
    public enum Kind { TechLevel, EntryUnlocked, PlanetStat, StationBuilt }

    public Kind kind = Kind.TechLevel;
    [Tooltip("TechLevel: gereken teknoloji seviyesi.")]
    public int techLevel = 1;
    [Tooltip("EntryUnlocked: önce açılması gereken tarif / istasyon / teknoloji. StationBuilt: inşa edilmiş olması gereken istasyon.")]
    public GuideEntry entry;
    [Tooltip("PlanetStat: hangi gezegen değeri ve en az ne kadar olmalı.")]
    public PlanetStat stat = PlanetStat.Oxygen;
    public float minValue;
}

/// <summary>
/// Common data of everything shown in the crafting / technology guide (B): name, picture, description,
/// materials (with amounts), the station it is made at, and how it unlocks.
/// Concrete kinds: <see cref="Recipe"/>, <see cref="CraftingStation"/>, <see cref="TerraformingTech"/>.
/// Assets placed anywhere under a "Resources/Guide" folder appear in the guide automatically.
/// </summary>
public abstract class GuideEntry : ScriptableObject
{
    [Header("Kimlik")]
    [Tooltip("Kalıcı kimlik (ileride kayıt ve kilit sistemi kullanır). Boşsa dosya adı kullanılır.")]
    public string id;
    [Tooltip("Defterde görünen ad.")]
    public string displayName;
    [Tooltip("İsteğe bağlı: UI tablosundaki çeviri anahtarı (doluysa ad bu dile göre gösterilir).")]
    public string nameKey;
    [TextArea(2, 5)] public string description;
    [Tooltip("İsteğe bağlı açıklama çeviri anahtarı.")]
    public string descriptionKey;
    [Tooltip("Görsel. Boşsa üretilen eşyanın ikonu ya da kategori simgesi kullanılır.")]
    public Sprite icon;
    [Tooltip("Listede sıralama (küçük önce).")]
    public int order;

    [Header("Üretim")]
    [Tooltip("Gerekli malzemeler ve miktarları (istasyonlar için: inşa maliyeti).")]
    public Ingredient[] ingredients = new Ingredient[0];
    [Tooltip("Üretimin yapıldığı istasyon (boş = elde / istasyonsuz).")]
    public CraftingStation station;

    [Header("Kilit")]
    [Tooltip("Oyun başında açık mı?")]
    public bool startsUnlocked;
    [Tooltip("Kilitliyken adı gizlensin mi (??? olarak görünür).")]
    public bool hideNameWhenLocked;
    [Tooltip("Açılma şartları (hepsi sağlanınca açılır). Boş ve başta kilitliyse sadece kodla açılır (GuideProgress.Unlock).")]
    public UnlockRequirement[] requirements = new UnlockRequirement[0];
    [Tooltip("İsteğe bağlı: kilitliyken gösterilecek özel ipucu (boşsa şartlardan otomatik yazılır).")]
    [TextArea(1, 3)] public string lockedHint;

    public string Id => string.IsNullOrEmpty(id) ? name : id;

    public string Name => Localized(nameKey, string.IsNullOrEmpty(displayName) ? name : displayName);
    public string Description => Localized(descriptionKey, description);

    /// <summary>Picture to show: its own icon, otherwise a fallback chosen by the kind of entry.</summary>
    public virtual Sprite DisplayIcon => icon;

    /// <summary>Main tab of the guide this entry belongs to.</summary>
    public abstract GuideTab Tab { get; }

    /// <summary>Sub-category index inside its tab (see <see cref="GuideLibrary"/>).</summary>
    public abstract int SubCategory { get; }

    protected static string Localized(string key, string fallback)
    {
        if (string.IsNullOrEmpty(key)) return fallback;
        try
        {
            string s = L10n.Get(key);
            if (!string.IsNullOrEmpty(s) && !s.StartsWith("No translation found")) return s;
        }
        catch (Exception) { }
        return fallback;
    }
}

/// <summary>The three main sections of the guide.</summary>
public enum GuideTab { Crafting, Stations, Terraforming }
