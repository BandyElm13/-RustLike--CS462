// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

// A first-person controller that works with spherical gravity. It walks around
// the surface of the sphere, with "down" always pointing at the sphere's center.
//
// Setup on the Player object:
//   - Rigidbody         (added automatically via GravityBody's requirement)
//   - a Collider        (Capsule recommended)
//   - GravityBody       (this script forces its "Align To Surface" OFF automatically)
//   - this script
//   - a child Camera positioned at head height
//   - (optional) an empty child under the camera, assigned to "Weapon Socket"
//
// Input note: this uses the legacy Input Manager (Input.GetAxis / GetKey). If your
// project's Active Input Handling is "Input System Package (New)" only, switch it to
// "Both" (Project Settings > Player > Active Input Handling).
[RequireComponent(typeof(GravityBody))]
public class FirstPersonController : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Walking speed.")]
    public float walkSpeed = 6f;
    [Tooltip("Speed while holding Sprint (hold Left or Right Shift).")]
    public float sprintSpeed = 10f;

    [Header("Slide (Slide key while sprinting; again or jump cancels. Keys: GameKeys / Settings > Controls)")]
    [Tooltip("Slide starts at sprint speed x this, then slows down to walk speed.")]
    public float slideBoost = 1.5f;
    [Tooltip("Longest a slide lasts, in seconds.")]
    public float slideDuration = 0.8f;
    [Tooltip("How far the camera drops while sliding.")]
    public float slideCameraDrop = 0.6f;
    [Tooltip("Seconds after a slide before you can slide again.")]
    public float slideCooldown = 0.4f;

    [Header("Jump")]
    [Tooltip("Jump height in world units. The launch speed is derived from the sphere's gravity, so height stays consistent if you retune gravity.")]
    public float jumpHeight = 2f;
    [Tooltip("How far 'down' (toward the sphere) to check for ground. Roughly half the capsule height plus a little.")]
    public float groundCheckDistance = 1.1f;
    [Tooltip("Which layers count as ground. Leave as Everything, or restrict it to your level geometry.")]
    public LayerMask groundMask = ~0;

    [Header("Slopes")]
    [Tooltip("Steepest hill (degrees from the planet's up) you can walk up. Steeper surfaces make you slide off.")]
    public float maxSlopeAngle = 50f;
    [Tooltip("Small push into the ground while walking, so you follow hills down instead of launching off them.")]
    public float groundStick = 2f;

    [Header("Anti-fling (slopes and momentum)")]
    [Tooltip("ON: running up slopes / jumping off them can't build extra upward speed and fling you onto roofs. Turn OFF for the old behaviour.")]
    public bool limitSlopeLaunch = true;
    [Tooltip("Fastest you may move upward (units/sec) when you leave the ground WITHOUT jumping, e.g. running off the top of a slope.")]
    public float maxSlopeLaunchSpeed = 2.5f;
    [Tooltip("How much speed you lose walking UP a slope: 0 = none, 0.5 = half speed on the steepest walkable slope.")]
    [Range(0f, 0.9f)] public float uphillSlowdown = 0.45f;
    [Tooltip("Seconds after a jump during which the ground check is ignored, so the jump can leave the ground.")]
    public float jumpGroundIgnoreTime = 0.15f;

    [Header("Look")]
    [Tooltip("Mouse look sensitivity.")]
    public float lookSensitivity = 2f;
    [Tooltip("How far up/down you can look, in degrees.")]
    public float maxPitch = 85f;

    [Header("Strafe camera tilt")]
    [Tooltip("Degrees the camera rolls when strafing left/right.")]
    public float strafeTiltAngle = 2.5f;
    [Tooltip("How quickly the tilt eases in and out.")]
    public float tiltSpeed = 8f;

    [Header("Sprint FOV")]
    [Tooltip("Extra field of view added while sprinting forward.")]
    public float sprintFovBoost = 10f;
    [Tooltip("How quickly the FOV eases toward its target.")]
    public float fovLerpSpeed = 8f;

    [Header("Aim Down Sights (set by PlayerShooting)")]
    [Tooltip("FOV while aiming = base FOV x this.")]
    public float aimFovMultiplier = 0.7f;
    [Tooltip("Mouse sensitivity while aiming = normal x this.")]
    public float aimSensitivityMultiplier = 0.6f;

    [Header("Weapon hook (for a later gun component)")]
    [Tooltip("Empty child under the camera where a gun model/component will attach. Optional for now.")]
    public Transform weaponSocket;

    // ---- Public state a future gun script can read ----
    public Camera Camera => cam;
    public Transform CameraTransform => cameraTransform;
    public bool IsSprinting { get; private set; }
    public bool IsMoving { get; private set; }
    public bool IsGrounded { get; private set; }
    public bool IsSliding => slideTime >= 0f;
    // Set by the gun while right mouse is held: zooms, slows look, and blocks sprinting.
    public bool IsAiming { get; set; }
    // Powerup hooks (PowerupEffects): multiply walk/sprint speed and jump height; 1 = normal.
    public float SpeedMultiplier { get; set; } = 1f;
    public float JumpMultiplier { get; set; } = 1f;
    /// <summary>Raised each time the player actually leaves the ground with a jump.</summary>
    public event System.Action Jumped;
    // A ray straight out of the camera - use this for aiming/shooting later.
    public Ray AimRay => new Ray(cameraTransform.position, cameraTransform.forward);

    private GravityBody gravityBody;
    private Rigidbody rb;
    private Camera cam;
    private Transform cameraTransform;
    private CapsuleCollider bodyCollider;
    private Vector3 groundNormal = Vector3.up;

    private Vector2 moveInput;   // x = strafe, y = forward
    private float yawDelta;      // accumulated mouse-X, applied to the body in FixedUpdate
    private float pitch;         // accumulated camera pitch
    private float currentRoll;   // smoothed strafe tilt
    private float baseFov;
    private bool jumpRequested;  // set on jump press, consumed in FixedUpdate
    private bool rising;         // going up because of a real jump (until the top of the arc)
    private float jumpLaunchSpeed; // upward speed that jump gave; you can never go up faster than this
    private float lastJumpTime = -10f;
    private float slideTime = -1f;   // seconds into the current slide; -1 = not sliding
    private float nextSlideTime;
    private float cameraDrop;        // how far the camera is lowered right now (applied as a change each frame)
    private bool bodyHeld;           // downed, dead, or paused: enemies must not shove this body
    private float holdFall;
    private float holdStep = -1f;
    private readonly RaycastHit[] holdHits = new RaycastHit[24];

    private void Awake()
    {
        gravityBody = GetComponent<GravityBody>();
        gravityBody.alignToSurface = false; // we handle rotation (align + yaw) ourselves

        rb = GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.Interpolate; // smooth out physics-rate motion

        cam = GetComponentInChildren<Camera>();
        if (cam != null) cameraTransform = cam.transform;

        bodyCollider = GetComponent<CapsuleCollider>();

        // We set velocity directly every physics step, so friction only makes the player
        // stick to walls and slopes. Use a frictionless material unless one is assigned.
        Collider col = GetComponent<Collider>();
        if (col != null && col.sharedMaterial == null)
        {
            col.sharedMaterial = new PhysicsMaterial("PlayerNoFriction")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounciness = 0f,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
        }
    }

    private void Start()
    {
        if (cam != null) baseFov = cam.fieldOfView;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        // --- Gather input ---
        moveInput = new Vector2(Axis(GameAction.Right, GameAction.Left), Axis(GameAction.Forward, GameAction.Back)); // rebindable (GameKeys)
        IsSprinting = !IsAiming && GameKeys.Held(GameAction.Sprint);
        IsMoving = moveInput.sqrMagnitude > 0.01f;

        if (GameKeys.Down(GameAction.Jump)) { jumpRequested = true; EndSlide(); }

        // Slide: Ctrl while sprinting forward on the ground; Ctrl again cancels.
        if (GameKeys.Down(GameAction.Slide))
        {
            if (IsSliding) EndSlide();
            else if (IsSprinting && IsGrounded && moveInput.y > 0.1f && Time.time >= nextSlideTime) slideTime = 0f;
        }

        // Camera eases down while sliding and back up after.
        if (cameraTransform != null)
        {
            float drop = Mathf.MoveTowards(cameraDrop, IsSliding ? slideCameraDrop : 0f, slideCameraDrop * 8f * Time.deltaTime);
            cameraTransform.localPosition += Vector3.down * (drop - cameraDrop);
            cameraDrop = drop;
        }

        float sensitivity = lookSensitivity * GameKeys.Sensitivity * (IsAiming ? aimSensitivityMultiplier : 1f);
        float mouseX = Input.GetAxis("Mouse X") * sensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * sensitivity;

        // Yaw turns the whole body; applied in FixedUpdate (physics rotation), just banked here.
        yawDelta += mouseX;

        if (cameraTransform != null)
        {
            // Pitch (look up/down), clamped.
            pitch = Mathf.Clamp(pitch - mouseY, -maxPitch, maxPitch);

            // Strafe tilt: roll the camera slightly, opposite the strafe direction.
            float targetRoll = -moveInput.x * strafeTiltAngle;
            currentRoll = Mathf.Lerp(currentRoll, targetRoll, tiltSpeed * Time.deltaTime);

            cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, currentRoll);
        }

        // Sprint FOV only when actually sprinting forward; aiming zooms in.
        if (cam != null)
        {
            bool sprintingForward = IsSprinting && moveInput.y > 0.1f;
            float targetFov = IsAiming
                ? baseFov * aimFovMultiplier
                : baseFov + (sprintingForward ? sprintFovBoost : 0f);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, fovLerpSpeed * Time.deltaTime);
        }
    }

    private void FixedUpdate()
    {
        Vector3 up = gravityBody.UpDirection;

        IsGrounded = CheckGround(up);

        // --- Rotation: keep feet on the surface, then apply the player's yaw ---
        Quaternion align = Quaternion.FromToRotation(transform.up, up) * rb.rotation;
        Quaternion yaw = Quaternion.AngleAxis(yawDelta, up);
        rb.MoveRotation(yaw * align);
        yawDelta = 0f;

        // --- Movement: direct control in the tangent plane, keeping gravity's pull ---
        float speed = (IsSprinting ? sprintSpeed : walkSpeed) * SpeedMultiplier;
        Vector3 wish = transform.forward * moveInput.y + transform.right * moveInput.x;
        wish = Vector3.ClampMagnitude(wish, 1f) * speed;

        // Sliding: straight ahead (mouse still steers), fast at first, slowing to walk speed; ends early in the air.
        if (IsSliding)
        {
            slideTime += Time.fixedDeltaTime;
            if (slideTime >= slideDuration || !IsGrounded) EndSlide();
            else wish = transform.forward * Mathf.Lerp(sprintSpeed * slideBoost, walkSpeed, slideTime / slideDuration) * SpeedMultiplier;
        }

        float fallSpeed = Vector3.Dot(rb.linearVelocity, up); // preserve the vertical (gravity/fall) component

        bool jump = jumpRequested && IsGrounded;
        jumpRequested = false;
        bool justJumped = Time.time - lastJumpTime < jumpGroundIgnoreTime;

        if (jump)
        {
            // Launch along "up" with the speed needed to reach jumpHeight under current gravity.
            // The jump REPLACES any upward speed you already had (from running up a slope), it never adds to it.
            fallSpeed = Mathf.Sqrt(2f * gravityBody.CurrentGravity * jumpHeight * JumpMultiplier);
            jumpLaunchSpeed = fallSpeed;
            rising = true;
            lastJumpTime = Time.time;
            Jumped?.Invoke();
            rb.linearVelocity = wish + up * fallSpeed;
        }
        else if (IsGrounded && (limitSlopeLaunch ? !justJumped : fallSpeed <= 0.1f))
        {
            // Walk along the ground's surface: up hills instead of into them,
            // and down hills instead of flying off the top.
            // (Anti-fling: while standing on ground we ALWAYS follow it, so bumping into a slope
            //  can't stack up hidden upward speed from frame to frame.)
            rising = false;
            Vector3 along = Vector3.ProjectOnPlane(wish, groundNormal);
            if (along.sqrMagnitude > 0.0001f)
            {
                along = along.normalized * wish.magnitude;
                if (limitSlopeLaunch && Vector3.Dot(along, up) > 0f && maxSlopeAngle > 0f)
                {
                    // Going uphill: slower the steeper it is (like a real person).
                    float steep = Mathf.Clamp01(Vector3.Angle(groundNormal, up) / maxSlopeAngle);
                    along *= 1f - uphillSlowdown * steep;
                }
            }
            rb.linearVelocity = along - groundNormal * groundStick;
        }
        else
        {
            // Airborne (or rising from a jump): keep gravity's vertical component.
            if (limitSlopeLaunch && fallSpeed > 0f)
            {
                if (!rising) fallSpeed = Mathf.Min(fallSpeed, maxSlopeLaunchSpeed);   // ran off a slope: small hop only
                else fallSpeed = Mathf.Min(fallSpeed, jumpLaunchSpeed);            // after a jump: never faster than the jump
            }
            if (fallSpeed <= 0f) rising = false; // top of the arc
            rb.linearVelocity = wish + up * fallSpeed;
        }
    }

    private static float Axis(GameAction positive, GameAction negative) =>
        (GameKeys.Held(positive) ? 1f : 0f) - (GameKeys.Held(negative) ? 1f : 0f);

    private void EndSlide()
    {
        if (!IsSliding) return;
        slideTime = -1f;
        nextSlideTime = Time.time + slideCooldown;
    }

    // Disabled mid-slide (downed, cutscene...): stop sliding and put the camera back.
    private void OnDisable()
    {
        slideTime = -1f;
        if (cameraTransform != null) cameraTransform.localPosition += Vector3.up * cameraDrop;
        cameraDrop = 0f;
        // The collider is frictionless, so without this the body would keep gliding (e.g. multiplayer pause,
        // where time keeps running). Keep only the fall speed.
        if (rb != null && !rb.isKinematic && gravityBody != null)
            rb.linearVelocity = Vector3.Project(rb.linearVelocity, gravityBody.UpDirection);
    }

    /// <summary>
    /// Stop enemy collisions from shoving this player. The body becomes kinematic (dynamic enemies bounce off
    /// instead of pushing it) and still drops to the ground. Call again each physics step while it should stay put.
    /// </summary>
    public void HoldStill()
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (gravityBody == null) gravityBody = GetComponent<GravityBody>();
        if (rb == null) return;

        Vector3 up = gravityBody != null ? gravityBody.UpDirection : Vector3.up;
        if (!bodyHeld)
        {
            bodyHeld = true;
            holdFall = rb.isKinematic ? 0f : Mathf.Max(0f, -Vector3.Dot(rb.linearVelocity, up));
        }
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        if (holdStep == Time.fixedTime) return; // pause and spectate can both ask in the same step
        holdStep = Time.fixedTime;
        SettleDown(up);
    }

    /// <summary>Movement is allowed again. Downed and spectating keep their own hold, so don't call this over those.</summary>
    public void ReleaseHold()
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        bodyHeld = false;
        holdFall = 0f;
        if (rb != null && rb.isKinematic) rb.isKinematic = false;
    }

    // Drop along the planet's up until the ground, ignoring enemies so a robot underfoot isn't treated as the floor.
    private void SettleDown(Vector3 up)
    {
        if (up.sqrMagnitude < 0.001f) up = Vector3.up;
        float radius = bodyCollider != null ? bodyCollider.radius * 0.9f : 0.4f;
        Vector3 origin = bodyCollider != null ? transform.TransformPoint(bodyCollider.center) : rb.position;
        float reach = Mathf.Max(0.05f, groundCheckDistance);
        if (CastDown(origin, radius, -up, reach, out RaycastHit ground) && Vector3.Angle(ground.normal, up) <= maxSlopeAngle)
        {
            holdFall = 0f;
            return;
        }

        float g = gravityBody != null ? gravityBody.CurrentGravity : Physics.gravity.magnitude;
        holdFall += g * Time.fixedDeltaTime;
        float step = holdFall * Time.fixedDeltaTime;
        if (CastDown(origin, radius, -up, step + reach, out RaycastHit ahead))
            step = Mathf.Min(step, Mathf.Max(0f, ahead.distance - 0.02f));
        if (step <= 0.0001f) { holdFall = 0f; return; }
        rb.MovePosition(rb.position - up * step);
    }

    private bool CastDown(Vector3 origin, float radius, Vector3 dir, float distance, out RaycastHit best)
    {
        best = default;
        int count = Physics.SphereCastNonAlloc(origin, radius, dir, holdHits, distance, groundMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool hit = false;
        for (int i = 0; i < count; i++)
        {
            Collider c = holdHits[i].collider;
            if (c == null || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<EnemyStats>() != null) continue;
            if (holdHits[i].distance < nearest)
            {
                nearest = holdHits[i].distance;
                best = holdHits[i];
                hit = true;
            }
        }
        return hit;
    }

    // Sphere-cast "down" (toward the planet) from the body center. A sphere catches the
    // ground on slopes and edges where a single thin ray would miss. Casts ignore the
    // player's own collider because they start inside it.
    private bool CheckGround(Vector3 up)
    {
        groundNormal = up;

        float scale = Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
        float radius = bodyCollider != null ? bodyCollider.radius * scale * 0.9f : 0.45f;
        Vector3 origin = bodyCollider != null ? transform.TransformPoint(bodyCollider.center) : transform.position;
        float distance = Mathf.Max(0.01f, groundCheckDistance - radius);

        if (!Physics.SphereCast(origin, radius, -up, out RaycastHit hit, distance, groundMask, QueryTriggerInteraction.Ignore))
            return false;

        // Too steep to stand on: treat as a wall and let gravity slide us off.
        if (Vector3.Angle(hit.normal, up) > maxSlopeAngle)
            return false;

        groundNormal = hit.normal;
        return true;
    }
}
