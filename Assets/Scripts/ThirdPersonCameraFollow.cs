using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Player camera.
/// Third person: orbits the character at a fixed distance; the mouse (or right stick) turns the camera freely and the
/// character walks relative to it (see AstronautController), so the camera never swings around on its own.
/// V switches to first person (eye height, character body hidden but still casting a shadow) and back.
/// In first person the mouse turns the character itself (shooter-style controls, see AstronautController.FirstPerson).
/// </summary>
public class ThirdPersonCameraFollow : MonoBehaviour
{
    [Tooltip("Takip edilecek karakter.")]
    public Transform target;

    [Header("3. şahıs")]
    [Tooltip("Karakterin arkasında kalınacak yatay mesafe.")]
    public float distance = 4f;
    [Tooltip("Karakterin pivotunun ne kadar üstünde durulacağı.")]
    public float height = 1.5f;
    [Tooltip("Kameranın bakacağı nokta: pivotun ne kadar üstü.")]
    public float lookAtHeight = 1f;
    [Tooltip("Modelin önünü gösteren yerel eksen.")]
    public Vector3 modelForwardAxis = Vector3.forward;
    [Tooltip("Pozisyon takibi yumuşatma süresi (sn). 0 = anında.")]
    public float positionSmoothTime = 0.1f;
    [Tooltip("Kamera ile arazi arasında bırakılacak boşluk. Kamera tepelerin içine girmesin diye öne çekilir.")]
    public float collisionRadius = 0.03f;

    [Header("Fareyle bakınma")]
    [Tooltip("Fare hassasiyeti (derece / piksel).")]
    public float mouseSensitivity = 0.15f;
    [Tooltip("Gamepad sağ çubuk hızı (derece / sn).")]
    public float stickSensitivity = 150f;
    [Tooltip("Fareyi dikey eksende ters çevir.")]
    public bool invertY = false;
    [Tooltip("3. şahısta yukarı/aşağı bakma sınırı (derece; eksi = aşağıdan, artı = yukarıdan bakış).")]
    public Vector2 thirdPersonPitchLimits = new Vector2(-15f, 70f);
    [Tooltip("1. şahısta yukarı/aşağı bakma sınırı (derece).")]
    public Vector2 firstPersonPitchLimits = new Vector2(-75f, 80f);
    [Tooltip("1. şahısta karakterin önüne göre sağa/sola en fazla bakma açısı (derece). Kendi gövdenin içini görmeni engeller.")]
    public float firstPersonYawLimit = 110f;

    [Header("1. şahıs")]
    [Tooltip("Göz yüksekliği, karakter boyunun oranı olarak.")]
    [Range(0.5f, 1f)] public float eyeHeightRatio = 0.9f;
    [Tooltip("Gözün kafanın ne kadar önünde olduğu, karakter boyunun oranı olarak.")]
    public float eyeForwardRatio = 0.06f;
    [Tooltip("1. şahısta kameranın yakın kesme düzlemi (karakter küçük olduğu için çok küçük olmalı).")]
    public float firstPersonNearClip = 0.005f;

    public bool IsFirstPerson { get; private set; }

    /// <summary>
    /// Shows the character's body even in first person (used by the inventory's character preview,
    /// which needs the body visible while the screen is open).
    /// </summary>
    public bool ForceBodyVisible
    {
        get => forceBodyVisible;
        set { if (forceBodyVisible == value) return; forceBodyVisible = value; ApplyBodyVisibility(); }
    }
    bool forceBodyVisible;

    float orbitYaw;                 // third person: the camera's own heading around the character (world degrees)
    Vector3 pivot, pivotVelocity;
    float yawOffset, pitchOffset;   // first person: look relative to the heading; both: pitch relative to the rest pitch
    float thirdPersonNearClip;

    Camera cam;
    CharacterController targetController;
    AstronautController targetMover;
    Renderer[] targetRenderers;
    ShadowCastingMode[] originalShadowModes;
    InputAction lookAction, toggleViewAction;
    readonly RaycastHit[] hits = new RaycastHit[16];

    void Awake()
    {
        cam = GetComponent<Camera>();
        thirdPersonNearClip = cam != null ? cam.nearClipPlane : 0.3f;
        lookAction = InputSystem.actions.FindAction("Player/Look", true);
        toggleViewAction = InputSystem.actions.FindAction("Player/ToggleView", false);
        CacheTarget();
    }

    void OnEnable()
    {
        lookAction.Enable();
        toggleViewAction?.Enable();
        if (Application.isPlaying) LockCursor(true);
    }

    void OnDisable()
    {
        if (IsFirstPerson) SetFirstPerson(false);
        if (Application.isPlaying) LockCursor(false);
    }

    void Start() => Snap();

    void CacheTarget()
    {
        if (target == null) return;
        targetController = target.GetComponent<CharacterController>();
        targetMover = target.GetComponent<AstronautController>();
        targetRenderers = target.GetComponentsInChildren<Renderer>();
        originalShadowModes = new ShadowCastingMode[targetRenderers.Length];
        for (int i = 0; i < targetRenderers.Length; i++) originalShadowModes[i] = targetRenderers[i].shadowCastingMode;
    }

    /// <summary>Jumps straight to the follow position without smoothing, behind the character.</summary>
    public void Snap()
    {
        if (target == null) return;
        orbitYaw = TargetYaw();
        yawOffset = 0f;
        pivot = target.position;
        pivotVelocity = Vector3.zero;
        Apply();
    }

