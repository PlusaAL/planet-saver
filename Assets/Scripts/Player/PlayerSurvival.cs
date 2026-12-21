using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What running low does to the astronaut (added to the player by <see cref="PlayerVitals"/>):
/// - below 30% hunger, thirst or oxygen the screen edges darken with that need's colour (oxygen blue, thirst cyan,
///   hunger amber) and pulse faster the lower it gets; a warning card appears at 30% and 10%;
/// - when any of them reaches 0 the astronaut dies: the screen fades to black, everything carried is lost, and the
///   astronaut wakes up at the landing spot (where the game started) with full bars.
/// Nothing happens in creative mode (/god).
/// </summary>
[RequireComponent(typeof(PlayerVitals))]
public class PlayerSurvival : MonoBehaviour
{
    const float WarnAt = 0.3f, CriticalAt = 0.1f;

    PlayerVitals vitals;
    AstronautController mover;
    Vector3 spawnPos;
    Quaternion spawnRot;
    bool dying;
    readonly bool[] warned = new bool[4], critical = new bool[4];

    Image vignette;
    CanvasGroup deathGroup;
    TMP_Text deathText;
    float pulse;

    static readonly VitalType[] Watched = { VitalType.Oxygen, VitalType.Thirst, VitalType.Hunger };

    void Awake()
    {
        vitals = GetComponent<PlayerVitals>();
        mover = GetComponent<AstronautController>();
        // the landing spot: where the scene put the astronaut (a loaded save moves it later, the spot stays)
        spawnPos = transform.position;
        spawnRot = transform.rotation;
        BuildOverlay();
    }

    void Update()
    {
        if (vitals == null || dying) return;
        if (AdminMode.Creative) { vignette.color = Color.clear; return; }

        // the most urgent need decides the colour
        float worst = 1f; VitalType worstType = VitalType.Oxygen;
        foreach (var t in Watched)
        {
            float f = vitals.Get(t) / Mathf.Max(1f, vitals.GetMax(t));
            Warn(t, f);
            if (f < worst) { worst = f; worstType = t; }
        }
        if (worst <= 0f) { StartCoroutine(Die(worstType)); return; }

        float strength = Mathf.Clamp01((WarnAt - worst) / WarnAt);           // 0 at 30%, 1 at empty
        pulse += Time.deltaTime * Mathf.Lerp(1.2f, 4.5f, strength);
        float beat = 0.75f + 0.25f * Mathf.Sin(pulse * Mathf.PI * 2f);
        var c = ColorOf(worstType);
        c.a = strength * beat * 0.85f;
        vignette.color = c;
    }

    void Warn(VitalType t, float f)
    {
        int i = (int)t;
        if (f > WarnAt + 0.05f) { warned[i] = critical[i] = false; return; }
        if (!warned[i] && f <= WarnAt) { warned[i] = true; ScreenNotice.Show(Message(t, false), ScreenNotice.Kind.Warning); }
        if (!critical[i] && f <= CriticalAt) { critical[i] = true; ScreenNotice.Show(Message(t, true), ScreenNotice.Kind.Error); Sfx.Play2D(Sfx.Error, 0.6f); }
    }

    static Color ColorOf(VitalType t) => t switch
    {
        VitalType.Oxygen => new Color(0.25f, 0.45f, 1f),
        VitalType.Thirst => new Color(0.15f, 0.75f, 0.9f),
        _ => new Color(0.95f, 0.5f, 0.12f),
    };

    static string Message(VitalType t, bool critical)
    {
        switch (t)
        {
            case VitalType.Oxygen: return critical
                ? MachineText.Get("vitals.oxygen_critical", "Oksijen bitmek üzere! Hemen bir oksijen alanına dön ya da oksijen tüpü kullan.")
                : MachineText.Get("vitals.oxygen_low", "Oksijenin azalıyor: mekiğin ya da bir oksijen jeneratörünün mavi alanına dön.");
            case VitalType.Thirst: return critical
                ? MachineText.Get("vitals.thirst_critical", "Susuzluktan bayılmak üzeresin! Bir su kesesi iç.")
                : MachineText.Get("vitals.thirst_low", "Susadın: bir su kesesi iç.");
            default: return critical
                ? MachineText.Get("vitals.hunger_critical", "Açlıktan bayılmak üzeresin! Bir şey ye.")
                : MachineText.Get("vitals.hunger_low", "Acıktın: bir yemek paketi ye.");
        }
    }

