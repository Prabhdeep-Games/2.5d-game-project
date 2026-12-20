using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;

namespace TheSpaceBetween
{
    /// <summary>
    /// The collapse of the Falling Bridge in L07: an authored sequence on the real bridge pieces, so every attempt plays
    /// the same way and every gap is one the player can make.
    ///
    /// When the player enters the Trigger box, a deep impact shakes the camera and the bridge, and a collapse front starts
    /// behind the player. The front moves along X at a speed that keeps a running player about Target Gap ahead of it: it
    /// speeds up when they pull away and slows down when it is close, within Minimum and Maximum Speed. It reads as a chase
    /// without ever catching someone who keeps running; stopping for long does get caught. Each piece reacts by its kind:
    /// - Behind: strains for Behind Strain Seconds after the impact, then falls (the section the player just crossed).
    /// - Front: strains (tilts about its hinge, shivers, its supports bend) as the front crosses it, and falls when the
    ///   front reaches its far end.
    /// - Gap: strains briefly and drops once the player is within Open Distance of it, so a jump must be made there.
    /// - Last: holds until the player has left it to the right in the air (the final leap), then falls, and every piece
    ///   still standing follows in a cascade.
    /// Any piece can also Sag: lurch down by Sag Distance when the player passes Sag At X, and then hold there.
    ///
    /// A falling piece loses its colliders at once, swings about its hinge end, drops and is hidden far below. A reset
    /// of any room in Reset With puts the whole bridge back. Once the player stands in the Checkpoint Room (the platform
    /// after the leap), the Pit Hazards send a fall back there instead of to the start of the run.
    ///
    /// Only running gets the player across. Once the front is moving, a player who walks or stands on a collapsing
    /// piece (grounded and not holding run) for Walk Grace seconds feels it give way under them: it cracks for Give Way
    /// Seconds and drops. Running drains the meter again, so a brief stumble is forgiven; a stroll is not.
    ///
    /// Began, Piece Fell, Cascade Started and Restored let other parts of the level (the machinery) follow the collapse.
    ///
    /// The camera shake is a Cinemachine Impulse (the follow camera has the listener). The camera also pushes in slowly
    /// over the last stretch (from Push In From X) and lets go at the final leap. Every sound slot may be left empty, in
    /// which case that moment is silent. It runs on game time, so it slows with slow motion and stops while paused.
    ///
    /// It also decides when the level's Tutorial Guide may flash RUN (put this in that hint's Only While): from the moment
    /// the player really has control after the impact until they run.
    /// </summary>
    public sealed class BridgeCollapse : MonoBehaviour, TutorialGuide.IHintCondition
    {
        private const float RunningSpeed = 6.5f;       // Faster than a walk: the player has answered the RUN prompt.
        private const float PushInHoldSeconds = 60f;   // Held until the final leap lets it go.
        private const float LeftPieceMargin = 0.1f;    // How far past a piece's end the player must be to have left it.
        private const float ShiverFrequency = 31f;
        private const float SagOvershoot = 1.12f;

        /// <summary>How a piece takes part in the collapse.</summary>
        public enum PieceKind
        {
            Behind,
            Front,
            Gap,
            Last
        }

        /// <summary>Where the collapse is.</summary>
        public enum CollapseState
        {
            Waiting,
            Collapsing,
            Done
        }

        private enum Phase
        {
            Standing,
            Straining,
            Falling,
            Gone
        }

        /// <summary>One piece of the bridge that collapses.</summary>
        [System.Serializable]
        public sealed class Piece
        {
            [Tooltip("The piece. Its deck, girders, rails and supports are its children; every collider, renderer and light under it goes with it.")]
            public Transform body;

            [Tooltip("Behind: falls after the impact. Front: strains as the collapse front crosses it and falls when the front reaches its far end. Gap: drops ahead of the player, leaving a gap to jump. Last: falls once the player has left it in the air (the final leap); every piece still standing follows.")]
            public PieceKind kind = PieceKind.Front;

            [Tooltip("The end it swings about when it falls (and tilts about while it strains). On: the right end (+X), so the left end drops. Off: the left end.")]
            public bool hingeRight = true;

            [Tooltip("Gap: drops once the player is this close to its near (left) end, along X.")]
            [Min(0f)] public float openDistance = 9f;

            [Tooltip("Lurches down by this much, and holds there, when the player passes Sag At X. 0: no sag.")]
            [Min(0f)] public float sagDistance;

            [Tooltip("Where along X the player starts the sag.")]
            public float sagAtX;

            [Tooltip("Supports that bend while the piece strains. Each turns about its own pivot, so put the pivot where it meets the deck.")]
            public Transform[] supports = new Transform[0];
        }