    void LateUpdate()
    {
        if (target == null) return;
        // A screen such as the inventory is open: keep following, but no looking around, view switching or cursor grabbing.
        if (!GameplayInput.LookBlocked)
        {
            HandleCursor();
            if (toggleViewAction != null && toggleViewAction.WasPressedThisFrame()) SetFirstPerson(!IsFirstPerson);
            HandleLook();
        }

        pivot = positionSmoothTime > 0f && !IsFirstPerson
            ? Vector3.SmoothDamp(pivot, target.position, ref pivotVelocity, positionSmoothTime)
            : target.position;

        Apply();
    }

    void HandleLook()
    {
        bool cursorFree = Cursor.lockState != CursorLockMode.Locked;
        Vector2 delta = Vector2.zero;
        var control = lookAction.activeControl;
        Vector2 raw = lookAction.ReadValue<Vector2>();
        // the settings' "Mouse sensitivity" scales both the mouse and the stick
        if (control != null && control.device is Gamepad) delta = raw * stickSensitivity * GameSettings.MouseSensitivity * Time.deltaTime;
        else if (!cursorFree) delta = raw * mouseSensitivity * GameSettings.MouseSensitivity;

        pitchOffset += invertY != GameSettings.InvertY ? delta.y : -delta.y;

        if (IsFirstPerson)
        {
            yawOffset += delta.x;
            // Mouse left/right turns the body, so you always walk where you look.
            if (targetMover != null) { targetMover.AddYaw(yawOffset); yawOffset = 0f; }
            else yawOffset = Mathf.Clamp(Mathf.DeltaAngle(0f, yawOffset), -firstPersonYawLimit, firstPersonYawLimit);
            pitchOffset = Mathf.Clamp(pitchOffset, firstPersonPitchLimits.x, firstPersonPitchLimits.y);
        }
        else
        {
            orbitYaw = Mathf.Repeat(orbitYaw + delta.x, 360f);
            pitchOffset = Mathf.Clamp(pitchOffset, thirdPersonPitchLimits.x - RestPitch(), thirdPersonPitchLimits.y - RestPitch());
        }
    }

    void Apply()
    {
        if (IsFirstPerson) { ApplyFirstPerson(); return; }

        Vector3 lookPoint = pivot + Vector3.up * lookAtHeight;
        float pitch = RestPitch() + pitchOffset;
        Quaternion orbit = Quaternion.Euler(pitch, orbitYaw, 0f);
        Vector3 desired = lookPoint + orbit * new Vector3(0f, 0f, -RestDistance());

        // Pull the camera in if terrain is between the character and the camera.
        Vector3 dir = desired - lookPoint;
        float len = dir.magnitude;
        if (len > 1e-4f)
        {
            dir /= len;
            int n = Physics.SphereCastNonAlloc(lookPoint, collisionRadius, dir, hits, len, ~0, QueryTriggerInteraction.Ignore);
            float closest = len;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider.transform.IsChildOf(target)) continue; // ignore the character itself
                if (hits[i].distance > 0f && hits[i].distance < closest) closest = hits[i].distance;
            }
            desired = lookPoint + dir * closest;
        }

        transform.position = desired;
        transform.rotation = Quaternion.LookRotation(lookPoint - desired, Vector3.up);
    }

    void ApplyFirstPerson()
    {
        float h = CharacterHeight();
        Vector3 feet = FeetPosition();
        Quaternion heading = Quaternion.Euler(0f, TargetYaw(), 0f);
        transform.position = feet + Vector3.up * (h * eyeHeightRatio) + heading * Vector3.forward * (h * eyeForwardRatio);
        transform.rotation = Quaternion.Euler(pitchOffset, TargetYaw() + yawOffset, 0f);
    }

    void SetFirstPerson(bool on)
    {
        if (IsFirstPerson == on) return;
        IsFirstPerson = on;
        ApplyBodyVisibility();
        if (targetMover == null && target != null) targetMover = target.GetComponent<AstronautController>();
        // First person: turn the body to where the camera was looking, then the mouse steers the body.
        if (on && targetMover != null) targetMover.AddYaw(Mathf.DeltaAngle(TargetYaw(), orbitYaw));
        yawOffset = 0f;
        if (targetMover != null) targetMover.FirstPerson = on;
        if (cam != null) cam.nearClipPlane = on ? firstPersonNearClip : thirdPersonNearClip;

        // Keep looking in the same direction when switching.
        pitchOffset = 0f;
        orbitYaw = TargetYaw();
        pivot = target.position;
        pivotVelocity = Vector3.zero;
    }

    // First person hides the body from the camera but keeps its shadow on the ground.
    void ApplyBodyVisibility()
    {
        if (targetRenderers == null) CacheTarget();
        if (targetRenderers == null) return;
        bool hide = IsFirstPerson && !forceBodyVisible;
        for (int i = 0; i < targetRenderers.Length; i++)
            if (targetRenderers[i] != null)
                targetRenderers[i].shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : originalShadowModes[i];
    }

    void HandleCursor()
    {
        // Esc opens the pause menu (PauseMenu), which frees the cursor; a click in the game grabs it again.
        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) LockCursor(true);
    }

    static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    float RestPitch() => Mathf.Atan2(height - lookAtHeight, Mathf.Max(distance, 1e-4f)) * Mathf.Rad2Deg;
    float RestDistance() => new Vector2(distance, height - lookAtHeight).magnitude;

    float CharacterHeight() => targetController != null
        ? targetController.height * target.lossyScale.y
        : 1.8f;

    Vector3 FeetPosition()
    {
        if (targetController == null) return target.position;
        Vector3 center = target.TransformPoint(targetController.center);
        return center - Vector3.up * (CharacterHeight() * 0.5f);
    }

    // Heading of the model on the ground plane, in degrees around world Y.
    float TargetYaw()
    {
        Vector3 forward = target.rotation * modelForwardAxis;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) return orbitYaw; // facing straight up/down: keep last heading
        return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
    }
}