    IEnumerator Die(VitalType cause)
    {
        dying = true;
        GameplayInput.Block(this);
        vignette.color = Color.clear;
        var fader = ScreenFader.Get();
        yield return fader.Fade(1f, 1.2f);

        string why = cause == VitalType.Oxygen ? MachineText.Get("death.oxygen", "Oksijenin bitti.")
                   : cause == VitalType.Thirst ? MachineText.Get("death.thirst", "Susuzluktan bayıldın.")
                   : MachineText.Get("death.hunger", "Açlıktan bayıldın.");
        deathText.text = "<size=140%><b>" + MachineText.Get("death.title", "BAYILDIN") + "</b></size>\n" + why + "\n<size=80%><color=#C9B7A6>" +
                         MachineText.Get("death.lost", "Üzerindeki her şey kayboldu. İniş noktasında uyanıyorsun…") + "</color></size>";
        for (float t = 0f; t < 0.4f; t += Time.unscaledDeltaTime) { deathGroup.alpha = t / 0.4f; yield return null; }
        deathGroup.alpha = 1f;

        // lose everything carried, wake up at the landing spot with full bars
        var inv = GetComponent<Inventory>();
        if (inv != null) for (int i = 0; i < inv.SlotCount; i++) if (!inv.Get(i).IsEmpty) inv.Set(i, ItemStack.Empty);
        if (InteriorEnvironment.Inside) InteriorEnvironment.SetInside(false);
        if (mover != null) mover.TeleportTo(spawnPos, spawnRot); else transform.SetPositionAndRotation(spawnPos, spawnRot);
        var cam = FindAnyObjectByType<ThirdPersonCameraFollow>();
        if (cam != null) cam.Snap();
        vitals.Revive();
        GameStats.Add(GameStats.Deaths, 1);

        yield return new WaitForSecondsRealtime(2.2f);
        for (float t = 0f; t < 0.4f; t += Time.unscaledDeltaTime) { deathGroup.alpha = 1f - t / 0.4f; yield return null; }
        deathGroup.alpha = 0f;
        yield return fader.Fade(0f, 1f);
        GameplayInput.Unblock(this);
        ScreenNotice.Show(MachineText.Get("death.respawned", "Yeniden doğdun. Envanterindeki eşyalar kayboldu."), ScreenNotice.Kind.Info);
        for (int i = 0; i < 4; i++) warned[i] = critical[i] = false;
        dying = false;
    }

    void OnDestroy() { if (dying) GameplayInput.Unblock(this); }

    // ---- overlay -------------------------------------------------------------------------------------------------

    void BuildOverlay()
    {
        var canvas = MenuKit.NewCanvas("[SurvivalOverlay]", 1001); // over the screen fader (1000) for the death text
        canvas.transform.SetParent(transform, false);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;

        var v = MenuKit.Rect("Vignette", canvas.transform); MenuKit.Stretch(v);
        vignette = v.gameObject.AddComponent<Image>();
        vignette.sprite = VignetteSprite();
        vignette.raycastTarget = false;
        vignette.color = Color.clear;

        var d = MenuKit.Rect("Death", canvas.transform); MenuKit.Stretch(d);
        deathGroup = d.gameObject.AddComponent<CanvasGroup>();
        deathGroup.alpha = 0f; deathGroup.blocksRaycasts = false; deathGroup.interactable = false;
        deathText = MenuKit.Text(d, "", 34f, new Color(0.95f, 0.88f, 0.8f), TextAlignmentOptions.Center);
        deathText.textWrappingMode = TextWrappingModes.Normal;
        foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include)) if (t.font != null && t != deathText) { deathText.font = t.font; break; }
    }

    // A soft dark edge, clear in the middle (white, tinted by the image colour).
    static Sprite VignetteSprite()
    {
        const int S = 128;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.1f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 0.55f) / 0.65f));
                px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
    }
}
