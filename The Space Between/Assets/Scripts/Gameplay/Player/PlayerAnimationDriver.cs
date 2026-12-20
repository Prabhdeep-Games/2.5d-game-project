using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Passes the player's movement state to the Animator. It only reports what the movement already did; the
    /// Animator never decides whether the player moves, jumps or wall runs, so a missing or unfinished clip can
    /// never block traversal.
    ///
    /// Sustained conditions are written every frame:
    ///   Speed          float  how fast the player really moves along the ground or a surface, or sideways in the air (smoothed)
    ///   VerticalSpeed  float  how fast the player really moves up (positive) or down (negative), for the jump apex and the fall
    ///   IsGrounded     bool   standing on something
    ///   IsWallRunning  bool   on a surface in a wall run
    ///   IsTraversing   bool   the body is still turning to a new surface direction (a curve, or attaching to a wall)
    ///   IsSliding      bool   sliding along the ground
    ///   TimeToLand     float  seconds until the feet reach the ground while falling (99 when not falling or no ground
    ///                         below), so the legs can reach for the floor before the landing instead of after it. Optional.
    /// One-shot events are triggers, set when the movement raises the matching event:
    ///   Jump, WallJump, Swap
    ///   Land      a landing at least Min Landing Speed hard
    ///   HardLand  such a landing after a fall of at least Hard Landing Height, played as the roll
    /// The roll carries the player forward with the roll clip's own motion (RollRootMotion, added to the Animator's object).
    ///
    /// Put this on the player, next to the PlaceholderPlayerController. The Animator sits on the Body child.
    /// </summary>
    // Runs after the movement's Update, so the parameters describe this frame's movement. The Animator reads them
    // after every Update has run, so nothing is a frame late.
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(PlaceholderPlayerController))]
    public class PlayerAnimationDriver : MonoBehaviour
    {
        private const string RollState = "Roll";

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int VerticalSpeedId = Animator.StringToHash("VerticalSpeed");
        private static readonly int IsGroundedId = Animator.StringToHash("IsGrounded");
        private static readonly int IsWallRunningId = Animator.StringToHash("IsWallRunning");
        private static readonly int IsTraversingId = Animator.StringToHash("IsTraversing");
        private static readonly int IsSlidingId = Animator.StringToHash("IsSliding");
        private static readonly int JumpId = Animator.StringToHash("Jump");
        private static readonly int WallJumpId = Animator.StringToHash("WallJump");
        private static readonly int LandId = Animator.StringToHash("Land");
        private static readonly int HardLandId = Animator.StringToHash("HardLand");
        private static readonly int SwapId = Animator.StringToHash("Swap");
        private static readonly int TimeToLandId = Animator.StringToHash("TimeToLand");

        // TimeToLand when the player is not falling towards any ground.
        private const float NoLanding = 99f;

        // The states that play a running stride: on the ground, along a wall, and while the body turns onto a surface.
        private static readonly int LocomotionStateId = Animator.StringToHash("Locomotion");
        private static readonly int WallRunStateId = Animator.StringToHash("WallRun");
        private static readonly int TraverseStateId = Animator.StringToHash("Traverse");

        private static readonly string[] RequiredParameters =
        {
            "Speed", "VerticalSpeed", "IsGrounded", "IsWallRunning", "IsTraversing", "IsSliding",
            "Jump", "WallJump", "Land", "HardLand", "Swap"
        };

        // The states of the player controllers, so the debug field can name the current one.
        private static readonly string[] KnownStates =
        {
            "Idle", "Run", "Locomotion", "Jump", "Fall", "LandReach", "Land", RollState, "Slide", "WallRun", "Traverse", "WallJump", "Swap"
        };

        //==================== REFERENCES =====================
        [Header("References")]
        [Tooltip("The Animator on the player's visible body. Empty means the first Animator in the children.")]
        [SerializeField] private Animator animator;

        //==================== LANDING =====================
        [Header("Landing")]
        [Tooltip("Slowest downward speed, in units per second, that plays a landing. Smaller drops, like an ordinary jump or stepping off a low ledge, go straight back to idle or running.")]
        [SerializeField, Min(0f)] private float minLandingSpeed = 4f;

        [Tooltip("Fall height in metres (1 world unit is 1 m), from the highest point in the air down to the ground, at which a landing becomes the landing roll. The player is 2 m tall and an ordinary jump peaks 1.8 m up. Without a Roll state in the Animator controller, every landing is a normal one.")]
        [SerializeField, Min(0f)] private float hardLandingHeight = 6f;

        [Tooltip("How far below the feet, in metres, the ground is looked for while falling, to work out the TimeToLand parameter. The Animator's LandReach transitions decide how early the legs reach for the floor.")]
        [SerializeField, Min(0.5f)] private float landingLookDistance = 6f;

        [Tooltip("Seconds of sideways travel ahead of the feet that are also checked for ground, so a run onto a ledge is seen coming.")]
        [SerializeField, Min(0f)] private float landingLookAheadSeconds = 0.1f;

        //==================== SMOOTHING =====================
        [Header("Smoothing")]
        [Tooltip("Seconds the Speed parameter takes to catch up with the real speed. Above 0 stops a blend between walking and running from jumping when the speed changes suddenly. 0 passes it straight through.")]
        [SerializeField, Min(0f)] private float speedDampSeconds;

        [Tooltip("Running onto a wall, along a curve and back to the ground keeps the stride where it is instead of starting it again, so the feet never jump back a step.")]
        [SerializeField] private bool keepStrideAcrossStates = true;

        [Tooltip("Seconds the stride takes to blend from running on the ground to running on a wall, and back.")]
        [SerializeField, Min(0.01f)] private float strideBlendSeconds = 0.12f;

        [Tooltip("Seconds between the two wall run states, which play the same running clips: almost a cut, since the stride is already in step.")]
        [SerializeField, Min(0.01f)] private float wallStrideBlendSeconds = 0.05f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Write every trigger to the Console.")]
        [SerializeField] private bool logTriggers;

        [Tooltip("The Animator state the body is in right now.")]
        [ReadOnly, SerializeField] private string currentState = "none";

        [Tooltip("How the last landing was played, with its fall height and impact speed.")]
        [ReadOnly, SerializeField] private string lastLanding = "none yet";

        [Tooltip("Seconds until the feet reach the ground, as passed to the Animator (99: not falling, or no ground below).")]
        [ReadOnly, SerializeField] private float timeToLand = NoLanding;

        private PlaceholderPlayerController movement;
        private SwapAbility swapAbility;
        private bool animatorReady;
        private bool hasRollState;
        private int strideHandedTo;
        private bool hasTimeToLand;
        private CharacterController body;
        private float lastVerticalSpeed;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        /// <summary>The name of the Animator state the body is in right now, or "none".</summary>
        public string CurrentState => currentState;

        /// <summary>How the last landing was played: "roll", "land" or "none", with its fall height and impact speed.</summary>
        public string LastLanding => lastLanding;

        public Animator Animator => animator;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            movement = GetComponent<PlaceholderPlayerController>();
            swapAbility = GetComponent<SwapAbility>();

            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            animatorReady = CheckAnimator();
            hasTimeToLand = animatorReady && HasParameter("TimeToLand");
            body = GetComponent<CharacterController>();
        }

        // The Animator has bound its controller by now, so its states can be looked up.
        private void Start()
        {
            hasRollState = animatorReady && animator.HasState(0, Animator.StringToHash(animator.GetLayerName(0) + "." + RollState));

            // The roll travels the way the player fell, with the roll clip's own forward motion.
            if (hasRollState)
            {
                RollRootMotion carrier = animator.GetComponent<RollRootMotion>();
                if (carrier == null)
                {
                    carrier = animator.gameObject.AddComponent<RollRootMotion>();
                }

                carrier.Bind(movement, Animator.StringToHash(RollState));
            }
        }

        private void OnEnable()
        {
            movement.Jumped += OnJumped;
            movement.WallJumped += OnWallJumped;
            movement.Landed += OnLanded;
            if (swapAbility != null)
            {
                swapAbility.Swapped += OnSwapped;
            }
        }

        private void OnDisable()
        {
            movement.Jumped -= OnJumped;
            movement.WallJumped -= OnWallJumped;
            movement.Landed -= OnLanded;
            if (swapAbility != null)
            {
                swapAbility.Swapped -= OnSwapped;
            }
        }

        private void Update()
        {
            if (!animatorReady)
            {
                return;
            }

            animator.SetFloat(SpeedId, LocomotionSpeed(), speedDampSeconds, Time.deltaTime);
            animator.SetFloat(VerticalSpeedId, VerticalSpeed());
            animator.SetBool(IsGroundedId, movement.IsGrounded);
            animator.SetBool(IsWallRunningId, movement.IsWallRunning);
            animator.SetBool(IsTraversingId, movement.IsTraversing);
            animator.SetBool(IsSlidingId, movement.IsSliding);
            if (hasTimeToLand)
            {
                timeToLand = TimeToLand();
                animator.SetFloat(TimeToLandId, timeToLand);
            }

            // A landing only plays on the ground it happened on. Jumping straight off again, or landing into a slide,
            // drops it, so it cannot fire later in mid-air.
            if (!movement.IsGrounded || movement.IsSliding)
            {
                animator.ResetTrigger(LandId);
                animator.ResetTrigger(HardLandId);
            }

            currentState = NameOf(animator.GetCurrentAnimatorStateInfo(0).shortNameHash);
        }

        // After the Animator's update, so a hand-over it has just started can be redone before anyone sees it.
        private void LateUpdate()
        {
            if (animatorReady && keepStrideAcrossStates)
            {
                KeepStride();
            }
        }

        //==================== STRIDE =====================
        // Running on the ground, running up a curve and running along a wall are one stride. The Animator would start each
        // new running state from its first frame, so at the start of a wall run (ground, then the wall, then the turn onto
        // it, then the wall again) the feet jumped back up to three times in half a second and the step looked repeated
        // or slipping. The hand-over is redone from the point the stride has reached, so the run carries on unbroken.
        private void KeepStride()
        {
            if (!animator.IsInTransition(0))
            {
                strideHandedTo = 0;
                return;
            }

            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
            if (next.shortNameHash == strideHandedTo)
            {
                return;
            }

            strideHandedTo = next.shortNameHash;
            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
            if (!IsStride(current.shortNameHash) || !IsStride(next.shortNameHash) || current.shortNameHash == next.shortNameHash)
            {
                return;
            }

            // Standing still there is no stride to carry on.
            if (current.shortNameHash == LocomotionStateId && animator.GetFloat(SpeedId) < 2f)
            {
                return;
            }

            // Redoing a hand-over the Animator has started holds the old pose still while it fades, so the blend is kept short:
            // the stride is already in step, so there is nothing to hide.
            float phase = current.normalizedTime - Mathf.Floor(current.normalizedTime);
            bool bothOnTheWall = current.shortNameHash != LocomotionStateId && next.shortNameHash != LocomotionStateId;
            float seconds = bothOnTheWall ? wallStrideBlendSeconds : strideBlendSeconds;
            animator.CrossFade(next.shortNameHash, seconds / Mathf.Max(current.length, 0.01f), 0, phase);
        }

        private static bool IsStride(int stateId)
        {
            return stateId == LocomotionStateId || stateId == WallRunStateId || stateId == TraverseStateId;
        }

        //==================== PARAMETERS =====================
        // Along the ground or a surface the full speed counts, so running up a slope or a wall still reads as running.
        // In the air only the sideways part counts, so a standing jump is not mistaken for a running one.
        private float LocomotionSpeed()
        {
            Vector3 velocity = movement.Velocity;
            return movement.IsGrounded || movement.IsWallRunning ? velocity.magnitude : Mathf.Abs(velocity.x);
        }

        // Positive while rising, negative while falling, whichever way the player's gravity points.
        private float VerticalSpeed()
        {
            return movement.Velocity.y * movement.Up.y;
        }

        // Seconds until the feet touch the ground, from the gap below them, the fall speed and how fast it is growing.
        // Without it the falling pose (legs tucked up) was still showing when the body hit the floor, and the legs
        // dropped to the floor in the 0.1 s after: the landing looked late and floaty.
        private float TimeToLand()
        {
            Vector3 velocity = movement.Velocity;
            float vertical = VerticalSpeed();
            float fallAcceleration = Time.deltaTime > 0f ? Mathf.Clamp((lastVerticalSpeed - vertical) / Time.deltaTime, 0f, 60f) : 0f;
            lastVerticalSpeed = vertical;

            if (body == null || movement.IsGrounded || movement.IsWallRunning || movement.IsSliding || vertical > -0.5f)
            {
                return NoLanding;
            }

            Vector3 sideways = new Vector3(velocity.x, 0f, velocity.z) * landingLookAheadSeconds;
            float gap = Mathf.Min(GroundBelow(Vector3.zero), GroundBelow(sideways));
            if (float.IsInfinity(gap))
            {
                return NoLanding;
            }

            // gap = speed * t + acceleration * t * t / 2
            float speed = -vertical;
            return fallAcceleration > 0.01f
                ? (Mathf.Sqrt(speed * speed + 2f * fallAcceleration * gap) - speed) / fallAcceleration
                : gap / speed;
        }

        // The gap between the soles and the walkable ground below, or infinity when there is none within reach.
        private float GroundBelow(Vector3 offset)
        {
            float scale = transform.lossyScale.y;
            float radius = body.radius * scale;
            float probeRadius = radius * 0.9f;
            Vector3 lowSphere = transform.TransformPoint(body.center) - movement.Up * (body.height * 0.5f * scale - radius) + offset;
            int count = Physics.SphereCastNonAlloc(lowSphere, probeRadius, -movement.Up, groundHits, landingLookDistance, ~0, QueryTriggerInteraction.Ignore);

            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                if (hit.distance <= 0f || hit.normal.y * movement.Up.y < 0.5f || hit.collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                // The probe is a little narrower than the body, and the controller counts as grounded within its skin.
                best = Mathf.Min(best, Mathf.Max(0f, hit.distance - (radius - probeRadius) - body.skinWidth));
            }

            return best;
        }

        //==================== EVENTS =====================
        private void OnJumped(bool fromGround)
        {
            Fire(JumpId, "Jump");
        }

        private void OnWallJumped()
        {
            Fire(WallJumpId, "WallJump");
        }

        // The impact speed confirms a real fall, so being placed somewhere lower, as a test or a reset does, never rolls.
        private void OnLanded(float impactSpeed)
        {
            float fallHeight = movement.LastFallHeight;
            string measured = $"after {fallHeight:F1} units at {impactSpeed:F1} u/s";

            if (impactSpeed < minLandingSpeed)
            {
                lastLanding = "none " + measured;
                return;
            }

            bool hard = hasRollState && fallHeight >= hardLandingHeight;
            lastLanding = (hard ? "roll " : "land ") + measured;
            Fire(hard ? HardLandId : LandId, hard ? "HardLand" : "Land");
        }

        private void OnSwapped(Swappable target)
        {
            Fire(SwapId, "Swap");
        }

        private void Fire(int id, string parameter)
        {
            if (!animatorReady)
            {
                return;
            }

            animator.SetTrigger(id);
            if (logTriggers)
            {
                Debug.Log($"[{nameof(PlayerAnimationDriver)}] {parameter} at {Time.time:F2} s", this);
            }
        }

        //==================== CHECKS =====================
        // A missing Animator or parameter is reported once, instead of failing silently every frame.
        private bool CheckAnimator()
        {
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                Debug.LogWarning($"[{nameof(PlayerAnimationDriver)}] '{name}' has no Animator with a controller, so no animation plays. Movement is unaffected.", this);
                return false;
            }

            foreach (string parameter in RequiredParameters)
            {
                if (!HasParameter(parameter))
                {
                    Debug.LogWarning($"[{nameof(PlayerAnimationDriver)}] The Animator controller '{animator.runtimeAnimatorController.name}' has no '{parameter}' parameter. Add it, spelled exactly like this.", this);
                }
            }

            return true;
        }

        private bool HasParameter(string parameter)
        {
            foreach (AnimatorControllerParameter existing in animator.parameters)
            {
                if (existing.name == parameter)
                {
                    return true;
                }
            }

            return false;
        }

        private static string NameOf(int stateHash)
        {
            foreach (string state in KnownStates)
            {
                if (Animator.StringToHash(state) == stateHash)
                {
                    return state;
                }
            }

            return "other";
        }
    }
}
