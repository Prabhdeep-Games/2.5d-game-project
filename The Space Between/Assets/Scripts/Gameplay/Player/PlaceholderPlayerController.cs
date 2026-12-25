using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Serialization;

namespace TheSpaceBetween
{
    /// <summary>
    /// Temporary side-scroller movement so the swap mechanic can be tried in a scene.
    /// Moves along the world X axis, runs, jumps, falls, and runs along marked surfaces.
    /// It will be replaced by the real movement work (Trello card 2), so it is deliberately small.
    ///
    /// Wall running: while running, pushing into a surface that has a WallRunSurface component and is
    /// steeper than the Character Controller's Slope Limit starts a wall run. The run keeps the speed the
    /// player arrived with and turns it along the surface. Holding run plus either movement key keeps running
    /// along it at Run Speed. Letting go of run, or of the movement keys, lets go of the surface: a small push away from
    /// it (Let Go Push Distance), then a normal fall. A surface reached without running (landing on a steep marked slope)
    /// is slid slowly down instead. Running off the top of a surface adds Wall Top Lift, so the player clears the ledge.
    /// Jump is the way off: it launches away from the surface, and
    /// movement keys are ignored until the jump ends. If the player's capsule touches another marked surface
    /// during that jump, the wall run continues on it; otherwise the player falls. Landing on a marked steep
    /// surface without running slides the player down it. Running into a ceiling ends the run and the player drops.
    /// A swap that moves the player ends a wall jump in progress and gives the movement keys back. A wall run only
    /// carries on after a swap when the new position is right against a surface that can be run on.
    ///
    /// Sliding: pressing slide while moving along the ground shrinks the capsule so the player fits under low ceilings,
    /// and carries the speed the player arrived with, which then fades. A press just before landing still counts. Pushing
    /// into something the slide fits under, like the front of a low hood, also slides, at the speed the keys ask for. Under a
    /// ceiling the slide cannot end, so it continues at End Speed and the movement keys choose the way out. Jump leaves a
    /// slide, and running into a wall run surface with run held turns it into a wall run. Every way out keeps the slide's
    /// speed and lets it fade, so nothing snaps. Scenes saved before the slide existed get its default keys automatically.
    ///
    /// Presentation (the Animator and particle effects) listens to the Jumped, WallJumped, Landed and slide events and reads
    /// the state properties. Nothing here waits for an animation, so movement never depends on presentation. The one thing
    /// an animation can do is carry the player along the ground with its own motion (MoveByAnimation, used by the landing
    /// roll), and only while the player stands on walkable ground.
    /// A plain steep surface without the component is just a wall.
    ///
    /// Air control: in the air the sideways speed keeps its momentum and the movement keys steer it, reaching Run Speed
    /// from standing in a quarter of a second, so a jump can be corrected but not reversed on the spot. With no key held
    /// the momentum fades gradually. A wall jump keeps ignoring the keys until it lands or reaches another surface.
    ///
    /// Gravity: the player's own gravity can be turned over with GravityInverted. Standing, jumping, falling, sliding and wall
    /// running then work the same way from the other side. It changes this player only, never the project's physics settings.
    ///
    /// It reads its own input actions, so no Player Input component is needed on the player.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlaceholderPlayerController : MonoBehaviour, IMotionResettable, IAirJumpGrantable, IFacingSource
    {
        private const float FacingInputThreshold = 0.1f;
        private const float GroundedStickSpeed = -2f;

        // Fixed wall run tuning. These rarely need changing, so they are kept out of the Inspector.
        private const float ContactGraceSeconds = 0.1f;         // How long a touched surface still counts as touched.
        private const float SameWallCooldownSeconds = 0.35f;    // After leaving a surface, it cannot be grabbed again for this long.
        private const float SameWallDot = 0.5f;                 // Surfaces whose normals agree more than this count as the same wall.
        private const float MinEntrySpeed = 4f;                 // Approach speed needed to start a wall run from the ground.
        private const float SurfaceAcceleration = 40f;          // How fast the speed along a surface changes toward its target.
        private const float SurfaceProbeDistance = 0.4f;        // How far past the body the surface is searched for each frame.
        private const float StickSpeed = 2f;                    // Fastest pull toward a surface that curves away.
        private const float GroundProbeDistance = 0.3f;         // How far below the feet walkable ground is looked for.
        private const float MinSlideNormalY = 0.05f;            // A surface must face at least this much upward to be slid down.
        private const float CarriedMomentumDecay = 6f;          // How fast speed left over from a wall run or slide fades, per second; also momentum in the air with no key held.
        private const float WallKeyGraceSeconds = 0.2f;         // On a wall, how long the movement keys may read nothing before it counts as letting go.
        private const float LetGoSpentSpeed = 0.1f;             // Below this speed away from the surface the push is over and the keys steer again.
        private const float WallJumpScanDistance = 20f;         // How far ahead the debug scan looks for an opposite wall.
        private const float CeilingProbeDistance = 0.2f;        // How far above the head a ceiling is looked for.
        private const float MinCeilingNormalY = 0.5f;           // A ceiling must face at least this much downward.
        private const float SwapReattachTolerance = 0.15f;      // After a swap, a wall run only continues on a surface at most this far from the body.
        private const float TraversalTurnAngle = 5f;            // The body counts as turning between surfaces while it is more than this many degrees off.
        private const float SlideBufferSeconds = 0.15f;         // A slide press this long before touching the ground still counts.
        private const float SlideCooldownSeconds = 0.25f;       // After a slide ends, the next one cannot start for this long.
        private const float HeadroomRadiusScale = 0.95f;        // The headroom check is slightly thinner than the body, so a wall beside it does not count.
        private const float SlideProbeLift = 0.05f;             // The check for room ahead of a slide starts this far above the floor.
        private const float ScriptMoveSlowing = 5f;             // How fast Script Move changes the pace, per second: the same slowing as a level's walk in (WalkIn).
        private const int HeadroomBufferSize = 8;

        //==================== INPUT =====================
        [Header("Input")]
        [Tooltip("Horizontal movement. Reads A and D, the arrow keys, and the gamepad left stick.")]
        [SerializeField] private InputAction moveAction = new InputAction("Move", InputActionType.Value);

        [Tooltip("Jump. Reads Space and the gamepad south button.")]
        [SerializeField] private InputAction jumpAction = new InputAction("Jump", InputActionType.Button);

        [Tooltip("Hold to run. Reads Left Shift and a press of the gamepad left stick (L3).")]
        [SerializeField] private InputAction runAction = new InputAction("Run", InputActionType.Button);

        [Tooltip("Slide. Reads C and the gamepad east button.")]
        [SerializeField] private InputAction slideAction = new InputAction("Slide", InputActionType.Button);

        //==================== MOVEMENT =====================
        [Header("Movement")]
        [Tooltip("Walking speed in units per second.")]
        [SerializeField, Min(0f)] private float moveSpeed = 6f;

        [Tooltip("Running speed in units per second. Also the speed of running along a wall, which needs run held too.")]
        [SerializeField, Min(0f)] private float runSpeed = 10f;

        [Tooltip("How high a jump lifts the player, in world units. Also sets the upward push of a wall jump.")]
        [SerializeField, Min(0.1f)] private float jumpHeight = 1.8f;

        [Tooltip("Downward acceleration in units per second squared. Use a positive number. Pulls the player down during a wall jump too.")]
        [SerializeField, Min(0.1f)] private float gravity = 25f;

        [Tooltip("Air control: seconds a held movement key takes to bring the player from standing to Run Speed in the air. Reversing takes twice as long. Lower steers more sharply; with no key held the speed fades on its own.")]
        [SerializeField, Min(0.01f)] private float airControlSeconds = 0.25f;

        //==================== WALL RUN =====================
        [Header("Wall Run")]
        [Tooltip("Master switch for wall running.")]
        [SerializeField] private bool wallRunEnabled = true;

        [Tooltip("Steepest surface the player can run along, as the surface's tilt from flat ground: 90 is a vertical wall, above 90 leans over the player. Surfaces gentler than the Character Controller's Slope Limit are walked on normally.")]
        [FormerlySerializedAs("wallRunMaxAngle")]
        [SerializeField, Range(45f, 150f)] private float maxWallRunSurfaceAngle = 100f;

        [Tooltip("How fast the player slides down a surface reached without running, such as a steep marked slope landed on, in units per second. 0 clings in place.")]
        [SerializeField, Min(0f)] private float wallSlideSpeed = 2f;

        [Tooltip("How far, in world units, letting go of run or the movement keys pushes the player away from the surface before the fall.")]
        [SerializeField, Min(0f)] private float letGoPushDistance = 0.5f;

        [Tooltip("Extra height, in world units, added when running off the top of a surface, on top of what the run speed carries. 0.96 puts the feet about 1 above the ledge at Run Speed 7.6.")]
        [SerializeField, Min(0f)] private float wallTopLift = 0.96f;

        //==================== WALL JUMP =====================
        [Header("Wall Jump")]
        [Tooltip("Sideways speed of a jump off a surface, in units per second. Higher crosses wider gaps between opposite walls.")]
        [SerializeField, Min(0f)] private float wallJumpAwaySpeed = 9f;

        //==================== SLIDE =====================
        [Header("Slide")]
        [Tooltip("Master switch for sliding.")]
        [SerializeField] private bool slideEnabled = true;

        [Tooltip("Slowest speed along the ground, in units per second, that can start a slide. Below this, the slide key does nothing, unless the player is pushing into something the slide fits under, like the front of a low hood; then the speed the keys ask for counts.")]
        [SerializeField, Min(0f)] private float minSlideEntrySpeed = 4f;

        [Tooltip("Speed at the start of a slide, as a multiple of the speed the player arrived with.")]
        [SerializeField, Range(1f, 2f)] private float slideBoost = 1.15f;

        [Tooltip("How fast a slide loses speed, in units per second squared. Lower slides further.")]
        [SerializeField, Min(0.1f)] private float slideFriction = 8f;

        [Tooltip("Speed, in units per second, at which a slide ends. Under a low ceiling it holds this speed until the player can stand.")]
        [SerializeField, Min(0.1f)] private float slideEndSpeed = 3f;

        [Tooltip("Height of the capsule during a slide, in world units. A gap must be taller than this to slide under it. It cannot go below the capsule's width.")]
        [SerializeField, Min(0.1f)] private float slideHeight = 1f;

        [Tooltip("How far the visible body sinks during a slide, in world units. Use about half the height difference for a body with no slide animation, and 0 when the animation already lowers the body.")]
        [SerializeField, Min(0f)] private float slideBodyDrop = 0.5f;

        //==================== BODY =====================
        [Header("Body")]
        [Tooltip("The visible body. It turns to follow the surface and is moved so its feet rest on it. Leave empty to turn the whole player instead, which clips into the surface because the Character Controller capsule never rotates.")]
        [SerializeField] private Transform body;

        [Tooltip("How quickly the body turns to a new surface and back upright. Higher is snappier.")]
        [FormerlySerializedAs("tiltSharpness")]
        [SerializeField, Min(0.1f)] private float bodyTurnSpeed = 14f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Draw the surface normal, the run direction and the last wall jump scan, when selected.")]
        [SerializeField] private bool drawGizmos = true;

        [Tooltip("Write each wall jump to the Console: what lies ahead, and whether a wall was actually reached.")]
        [SerializeField] private bool logWallJumps;

        [Tooltip("Whether the player is standing on something.")]
        [ReadOnly, SerializeField] private bool isGrounded;

        [Tooltip("Whether the run button is held while moving.")]
        [ReadOnly, SerializeField] private bool isRunning;

        [Tooltip("Whether the player is sliding along the ground.")]
        [ReadOnly, SerializeField] private bool isSliding;

        [Tooltip("Current speed of the slide.")]
        [ReadOnly, SerializeField] private float slideSpeed;

        [Tooltip("Whether the player is currently on a surface in a wall run.")]
        [ReadOnly, SerializeField] private bool isWallRunning;

        [Tooltip("Speed along the surface. Positive is up the surface, negative is sliding down.")]
        [ReadOnly, SerializeField] private float surfaceSpeed;

        [Tooltip("Current vertical speed.")]
        [ReadOnly, SerializeField] private float verticalSpeed;

        [Tooltip("Height of the last fall in world units, from the highest point reached in the air to the landing.")]
        [ReadOnly, SerializeField] private float lastFallHeight;

        [Tooltip("Extra jumps that can still be used in mid-air. A swap that leaves the player airborne grants one.")]
        [ReadOnly, SerializeField] private int airJumpsLeft;

        [Tooltip("What the last wall jump was heading for, and whether it was reached.")]
        [ReadOnly, SerializeField] private string lastWallJump = "none yet";

        [Tooltip("Whether movement input is being ignored, for example while the player observes a room. Gravity still applies.")]
        [ReadOnly, SerializeField] private bool controlLocked;

        private CharacterController controller;
        private Swappable swappable;
        private float gravitySign = 1f;          // 1: the player falls down, as everywhere. -1: the player falls up and stands on ceilings.
        private bool treatAsAirborneThisFrame;
        private bool wasFrozen;
        private float facingSign = 1f;

        private Vector3 approachVelocity;
        private float carriedX;
        private float airVelocityX;              // Sideways speed in the air, kept between frames so air control steers momentum.
        private float lastWallInput;             // The last movement key read, and when one was last held. Followed off the wall too, so it is known from the first frame on one.
        private float wallKeyHeldAt = float.NegativeInfinity;
        private bool ranOnThisWall;              // The player has run on the current surface, so letting go of run or the keys lets go of it.
        private float letGoSign;                 // After letting go of a wall: the way away from it, until the push is spent. 0 otherwise.
        private float airbornePeakY;

        private float animationMotionX;          // Speed along X handed over by an animation's own motion, such as the landing roll.
        private int animationMotionFrame = -1;   // The frame it was handed over on.

        private float? scriptedMove;             // Scripted Move.
        private float? scriptedMoveTo;           // While Script Move is easing the pace: where it is going.

        private int carriedFrame = -10;          // The last frame a moving platform carried the player.
        private Vector3 carriedVelocity;         // How fast it carried them, in units per second.
        private bool walkTouchedGround;          // The player's own last step ended on something below them.

        private Vector3 contactNormal;
        private Collider contactCollider;
        private float contactTime = float.NegativeInfinity;
        private Vector3 wallNormal = Vector3.up;
        private Vector3 lastWallNormal;
        private float surfaceDistance;
        private float cooldownUntil;

        private bool inWallJump;
        private float wallJumpVelocityX;
        private float wallJumpTime;
        private Vector3 scanFrom;
        private Vector3 scanTo;
        private bool scanFoundWall;

        private Vector3 tiltNormal = Vector3.up;
        private float attachWeight;

        private CapsuleCollider bodyCollider;
        private float standingHeight;
        private Vector3 standingCenter;
        private float colliderStandingHeight;
        private Vector3 colliderStandingCenter;
        private float slideDirection = 1f;
        private float slideRequestedUntil = float.NegativeInfinity;
        private float slideReadyAt;
        private bool slideBlocked;
        private int pushedIntoSideFrame = -1;    // The last frame the movement pushed into something sideways.
        private float pushedIntoSideSign;        // Which way it pushed.
        private float bodyDrop;
        private readonly RaycastHit[] headroomBuffer = new RaycastHit[HeadroomBufferSize];

        //==================== EVENTS =====================
        /// <summary>Raised on the frame a jump starts. True for a jump from the ground, false for a mid-air jump.</summary>
        public event Action<bool> Jumped;

        /// <summary>Raised on the frame a wall jump launches the player away from a surface.</summary>
        public event Action WallJumped;

        /// <summary>Raised on the frame the player lands on the ground, with the downward speed at impact in units per second.</summary>
        public event Action<float> Landed;

        /// <summary>Raised on the frame a slide starts.</summary>
        public event Action SlideStarted;

        /// <summary>Raised on the frame a slide ends, whichever way it ended.</summary>
        public event Action SlideEnded;

        /// <summary>
        /// The player's own gravity turned over: they fall up, stand on ceilings, and the body stands the other way round. It turns
        /// in the picture plane, as if the view had rolled half a turn, so the player also faces the other way along X. Turning it
        /// over stops all movement. Off everywhere except where a level sets it.
        /// </summary>
        public bool GravityInverted
        {
            get => gravitySign < 0f;
            set
            {
                if (value == GravityInverted)
                {
                    return;
                }

                gravitySign = value ? -1f : 1f;
                facingSign = -facingSign;
                if (swappable != null)
                {
                    swappable.GravityInverted = value;
                }

                transform.rotation = Flip;
                tiltNormal = Up;
                wallNormal = Up;
                ResetMotion();
            }
        }

        /// <summary>Up for the player: away from the ground they stand on. World up, except while gravity is inverted.</summary>
        public Vector3 Up => new Vector3(0f, gravitySign, 0f);

        // How high the player is, measured along their own up.
        private float Height => transform.position.y * gravitySign;

        // Turned about X, so the body still faces the same way along X.
        private Quaternion Flip => gravitySign > 0f ? Quaternion.identity : Quaternion.Euler(180f, 0f, 0f);

        private CollisionFlags FeetSide => gravitySign > 0f ? CollisionFlags.Below : CollisionFlags.Above;

        private CollisionFlags HeadSide => gravitySign > 0f ? CollisionFlags.Above : CollisionFlags.Below;

        // The controller's grounded flag only ever looks down, so upside down the side the last move touched is read instead.
        private bool FeetTouched => gravitySign > 0f ? controller.isGrounded : (controller.collisionFlags & FeetSide) != 0;

        // A point given in the player's own space, such as the capsule's centre.
        private Vector3 WorldPoint(Vector3 local)
        {
            return transform.position + new Vector3(local.x, local.y * gravitySign, local.z);
        }

        /// <summary>The way the player last moved, as a world direction along X.</summary>
        public Vector3 Facing => new Vector3(facingSign, 0f, 0f);

        public bool IsRunning => isRunning;

        /// <summary>The input actions, read only, so on-screen guidance can show their real bindings.</summary>
        public InputAction MoveAction => moveAction;

        public InputAction JumpAction => jumpAction;

        public InputAction RunAction => runAction;

        public InputAction SlideAction => slideAction;

        public bool IsWallRunning => isWallRunning;

        /// <summary>True from the start of a slide until the player is standing again.</summary>
        public bool IsSliding => isSliding;

        /// <summary>
        /// Which way along X the visible character should face: +1 or -1. Up the surface during a wall run, along the launch
        /// during a wall jump, along the slide during a slide, and otherwise the way the player last moved.
        /// </summary>
        public float BodyFacingSign
        {
            get
            {
                if (isWallRunning && Mathf.Abs(wallNormal.x) > FacingInputThreshold)
                {
                    return -Mathf.Sign(wallNormal.x);
                }

                if (inWallJump)
                {
                    return Mathf.Sign(wallJumpVelocityX);
                }

                return isSliding ? slideDirection : facingSign;
            }
        }

        /// <summary>
        /// While true, movement and jump input are ignored, so the player stands still. Gravity and being carried by a
        /// platform still apply, so the player cannot be left floating. Other abilities are locked by whoever sets this.
        /// </summary>
        public bool ControlLocked
        {
            get => controlLocked;
            set => controlLocked = value;
        }

        /// <summary>True while standing on something. False during a wall run, which has its own surface.</summary>
        public bool IsGrounded => isGrounded;

        /// <summary>
        /// True while an animation carries the player along the ground with its own motion, such as the landing roll.
        /// The player keeps facing the way it is carried, and the movement keys can only make it faster that way.
        /// </summary>
        // The motion is handed over after this frame's Update, by the Animator, so it is used on the next frame.
        public bool IsMovedByAnimation => Time.frameCount - animationMotionFrame <= 1;

        /// <summary>
        /// Carries the player along the ground by one frame of an animation's own motion, for example the landing roll
        /// travelling on the way the player fell. Pass that frame's world movement and its length in seconds; only the part
        /// along X is used, on the player's next move. Call it every frame the motion lasts. It is ignored in the air, on a
        /// wall, in a slide and in a wall jump, so an animation can never hold the player somewhere movement would not.
        /// </summary>
        public void MoveByAnimation(Vector3 worldMotion, float seconds)
        {
            if (seconds <= 0f || !isGrounded || isSliding || isWallRunning || inWallJump)
            {
                return;
            }

            animationMotionX = worldMotion.x / seconds;
            animationMotionFrame = Time.frameCount;
        }

        /// <summary>
        /// Called by a moving platform after it has carried the player by one frame of its travel. The carry is a move of
        /// its own, so the controller's grounded flag would read as off the ground, and the player would fall in place and
        /// be unable to jump. While carried the player counts as standing on the platform, and a jump or a step off it
        /// keeps the platform's sideways speed.
        /// </summary>
        public void CarriedByPlatform(Vector3 delta)
        {
            if (Time.deltaTime <= 0f)
            {
                return;
            }

            carriedFrame = Time.frameCount;
            carriedVelocity = delta / Time.deltaTime;
        }

        // Carried this frame or the last one: a platform that runs before the player marks the frame it moves them.
        private bool CarriedByPlatformNow => Time.frameCount - carriedFrame <= 1;

        /// <summary>
        /// True while the body is still turning to match a new surface direction: attaching to a wall, following a curve,
        /// or turning back upright after leaving a wall. False once the body lines up with its surface.
        /// </summary>
        public bool IsTraversing => Vector3.Angle(tiltNormal, isWallRunning ? wallNormal : Up) > TraversalTurnAngle;

        /// <summary>
        /// A stretch of route that bends away from the straight line, such as a spiral stair. While set, walking, running,
        /// sliding and the air all move along it instead of along X. Empty on the straight route. Whoever sets it clears it.
        /// </summary>
        public IPlayerPath MovementPath { get; set; }

        /// <summary>
        /// For a cutscene that walks the protagonist with their own movement, so the speed, the steps, the animation and
        /// the footsteps are exactly those of play: while set, it stands in for the movement keys (-1 to 1 along X, a part
        /// of 1 walks slower), even under a control lock, and the keys themselves are ignored. Jump and slide stay locked
        /// with the lock. Null gives the keys back. Whoever sets it clears it.
        /// </summary>
        public float? ScriptedMove
        {
            get => scriptedMove;
            set
            {
                scriptedMove = value;
                scriptedMoveTo = null;
            }
        }

        /// <summary>While Scripted Move is set, whether it runs (the run key). Ignored otherwise.</summary>
        public bool ScriptedRun { get; set; }

        /// <summary>Walking speed in units per second (Move Speed), so a scripted walk can turn a pace into Scripted Move.</summary>
        public float MoveSpeed => moveSpeed;

        /// <summary>Running speed in units per second (Run Speed).</summary>
        public float RunSpeed => runSpeed;

        /// <summary>
        /// Scripted Move, for an event in the Inspector (for example a trigger at the start of a cutscene walk). The pace
        /// starts from the one the player is moving at and eases to this one, so a run slows to a walk over a few steps, as
        /// in a level's walk in, instead of braking in a single frame while the legs are still running.
        /// </summary>
        public void ScriptMove(float input)
        {
            float target = Mathf.Clamp(input, -1f, 1f);
            ScriptedMove = moveSpeed > 0f ? Mathf.Clamp(Velocity.x / moveSpeed, -1f, 1f) : target;
            scriptedMoveTo = target;
        }

        /// <summary>Gives the movement back to the keys after Script Move.</summary>
        public void EndScriptedMove()
        {
            ScriptedMove = null;
            ScriptedRun = false;
        }

        /// <summary>How fast the player actually moved last frame, in units per second, along the ground, a surface or the air.</summary>
        public float Speed => Velocity.magnitude;

        /// <summary>How the player actually moved last frame, in units per second. Zero while the controller is off.</summary>
        public Vector3 Velocity => controller != null && controller.enabled ? controller.velocity : Vector3.zero;

        /// <summary>
        /// Height of the last fall in world units, from the highest point reached in the air to the landing. Set before
        /// Landed is raised. A wall run, a swap or a reset starts the measurement again from where the player is.
        /// </summary>
        public float LastFallHeight => lastFallHeight;

        /// <summary>True from a wall jump until the player reaches another surface or the ground.</summary>
        public bool IsInWallJump => inWallJump;

        /// <summary>Speed along the surface during a wall run. Positive is up, negative is sliding down.</summary>
        public float SurfaceSpeed => surfaceSpeed;

        /// <summary>The steepest surface tilt that can be run along. Changing it at runtime takes effect immediately.</summary>
        public float MaxWallRunSurfaceAngle
        {
            get => maxWallRunSurfaceAngle;
            set => maxWallRunSurfaceAngle = value;
        }

        //==================== LIFECYCLE =====================
        private void Reset()
        {
            moveAction = new InputAction("Move", InputActionType.Value);
            moveAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/a")
                .With("Positive", "<Keyboard>/d");
            moveAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/leftArrow")
                .With("Positive", "<Keyboard>/rightArrow");
            moveAction.AddBinding("<Gamepad>/leftStick/x");

            jumpAction = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
            jumpAction.AddBinding("<Gamepad>/buttonSouth");

            runAction = new InputAction("Run", InputActionType.Button, "<Keyboard>/leftShift");
            runAction.AddBinding("<Gamepad>/leftStickPress");

            slideAction = new InputAction("Slide", InputActionType.Button);
            AddDefaultSlideBindings();
        }

        private void AddDefaultSlideBindings()
        {
            slideAction.AddBinding("<Keyboard>/c");
            slideAction.AddBinding("<Gamepad>/buttonEast");
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            swappable = GetComponent<Swappable>();
            bodyCollider = GetComponent<CapsuleCollider>();

            standingHeight = controller.height;
            standingCenter = controller.center;
            if (bodyCollider != null)
            {
                colliderStandingHeight = bodyCollider.height;
                colliderStandingCenter = bodyCollider.center;
            }

            // A player saved in a scene before the slide existed has no bindings for it.
            if (slideAction.bindings.Count == 0)
            {
                AddDefaultSlideBindings();
            }

            // The jump key chosen in Settings (W or Space), if one has been chosen.
            GameSettings.ApplyJumpKey(jumpAction);

            WarnIfUnbound(moveAction);
            WarnIfUnbound(jumpAction);
            WarnIfUnbound(runAction);
        }

        // An action added to an existing component starts with no bindings, so its key silently does nothing.
        private void WarnIfUnbound(InputAction action)
        {
            if (action.bindings.Count == 0)
            {
                Debug.LogWarning($"{name}: the {action.name} action has no bindings, so it can never be pressed. Add them in the Inspector under Input.", this);
            }
        }

        private void OnEnable()
        {
            moveAction.Enable();
            jumpAction.Enable();
            runAction.Enable();
            slideAction.Enable();
        }

        private void OnDisable()
        {
            moveAction.Disable();
            jumpAction.Disable();
            runAction.Disable();
            slideAction.Disable();
            isWallRunning = false;
            inWallJump = false;
            StopSliding();
        }

        private void Update()
        {
            // A swap in progress holds the player still, so input is ignored until it ends.
            if (swappable != null && swappable.IsFrozen)
            {
                wasFrozen = true;
                return;
            }

            if (scriptedMoveTo.HasValue && moveSpeed > 0f)
            {
                scriptedMove = Mathf.MoveTowards(scriptedMove ?? 0f, scriptedMoveTo.Value, ScriptMoveSlowing / moveSpeed * Time.deltaTime);
            }

            bool scripted = ScriptedMove.HasValue;
            float input = scripted ? Mathf.Clamp(ScriptedMove.Value, -1f, 1f) : controlLocked ? 0f : moveAction.ReadValue<float>();
            float heldOnWall = HeldOnWall(input);
            if (isWallRunning && !controlLocked)
            {
                input = heldOnWall;
            }

            if (wasFrozen)
            {
                wasFrozen = false;
                OnMovedBySwap(input);
            }

            // A slide, a wall jump, or a roll carried by its animation, keeps its direction until it ends, so the character
            // does not spin around halfway through, and a landing roll after a wall jump tumbles on the way of the launch.
            if (!isSliding && !inWallJump && !IsMovedByAnimation && Mathf.Abs(input) > FacingInputThreshold)
            {
                facingSign = Mathf.Sign(input);
            }

            if (!controlLocked && !scripted && slideAction.WasPressedThisFrame())
            {
                slideRequestedUntil = Time.time + SlideBufferSeconds;
            }

            isRunning = (scripted ? ScriptedRun : runAction.IsPressed()) && Mathf.Abs(input) > FacingInputThreshold;

            // Under a low ceiling there is no room to stand up, so a slide cannot turn into a wall run yet.
            bool canLeaveGround = !isSliding || HasHeadroom();

            if (!isWallRunning && canLeaveGround && CanStartWallRun(input))
            {
                BeginWallRun(EntrySpeed(contactNormal));
            }
            else if (!isWallRunning && canLeaveGround && CanStartSlide())
            {
                // Landing on a steep surface without running keeps only the speed that already points along it.
                BeginWallRun(Vector3.Dot(approachVelocity, UpAlong(contactNormal)));
            }

            if (isWallRunning)
            {
                UpdateWallRun(input);
            }

            // A wall run that ended this frame did not move, so normal movement takes the frame instead of stalling.
            if (!isWallRunning)
            {
                UpdateWalking(input);
            }
        }

        private void LateUpdate()
        {
            ApplyBodyPose();
        }

        //==================== WALKING AND JUMPING =====================
        private void UpdateWalking(float input)
        {
            // Right after a teleport the controller's grounded flag is out of date, so one frame is skipped.
            // The controller's flag belongs to the last move made, so after a platform's carry it reads as airborne. While
            // carried, the player's own last step is what tells: it touched the platform, and they are not rising from a jump.
            bool wasGrounded = isGrounded;
            bool onGround = CarriedByPlatformNow ? walkTouchedGround && verticalSpeed <= 0f : FeetTouched;
            isGrounded = onGround && !treatAsAirborneThisFrame;
            treatAsAirborneThisFrame = false;

            // Read before the grounded speed below replaces it, so the event reports how hard the landing was.
            if (isGrounded && !wasGrounded)
            {
                lastFallHeight = Mathf.Max(airbornePeakY - Height, 0f);
                Landed?.Invoke(Mathf.Max(-verticalSpeed, 0f));
            }

            TrackAirbornePeak();

            if (isGrounded)
            {
                airJumpsLeft = 0;
                if (verticalSpeed < 0f)
                {
                    verticalSpeed = GroundedStickSpeed;
                }
            }

            // The controller also reports steep slopes as ground, so a wall jump only ends on ground that can be walked on.
            if (inWallJump && isGrounded && verticalSpeed <= 0f && StandingOnWalkableGround())
            {
                inWallJump = false;
                ReportWallJump("landed on the ground without reaching a wall");
            }

            if (isSliding)
            {
                UpdateGroundSlide(input);
            }
            else if (CanStartGroundSlide(input))
            {
                BeginGroundSlide(input);
            }

            // A jump needs room to stand up, so under a low ceiling the press is ignored.
            if (JumpPressedThisFrame() && (!isSliding || TryEndGroundSlide(input)))
            {
                if (isGrounded)
                {
                    verticalSpeed = JumpSpeed();
                    Jumped?.Invoke(true);
                }
                else if (airJumpsLeft > 0)
                {
                    airJumpsLeft--;
                    verticalSpeed = JumpSpeed();
                    Jumped?.Invoke(false);
                }
            }

            verticalSpeed -= gravity * Time.deltaTime;

            float horizontal;
            if (inWallJump)
            {
                // The launch alone carries the player across, whichever key is held, so a wall jump always heads
                // for the opposite wall and never turns back to the one just left.
                horizontal = wallJumpVelocityX;
            }
            else if (isSliding)
            {
                horizontal = slideDirection * slideSpeed;
            }
            else if (!isGrounded)
            {
                // Air control: a held key steers the momentum the player already has instead of replacing it. With no key
                // held the momentum fades the way speed left over from a wall run always has, so it is kept, not stopped.
                // Just after letting go of a wall, a key still held toward it waits until the push away is spent, so the
                // player always drops clear of the wall instead of sliding down against it.
                float steer = input * letGoSign < 0f ? 0f : input;
                if (Mathf.Abs(steer) > FacingInputThreshold)
                {
                    float target = steer * (isRunning ? runSpeed : moveSpeed);
                    airVelocityX = Mathf.MoveTowards(airVelocityX, target, AirAcceleration() * Time.deltaTime);
                }
                else
                {
                    airVelocityX *= Mathf.Exp(-CarriedMomentumDecay * Time.deltaTime);
                }

                // The ground's leftover speed fades exactly as before, so a frame back on the ground carries on unchanged.
                carriedX *= Mathf.Exp(-CarriedMomentumDecay * Time.deltaTime);
                horizontal = airVelocityX;
                if (airVelocityX * letGoSign <= LetGoSpentSpeed)
                {
                    letGoSign = 0f;
                }
            }
            else
            {
                // Speed left over from a wall run or a slide fades out so the change to normal control is smooth.
                carriedX *= Mathf.Exp(-CarriedMomentumDecay * Time.deltaTime);
                horizontal = input * (isRunning ? runSpeed : moveSpeed) + carriedX;
                if (IsMovedByAnimation)
                {
                    horizontal = WithAnimationMotion(horizontal);
                }
            }

            // Whatever moves the player on the ground, in a slide or in a wall jump is the momentum the air starts from.
            // On a moving platform the air also starts from the platform's own speed, so a jump from it lands where it aims.
            if (isGrounded || inWallJump || isSliding)
            {
                airVelocityX = horizontal + (isGrounded && CarriedByPlatformNow ? carriedVelocity.x : 0f);
                letGoSign = 0f;
            }

            // The movement actually made last frame. The frame that touches a surface is blocked by it,
            // so a wall run started next frame uses this, not the blocked result.
            approachVelocity = controller.velocity;

            Vector3 velocity = new Vector3(horizontal, verticalSpeed * gravitySign, 0f);
            if (MovementPath != null)
            {
                velocity = MovementPath.Steer(transform.position, velocity, Time.deltaTime);
            }

            CollisionFlags hits = controller.Move(velocity * Time.deltaTime);
            walkTouchedGround = (hits & FeetSide) != 0;
            slideBlocked = isSliding && (hits & CollisionFlags.Sides) != 0;
            if (!isSliding && (hits & CollisionFlags.Sides) != 0 && Mathf.Abs(horizontal) > FacingInputThreshold)
            {
                pushedIntoSideFrame = Time.frameCount;
                pushedIntoSideSign = Mathf.Sign(horizontal);
            }
        }

        // The animation sets the pace along the way the player faces. Keys held that way only count when they are faster;
        // keys held the other way wait until the animation ends.
        private float WithAnimationMotion(float horizontal)
        {
            float along = Mathf.Max(animationMotionX * facingSign, 0f);
            return facingSign * Mathf.Max(horizontal * facingSign, along);
        }

        // How quickly the keys change the sideways speed in the air, in units per second squared.
        private float AirAcceleration()
        {
            return Mathf.Max(runSpeed, moveSpeed) / airControlSeconds;
        }

        //==================== FALL HEIGHT =====================
        // On the ground the fall starts where the player stands; in the air it starts at the highest point reached.
        private void TrackAirbornePeak()
        {
            float height = Height;
            airbornePeakY = isGrounded ? height : Mathf.Max(airbornePeakY, height);
        }

        // Starts measuring a fall from here, after anything that moved the player without a fall: a wall run, a swap, a reset.
        private void RestartFallMeasurement()
        {
            airbornePeakY = Height;
        }

        //==================== SLIDE =====================
        private bool CanStartGroundSlide(float input)
        {
            return slideEnabled
                   && Time.time <= slideRequestedUntil
                   && Time.time >= slideReadyAt
                   && isGrounded
                   && !inWallJump
                   && StandingOnWalkableGround()
                   && Mathf.Abs(SlideEntryVelocity(input)) >= minSlideEntrySpeed;
        }

        private void BeginGroundSlide(float input)
        {
            float arrivalSpeed = SlideEntryVelocity(input);
            isSliding = true;
            slideDirection = Mathf.Sign(arrivalSpeed);
            slideSpeed = Mathf.Abs(arrivalSpeed) * slideBoost;
            slideBlocked = false;
            slideRequestedUntil = float.NegativeInfinity;
            carriedX = 0f;

            SetCapsuleHeight(Mathf.Max(slideHeight, controller.radius * 2f));
            SlideStarted?.Invoke();
        }

        // The speed a slide starts from: how fast the player really moves along the ground. When the player is pushing
        // into something they would fit under while sliding, like the front of a low hood, it is the speed the keys ask
        // for instead, so a jump that ends against the hood can still slide under it without backing off first.
        private float SlideEntryVelocity(float input)
        {
            float actual = controller.velocity.x;
            float held = input * (isRunning ? runSpeed : moveSpeed);
            bool pushing = Time.frameCount - pushedIntoSideFrame <= 1
                           && Mathf.Abs(input) > FacingInputThreshold
                           && Mathf.Sign(held) == pushedIntoSideSign
                           && Mathf.Abs(held) > Mathf.Abs(actual);

            return pushing && SlideFitsAhead(pushedIntoSideSign) ? held : actual;
        }

        // Whether the slide capsule has room to move forward from here. A wall or a barrier stops it; a gap under a
        // hood does not. The bottom is raised a little so the floor itself never counts.
        private bool SlideFitsAhead(float direction)
        {
            float height = Mathf.Max(slideHeight, controller.radius * 2f);
            Vector3 feet = WorldPoint(standingCenter) - Up * (standingHeight * 0.5f);
            Vector3 top = feet + Up * (height - controller.radius);
            Vector3 bottom = feet + Up * Mathf.Min(controller.radius + controller.skinWidth + SlideProbeLift, height - controller.radius);
            float distance = controller.radius + controller.skinWidth;
            int hits = Physics.CapsuleCastNonAlloc(bottom, top, controller.radius * HeadroomRadiusScale, Vector3.right * direction, headroomBuffer, distance, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits; i++)
            {
                if (headroomBuffer[i].collider.transform != transform)
                {
                    return false;
                }
            }

            return true;
        }

        private void UpdateGroundSlide(float input)
        {
            slideSpeed = Mathf.MoveTowards(slideSpeed, slideEndSpeed, slideFriction * Time.deltaTime);

            bool spent = slideSpeed <= slideEndSpeed || slideBlocked;
            bool leftTheGround = !isGrounded && !StandingOnWalkableGround();
            if ((spent || leftTheGround) && TryEndGroundSlide(input))
            {
                return;
            }

            // Still here means something overhead stops the player standing, so the keys choose the way out.
            if (spent)
            {
                slideSpeed = slideEndSpeed;
                if (Mathf.Abs(input) > FacingInputThreshold)
                {
                    slideDirection = Mathf.Sign(input);
                    facingSign = slideDirection;
                }
            }
        }

        // Stands up if there is room, handing the slide's speed to normal movement so it fades instead of snapping.
        private bool TryEndGroundSlide(float input)
        {
            if (!HasHeadroom())
            {
                return false;
            }

            carriedX = slideDirection * slideSpeed - input * (isRunning ? runSpeed : moveSpeed);
            StopSliding();
            return true;
        }

        // Puts the capsule back straight away. Callers check for headroom first when it matters.
        private void StopSliding()
        {
            if (!isSliding)
            {
                return;
            }

            isSliding = false;
            slideSpeed = 0f;
            slideBlocked = false;
            slideReadyAt = Time.time + SlideCooldownSeconds;
            SetCapsuleHeight(standingHeight);
            SlideEnded?.Invoke();
        }

        // Changes the height of the capsules while keeping the feet where they are.
        private void SetCapsuleHeight(float height)
        {
            float lowered = (standingHeight - height) * 0.5f;
            controller.height = height;
            controller.center = standingCenter + Vector3.down * lowered;

            if (bodyCollider != null)
            {
                bodyCollider.height = colliderStandingHeight - (standingHeight - height);
                bodyCollider.center = colliderStandingCenter + Vector3.down * lowered;
            }
        }

        // Whether the full standing capsule would fit here. The player's own colliders do not count.
        private bool HasHeadroom()
        {
            float extraHeight = standingHeight - controller.height;
            Vector3 feet = WorldPoint(standingCenter) - Up * (standingHeight * 0.5f);
            Vector3 headSphere = feet + Up * (controller.height - controller.radius);
            int hits = Physics.SphereCastNonAlloc(headSphere, controller.radius * HeadroomRadiusScale, Up, headroomBuffer, extraHeight + controller.skinWidth, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits; i++)
            {
                if (headroomBuffer[i].collider.transform != transform)
                {
                    return false;
                }
            }

            return true;
        }

        //==================== WALL RUN: STARTING =====================
        // The controller reports every surface it touches while moving. Remember steep, marked ones.
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!wallRunEnabled || !IsRunnable(hit.collider, hit.normal))
            {
                return;
            }