        // What a piece is doing, and what is needed to put it back.
        private sealed class PieceRuntime
        {
            public Vector3 restPosition;
            public Quaternion restRotation;
            public float left;
            public float right;
            public float top;
            public Collider[] colliders = new Collider[0];
            public bool[] collidersOn = new bool[0];
            public Renderer[] renderers = new Renderer[0];
            public bool[] renderersOn = new bool[0];
            public Light[] lights = new Light[0];
            public bool[] lightsOn = new bool[0];
            public Quaternion[] supportRest = new Quaternion[0];
            public Phase phase;
            public float phaseStart;
            public float strainSeconds;
            public float tilt;
            public float sag;
            public bool sagStarted;
            public float sagStart;
            public float angle;
            public float angularSpeed;
            public float drop;
            public float dropSpeed;
            public float fallAt = -1f;
            public float shiverPhase;
            public bool displaced;
        }

        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The collapse starts when the player enters this box.")]
        [SerializeField] private BoxCollider trigger;

        [Tooltip("Rooms whose reset puts the whole bridge back: the run's own section, and the one before it.")]
        [SerializeField] private List<RoomReset> resetWith = new List<RoomReset>();

        [Tooltip("The section after the final leap. Once the player stands in it, the Pit Hazards return a fall there instead of to the start of the run.")]
        [SerializeField] private RoomReset checkpointRoom;

        [Tooltip("The hazards at the bottom of the chasm.")]
        [SerializeField] private List<TraversalHazard> pitHazards = new List<TraversalHazard>();

        //==================== PIECES =====================
        [Header("Pieces")]
        [Tooltip("The pieces that collapse, in route order along X.")]
        [SerializeField] private List<Piece> pieces = new List<Piece>();

        //==================== IMPACT =====================
        [Header("Impact")]
        [Tooltip("Game seconds every piece shivers after the impact.")]
        [SerializeField, Min(0f)] private float impactShiverSeconds = 0.8f;

        [Tooltip("Game seconds a Behind piece strains after the impact before it falls.")]
        [SerializeField, Min(0f)] private float behindStrainSeconds = 0.55f;

        [Tooltip("How far a straining piece shivers, in world units.")]
        [SerializeField, Min(0f)] private float shiverAmount = 0.03f;

        //==================== COLLAPSE FRONT =====================
        [Header("Collapse Front")]
        [Tooltip("Where along X the front starts: the near end of the first Front piece.")]
        [SerializeField] private float frontStartX = 22f;

        [Tooltip("Game seconds after the impact before the front starts moving.")]
        [SerializeField, Min(0f)] private float frontDelay = 1.2f;

        [Tooltip("Used instead of Front Delay when a cutscene started the collapse (Begin Now). Counted from the impact, so it covers the rest of the cutscene plus the head start the player gets once control is back.")]
        [SerializeField, Min(0f)] private float cutsceneFrontDelay = 3.5f;

        [Tooltip("Shortest time the RUN prompt is shown once the player has control, in game seconds, so a player who is already holding run still sees it.")]
        [SerializeField, Min(0f)] private float runPromptSeconds = 1f;

        [Tooltip("Speed of the front when the player is exactly Target Gap ahead of it, in units per second.")]
        [SerializeField, Min(0f)] private float baseSpeed = 7f;

        [Tooltip("How much faster the front goes for each unit the player is further ahead than Target Gap (and slower when closer).")]
        [SerializeField, Min(0f)] private float catchUp = 0.6f;

        [Tooltip("How far ahead of the front the player is kept, in units, before the speed limits apply. A runner settles a little further ahead.")]
        [SerializeField, Min(0f)] private float targetGap = 5.5f;

        [Tooltip("Slowest the front moves, in units per second.")]
        [SerializeField, Min(0f)] private float minimumSpeed = 4.5f;

        [Tooltip("Fastest the front moves, in units per second.")]
        [SerializeField, Min(0f)] private float maximumSpeed = 9.5f;

        //==================== STRAIN AND FALL =====================
        [Header("Strain And Fall")]
        [Tooltip("How far a straining piece tilts about its hinge, in degrees, by the time it falls.")]
        [SerializeField, Range(0f, 15f)] private float maximumTilt = 4f;

        [Tooltip("How far the supports of a straining piece bend, in degrees.")]
        [SerializeField, Range(0f, 30f)] private float supportBend = 7f;

        [Tooltip("Game seconds a Gap piece strains before it drops.")]
        [SerializeField, Min(0f)] private float gapStrainSeconds = 0.35f;

        [Tooltip("Game seconds the sag lurch takes, with a small bounce.")]
        [SerializeField, Min(0.05f)] private float sagSeconds = 0.45f;

        [Tooltip("Game seconds between the pieces of the final cascade.")]
        [SerializeField, Min(0f)] private float cascadeStagger = 0.12f;

        [Tooltip("Game seconds a falling piece swings on its hinge before it drops free.")]
        [SerializeField, Min(0f)] private float hingeSeconds = 0.3f;

        [Tooltip("How quickly a falling piece swings, in degrees per second squared.")]
        [SerializeField, Min(0f)] private float swingAcceleration = 160f;

        [Tooltip("Furthest a falling piece swings, in degrees.")]
        [SerializeField, Range(0f, 120f)] private float maximumSwing = 75f;

