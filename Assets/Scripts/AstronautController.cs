using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Astronaut movement. Third person (camera-relative, like most modern games): W/A/S/D walk towards where the camera
/// looks (W away from the camera, S towards it, A/D to its sides) and the body turns smoothly to face the way it walks;
/// the mouse only moves the camera (<see cref="ThirdPersonCameraFollow"/>). First person (shooter style, set by the
/// camera through <see cref="FirstPerson"/>): the mouse turns the body (<see cref="AddYaw"/>), W/S forward/back, A/D strafe.
/// Shift runs, Space jumps.
/// Gravity comes from Physics.gravity (set to Mars gravity scaled to the scene).
/// Speeds are given in real-world metres and converted with the character's height,
/// because the scene is not at 1 unit = 1 metre.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class AstronautController : MonoBehaviour
{
    [Header("Ölçek")]
    [Tooltip("Karakterin gerçek boyu (metre). Sahne birimi ↔ metre dönüşümü bundan hesaplanır.")]
    public float characterHeightMeters = 1.8f;

    [Header("Hareket (metre/sn)")]
    [Tooltip("Uzay giysisiyle yürüme hızı.")]
    public float walkSpeed = 2.0f;
    [Tooltip("Shift basılıyken koşma hızı.")]
    public float runSpeed = 4.4f;
    [Tooltip("1. şahısta geri geri yürürken hız çarpanı.")]
    [Range(0.1f, 1f)] public float backwardMultiplier = 0.6f;
    [Tooltip("Hızlanma (m/sn²). Düşük yerçekiminde zemin tutuşu az olduğu için düşük tutuldu.")]
    public float acceleration = 14f;
    [Tooltip("Durma (yavaşlama) hızı (m/sn²). Tuş bırakılınca karakter bu hızla durur.")]
    public float deceleration = 18f;
    [Tooltip("1. şahısta yana yürüme (A/D) hız çarpanı.")]
    [Range(0.1f, 1f)] public float strafeMultiplier = 0.85f;

    [Header("Dönüş")]
    [Tooltip("3. şahısta karakterin yürüdüğü yöne dönme hızı (derece/sn).")]
    public float faceTurnSpeed = 600f;

    [Header("Zemine yapışma")]
    [Tooltip("Yokuş aşağı inerken karakterin zeminden kopmadan yapışık kalacağı en büyük boşluk (metre). Bundan derin düşüşler gerçek düşme sayılır.")]
    public float groundSnapDistance = 0.35f;

    [Header("Zıplama")]
    [Tooltip("Zıplama yüksekliği (metre). Mars'ta Dünya'dakinin ~2,6 katı.")]
    public float jumpHeightMeters = 0.8f;
    [Tooltip("Havadayken yön değiştirme oranı (0 = hiç, 1 = yerdeki kadar).")]
    [Range(0f, 1f)] public float airControl = 0.2f;
    [Tooltip("Yere indikten sonra tekrar zıplamadan önce beklenecek süre (sn). Space spam'ini engeller.")]
    public float jumpCooldown = 0.35f;
    [Tooltip("Space basışının hatırlandığı süre (sn). Koşarken zemin teması bir kare kopsa bile basış kaybolmaz. Cooldown'dan kısa olmalı ki spam'e yol açmasın.")]
    public float jumpBufferTime = 0.15f;
    [Tooltip("Zıpladıktan sonra yere değme kontrolünün yok sayıldığı süre (sn). Kalkış karesinde yanlışlıkla 'indi' sayılmasını engeller.")]
    public float minAirTime = 0.1f;
    [Tooltip("Zemin teması bu kadar süre kesilirse havada sayılır (sn). Engebeli zeminde titremeyi önler.")]
    public float groundedGraceTime = 0.12f;

    [Header("Noclip (yönetici)")]
    [Tooltip("Uçma hızı (metre/sn).")]
    public float noclipSpeed = 12f;
    [Tooltip("Shift basılıyken uçma hızı çarpanı.")]
    public float noclipFastMultiplier = 3f;

    // Animator parameters; each one is only set if the controller has it.
    static readonly int SpeedParam = Animator.StringToHash("Speed");
    static readonly int GroundedParam = Animator.StringToHash("Grounded");
    static readonly int VerticalSpeedParam = Animator.StringToHash("VerticalSpeed");
    static readonly int JumpParam = Animator.StringToHash("Jump");

    CharacterController controller;
    Animator animator;
    PlayerVitals vitals;    // optional: stamina limits running
    bool hasSpeedParam, hasGroundedParam, hasVerticalSpeedParam, hasJumpParam;
    InputAction moveAction, sprintAction, jumpAction, flyUpAction, flyDownAction;

    float forwardSpeed;      // current speed along the facing direction, in units/s (third person: the walking speed)
    float strafeSpeed;       // current sideways speed (first person only), in units/s
    Vector3 moveVelocity;    // third person: current planar velocity, in units/s
    Transform view;          // the player camera (third person moves relative to it)
    float verticalVelocity;  // units/s, gravity/jump only (ground-sticking is applied separately)
    bool isJumping;          // true from take-off until landing
    float jumpStartTime;
    float lastLandTime = float.NegativeInfinity;
    float lastGroundedTime;
    float jumpBufferedUntil = float.NegativeInfinity;

    // World-space height of the controller capsule, so the conversion also holds when the character is scaled.
    float UnitsPerMeter => controller.height * transform.lossyScale.y / characterHeightMeters;

    /// <summary>Grounded with a short grace period, so small bumps don't count as being in the air.</summary>
    bool IsGroundedStable => !isJumping && Time.time - lastGroundedTime <= groundedGraceTime;

    /// <summary>True from take-off until the character lands again.</summary>
    public bool IsJumping => isJumping;

    /// <summary>Shift held while moving forward with stamina left (this is what costs stamina).</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Fly mode (/noclip): no gravity or collisions; Q rises, E sinks, Shift is faster.</summary>
    public bool Noclip { get; private set; }

    /// <summary>Walking or running in any direction (turning in place doesn't count).</summary>
    public bool IsMoving => new Vector2(forwardSpeed, strafeSpeed).magnitude > 0.05f * UnitsPerMeter;

    /// <summary>
    /// First-person controls (set by the camera): the mouse turns the body and A/D walk sideways
    /// instead of turning, so the character always walks where the player is looking.
    /// </summary>
    public bool FirstPerson { get; set; }

    /// <summary>Turns the body by this many degrees (first-person mouse look).</summary>
    public void AddYaw(float degrees) => transform.Rotate(0f, degrees, 0f, Space.World);

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        animator = GetComponentInChildren<Animator>();
        vitals = GetComponent<PlayerVitals>();
        if (animator != null)
        {
            foreach (var p in animator.parameters)
            {
                if (p.nameHash == SpeedParam) hasSpeedParam = true;
                else if (p.nameHash == GroundedParam) hasGroundedParam = true;
                else if (p.nameHash == VerticalSpeedParam) hasVerticalSpeedParam = true;
                else if (p.nameHash == JumpParam) hasJumpParam = true;
            }
        }
        moveAction = InputSystem.actions.FindAction("Player/Move", true);
        sprintAction = InputSystem.actions.FindAction("Player/Sprint", true);
        jumpAction = InputSystem.actions.FindAction("Player/Jump", true);
        flyUpAction = InputSystem.actions.FindAction("Player/FlyUp", false);
        flyDownAction = InputSystem.actions.FindAction("Player/FlyDown", false);
        lastGroundedTime = Time.time;
    }

    void OnEnable()
    {
        moveAction.Enable();
        sprintAction.Enable();
        jumpAction.Enable();
        flyUpAction?.Enable();
        flyDownAction?.Enable();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float upm = UnitsPerMeter;
        if (Noclip) { UpdateNoclip(dt); return; }

        bool blocked = GameplayInput.Blocked; // e.g. inventory open: stand still
        Vector2 input = blocked ? Vector2.zero : moveAction.ReadValue<Vector2>();
        if (controller.isGrounded) lastGroundedTime = Time.time;
        bool groundedStable = IsGroundedStable;
        float control = groundedStable ? 1f : airControl;

        Vector3 planar;
        if (FirstPerson)
        {
            // W/S along the facing direction, A/D strafe; the mouse turns the body (AddYaw).
            // Shift: run, as long as there is stamina (an exhausted astronaut walks until it has refilled).
            IsRunning = !blocked && sprintAction.IsPressed() && input.y > 0f && (vitals == null || vitals.CanRun);
            float speedMeters = IsRunning ? runSpeed : walkSpeed;
            if (input.y < 0f) speedMeters *= backwardMultiplier;
            forwardSpeed = Approach(forwardSpeed, input.y * speedMeters * upm, upm * control * dt);
            strafeSpeed = Approach(strafeSpeed, input.x * walkSpeed * strafeMultiplier * upm, upm * control * dt);
            planar = transform.forward * forwardSpeed + transform.right * strafeSpeed;
            moveVelocity = planar;
        }
        else
        {
            // Camera-relative: the stick/keys give a direction on the ground seen from the camera.
            Vector3 wish = CameraRelative(input);
            IsRunning = !blocked && sprintAction.IsPressed() && wish.sqrMagnitude > 0.01f && (vitals == null || vitals.CanRun);
            Vector3 targetVelocity = wish * ((IsRunning ? runSpeed : walkSpeed) * upm);
            float rate = (targetVelocity.sqrMagnitude >= moveVelocity.sqrMagnitude ? acceleration : deceleration) * upm * control * dt;
            moveVelocity = Vector3.MoveTowards(moveVelocity, targetVelocity, rate);
            // Face the way we walk (turning in place first would feel sluggish, so the body catches up while moving).
            if (wish.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish, Vector3.up), faceTurnSpeed * dt);
            forwardSpeed = moveVelocity.magnitude;
            strafeSpeed = 0f;
            planar = moveVelocity;
        }

        // Space: remembered briefly so a press isn't lost on a frame where ground contact flickers (e.g. running).
        if (!blocked && jumpAction.WasPressedThisFrame()) jumpBufferedUntil = Time.time + jumpBufferTime;
        if (Time.time <= jumpBufferedUntil && TryJump()) jumpBufferedUntil = float.NegativeInfinity;

        float gravity = Physics.gravity.y; // negative, already in scene units
        if (!isJumping && groundedStable && verticalVelocity < 0f)
            verticalVelocity = 0f;
        verticalVelocity += gravity * dt;

        // While walking on the ground, push down at least as fast as the slope can drop away
        // (up to the slope limit), so going downhill doesn't launch the character into the air.
        float stick = 0f;
        if (!isJumping && groundedStable)
            stick = planar.magnitude * Mathf.Tan(controller.slopeLimit * Mathf.Deg2Rad) + 0.05f * upm;

        bool wasGrounded = controller.isGrounded;
        Vector3 motion = planar + Vector3.up * (verticalVelocity - stick);
        CollisionFlags flags = controller.Move(motion * dt);

        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            verticalVelocity = 0f;

        // Lost contact while walking (crest of a hill, small step down): snap back to ground if it's close.
        if (!isJumping && wasGrounded && !controller.isGrounded)
            SnapToGround(groundSnapDistance * upm);

        if (controller.isGrounded) lastGroundedTime = Time.time;

        if (isJumping && Time.time - jumpStartTime >= minAirTime && controller.isGrounded && verticalVelocity <= 0f)
            Land();

        UpdateAnimator(dt);
    }

    /// <summary>Moves the astronaut instantly (e.g. a teleport pad), standing still on arrival.</summary>
    public void TeleportTo(Vector3 position, Quaternion rotation)
    {
        bool wasEnabled = controller.enabled;
        controller.enabled = false; // CharacterController would undo a plain position change
        transform.SetPositionAndRotation(position, rotation);
        controller.enabled = wasEnabled;
        forwardSpeed = 0f;
        strafeSpeed = 0f;
        moveVelocity = Vector3.zero;
        verticalVelocity = 0f;
        isJumping = false;
        jumpBufferedUntil = float.NegativeInfinity;
        lastGroundedTime = Time.time;
        Physics.SyncTransforms();
    }

    /// <summary>Turns fly mode on or off. Turning it off mid-air lets the astronaut fall to the ground.</summary>
    public void SetNoclip(bool on)
    {
        if (Noclip == on) return;
        Noclip = on;
        forwardSpeed = 0f;
        strafeSpeed = 0f;
        moveVelocity = Vector3.zero;
        verticalVelocity = 0f;
        isJumping = false;
        IsRunning = false;
        jumpBufferedUntil = float.NegativeInfinity;
        if (on)
        {
            controller.enabled = false; // no collisions while flying
        }
        else
        {
            MoveOutOfGround();
            controller.enabled = true;
            lastGroundedTime = float.NegativeInfinity; // fall from where we are
        }
    }

    void UpdateNoclip(float dt)
    {
        float upm = UnitsPerMeter;
        bool blocked = GameplayInput.Blocked;
        Vector2 input = blocked ? Vector2.zero : moveAction.ReadValue<Vector2>();
        float vertical = 0f;
        if (!blocked)
        {
            if (flyUpAction != null && flyUpAction.IsPressed()) vertical += 1f;
            if (flyDownAction != null && flyDownAction.IsPressed()) vertical -= 1f;
        }
        float speed = noclipSpeed * upm * (!blocked && sprintAction.IsPressed() ? noclipFastMultiplier : 1f);

        Vector3 planar;
        if (FirstPerson) planar = transform.forward * input.y + transform.right * input.x;
        else
        {
            planar = CameraRelative(input);
            if (planar.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(planar, Vector3.up), faceTurnSpeed * dt);
        }
        transform.position += (planar + Vector3.up * vertical) * (speed * dt);

        if (animator != null)
        {
            if (hasSpeedParam) animator.SetFloat(SpeedParam, 0f, 0.1f, dt);
            if (hasGroundedParam) animator.SetBool(GroundedParam, true);
            if (hasVerticalSpeedParam) animator.SetFloat(VerticalSpeedParam, 0f);
        }
    }

    // Turns move input into a ground direction seen from the player camera (length 0…1).
    Vector3 CameraRelative(Vector2 input)
    {
        if (input.sqrMagnitude < 0.0001f) return Vector3.zero;
        if (view == null) { var cam = Camera.main; if (cam != null) view = cam.transform; }
        Vector3 forward = view != null ? view.forward : transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) forward = view != null ? view.up : transform.forward; // looking straight down
        forward.y = 0f;
        forward.Normalize();
        Vector3 right = new Vector3(forward.z, 0f, -forward.x);
        return Vector3.ClampMagnitude(forward * input.y + right * input.x, 1f);
    }

    // After flying through the terrain: if the feet ended up below the ground surface, put them back on top of it.
    void MoveOutOfGround()
    {
        float height = controller.height * transform.lossyScale.y;
        Vector3 feet = transform.TransformPoint(controller.center) - Vector3.up * (height * 0.5f);
        var hits = Physics.RaycastAll(new Vector3(feet.x, feet.y + 5000f, feet.z), Vector3.down, 10000f, ~0, QueryTriggerInteraction.Ignore);
        float surface = float.NegativeInfinity;
        foreach (var h in hits)
            if (!h.collider.transform.IsChildOf(transform)) surface = Mathf.Max(surface, h.point.y);
        if (surface > feet.y) transform.position += Vector3.up * (surface - feet.y + controller.skinWidth + 0.01f * height);
    }

    void SnapToGround(float maxDistance)
    {
        float scale = transform.lossyScale.y;
        float radius = controller.radius * scale;
        float halfHeight = controller.height * scale * 0.5f;
        Vector3 center = transform.TransformPoint(controller.center);
        float toBottomSphere = halfHeight - radius;
        if (Physics.SphereCast(center, radius * 0.95f, Vector3.down, out RaycastHit hit,
                toBottomSphere + maxDistance, ~0, QueryTriggerInteraction.Ignore))
        {
            float gap = hit.distance - toBottomSphere;
            if (gap > 0f) controller.Move(Vector3.down * (gap + controller.skinWidth));
            verticalVelocity = 0f;
        }
    }

    // Speeds up with `acceleration`, slows down (or reverses) with the stronger `deceleration`.
    float Approach(float current, float target, float scale)
    {
        bool speedingUp = Mathf.Abs(target) > Mathf.Abs(current) && Mathf.Sign(target) == Mathf.Sign(current) || current == 0f;
        return Mathf.MoveTowards(current, target, (speedingUp ? acceleration : deceleration) * scale);
    }

    /// <summary>
    /// One jump per call. Calls while airborne, while landing, or during the cooldown are ignored
    /// and never reach the Animator, so they can't queue up a second jump. Returns whether a jump started.
    /// </summary>
    public bool TryJump()
    {
        if (!CanJump()) return false;
        StartJump();
        return true;
    }

    // Uses the stable grounded check, so running over bumpy ground (contact flickering for a frame) still allows jumping.
    bool CanJump() =>
        !isJumping
        && IsGroundedStable
        && Time.time - lastLandTime >= jumpCooldown
        && (vitals == null || vitals.CanJump);

    void StartJump()
    {
        isJumping = true;
        jumpStartTime = Time.time;
        if (vitals != null) vitals.SpendJump();
        verticalVelocity = Mathf.Sqrt(2f * jumpHeightMeters * UnitsPerMeter * -Physics.gravity.y);
        if (animator != null && hasJumpParam) animator.SetTrigger(JumpParam);
    }

    void Land()
    {
        isJumping = false;
        lastLandTime = Time.time;
        lastGroundedTime = Time.time;
        verticalVelocity = 0f;
        // Safety net: a trigger that was never consumed must not fire a jump later.
        if (animator != null && hasJumpParam) animator.ResetTrigger(JumpParam);
    }

    void UpdateAnimator(float dt)
    {
        if (animator == null) return;
        float upm = UnitsPerMeter;
        // Speed in metres/s (negative when walking backwards), so Animator thresholds match walkSpeed/runSpeed.
        // Sideways walking (first person, body hidden) uses the walk animation for the shadow.
        float animSpeed = Mathf.Abs(strafeSpeed) > Mathf.Abs(forwardSpeed) ? Mathf.Abs(strafeSpeed) : forwardSpeed;
        if (hasSpeedParam) animator.SetFloat(SpeedParam, animSpeed / upm, 0.1f, dt);
        if (hasGroundedParam) animator.SetBool(GroundedParam, IsGroundedStable);
        // Only gravity/jump velocity, never the ground-sticking push, so walking downhill reads as ~0.
        if (hasVerticalSpeedParam) animator.SetFloat(VerticalSpeedParam, IsGroundedStable ? 0f : verticalVelocity / upm);
    }
}
