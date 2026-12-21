using UnityEngine;

/// <summary>
/// Makes an AudioSource follow the Music or Sound Effects volume from <see cref="GameSettings"/>.
/// The AudioSource's own volume (set in the Inspector) is kept as the base and multiplied by the setting.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class AudioVolumeChannel : MonoBehaviour
{
    public enum Channel { Music, SoundEffects }

    [Tooltip("Bu ses kaynağı hangi ses ayarına bağlı?")]
    public Channel channel = Channel.SoundEffects;

    AudioSource source;
    float baseVolume;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        baseVolume = source.volume;
    }

    void OnEnable()
    {
        GameSettings.Changed += Apply;
        Apply();
    }

    void OnDisable() => GameSettings.Changed -= Apply;

    void Apply()
    {
        float channelVolume = channel == Channel.Music ? GameSettings.MusicVolume : GameSettings.SfxVolume;
        source.volume = baseVolume * channelVolume;
    }
}
