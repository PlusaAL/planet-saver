using UnityEngine;

/// <summary>
/// Keeps this camera's draw distance (and the distance haze) from going below a minimum, whatever the
/// View Distance setting is. Used on the main menu camera so the background scenery stays visible on Low.
/// </summary>
[RequireComponent(typeof(Camera))]
public class ViewDistanceFloor : MonoBehaviour
{
    [Tooltip("En düşük çizim mesafesi (sahne birimi).")]
    public float minimum = 160f;

    void OnEnable() => GameSettings.ApplyCameras();
}
