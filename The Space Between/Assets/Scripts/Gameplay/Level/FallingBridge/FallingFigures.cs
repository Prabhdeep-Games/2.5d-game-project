using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Background storytelling for the Falling Bridge: dark figures fall through the shaft, all the time, from high
    /// above. Nothing here touches the player or the route; it only shows what the facility does with the people it no
    /// longer needs.
    ///
    /// Figures are copies of one switched-off Template (the Protagonist model in the shadow material, without the player's
    /// scripts), made when the level starts and reused. While the player is inside Active Area a figure drops every
    /// Interval seconds (give or take Variation), always somewhere in view:
    /// - From the Line (Line Share of the time): a carrier of the overhead Transport Line opens its hatch and the figure
    ///   drops out of it.
    /// - From above: the figure enters the top of the frame already falling, at a depth between Near Depth and Far Depth,
    ///   as if from the levels of the shaft that are never seen.
    /// Each fall differs: Ragdoll Share of them go limp (the model's bones with rigidbodies and joints but no colliders,
    /// so they can touch nothing), the rest play the airborne Fall animation at their own speed and tumble; size, depth,
    /// drift and timing all come from Seed, so every visit plays the same.
    ///
    /// Foreground Moments drop a figure much nearer the camera (in front of the bridge) at set points: when the player
    /// passes an X, or at the collapse's impact. It falls on the side of the screen away from the player and is gone
    /// in about a second, so it never covers them. A reset of a room in Reset With makes the moments ready again.
    ///
    /// A figure that falls into one of the Fires is gone in its flames; any other keeps falling until it is far below
    /// every frame. Drop Near drops one at once near a point (the observation point calls it). Sound slots may be left
    /// empty, in which case the figures are silent. It runs on game time.
    /// </summary>
    public sealed class FallingFigures : MonoBehaviour
    {
        private const float FallingVerticalSpeed = -15f;  // What the animator is told, so it stays in the fall.
        private const float ViewMargin = 0.08f;           // Kept clear of the frame's left and right edges.
        private const float JointSwing = 55f;
        private const float JointTwist = 35f;
        private const float MaxCrossingStep = 2f;         // More than this in one frame is a restart or a teleport, not a step.

        private static readonly int IsGroundedId = Animator.StringToHash("IsGrounded");
        private static readonly int VerticalSpeedId = Animator.StringToHash("VerticalSpeed");
        private static readonly int SpeedId = Animator.StringToHash("Speed");

        // The limbs that get a rigidbody in a limp fall, their parent limb and mass, and how much the air holds them.
        private static readonly (HumanBodyBones bone, HumanBodyBones parent, float mass, float drag)[] RagdollBones =
        {
            (HumanBodyBones.Hips, HumanBodyBones.LastBone, 3f, 0.02f),
            (HumanBodyBones.Chest, HumanBodyBones.Hips, 3f, 0.05f),
            (HumanBodyBones.Head, HumanBodyBones.Chest, 1f, 0.15f),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.Chest, 1f, 0.35f),
            (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftUpperArm, 0.7f, 0.5f),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.Chest, 1f, 0.35f),
            (HumanBodyBones.RightLowerArm, HumanBodyBones.RightUpperArm, 0.7f, 0.5f),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.Hips, 1.5f, 0.3f),
            (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftUpperLeg, 1.2f, 0.45f),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.Hips, 1.5f, 0.3f),
            (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightUpperLeg, 1.2f, 0.45f)
        };

        /// <summary>A figure dropped near the camera at a set point.</summary>
        [Serializable]
        public sealed class ForegroundMoment
        {
            [Tooltip("Name, for the Inspector and the log.")]
            public string label = "Moment";

            [Tooltip("At the Bridge Collapse's impact instead of at an X.")]
            public bool atCollapse;

            [Tooltip("Drops when the player walks or runs over this X, going right (ignored with At Collapse). Arriving past it, by a restart or a teleport, does not drop it.")]
            public float atX;

            [Tooltip("Depth of the figure, in world Z. The bridge's play line is at 0, so negative is in front of it.")]
            public float depthZ = -14f;

            [Tooltip("Which side of the player it falls on: -1 left, 1 right, 0 whichever side has more room.")]
            [Range(-1, 1)] public int side;

            [Tooltip("Falls limp instead of in the Fall animation.")]
            public bool ragdoll;

            [NonSerialized] public bool done;
        }

        // One copy of the template, falling or waiting.
        private sealed class Figure
        {
            public GameObject body;
            public Animator animator;
            public AudioSource voice;
            public Transform hips;
            public bool foreground;
            public bool limp;
            public Vector3 velocity;
            public Vector3 tumbleAxis;
            public float tumbleSpeed;
            public Vector3 restScale;
            public Rigidbody[] bodies = new Rigidbody[0];
            public Transform[] bones = new Transform[0];
            public Vector3[] bonePositions = new Vector3[0];
            public Quaternion[] boneRotations = new Quaternion[0];
        }

        //==================== FIGURES =====================
        [Header("Figures")]
        [Tooltip("The dark figure every falling one is copied from: the Protagonist model in the shadow material, without the player's scripts. Keep it switched off.")]
        [SerializeField] private Animator template;

        [Tooltip("How many background figures can fall at once. The copies are made when the level starts.")]
        [SerializeField, Range(1, 24)] private int poolSize = 12;

        [Tooltip("How many foreground figures can fall at once.")]
        [SerializeField, Range(0, 4)] private int foregroundPoolSize = 2;

        [Tooltip("Animator state the figures play while they fall.")]
        [SerializeField] private string fallState = "Fall";

        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private Transform player;

        [Tooltip("The camera the figures must be seen by. Empty means the main camera.")]
        [SerializeField] private Camera view;

        //==================== SOURCES =====================
        [Header("Sources")]
        [Tooltip("The overhead line whose carriers drop figures.")]
        [SerializeField] private TransportLine line;

        [Tooltip("Share of the drops that come out of a carrier of the line (when one is in view).")]
        [SerializeField, Range(0f, 1f)] private float lineShare = 0.55f;

        [Tooltip("Nearest depth (world Z) of a figure falling from above. Keep it behind the bridge.")]
        [SerializeField] private float nearDepth = 9f;

        [Tooltip("Farthest depth (world Z) of a figure falling from above. Keep it in front of the back wall.")]
        [SerializeField] private float farDepth = 24f;

        [Tooltip("How far above the top of the frame a figure from above starts, in units.")]
        [SerializeField, Min(0f)] private float aboveFrame = 2f;

        [Tooltip("Downward speed a figure from above already has as it enters the frame, in units per second (smallest and largest).")]
        [SerializeField] private Vector2 enterSpeed = new Vector2(3f, 9f);

        //==================== TIMING =====================
        [Header("Timing")]
        [Tooltip("Figures drop only while the player is inside this box. Empty means always.")]
        [SerializeField] private BoxCollider activeArea;

        [Tooltip("Game seconds after the player enters the area before the first figure drops.")]
        [SerializeField, Min(0f)] private float firstDelay = 1f;

        [Tooltip("Average game seconds between drops.")]
        [SerializeField, Min(0.2f)] private float interval = 1.1f;

        [Tooltip("How much each interval may differ from the average, in seconds either way.")]
        [SerializeField, Min(0f)] private float variation = 0.6f;

        [Tooltip("A new drop is kept at least this far along X from the last two, so falls do not stack up.")]
        [SerializeField, Min(0f)] private float spacing = 4f;

        [Tooltip("Seed of everything that varies, so every visit plays the same.")]
        [SerializeField] private int seed = 7;

        //==================== MOTION =====================
        [Header("Motion")]
        [Tooltip("Gravity of a figure falling in the Fall animation, in units per second squared. Limp ones use the physics gravity.")]
        [SerializeField, Min(0f)] private float gravity = 9.81f;

        [Tooltip("Share of the background figures that fall limp.")]
        [SerializeField, Range(0f, 1f)] private float ragdollShare = 0.5f;

        [Tooltip("How fast a figure turns over as it falls, in degrees per second (smallest and largest).")]
        [SerializeField] private Vector2 tumbleRange = new Vector2(10f, 70f);

        [Tooltip("Speed of the Fall animation, as a multiple (smallest and largest).")]
        [SerializeField] private Vector2 animationSpeed = new Vector2(0.7f, 1.3f);

        [Tooltip("Size of a figure, as a multiple of the template (smallest and largest).")]
        [SerializeField] private Vector2 sizeRange = new Vector2(0.94f, 1.06f);

        [Tooltip("Sideways drift of a falling figure, in units per second either way.")]
        [SerializeField, Min(0f)] private float drift = 0.8f;

        [Tooltip("How hard a limp figure's limbs are flung as it starts to fall, in radians per second.")]
        [SerializeField, Min(0f)] private float limbFling = 4f;

        [Tooltip("A figure is put away once it falls below this height. Keep it well below the bottom of every camera's frame (the observation view sees down to about y -46), so nothing vanishes in view.")]
        [SerializeField] private float putAwayBelow = -75f;

        [Tooltip("Fires in the pit. A figure falling into one is gone in its flames, once it is this share of the flames' height above their base.")]
        [SerializeField] private PitFire[] fires = new PitFire[0];

        [SerializeField, Range(0f, 1f)] private float goneInFlames = 0.3f;

        //==================== FOREGROUND =====================
        [Header("Foreground")]
        [Tooltip("Figures dropped near the camera at set points. Two or three at most.")]
        [SerializeField] private List<ForegroundMoment> foreground = new List<ForegroundMoment>();

        [Tooltip("The bridge's collapse, for moments At Collapse.")]
        [SerializeField] private BridgeCollapse collapse;

        [Tooltip("A reset of any of these rooms makes the foreground moments ready again.")]
        [SerializeField] private List<RoomReset> resetWith = new List<RoomReset>();

        [Tooltip("How far across the screen a foreground figure stays from the player, as a fraction of the frame's width.")]
        [SerializeField, Range(0.1f, 0.6f)] private float foregroundClearance = 0.34f;

        [Tooltip("Downward speed of a foreground figure as it enters the frame, in units per second.")]
        [SerializeField, Min(0f)] private float foregroundEnterSpeed = 3f;

        [Tooltip("How much of the camera's sideways speed a foreground figure carries as it drops. At 1 it holds its place in the frame while the camera runs with the player; at 0 the camera passes it and it slides out of view.")]
        [SerializeField, Range(0f, 1f)] private float foregroundFollowsCamera = 1f;

        //==================== SOUND =====================
        [Header("Sound")]
        [Tooltip("Played from a figure as it drops. Empty: silent.")]
        [SerializeField] private AudioClip[] dropSounds = new AudioClip[0];

        [Tooltip("Played where a figure is put away, far below. Empty: silent.")]
        [SerializeField] private AudioClip[] endSounds = new AudioClip[0];

        [SerializeField, Range(0f, 1f)] private float volume = 0.7f;

        [Tooltip("Distance at which the figures' sounds have faded out.")]
        [SerializeField, Min(1f)] private float hearingDistance = 90f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Write each drop to the Console.")]
        [SerializeField] private bool logDrops;

        [ReadOnly, SerializeField] private int dropped;
        [ReadOnly, SerializeField] private int droppedLimp;
        [ReadOnly, SerializeField] private int droppedFromLine;
        [ReadOnly, SerializeField] private int droppedForeground;
        [ReadOnly, SerializeField] private int falling;
        [ReadOnly, SerializeField] private int soundsPlayed;
        [ReadOnly, SerializeField] private float nextDropIn;

        private readonly List<Figure> pool = new List<Figure>();
        private readonly List<Figure> foregroundPool = new List<Figure>();
        private System.Random random;
        private AudioSource endVoice;
        private int fallStateHash;
        private float lastX = float.MaxValue;
        private float lastX2 = float.MaxValue;
        private float lastForegroundViewportX = -1f;
        private float playerXBefore = float.NaN;
        private bool wasInside;
        private float cameraX = float.NaN;
        private float cameraSpeedX;

        public int Dropped => dropped;

        /// <summary>Drop and end sounds the figures have played, across attempts.</summary>
        public int SoundsPlayed => soundsPlayed;

        public int DroppedLimp => droppedLimp;

        public int DroppedFromLine => droppedFromLine;

        public int DroppedForeground => droppedForeground;

        public int Falling => falling;

        public int PoolSize => pool.Count;

        public IReadOnlyList<ForegroundMoment> Moments => foreground;

        /// <summary>Viewport X (0 left, 1 right) of the last foreground figure as it entered the frame, for tests.</summary>
        public float LastForegroundViewportX => lastForegroundViewportX;

        /// <summary>The foreground figures that are falling now.</summary>
        public IEnumerable<GameObject> ForegroundFalling()
        {
            foreach (Figure figure in foregroundPool)
            {
                if (figure.body.activeSelf)
                {
                    yield return figure.body;
                }
            }
        }

        /// <summary>The background figures that are falling now.</summary>
        public IEnumerable<GameObject> BackgroundFalling()
        {
            foreach (Figure figure in pool)
            {
                if (figure.body.activeSelf)
                {
                    yield return figure.body;
                }
            }
        }

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
                player = controller != null ? controller.transform : null;
            }

            random = new System.Random(seed);
            fallStateHash = Animator.StringToHash(fallState);
            BuildPool();
        }

        private void Start()
        {
            if (collapse != null)
            {
                collapse.Began += OnCollapseBegan;
            }

            foreach (RoomReset room in resetWith)
            {
                if (room != null)
                {
                    room.WasReset += ReadyMoments;
                }
            }
        }

        private void OnDestroy()
        {
            if (collapse != null)
            {
                collapse.Began -= OnCollapseBegan;
            }

            foreach (RoomReset room in resetWith)
            {
                if (room != null)
                {
                    room.WasReset -= ReadyMoments;
                }
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            bool inside = activeArea == null || (player != null && activeArea.bounds.Contains(player.position + Vector3.up * 0.5f));
            if (inside)
            {
                if (!wasInside)
                {
                    nextDropIn = firstDelay;
                }

                nextDropIn -= dt;
                if (nextDropIn <= 0f)
                {
                    DropSomewhere();
                    nextDropIn = Mathf.Max(0.2f, interval + Range(-variation, variation));
                }

                CheckMoments();
            }

            wasInside = inside;

            TrackCamera(dt);
            falling = 0;
            Move(pool, dt);
            Move(foregroundPool, dt);
        }

        //==================== DROPPING =====================
        /// <summary>Drops a figure at once near this point along X: from a carrier if one is close, else from above.</summary>
        public void DropNear(Transform near)
        {
            if (near == null)
            {
                return;
            }

            float x = near.position.x;
            Figure figure = Free(pool);
            if (figure == null)
            {
                return;
            }

            if (line != null && line.TryRelease(x - 4f, x + 14f, x + 5f, out Vector3 point, out Vector3 velocity))
            {
                Launch(figure, point, velocity + Vector3.down * 0.5f, Chance(ragdollShare), "the line, near " + near.name);
                droppedFromLine++;
            }
            else
            {
                float z = Range(nearDepth + 4f, farDepth);
                Launch(figure, new Vector3(x + Range(2f, 8f), 14f, z), Vector3.down * Range(enterSpeed.x, enterSpeed.y), Chance(ragdollShare), "above, near " + near.name);
            }

            nextDropIn = Mathf.Max(nextDropIn, interval * 0.5f);
        }

        // A drop somewhere in view: out of a carrier, or into the top of the frame from above.
        private void DropSomewhere()
        {
            Figure figure = Free(pool);
            if (figure == null)
            {
                return;
            }

            Camera cam = Cam();
            float depth = Range(nearDepth, farDepth);
            Bounds(cam, depth, out float minX, out float maxX, out float topY);
            float x = PickX(minX, maxX);
            bool limp = Chance(ragdollShare);

            if (line != null && Chance(lineShare))
            {
                Bounds(cam, line.Depth, out float lineMin, out float lineMax, out _);
                if (line.TryRelease(lineMin, lineMax, x, out Vector3 point, out Vector3 velocity))
                {
                    Launch(figure, point, velocity + Vector3.down * 0.5f, limp, "the line");
                    droppedFromLine++;
                    Remember(point.x);
                    return;
                }
            }

            Vector3 start = new Vector3(x, topY + aboveFrame, depth);
            Vector3 push = new Vector3(Range(-drift, drift), -Range(enterSpeed.x, enterSpeed.y), 0f);
            Launch(figure, start, push, limp, "above");
            Remember(x);
        }

        private void Launch(Figure figure, Vector3 at, Vector3 velocity, bool limp, string from)
        {
            Transform body = figure.body.transform;
            body.localScale = figure.restScale * Range(sizeRange.x, sizeRange.y);
            body.SetPositionAndRotation(at, Quaternion.Euler(Range(-20f, 20f), Range(0f, 360f), Range(-20f, 20f)));
            figure.velocity = velocity + new Vector3(Range(-drift, drift) * 0.5f, 0f, 0f);
            figure.tumbleAxis = new Vector3(Range(-1f, 1f), Range(-0.3f, 0.3f), Range(-1f, 1f)).normalized;
            if (figure.tumbleAxis == Vector3.zero)
            {
                figure.tumbleAxis = Vector3.right;
            }

            figure.tumbleSpeed = Range(tumbleRange.x, tumbleRange.y) * (Chance(0.5f) ? 1f : -1f);
            figure.limp = limp && figure.bodies.Length > 0;
            figure.body.SetActive(true);

            // Parameters return to their defaults when the animator is switched on, so the fall is set every time.
            figure.animator.enabled = true;
            figure.animator.applyRootMotion = false;
            figure.animator.speed = Range(animationSpeed.x, animationSpeed.y);
            figure.animator.SetBool(IsGroundedId, false);
            figure.animator.SetFloat(VerticalSpeedId, FallingVerticalSpeed);
            figure.animator.SetFloat(SpeedId, 0f);
            figure.animator.Play(fallStateHash, 0, Range(0f, 1f));

            if (figure.limp)
            {
                // Start from a pose out of the fall, then let go.
                figure.animator.Update(0f);
                figure.animator.enabled = false;
                for (int b = 0; b < figure.bodies.Length; b++)
                {
                    Rigidbody part = figure.bodies[b];
                    part.isKinematic = false;
                    part.linearVelocity = figure.velocity;
                    part.angularVelocity = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)) * limbFling;
                }

                droppedLimp++;
            }

            AudioClip clip = Pick(dropSounds);
            if (clip != null && figure.voice != null)
            {
                figure.voice.PlayOneShot(clip, volume);
                soundsPlayed++;
            }

            dropped++;
            if (logDrops)
            {
                Debug.Log($"[{nameof(FallingFigures)}] A figure drops from {from} at {at}, {(figure.limp ? "limp" : "falling")}.", this);
            }
        }

        private void Move(List<Figure> figures, float dt)
        {
            foreach (Figure figure in figures)
            {
                if (!figure.body.activeSelf)
                {
                    continue;
                }

                float height;
                if (figure.limp)
                {
                    height = figure.hips != null ? figure.hips.position.y : figure.body.transform.position.y;
                }
                else
                {
                    Transform body = figure.body.transform;
                    figure.velocity += Vector3.down * (gravity * dt);
                    body.position += figure.velocity * dt;
                    body.Rotate(figure.tumbleAxis, figure.tumbleSpeed * dt, Space.World);
                    height = body.position.y;
                }

                if (height >= putAwayBelow && !InFlames(figure, height))
                {
                    falling++;
                    continue;
                }

                AudioClip clip = Pick(endSounds);
                if (clip != null && endVoice != null)
                {
                    endVoice.transform.position = figure.body.transform.position;
                    endVoice.PlayOneShot(clip, volume);
                    soundsPlayed++;
                }

                PutAway(figure);
            }
        }

        // True once the figure is down inside one of the fires.
        private bool InFlames(Figure figure, float height)
        {
            if (fires == null || fires.Length == 0)
            {
                return false;
            }

            Vector3 at = figure.limp && figure.hips != null ? figure.hips.position : figure.body.transform.position;
            foreach (PitFire fire in fires)
            {
                if (fire == null)
                {
                    continue;
                }

                Vector3 local = fire.transform.InverseTransformPoint(at);
                if (Mathf.Abs(local.x) <= fire.Width * 0.5f && Mathf.Abs(local.z) <= fire.Depth * 0.5f
                    && height <= fire.transform.position.y + fire.FlameHeight * goneInFlames)
                {
                    return true;
                }
            }

            return false;
        }

        private void PutAway(Figure figure)
        {
            for (int b = 0; b < figure.bodies.Length; b++)
            {
                figure.bodies[b].isKinematic = true;
            }

            for (int b = 0; b < figure.bones.Length; b++)
            {
                figure.bones[b].SetLocalPositionAndRotation(figure.bonePositions[b], figure.boneRotations[b]);
            }

            figure.limp = false;
            figure.animator.enabled = true;
            figure.body.SetActive(false);
        }

        //==================== FOREGROUND =====================
        private void CheckMoments()
        {
            if (player == null)
            {
                return;
            }

            // Only a crossing counts: a frame's step over the mark, not a jump past it (a restart at a checkpoint, a teleport).
            float x = player.position.x;
            float before = float.IsNaN(playerXBefore) ? x : playerXBefore;
            playerXBefore = x;
            if (x - before > MaxCrossingStep)
            {
                return;
            }

            foreach (ForegroundMoment moment in foreground)
            {
                if (!moment.done && !moment.atCollapse && before < moment.atX && x >= moment.atX)
                {
                    DropForeground(moment);
                }
            }
        }

        private void OnCollapseBegan()
        {
            foreach (ForegroundMoment moment in foreground)
            {
                if (moment.atCollapse)
                {
                    moment.done = false;
                    DropForeground(moment);
                }
            }
        }

        private void ReadyMoments()
        {
            foreach (ForegroundMoment moment in foreground)
            {
                moment.done = false;
            }

            foreach (Figure figure in foregroundPool)
            {
                if (figure.body.activeSelf)
                {
                    PutAway(figure);
                }
            }
        }

        /// <summary>Drops one foreground figure now, on the side of the frame away from the player.</summary>
        public void DropForeground(ForegroundMoment moment)
        {
            moment.done = true;
            Figure figure = Free(foregroundPool);
            Camera cam = Cam();
            if (figure == null || cam == null || player == null)
            {
                return;
            }

            float playerX = cam.WorldToViewportPoint(player.position + Vector3.up).x;
            int side = moment.side != 0 ? moment.side : (playerX > 0.5f ? -1 : 1);
            float target = playerX + side * foregroundClearance;
            if (target < ViewMargin + 0.04f || target > 1f - ViewMargin - 0.04f)
            {
                target = playerX - side * foregroundClearance;
            }

            target = Mathf.Clamp(target, ViewMargin + 0.04f, 1f - ViewMargin - 0.04f);
            float distance = moment.depthZ - cam.transform.position.z;
            if (distance <= cam.nearClipPlane + 1f)
            {
                return;
            }

            Vector3 top = cam.ViewportToWorldPoint(new Vector3(target, 1f, distance));
            Vector3 start = new Vector3(top.x, top.y + 1.2f, moment.depthZ);
            lastForegroundViewportX = target;
            Vector3 velocity = new Vector3(cameraSpeedX * foregroundFollowsCamera, -foregroundEnterSpeed, 0f);
            Launch(figure, start, velocity, moment.ragdoll, "the foreground (" + moment.label + ")");
            figure.velocity = velocity;
            droppedForeground++;
        }

        // The camera's sideways speed, smoothed, so a foreground figure can drop with it. A cut (a jump of a few units) is ignored.
        private void TrackCamera(float dt)
        {
            Camera cam = Cam();
            if (cam == null)
            {
                return;
            }

            float x = cam.transform.position.x;
            if (!float.IsNaN(cameraX) && Mathf.Abs(x - cameraX) < 3f)
            {
                cameraSpeedX = Mathf.Lerp(cameraSpeedX, (x - cameraX) / dt, 1f - Mathf.Exp(-dt * 10f));
            }

            cameraX = x;
        }

        //==================== PLACEMENT =====================
        private Camera Cam()
        {
            if (view != null && view.isActiveAndEnabled)
            {
                return view;
            }

            return Camera.main;
        }

        // The X range in view at a depth, and the top of the frame there. Without a camera, around the player.
        private void Bounds(Camera cam, float depth, out float minX, out float maxX, out float topY)
        {
            if (cam == null)
            {
                float x = player != null ? player.position.x : transform.position.x;
                minX = x - 18f;
                maxX = x + 18f;
                topY = 16f;
                return;
            }

            float distance = Mathf.Max(cam.nearClipPlane + 1f, depth - cam.transform.position.z);
            Vector3 left = cam.ViewportToWorldPoint(new Vector3(ViewMargin, 1f, distance));
            Vector3 right = cam.ViewportToWorldPoint(new Vector3(1f - ViewMargin, 1f, distance));
            minX = Mathf.Min(left.x, right.x);
            maxX = Mathf.Max(left.x, right.x);
            topY = Mathf.Max(left.y, right.y);
        }

        // Somewhere in the range, kept apart from the last two drops.
        private float PickX(float minX, float maxX)
        {
            float x = Range(minX, maxX);
            for (int tries = 0; tries < 6; tries++)
            {
                if (Mathf.Abs(x - lastX) >= spacing && Mathf.Abs(x - lastX2) >= spacing)
                {
                    break;
                }

                x = Range(minX, maxX);
            }

            return x;
        }

        private void Remember(float x)
        {
            lastX2 = lastX;
            lastX = x;
        }

        private static Figure Free(List<Figure> figures)
        {
            foreach (Figure figure in figures)
            {
                if (!figure.body.activeSelf)
                {
                    return figure;
                }
            }

            return null;
        }

        private bool Chance(float share)
        {
            return random.NextDouble() < share;
        }

        private float Range(float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        private AudioClip Pick(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            return clips[random.Next(clips.Length)];
        }

        //==================== SETUP =====================
        private void BuildPool()
        {
            pool.Clear();
            foregroundPool.Clear();
            if (template == null)
            {
                Debug.LogWarning($"[{nameof(FallingFigures)}] '{name}' has no Template, so no figures fall.", this);
                return;
            }

            template.gameObject.SetActive(false);
            for (int i = 0; i < poolSize + foregroundPoolSize; i++)
            {
                bool near = i >= poolSize;
                GameObject copy = Instantiate(template.gameObject, transform);
                copy.name = near ? $"Foreground Figure {i - poolSize + 1}" : $"Falling Figure {i + 1}";
                copy.SetActive(false);

                Animator animator = copy.GetComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                var figure = new Figure
                {
                    body = copy,
                    animator = animator,
                    voice = AddVoice(copy),
                    foreground = near,
                    restScale = copy.transform.localScale
                };

                AddRagdoll(figure);
                (near ? foregroundPool : pool).Add(figure);
            }

            var end = new GameObject("Fall End Sound");
            end.transform.SetParent(transform, false);
            endVoice = AddVoice(end);
        }

        // Rigidbodies and joints on the main limbs, without colliders, so a limp fall can touch nothing.
        private static void AddRagdoll(Figure figure)
        {
            Animator animator = figure.animator;
            if (animator.avatar == null || !animator.avatar.isHuman)
            {
                return;
            }

            var bodies = new List<Rigidbody>();
            var made = new Dictionary<HumanBodyBones, Rigidbody>();
            foreach (var entry in RagdollBones)
            {
                Transform bone = animator.GetBoneTransform(entry.bone);
                if (bone == null)
                {
                    continue;
                }

                Rigidbody part = bone.gameObject.AddComponent<Rigidbody>();
                part.isKinematic = true;
                part.mass = entry.mass;
                part.linearDamping = entry.drag;
                part.angularDamping = 0.6f;
                part.interpolation = RigidbodyInterpolation.Interpolate;
                part.automaticCenterOfMass = false;
                part.automaticInertiaTensor = false;
                Transform child = FirstChildBone(bone);
                part.centerOfMass = child != null ? child.localPosition * 0.5f : Vector3.zero;
                part.inertiaTensor = Vector3.one * (0.04f * entry.mass);
                part.inertiaTensorRotation = Quaternion.identity;

                if (made.TryGetValue(entry.parent, out Rigidbody parentBody))
                {
                    CharacterJoint joint = bone.gameObject.AddComponent<CharacterJoint>();
                    joint.connectedBody = parentBody;
                    joint.anchor = Vector3.zero;
                    joint.axis = child != null ? child.localPosition.normalized : Vector3.up;
                    joint.swingAxis = Vector3.Cross(joint.axis, Vector3.forward).sqrMagnitude > 0.01f ? Vector3.Cross(joint.axis, Vector3.forward).normalized : Vector3.right;
                    joint.lowTwistLimit = new SoftJointLimit { limit = -JointTwist };
                    joint.highTwistLimit = new SoftJointLimit { limit = JointTwist };
                    joint.swing1Limit = new SoftJointLimit { limit = JointSwing };
                    joint.swing2Limit = new SoftJointLimit { limit = JointSwing };
                    joint.enableProjection = true;
                }

                made[entry.bone] = part;
                bodies.Add(part);
                if (entry.bone == HumanBodyBones.Hips)
                {
                    figure.hips = bone;
                }
            }

            figure.bodies = bodies.ToArray();
            var bones = new List<Transform>(animator.GetComponentsInChildren<Transform>(true));
            bones.Remove(animator.transform);
            figure.bones = bones.ToArray();
            figure.bonePositions = new Vector3[figure.bones.Length];
            figure.boneRotations = new Quaternion[figure.bones.Length];
            for (int b = 0; b < figure.bones.Length; b++)
            {
                figure.bonePositions[b] = figure.bones[b].localPosition;
                figure.boneRotations[b] = figure.bones[b].localRotation;
            }
        }

        private static Transform FirstChildBone(Transform bone)
        {
            Transform best = null;
            foreach (Transform child in bone)
            {
                if (best == null || child.childCount > best.childCount)
                {
                    best = child;
                }
            }

            return best;
        }

        // A 3D source in the Sound Effects group, so the settings slider applies.
        private AudioSource AddVoice(GameObject owner)
        {
            AudioChannel channel = owner.AddComponent<AudioChannel>();
            AudioSource voice = channel.Source;
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 10f;
            voice.maxDistance = hearingDistance;
            voice.dopplerLevel = 0f;
            channel.Refresh();
            return voice;
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            if (!GeneratedRoom.ShowsGizmos(this))
            {
                return;
            }

            if (activeArea != null)
            {
                Gizmos.color = new Color(0.7f, 0.7f, 0.7f, 0.5f);
                Gizmos.DrawWireCube(activeArea.bounds.center, activeArea.bounds.size);
            }

            Gizmos.color = new Color(0.83f, 0.63f, 0.3f, 0.9f);
            foreach (ForegroundMoment moment in foreground)
            {
                if (!moment.atCollapse)
                {
                    Gizmos.DrawLine(new Vector3(moment.atX, -2f, moment.depthZ), new Vector3(moment.atX, 8f, moment.depthZ));
                }
            }
        }
    }
}