            contactNormal = Flatten(hit.normal);
            contactCollider = hit.collider;
            contactTime = Time.time;
        }

        // The surface angle is the angle between the surface normal and world up, which equals the surface's tilt
        // from flat ground: 0 is a floor, 90 a vertical wall, above 90 an overhang. Below the Slope Limit it is ground.
        private bool IsRunnable(Collider other, Vector3 normal)
        {
            WallRunSurface surface = other.GetComponentInParent<WallRunSurface>();
            if (surface == null || !surface.AllowWallRun)
            {
                return false;
            }

            float angle = Vector3.Angle(normal, Up);
            return angle > controller.slopeLimit && angle <= maxWallRunSurfaceAngle;
        }

        // The game plane is XY, so surface normals are kept in it.
        private Vector3 Flatten(Vector3 normal)
        {
            normal.z = 0f;
            return normal.sqrMagnitude > 0.0001f ? normal.normalized : Up;
        }

        private bool TouchedRecently()
        {
            return Time.time - contactTime <= ContactGraceSeconds;
        }

        // The surface just left cannot be grabbed again straight away; a different surface can.
        private bool BlockedAsSameWall()
        {
            return Time.time < cooldownUntil && Vector3.Dot(contactNormal, lastWallNormal) > SameWallDot;
        }

        private bool CanStartWallRun(float input)
        {
            if (!wallRunEnabled || !TouchedRecently() || BlockedAsSameWall())
            {
                return false;
            }

            // During a wall jump, actually touching another surface while moving into it is enough.
            if (inWallJump)
            {
                return Vector3.Dot(approachVelocity, contactNormal) < 0f;
            }

            return isRunning && PushingInto(contactNormal, input) && EntrySpeed(contactNormal) >= MinEntrySpeed;
        }

        // The Character Controller does not slide down surfaces steeper than its Slope Limit; it just stops on them.
        // Resting on a marked steep surface with no walkable ground below therefore starts a slide down it.
        private bool CanStartSlide()
        {
            if (!wallRunEnabled || !TouchedRecently() || BlockedAsSameWall())
            {
                return false;
            }

            return contactNormal.y * gravitySign > MinSlideNormalY && !StandingOnWalkableGround();
        }

        // True when the player's input points into the surface rather than away from it.
        private static bool PushingInto(Vector3 normal, float input)
        {
            return input * normal.x < 0f;
        }

        // The approach speed turned along the surface, not reduced to its upward share.
        private float EntrySpeed(Vector3 normal)
        {
            return Mathf.Max(Mathf.Abs(approachVelocity.x), Vector3.Dot(approachVelocity, UpAlong(normal)));
        }

        private void BeginWallRun(float speedAlongSurface)
        {
            if (inWallJump)
            {
                ReportWallJump($"reached {contactCollider.name} after {Time.time - wallJumpTime:F2} s at {speedAlongSurface:F1} u/s");
            }

            StopSliding();
            isWallRunning = true;
            isGrounded = false;
            inWallJump = false;
            wallNormal = contactNormal;
            surfaceDistance = controller.radius;
            surfaceSpeed = speedAlongSurface;
            verticalSpeed = 0f;
            carriedX = 0f;
            ranOnThisWall = isRunning;
            letGoSign = 0f;
        }

        //==================== WALL RUN: ON THE SURFACE =====================
        // On a wall either movement key keeps the run going, so changing hands must not drop the player: both keys held
        // together read as nothing, and so does the moment between letting go of one and pressing the other. The last key
        // counts until no key is held any more, and for a short grace after that.
        private float HeldOnWall(float input)
        {
            if (Mathf.Abs(input) > FacingInputThreshold)
            {
                lastWallInput = input;
                wallKeyHeldAt = Time.time;
                return input;
            }

            if (AnyMoveKeyHeld())
            {
                wallKeyHeldAt = Time.time;
            }

            return Time.time - wallKeyHeldAt <= WallKeyGraceSeconds ? lastWallInput : input;
        }

        private bool AnyMoveKeyHeld()
        {
            foreach (InputControl control in moveAction.controls)
            {
                if (control is ButtonControl key && key.isPressed)
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateWallRun(float input)
        {
            // Look at the surface in front of the body again every frame, so a curve is followed.
            Vector3 center = WorldPoint(controller.center);
            float probeLength = controller.height * 0.5f + SurfaceProbeDistance;
            bool onSurface = Physics.Raycast(center, -wallNormal, out RaycastHit probe, probeLength, ~0, QueryTriggerInteraction.Ignore)
                             && IsRunnable(probe.collider, probe.normal);

            if (onSurface)
            {
                wallNormal = Flatten(probe.normal);
                surfaceDistance = Vector3.Dot(center - probe.point, wallNormal);
            }

            // Sliding all the way down puts the player back on walkable ground.
            bool slidOff = surfaceSpeed <= 0f && StandingOnWalkableGround();
            if (!onSurface || slidOff)
            {
                // Running off the top: still moving up the surface when it ran out.
                bool ranOffTop = !onSurface && surfaceSpeed > 0f && AlongSurface().y * gravitySign > 0f;
                EndWallRun(input);
                if (ranOffTop)
                {
                    LiftOffTheTop();
                }

                return;
            }

            // Jumping is the way to leave a surface on purpose.
            if (JumpPressedThisFrame())
            {
                WallJump(input);
                return;
            }

            // Letting go of the movement keys lets go of the surface. Only once the player has run on it, so a surface reached
            // without running, such as a steep slope landed on, is still slid down and can be run up.
            ranOnThisWall |= isRunning;
            if (ranOnThisWall && Mathf.Abs(input) <= FacingInputThreshold)
            {
                LetGo(input);
                return;
            }

            // Run plus either movement key keeps running along the surface, so a key still held from the last wall
            // keeps the run going. Without run (released on the wall, or a surface not run on yet) the player stays on the
            // surface, still running against it, and is dragged slowly down it.
            float targetSpeed = isRunning ? runSpeed : -wallSlideSpeed;
            surfaceSpeed = Mathf.MoveTowards(surfaceSpeed, targetSpeed, SurfaceAcceleration * Time.deltaTime);

            // Pull toward the surface only to close a gap, for example where it curves away. A constant push
            // while already touching blocks the controller, which refuses to move sideways into a steep slope.
            float touching = HalfSegment() * Mathf.Abs(wallNormal.y) + controller.radius + controller.skinWidth;
            float gap = Mathf.Max(surfaceDistance - touching, 0f);
            float stick = Mathf.Min(gap / Time.deltaTime, StickSpeed);

            Vector3 velocity = AlongSurface() * surfaceSpeed - wallNormal * stick;
            CollisionFlags flags = controller.Move(velocity * Time.deltaTime);

            // Running into a ceiling ends the run like a jump that hits its head, so the player drops
            // instead of being held against it.
            if (surfaceSpeed > 0f && (flags & HeadSide) != 0 && CeilingOverhead())
            {
                surfaceSpeed = 0f;
                EndWallRun(input);
            }
        }

        // True when something facing down, and not itself a surface that can be run on, is right above the head.
        private bool CeilingOverhead()
        {
            Vector3 center = WorldPoint(controller.center);
            float reach = controller.height * 0.5f + controller.skinWidth + CeilingProbeDistance;
            return Physics.Raycast(center, Up, out RaycastHit hit, reach, ~0, QueryTriggerInteraction.Ignore)
                   && hit.normal.y * gravitySign < -MinCeilingNormalY
                   && !IsRunnable(hit.collider, hit.normal);
        }

        // The controller's own grounded flag also fires on steep slopes, so the ground below is checked directly.
        private bool StandingOnWalkableGround()
        {
            Vector3 center = WorldPoint(controller.center);
            float reach = controller.height * 0.5f + controller.skinWidth + GroundProbeDistance;
            if (!Physics.Raycast(center, -Up, out RaycastHit ground, reach, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            return Vector3.Angle(ground.normal, Up) <= controller.slopeLimit;
        }

        // Half the length of the straight middle part of the capsule.
        private float HalfSegment()
        {
            return Mathf.Max(controller.height * 0.5f - controller.radius, 0f);
        }

        // The direction straight up the current surface.
        private Vector3 AlongSurface()
        {
            return UpAlong(wallNormal);
        }

        // The direction straight up a surface with the given normal.
        private Vector3 UpAlong(Vector3 normal)
        {
            return Vector3.ProjectOnPlane(Up, normal).normalized;
        }

        // Hands the speed along the surface back to normal movement as an ordinary velocity, so nothing is lost.
        private void EndWallRun(float input)
        {
            Vector3 velocity = AlongSurface() * surfaceSpeed;
            verticalSpeed = velocity.y * gravitySign;
            carriedX = velocity.x - input * (isRunning ? runSpeed : moveSpeed);
            airVelocityX = velocity.x;

            isWallRunning = false;
            surfaceSpeed = 0f;
            lastWallNormal = wallNormal;
            cooldownUntil = Time.time + SameWallCooldownSeconds;
            RestartFallMeasurement();
        }

        // Letting go: a small push straight away from the surface, so the player drops clear of it and falls. The push fades
        // like any momentum in the air and comes to rest Let Go Push Distance away; a key still held toward the surface waits
        // until then. Whatever speed the run had is kept, so letting go while running up still rises a little before the fall.
        private void LetGo(float input)
        {
            float push = letGoPushDistance * CarriedMomentumDecay * wallNormal.x;
            EndWallRun(input);
            airVelocityX += push;
            carriedX += push;
            letGoSign = Mathf.Sign(wallNormal.x);
        }

        // Running off the top of a surface keeps its upward speed and adds Wall Top Lift of height, so the player clears the
        // ledge instead of only just reaching it. Worked out from gravity, so the extra height is the same at any run speed,
        // and nothing is moved directly.
        private void LiftOffTheTop()
        {
            if (verticalSpeed <= 0f)
            {
                return;
            }

            verticalSpeed = Mathf.Sqrt(verticalSpeed * verticalSpeed + 2f * gravity * wallTopLift);
        }

        //==================== WALL JUMP =====================
        // Launches away from the surface, keeping any upward speed. Another wall is only grabbed if the capsule touches it.
        private void WallJump(float input)
        {
            float upwardSpeed = Mathf.Max(AlongSurface().y * gravitySign * surfaceSpeed, 0f);
            float awaySign = Mathf.Sign(wallNormal.x);
            EndWallRun(input);

            verticalSpeed = Mathf.Max(JumpSpeed(), upwardSpeed);
            carriedX = 0f;
            inWallJump = true;
            wallJumpVelocityX = awaySign * wallJumpAwaySpeed;

            // The player now faces the launch, so whatever follows it, such as the landing roll, continues that way.
            facingSign = awaySign;
            wallJumpTime = Time.time;

            ScanForOppositeWall(awaySign);
            WallJumped?.Invoke();
        }

        // Debug only: looks straight ahead along the launch to show whether a wall lies there. It never attaches the player.
        private void ScanForOppositeWall(float awaySign)
        {
            scanFrom = WorldPoint(controller.center);
            Vector3 direction = new Vector3(awaySign, 0f, 0f);
            scanFoundWall = Physics.SphereCast(scanFrom, controller.radius * 0.9f, direction, out RaycastHit hit, WallJumpScanDistance, ~0, QueryTriggerInteraction.Ignore)
                            && IsRunnable(hit.collider, hit.normal);

            if (scanFoundWall)
            {
                scanTo = scanFrom + direction * hit.distance;
                ReportWallJump($"jumped toward {hit.collider.name}, {hit.distance:F1} units ahead");
            }
            else
            {
                scanTo = scanFrom + direction * WallJumpScanDistance;
                ReportWallJump($"jumped; no wall run surface within {WallJumpScanDistance:F0} units, the player will fall");
            }
        }

        private void ReportWallJump(string message)
        {
            lastWallJump = message;
            if (logWallJumps)
            {
                Debug.Log($"[Wall jump] {name} {message}", this);
            }
        }

        //==================== BODY =====================
        // Turns the body to match the surface and rests its feet on it, then eases it back upright afterwards.
        private void ApplyBodyPose()
        {
            float blend = 1f - Mathf.Exp(-bodyTurnSpeed * Time.deltaTime);
            Vector3 targetNormal = isWallRunning ? wallNormal : Up;
            tiltNormal = Vector3.Slerp(tiltNormal, targetNormal, blend).normalized;
            attachWeight = Mathf.Lerp(attachWeight, isWallRunning ? 1f : 0f, blend);
            bodyDrop = Mathf.Lerp(bodyDrop, isSliding ? slideBodyDrop : 0f, blend);

            Quaternion tilt = Quaternion.FromToRotation(Up, tiltNormal) * Flip;

            if (body == null)
            {
                transform.rotation = tilt;
                return;
            }

            // The controller capsule stays upright, so a turned body would sink into the surface.
            // Lifting it by the missing distance keeps the lowest point of the capsule on the surface.
            Vector3 bodyUp = tilt * Vector3.up;
            float reach = HalfSegment() * Mathf.Abs(Vector3.Dot(bodyUp, wallNormal)) + controller.radius;
            float lift = Mathf.Max(reach - surfaceDistance, 0f) * attachWeight;

            // The controller rests a skin width above whatever it stands on, so on the ground the body is lowered by it to
            // put the feet on the floor. On a wall the lift above already measures the real distance to the surface.
            float skin = controller.skinWidth * (1f - attachWeight);

            // Measured from the standing capsule: a slide lowers the body smoothly by Body Drop, never in one jump.
            body.SetPositionAndRotation(WorldPoint(standingCenter) + wallNormal * lift - Up * (bodyDrop + skin), tilt);
        }

        // A smooth swap keeps momentum, but the player is now somewhere else. A wall run only continues if a runnable
        // surface is right against the body at the new position; otherwise its speed is handed to normal movement, so
        // the player is never pulled onto a wall it has not reached. A wall jump was heading for a wall near the old
        // position, so it ends here; its sideways speed is kept and fades out under normal control.
        private void OnMovedBySwap(float input)
        {
            RestartFallMeasurement();
            if (isWallRunning && !SurfaceTouchingAfterSwap())
            {
                EndWallRun(input);
            }

            if (!inWallJump)
            {
                return;
            }

            inWallJump = false;
            carriedX = wallJumpVelocityX;
            airVelocityX = wallJumpVelocityX;
            ReportWallJump("ended by a swap");
        }

        // True when a surface that can be run on, facing the same way as the current one, is touching the body.
        private bool SurfaceTouchingAfterSwap()
        {
            Vector3 center = WorldPoint(controller.center);
            float touching = HalfSegment() * Mathf.Abs(wallNormal.y) + controller.radius + controller.skinWidth;
            return Physics.Raycast(center, -wallNormal, out RaycastHit hit, touching + SwapReattachTolerance, ~0, QueryTriggerInteraction.Ignore)
                   && IsRunnable(hit.collider, hit.normal);
        }

        //==================== PUBLIC API =====================
        /// <summary>Gives one extra jump that works in mid-air. Landing removes it if unused.</summary>
        public void GrantAirJump()
        {
            airJumpsLeft = 1;
            treatAsAirborneThisFrame = true;
            RestartFallMeasurement();
        }

        /// <summary>Removes all momentum, called after a swap or a reset. A slide ends too unless there is no room to stand.</summary>
        public void ResetMotion()
        {
            verticalSpeed = 0f;
            carriedX = 0f;
            airVelocityX = 0f;
            letGoSign = 0f;
            animationMotionFrame = -1;
            pushedIntoSideFrame = -1;
            surfaceSpeed = 0f;
            isWallRunning = false;
            inWallJump = false;
            slideSpeed = 0f;
            RestartFallMeasurement();
            if (isSliding && HasHeadroom())
            {
                StopSliding();
            }
        }

        // A lock ignores the button, so a press during it cannot start a jump as soon as it ends.
        private bool JumpPressedThisFrame()
        {
            return !controlLocked && !ScriptedMove.HasValue && jumpAction.WasPressedThisFrame();
        }

        private float JumpSpeed()
        {
            return Mathf.Sqrt(2f * gravity * jumpHeight);
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            if (!drawGizmos)
            {
                return;
            }

            // The last wall jump scan: green reached a wall run surface, red found nothing to land on.
            if (scanFrom != scanTo)
            {
                Gizmos.color = scanFoundWall ? Color.green : Color.red;
                Gizmos.DrawLine(scanFrom, scanTo);
                Gizmos.DrawWireSphere(scanTo, controller != null ? controller.radius * 0.9f : 0.45f);
            }

            if (!isWallRunning)
            {
                return;
            }

            Vector3 origin = transform.position;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(origin, origin + wallNormal * 1.5f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(origin, origin + AlongSurface() * 1.5f);
        }
    }
}
