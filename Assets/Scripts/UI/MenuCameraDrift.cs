using UnityEngine;

/// <summary>
/// Slow cinematic camera for the main menu background: orbits a point back and forth
/// with a gentle vertical sway, keeping the subject off-centre so the menu has room on the left.
/// </summary>
public class MenuCameraDrift : MonoBehaviour
{
    [Tooltip("Kameranın etrafında döndüğü nokta (örn. astronot).")]
    public Transform focus;
    [Tooltip("Odak noktası yoksa kullanılacak konum.")]
    public Vector3 focusPoint;
    [Tooltip("Odaktan yatay uzaklık.")]
    public float radius = 1.4f;
    [Tooltip("Odağın ne kadar üstünde durulacağı.")]
    public float height = 0.22f;
    [Tooltip("Bakılan noktanın odağın ne kadar üstünde olduğu.")]
    public float lookHeight = 0.25f;
    [Tooltip("Başlangıç açısı (derece, odağın etrafında).")]
    public float startAngle = 200f;
    [Tooltip("İleri-geri salınım genişliği (derece).")]
    public float sweepAngle = 18f;
    [Tooltip("Bir tam salınımın süresi (sn).")]
    public float sweepPeriod = 60f;
    [Tooltip("Dikey salınım miktarı.")]
    public float bob = 0.02f;
    [Tooltip("Odağı ekranın sağına kaydırmak için kameranın sola çevrileceği açı (derece).")]
    public float screenOffsetYaw = 14f;

    void LateUpdate()
    {
        float t = Time.unscaledTime;
        Vector3 center = focus != null ? focus.position : focusPoint;
        float angle = startAngle + Mathf.Sin(t * Mathf.PI * 2f / sweepPeriod) * sweepAngle;
        Vector3 offset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, -radius);
        Vector3 pos = center + offset + Vector3.up * (height + Mathf.Sin(t * 0.37f) * bob);
        transform.position = pos;
        Quaternion look = Quaternion.LookRotation(center + Vector3.up * lookHeight - pos, Vector3.up);
        transform.rotation = look * Quaternion.Euler(0f, -screenOffsetYaw, 0f);
    }
}
