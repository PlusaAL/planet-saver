using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Shows the player character in a UI image (inventory screen). A dedicated camera renders only the
/// character's layer into a texture with a transparent background, so the panel's own backdrop shows behind it.
/// This is the real player model, so anything worn later (oxygen tank, flashlight, …) appears here automatically.
/// Drag with the mouse to turn the view around the character.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class CharacterPreview : MonoBehaviour, IDragHandler
{
    [Tooltip("Gösterilecek karakter (boşsa AstronautController bulunur).")]
    public Transform target;
    [Tooltip("Sadece karakterin çizildiği katman.")]
    public string layerName = "CharacterPreview";
    [Tooltip("Kamera görüş açısı (derece).")]
    public float fieldOfView = 22f;
    [Tooltip("Karakter boyunun ekranda kaplayacağı pay (1 = tam sığar).")]
    [Range(0.4f, 1f)] public float fill = 0.86f;
    [Tooltip("Kameranın hafif yukarıdan bakma açısı (derece).")]
    public float pitch = 6f;
    [Tooltip("Fareyle sürükleyince dönüş hızı (derece / piksel).")]
    public float dragSpeed = 0.4f;
    [Tooltip("Görüntü çözünürlüğü (yükseklik, piksel).")]
    public int textureHeight = 1024;

    public bool Active { get; private set; }

    RawImage image;
    Camera cam;
    RenderTexture texture;
    CharacterController targetController;
    ThirdPersonCameraFollow follow;
    float yawOffset;
    int layer = -1;

    void Awake()
    {
        image = GetComponent<RawImage>();
        image.enabled = false;
        if (target == null)
        {
            var mover = FindAnyObjectByType<AstronautController>();
            if (mover != null) target = mover.transform;
        }
        if (target == null) return;
        targetController = target.GetComponent<CharacterController>();
        follow = FindAnyObjectByType<ThirdPersonCameraFollow>();

        layer = LayerMask.NameToLayer(layerName);
        if (layer < 0) { Debug.LogWarning($"[CharacterPreview] '{layerName}' katmanı yok (Tools > HUD > Rebuild Inventory ekler)."); return; }
        // The character's visible parts go on the preview layer; the main camera still draws every layer.
        foreach (var r in target.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = layer;

        var go = new GameObject("Character Preview Camera");
        go.hideFlags = HideFlags.DontSave;
        cam = go.AddComponent<Camera>();
        cam.enabled = false;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.cullingMask = 1 << layer;
        cam.fieldOfView = fieldOfView;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 20f;
        cam.allowHDR = false;
        cam.allowMSAA = true;
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.antialiasing = AntialiasingMode.None;
        data.renderShadows = true;
        data.requiresColorOption = CameraOverrideOption.Off;
        data.requiresDepthOption = CameraOverrideOption.Off;
    }

    void OnDestroy()
    {
        if (cam != null) Destroy(cam.gameObject);
        if (texture != null) { texture.Release(); Destroy(texture); }
        if (follow != null) follow.ForceBodyVisible = false;
    }

    /// <summary>Starts rendering the character (call when the screen opens).</summary>
    public void Begin()
    {
        if (cam == null) return;
        EnsureTexture();
        yawOffset = 0f;
        Active = true;
        cam.enabled = true;
        image.enabled = true;
        if (follow != null) follow.ForceBodyVisible = true; // first person hides the body otherwise
        LateUpdate();
    }

    /// <summary>Stops rendering (call when the screen has closed).</summary>
    public void End()
    {
        Active = false;
        if (cam != null) cam.enabled = false;
        image.enabled = false;
        if (follow != null) follow.ForceBodyVisible = false;
    }

    public void OnDrag(PointerEventData e) => yawOffset -= e.delta.x * dragSpeed;

    void EnsureTexture()
    {
        var size = ((RectTransform)transform).rect.size;
        float aspect = size.y > 1f ? size.x / size.y : 0.75f;
        int h = Mathf.Max(64, textureHeight), w = Mathf.Max(64, Mathf.RoundToInt(h * aspect));
        if (texture != null && texture.width == w && texture.height == h) return;
        if (texture != null) { texture.Release(); Destroy(texture); }
        texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "CharacterPreview", antiAliasing = 4 };
        texture.Create();
        cam.targetTexture = texture;
        cam.aspect = aspect;
        image.texture = texture;
    }

    void LateUpdate()
    {
        if (!Active || cam == null || target == null) return;
        float h = targetController != null ? targetController.height * target.lossyScale.y : 1.8f;
        Vector3 feet = target.position;
        if (targetController != null) feet = target.TransformPoint(targetController.center) - Vector3.up * (h * 0.5f);
        Vector3 focus = feet + Vector3.up * (h * 0.5f);

        float halfFov = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float distance = (h * 0.5f / fill) / Mathf.Tan(halfFov);
        Vector3 forward = target.forward; forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
        Quaternion around = Quaternion.LookRotation(forward.normalized) * Quaternion.Euler(-pitch, yawOffset, 0f);
        Vector3 pos = focus + around * Vector3.forward * distance;
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(focus - pos, Vector3.up));
    }
}