        [Tooltip("Gravity of a falling piece once it drops free, in units per second squared.")]
        [SerializeField, Min(0f)] private float fallGravity = 25f;

        [Tooltip("A falling piece is hidden once it has dropped this far.")]
        [SerializeField, Min(1f)] private float hideBelow = 45f;

        //==================== CAMERA =====================
        [Header("Camera")]
        [Tooltip("The follow camera's framing, for the push in. Empty means the one in the scene.")]
        [SerializeField] private CameraWallRunFraming framing;

        [Tooltip("The impulse for the impact and the final cascade. The follow camera needs a Cinemachine Impulse Listener.")]
        [SerializeField] private CinemachineImpulseSource impactImpulse;

        [Tooltip("The impulse for each piece that falls, and the sag.")]
        [SerializeField] private CinemachineImpulseSource fallImpulse;

        [SerializeField, Min(0f)] private float impactForce = 1f;

        [SerializeField, Min(0f)] private float fallForce = 0.4f;

        [Tooltip("Force of the shake as a piece cracks, before it falls. 0: no shake.")]
        [SerializeField, Min(0f)] private float strainForce;

        [SerializeField, Min(0f)] private float sagForce = 0.7f;

        [SerializeField, Min(0f)] private float cascadeForce = 0.8f;

        [Tooltip("The camera starts to push in once the player passes this along X.")]
        [SerializeField] private float pushInFromX = 52f;

        [Tooltip("How far the camera pushes in, in units. Negative is closer.")]
        [SerializeField] private float pushInAmount = -5f;

        [Tooltip("Real seconds the push in takes.")]
        [SerializeField, Min(0.01f)] private float pushInSeconds = 2.5f;

        [Tooltip("Real seconds the camera takes to let the push in go at the final leap.")]
        [SerializeField, Min(0.01f)] private float releaseSeconds = 0.8f;

        //==================== EFFECTS =====================
        [Header("Effects")]
        [Tooltip("Debris that falls from a piece as it strains and falls. Optional; it must simulate in world space.")]
        [SerializeField] private ParticleSystem debris;

        [SerializeField, Min(0)] private int debrisOnStrain = 10;

        [SerializeField, Min(0)] private int debrisOnFall = 40;

        [Tooltip("Sparks where a falling piece tears at its hinge. Optional; it must simulate in world space.")]
        [SerializeField] private ParticleSystem sparks;

        [SerializeField, Min(0)] private int sparksOnFall = 24;

        //==================== SOUND =====================
        [Header("Sound")]
        [Tooltip("Plays every collapse sound. Empty slots below are silent.")]
        [SerializeField] private AudioSource source;

        [Tooltip("The deep impact that starts the collapse.")]
        [SerializeField] private AudioClip impactClip;

        [Tooltip("A piece starting to strain.")]
        [SerializeField] private AudioClip crackClip;

        [Tooltip("Metal under stress: a piece sagging.")]
        [SerializeField] private AudioClip stressClip;

        [Tooltip("A piece giving way.")]
        [SerializeField] private AudioClip fallClip;

        [Tooltip("A fallen piece landing far below.")]
        [SerializeField] private AudioClip debrisClip;

        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        //==================== PANIC =====================
        [Header("Panic")]
        [Tooltip("Game seconds the player may walk or stand on a collapsing piece (grounded, not holding run) once the front is moving, before that piece gives way under them.")]
        [SerializeField, Min(0.1f)] private float walkGrace = 0.8f;

        [Tooltip("How fast running drains the walk meter again, in seconds of walking forgiven per second of running.")]
        [SerializeField, Min(0f)] private float walkRecovery = 1.5f;

        [Tooltip("Seconds a piece cracks and shivers under a walking player before it drops.")]
        [SerializeField, Min(0f)] private float giveWaySeconds = 0.3f;

        //==================== EVENTS =====================
        [Header("Events")]
        [Tooltip("Invoked at the impact, on every attempt: the bridge begins to fall apart.")]
        [SerializeField] private UnityEvent beganEvent;

        [Tooltip("Invoked at the final leap, as the last pieces follow.")]
        [SerializeField] private UnityEvent finalLeapEvent;

        [Tooltip("Invoked when a restart has put the bridge back.")]
        [SerializeField] private UnityEvent restoredEvent;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Write each step of the collapse to the Console.")]
        [SerializeField] private bool logCollapse;

        [ReadOnly, SerializeField] private CollapseState state = CollapseState.Waiting;
        [ReadOnly, SerializeField] private float frontX;
        [ReadOnly, SerializeField] private float frontSpeed;
        [ReadOnly, SerializeField] private int fallen;
        [ReadOnly, SerializeField] private float walkMeter;
        [ReadOnly, SerializeField] private int giveWays;
        [ReadOnly, SerializeField] private int attempts;

        private readonly List<PieceRuntime> runtime = new List<PieceRuntime>();
        private readonly List<RoomReset> hazardRooms = new List<RoomReset>();
        private readonly List<int> cascadeOrder = new List<int>();
        private bool frontActive;
        private bool pushedIn;
        private bool hazardsAtCheckpoint;
        private bool captured;
        private float startedAt;
        private float headStart;
        private float shiverUntil;
        private bool askToRun;
        private float inControlSince = -1f;

