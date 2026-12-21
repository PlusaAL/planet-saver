using System;
using UnityEngine;

/// <summary>
/// Every sound effect by id (a few variations each). The asset is <c>Resources/Audio/SoundLibrary</c>, made by
/// <b>Tools &gt; Audio &gt; Build Sounds and Effects</b> (<c>Editor/AudioFxBuilder.cs</c>), which synthesizes the clips
/// into <c>Assets/Audio/Generated/</c>. To use a recorded sound instead, drop the clip into the entry's list.
/// </summary>
[CreateAssetMenu(menuName = "Game/Sound Library")]
public class SoundLibrary : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public string id;
        public AudioClip[] clips;
        [Range(0f, 1.5f)] public float volume = 1f;
    }

    public Entry[] entries = new Entry[0];

    public Entry Find(string id)
    {
        foreach (var e in entries) if (e != null && e.id == id) return e;
        return null;
    }
}