        /// <summary>The impact: the collapse has begun.</summary>
        public event System.Action Began;

        /// <summary>A piece has started to fall (its index).</summary>
        public event System.Action<int> PieceFell;

        /// <summary>The final leap: every piece still standing follows the last one (its index).</summary>
        public event System.Action<int> CascadeStarted;

        /// <summary>The whole bridge is back and the collapse waits for the trigger again.</summary>
        public event System.Action Restored;

        public CollapseState State => state;

        /// <summary>Seconds of walking counted against the player on the collapsing bridge.</summary>
        public float WalkMeter => walkMeter;

        /// <summary>How many times a piece has given way under a walking player since the level started.</summary>
        public int GiveWays => giveWays;

        public float WalkGrace => walkGrace;

        public bool HasStarted => state != CollapseState.Waiting;

        /// <summary>Where the collapse front is along X. Only meaningful once it has started.</summary>
        public float FrontX => frontX;

        public bool FrontMoving => frontActive;

        public int PieceCount => pieces.Count;

        public int Fallen => fallen;

        public int Attempts => attempts;

        public PieceKind KindOf(int index) => pieces[index].kind;

        public Transform BodyOf(int index) => pieces[index].body;

        /// <summary>A piece's extent along X and its top, as it stands at rest.</summary>
        public float LeftOf(int index) => Runtime(index).left;

        public float RightOf(int index) => Runtime(index).right;

        public float TopOf(int index) => Runtime(index).top;

        /// <summary>True once a piece has given way (falling or already gone).</summary>
        public bool IsDown(int index) => Runtime(index).phase >= Phase.Falling;

        public bool IsStraining(int index) => Runtime(index).phase == Phase.Straining;

        /// <summary>The RUN prompt: never while a cutscene or a menu still holds the controls.</summary>
        public bool IsHintWanted(string hintName) => state == CollapseState.Collapsing && askToRun && inControlSince >= 0f;

        /// <summary>How far a piece has sagged, in units.</summary>
        public float SagOf(int index) => Runtime(index).sag;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (framing == null)
            {
                framing = FindAnyObjectByType<CameraWallRunFraming>();
            }

            frontX = frontStartX;
        }

        // Captured in Start, so every block has built its mesh and collider first.
        private void Start()
        {
            Capture();

            foreach (RoomReset room in resetWith)
            {
                if (room != null)
                {
                    room.WasReset += Restore;
                }
            }
        }

        private void OnDestroy()
        {
            foreach (RoomReset room in resetWith)
            {
                if (room != null)
                {
                    room.WasReset -= Restore;
                }
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (player == null || dt <= 0f)
            {
                return;
            }

            MoveHazardsToCheckpoint();

            if (state == CollapseState.Waiting)
            {
                if (trigger == null || !trigger.bounds.Contains(player.transform.position + Vector3.up * 0.5f))
                {
                    return;
                }

                Begin(frontDelay);
            }

            if (state == CollapseState.Done)
            {
                return;
            }

            float now = Time.time;
            UpdateRunPrompt(now);
            AdvanceFront(dt, now);

            float x = player.transform.position.x;
            CheckPanic(x, now, dt);
            if (!pushedIn && x >= pushInFromX)
            {
                pushedIn = true;
                if (framing != null)
                {
                    framing.Pulse(pushInAmount, 0f, pushInSeconds, PushInHoldSeconds, releaseSeconds);
                }

                Log("camera push in");
            }

            bool anyLeft = false;
            for (int i = 0; i < pieces.Count; i++)
            {
                Decide(i, x, now);
                Animate(i, now, dt);
                anyLeft |= runtime[i].phase != Phase.Gone;
            }

            if (!anyLeft)
            {
                state = CollapseState.Done;
                Log("every piece is gone");
            }
        }

        //==================== THE COLLAPSE =====================
        /// <summary>
        /// Starts the collapse now, as the player entering the Trigger would, but with Cutscene Front Delay before the
        /// front moves: the player stands still through the cutscene and needs time to take in the break and run. For the
        /// drone encounter, whose signal calls it when the drones hit the bridge. Ignored once the collapse has begun.
        /// </summary>
        public void BeginNow()
        {
            if (state == CollapseState.Waiting && player != null)
            {
                Begin(cutsceneFrontDelay);
            }
        }

        private void Begin(float delay)
        {
            if (!captured)
            {
                Capture();
            }

            float now = Time.time;
            state = CollapseState.Collapsing;
            startedAt = now;
            headStart = delay;
            attempts++;
            frontX = frontStartX;
            frontActive = false;
            shiverUntil = now + impactShiverSeconds;
            Play(impactClip);
            Shake(impactImpulse, impactForce);
            walkMeter = 0f;
            askToRun = true;
            inControlSince = -1f;
            Log($"impact (attempt {attempts})");
            Began?.Invoke();
            beganEvent?.Invoke();

            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i].body != null && pieces[i].kind == PieceKind.Behind)
                {
                    Strain(i, now, behindStrainSeconds);
                }
            }
        }

        private void UpdateRunPrompt(float now)
        {
            if (!askToRun)
            {
                return;
            }

            if (player.ControlLocked || TutorialGuide.HiddenByInterface)
            {
                inControlSince = -1f;
                return;
            }

            if (inControlSince < 0f)
            {
                inControlSince = now;
            }

            bool running = player.IsRunning && player.IsGrounded && player.Speed > RunningSpeed;
            askToRun = !running || now - inControlSince < runPromptSeconds;
        }

        // Walking or standing on a collapsing piece fills the meter; running drains it. A full meter breaks the piece.
        private void CheckPanic(float x, float now, float dt)
        {
            if (!frontActive)
            {
                walkMeter = 0f;
                return;
            }

            int under = player.IsGrounded ? PieceUnder(x) : -1;
            if (under >= 0 && !player.IsRunning)
            {
                walkMeter += dt;
            }
            else
            {
                walkMeter = Mathf.Max(0f, walkMeter - dt * walkRecovery);
            }

            if (under < 0 || walkMeter < walkGrace)
            {
                return;
            }

            PieceRuntime r = runtime[under];
            r.phase = Phase.Straining;
            r.phaseStart = now;
            r.strainSeconds = Mathf.Max(0.01f, giveWaySeconds);
            walkMeter = 0f;
            giveWays++;
            Play(crackClip);
            Shake(fallImpulse, fallForce);
            EmitDebris(r, debrisOnStrain);
            Log($"'{pieces[under].body.name}' gives way under a walking player");
        }

        // The collapsing piece the player stands on, or -1 (the static decks are never one).
        private int PieceUnder(float x)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                PieceRuntime r = runtime[i];
                if (pieces[i].body == null || pieces[i].kind == PieceKind.Behind || r.phase >= Phase.Falling)
                {
                    continue;
                }

                if (x >= r.left - LeftPieceMargin && x <= r.right + LeftPieceMargin)
                {
                    return i;
                }
            }

            return -1;
        }

        // The front keeps a running player about Target Gap ahead: faster when they pull away, slower when it is close.
        private void AdvanceFront(float dt, float now)
        {
            if (!frontActive)
            {
                if (now - startedAt < headStart)
                {
                    return;
                }

                frontActive = true;
                Log("the front starts");
            }

            float lead = player.transform.position.x - frontX;
            frontSpeed = Mathf.Clamp(baseSpeed + catchUp * (lead - targetGap), minimumSpeed, maximumSpeed);
            frontX += frontSpeed * dt;
        }

        private void Decide(int index, float x, float now)
        {
            Piece piece = pieces[index];
            PieceRuntime r = runtime[index];
            if (piece.body == null || r.phase >= Phase.Falling)
            {
                return;
            }

            if (piece.sagDistance > 0f && !r.sagStarted && x >= piece.sagAtX)
            {
                r.sagStarted = true;
                r.sagStart = now;
                Play(stressClip);
                Shake(fallImpulse, sagForce);
                EmitDebris(r, debrisOnStrain);
                Log($"'{piece.body.name}' sags");
            }

            if (r.fallAt >= 0f && now >= r.fallAt)
            {
                Fall(index, now);
                return;
            }

            bool frontPassed = frontActive && frontX >= r.right;
            switch (piece.kind)
            {
                case PieceKind.Front:
                    if (frontPassed)
                    {
                        Fall(index, now);
                        return;
                    }

                    if (r.phase == Phase.Standing && frontActive && frontX > r.left)
                    {
                        Strain(index, now, 0f);
                    }

                    break;

                case PieceKind.Gap:
                    if (r.phase == Phase.Standing && x >= r.left - piece.openDistance)
                    {
                        Strain(index, now, gapStrainSeconds);
                    }
                    else if (frontPassed)
                    {
                        Fall(index, now);
                        return;
                    }

                    break;

                case PieceKind.Last:
                    if (frontPassed)
                    {
                        Fall(index, now);
                        return;
                    }

                    // The final leap: the player has left it to the right and is in the air.
                    if (!player.IsGrounded && x > r.right + LeftPieceMargin)
                    {
                        Fall(index, now);
                        Cascade(index, now);
                        if (framing != null)
                        {
                            framing.ReleasePulses(releaseSeconds);
                        }

                        return;
                    }

                    break;
            }

            if (r.phase == Phase.Straining && r.strainSeconds > 0f && now - r.phaseStart >= r.strainSeconds)
            {
                Fall(index, now);
            }
        }

        private void Strain(int index, float now, float seconds)
        {
            PieceRuntime r = runtime[index];
            r.phase = Phase.Straining;
            r.phaseStart = now;
            r.strainSeconds = seconds;
            Play(crackClip);
            Shake(fallImpulse, strainForce);
            EmitDebris(r, debrisOnStrain);
            Log($"'{pieces[index].body.name}' strains");
        }

        // The colliders go first, so anything standing on it drops at once; the piece follows as wreckage.
        private void Fall(int index, float now)
        {
            Piece piece = pieces[index];
            PieceRuntime r = runtime[index];
            r.phase = Phase.Falling;
            r.phaseStart = now;
            r.angle = 0f;
            r.angularSpeed = 0f;
            r.drop = 0f;
            r.dropSpeed = 0f;
            r.fallAt = -1f;
            foreach (Collider part in r.colliders)
            {
                if (part != null)
                {
                    part.enabled = false;
                }
            }

            fallen++;
            Play(fallClip);
            Shake(fallImpulse, fallForce);
            EmitDebris(r, debrisOnFall);
            EmitSparks(new Vector3(piece.hingeRight ? r.right : r.left, r.top - r.sag, r.restPosition.z));
            Log($"'{piece.body.name}' falls");
            PieceFell?.Invoke(index);
        }

        // Every piece still standing follows the last one down, nearest first.
        private void Cascade(int from, float now)
        {
            float centre = (runtime[from].left + runtime[from].right) * 0.5f;
            cascadeOrder.Clear();
            for (int i = 0; i < pieces.Count; i++)
            {
                if (i != from && pieces[i].body != null && runtime[i].phase < Phase.Falling && runtime[i].fallAt < 0f)
                {
                    cascadeOrder.Add(i);
                }
            }

            cascadeOrder.Sort((a, b) => Distance(a, centre).CompareTo(Distance(b, centre)));
            for (int rank = 0; rank < cascadeOrder.Count; rank++)
            {
                runtime[cascadeOrder[rank]].fallAt = now + cascadeStagger * (rank + 1);
            }

            Shake(impactImpulse, cascadeForce);
            Log($"the final leap: {cascadeOrder.Count} more pieces follow");
            CascadeStarted?.Invoke(from);
            finalLeapEvent?.Invoke();
        }

        private float Distance(int index, float x)
        {
            return Mathf.Abs((runtime[index].left + runtime[index].right) * 0.5f - x);
        }

        //==================== MOVEMENT =====================
        private void Animate(int index, float now, float dt)
        {
            Piece piece = pieces[index];
            PieceRuntime r = runtime[index];
            if (piece.body == null || r.phase == Phase.Gone)
            {
                return;
            }

            float shiver = now < shiverUntil && impactShiverSeconds > 0f ? shiverAmount * (shiverUntil - now) / impactShiverSeconds : 0f;
            float strain = 0f;
            switch (r.phase)
            {
                case Phase.Straining:
                    strain = r.strainSeconds > 0f
                        ? Mathf.Clamp01((now - r.phaseStart) / r.strainSeconds)
                        : Mathf.Clamp01(Mathf.InverseLerp(r.left, r.right, frontX));
                    r.tilt = strain * maximumTilt;
                    shiver = Mathf.Max(shiver, shiverAmount * (0.35f + 0.65f * strain));
                    break;

                case Phase.Falling:
                    strain = 1f;
                    r.angularSpeed += swingAcceleration * dt;
                    r.angle = Mathf.Min(r.angle + r.angularSpeed * dt, maximumSwing);
                    if (now - r.phaseStart >= hingeSeconds)
                    {
                        r.dropSpeed += fallGravity * dt;
                        r.drop += r.dropSpeed * dt;
                    }

                    if (r.drop >= hideBelow)
                    {
                        Hide(r);
                        r.phase = Phase.Gone;
                        Play(debrisClip);
                        return;
                    }

                    break;
            }

            bool sagMoving = false;
            if (r.sagStarted)
            {
                float u = (now - r.sagStart) / sagSeconds;
                r.sag = piece.sagDistance * SagCurve(u);
                sagMoving = u < 1f;
                if (sagMoving)
                {
                    shiver = Mathf.Max(shiver, shiverAmount);
                }
            }

            // A piece at rest is left alone, so its colliders are not moved every frame.
            bool moving = r.phase != Phase.Standing || shiver > 0f || sagMoving;
            if (!moving && !r.displaced)
            {
                return;
            }

            float bend = strain * supportBend;
            for (int s = 0; s < piece.supports.Length; s++)
            {
                if (piece.supports[s] != null)
                {
                    float side = s % 2 == 0 ? 1f : -1f;
                    piece.supports[s].localRotation = r.supportRest[s] * Quaternion.AngleAxis(side * bend, Vector3.forward);
                }
            }

            Pose(piece, r, shiver, now);
            r.displaced = moving;
        }

        private static void Pose(Piece piece, PieceRuntime r, float shiver, float now)
        {
            float sign = piece.hingeRight ? 1f : -1f;
            Quaternion turn = Quaternion.AngleAxis(sign * (r.tilt + r.angle), Vector3.forward);
            Vector3 sagOffset = Vector3.down * r.sag;
            Vector3 hinge = new Vector3(piece.hingeRight ? r.right : r.left, r.top, r.restPosition.z) + sagOffset;
            Vector3 position = hinge + turn * (r.restPosition + sagOffset - hinge) + Vector3.down * r.drop;
            if (shiver > 0f)
            {
                float t = now * ShiverFrequency + r.shiverPhase;
                position += new Vector3(Mathf.Sin(t), Mathf.Sin(t * 1.37f + 1.1f) * 0.6f, 0f) * shiver;
            }

            piece.body.SetPositionAndRotation(position, turn * r.restRotation);
        }

        // Down to the full sag with a small overshoot, then back up to it.
        private static float SagCurve(float u)
        {
            if (u >= 1f)
            {
                return 1f;
            }

            const float Turn = 0.45f;
            if (u < Turn)
            {
                return Mathf.SmoothStep(0f, SagOvershoot, u / Turn);
            }

            return Mathf.Lerp(SagOvershoot, 1f, Mathf.SmoothStep(0f, 1f, (u - Turn) / (1f - Turn)));
        }

        private static void Hide(PieceRuntime r)
        {
            foreach (Renderer part in r.renderers)
            {
                if (part != null)
                {
                    part.enabled = false;
                }
            }

            foreach (Light lamp in r.lights)
            {
                if (lamp != null)
                {
                    lamp.enabled = false;
                }
            }
        }

        //==================== RESET =====================
        /// <summary>Puts every piece back as it started and waits for the player again. Called when a listed room is reset.</summary>
        public void Restore()
        {
            if (!captured)
            {
                return;
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                Piece piece = pieces[i];
                PieceRuntime r = runtime[i];
                if (piece.body == null)
                {
                    continue;
                }

                r.phase = Phase.Standing;
                r.tilt = r.sag = r.angle = r.angularSpeed = r.drop = r.dropSpeed = 0f;
                r.strainSeconds = 0f;
                r.sagStarted = false;
                r.fallAt = -1f;
                r.displaced = false;
                piece.body.SetPositionAndRotation(r.restPosition, r.restRotation);
                for (int s = 0; s < piece.supports.Length; s++)
                {
                    if (piece.supports[s] != null)
                    {
                        piece.supports[s].localRotation = r.supportRest[s];
                    }
                }

                for (int c = 0; c < r.colliders.Length; c++)
                {
                    if (r.colliders[c] != null)
                    {
                        r.colliders[c].enabled = r.collidersOn[c];
                    }
                }

                for (int c = 0; c < r.renderers.Length; c++)
                {
                    if (r.renderers[c] != null)
                    {
                        r.renderers[c].enabled = r.renderersOn[c];
                    }
                }

                for (int c = 0; c < r.lights.Length; c++)
                {
                    if (r.lights[c] != null)
                    {
                        r.lights[c].enabled = r.lightsOn[c];
                    }
                }
            }

            state = CollapseState.Waiting;
            frontX = frontStartX;
            frontActive = false;
            frontSpeed = 0f;
            pushedIn = false;
            shiverUntil = 0f;
            fallen = 0;
            if (framing != null)
            {
                framing.ClearPulses();
            }

            for (int i = 0; i < pitHazards.Count && i < hazardRooms.Count; i++)
            {
                if (pitHazards[i] != null)
                {
                    pitHazards[i].Room = hazardRooms[i];
                }
            }

            hazardsAtCheckpoint = false;
            walkMeter = 0f;
            Physics.SyncTransforms();
            Log("the bridge is back");
            Restored?.Invoke();
            restoredEvent?.Invoke();
        }

        // After the leap, a fall into the chasm returns the player to the platform, not to the start of the run.
        private void MoveHazardsToCheckpoint()
        {
            if (hazardsAtCheckpoint || checkpointRoom == null || !checkpointRoom.PlayerInside)
            {
                return;
            }

            hazardsAtCheckpoint = true;
            foreach (TraversalHazard hazard in pitHazards)
            {
                if (hazard != null)
                {
                    hazard.Room = checkpointRoom;
                }
            }

            Log("the checkpoint is reached: the pit now returns the player there");
        }

        //==================== SETUP =====================
        private void Capture()
        {
            runtime.Clear();
            for (int i = 0; i < pieces.Count; i++)
            {
                runtime.Add(CaptureOne(pieces[i], i));
            }

            hazardRooms.Clear();
            foreach (TraversalHazard hazard in pitHazards)
            {
                hazardRooms.Add(hazard != null ? hazard.Room : null);
            }

            captured = true;
        }

        private static PieceRuntime CaptureOne(Piece piece, int index)
        {
            var r = new PieceRuntime { shiverPhase = index * 1.7f };
            if (piece.body == null)
            {
                return r;
            }

            r.restPosition = piece.body.position;
            r.restRotation = piece.body.rotation;
            r.colliders = piece.body.GetComponentsInChildren<Collider>(true);
            r.collidersOn = new bool[r.colliders.Length];
            r.renderers = piece.body.GetComponentsInChildren<Renderer>(true);
            r.renderersOn = new bool[r.renderers.Length];
            r.lights = piece.body.GetComponentsInChildren<Light>(true);
            r.lightsOn = new bool[r.lights.Length];

            // The extent is the walkable part: the solid colliders, or the renderers when there are none.
            bool any = false;
            var extent = new Bounds(r.restPosition, Vector3.zero);
            for (int c = 0; c < r.colliders.Length; c++)
            {
                Collider part = r.colliders[c];
                r.collidersOn[c] = part.enabled;
                if (part.enabled && !part.isTrigger)
                {
                    extent = Grow(extent, part.bounds, ref any);
                }
            }

            for (int c = 0; c < r.renderers.Length; c++)
            {
                r.renderersOn[c] = r.renderers[c].enabled;
                if (r.colliders.Length == 0)
                {
                    extent = Grow(extent, r.renderers[c].bounds, ref any);
                }
            }

            for (int c = 0; c < r.lights.Length; c++)
            {
                r.lightsOn[c] = r.lights[c].enabled;
            }

            r.left = extent.min.x;
            r.right = extent.max.x;
            r.top = extent.max.y;

            r.supportRest = new Quaternion[piece.supports.Length];
            for (int s = 0; s < piece.supports.Length; s++)
            {
                r.supportRest[s] = piece.supports[s] != null ? piece.supports[s].localRotation : Quaternion.identity;
            }

            return r;
        }

        private static Bounds Grow(Bounds extent, Bounds add, ref bool any)
        {
            if (!any)
            {
                any = true;
                return add;
            }

            extent.Encapsulate(add);
            return extent;
        }

        private PieceRuntime Runtime(int index)
        {
            if (!captured)
            {
                Capture();
            }

            return runtime[index];
        }

        //==================== FEEDBACK =====================
        private void Play(AudioClip clip)
        {
            if (source != null && clip != null)
            {
                source.PlayOneShot(clip, volume);
            }
        }

        private static void Shake(CinemachineImpulseSource impulse, float force)
        {
            if (impulse != null && force > 0f)
            {
                impulse.GenerateImpulseWithForce(force);
            }
        }

        private void EmitDebris(PieceRuntime r, int count)
        {
            if (debris == null || count <= 0)
            {
                return;
            }

            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int k = 0; k < count; k++)
            {
                emit.position = new Vector3(Random.Range(r.left, r.right), r.top - r.sag - 0.6f, r.restPosition.z + Random.Range(-1.6f, 1.6f));
                debris.Emit(emit, 1);
            }
        }

        private void EmitSparks(Vector3 at)
        {
            if (sparks == null || sparksOnFall <= 0)
            {
                return;
            }

            var emit = new ParticleSystem.EmitParams { position = at, applyShapeToPosition = true };
            sparks.Emit(emit, sparksOnFall);
        }

        private void Log(string message)
        {
            if (logCollapse)
            {
                Debug.Log($"[{nameof(BridgeCollapse)}] {message} (front x {frontX:0.0}, player x {(player != null ? player.transform.position.x : 0f):0.0}).", this);
            }
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            if (!GeneratedRoom.ShowsGizmos(this))
            {
                return;
            }

            if (trigger != null)
            {
                Gizmos.color = new Color(0.83f, 0.63f, 0.3f, 0.8f);
                Gizmos.DrawWireCube(trigger.bounds.center, trigger.bounds.size);
            }

            foreach (Piece piece in pieces)
            {
                if (piece == null || piece.body == null)
                {
                    continue;
                }

                Bounds extent = new Bounds(piece.body.position, Vector3.zero);
                bool any = false;
                foreach (Collider part in piece.body.GetComponentsInChildren<Collider>())
                {
                    if (part.enabled && !part.isTrigger)
                    {
                        extent = Grow(extent, part.bounds, ref any);
                    }
                }

                Gizmos.color = piece.kind == PieceKind.Gap ? Color.red : piece.kind == PieceKind.Last ? Color.yellow : piece.kind == PieceKind.Behind ? Color.gray : new Color(1f, 0.5f, 0.2f);
                Gizmos.DrawWireCube(extent.center, extent.size);
                Gizmos.DrawSphere(new Vector3(piece.hingeRight ? extent.max.x : extent.min.x, extent.max.y, extent.center.z), 0.25f);
                if (piece.kind == PieceKind.Gap)
                {
                    float openAt = extent.min.x - piece.openDistance;
                    Gizmos.DrawLine(new Vector3(openAt, extent.max.y, 0f), new Vector3(openAt, extent.max.y + 3f, 0f));
                }

                if (piece.sagDistance > 0f)
                {
                    Gizmos.color = new Color(0.45f, 0.5f, 1f);
                    Gizmos.DrawLine(new Vector3(piece.sagAtX, extent.max.y, 0f), new Vector3(piece.sagAtX, extent.max.y + 3f, 0f));
                }
            }

            Gizmos.color = Color.white;
            Gizmos.DrawLine(new Vector3(frontStartX, -2f, 0f), new Vector3(frontStartX, 4f, 0f));
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(new Vector3(pushInFromX, -2f, 0f), new Vector3(pushInFromX, 4f, 0f));
        }
    }
}
