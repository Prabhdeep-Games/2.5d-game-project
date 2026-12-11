using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The gear train above the Falling Bridge, and how it fails with the bridge. One chain of meshing cogs runs along
    /// the whole shaft, mounted on a gantry on the back wall, with the overhead Transport Line hanging in front of it.
    /// The power comes in at the right-hand end, so every stretch turns while the stretch to its right is whole.
    ///
    /// The train is split into Stretches, one per bay, each a root whose direct children are the parts that fall together
    /// (cogs, axles, the gantry and rail segments). Every cog in Gears is turned from its stretch's angle times its Ratio
    /// (negative turns the other way; meshing cogs use the inverse ratio of their teeth), so the teeth stay meshed, also
    /// after the train has stopped and been put back.
    ///
    /// The collapse (from the Bridge Collapse):
    /// - Impact: the whole train shudders and labours for a moment, and the line jerks.
    /// - As the collapse front reaches a stretch's Break At Front X, that stretch strains (shudders and races) for Strain
    ///   Seconds and then breaks: its parts drop, spinning, into the pit, the rail under it is gone (its carriers fall),
    ///   and every stretch to its left loses its drive and grinds to a stop. The first break stops the line.
    /// - The final leap: every stretch still standing follows, nearest to the last span first.
    /// A reset of the bridge (Restored) puts the whole machine back, turning. Everything falls far behind the bridge and
    /// has no collider, so nothing here can touch the player or the route. Falling parts drift a little towards the
    /// bridge, so they fall clear of the back wall, and keep falling until they are far below every frame; the first to
    /// get there sounds a distant crash. It runs on game time and every attempt plays the same way. Sound slots may be
    /// left empty, in which case it is silent.
    /// </summary>
    public sealed class FailingMachinery : MonoBehaviour
    {
        private const float LabourEaseSeconds = 0.25f;
        private const float RecoverSeconds = 1.2f;
        private const float RaceDrive = 1.35f;

        /// <summary>A cog of the train and how fast it turns against its stretch's angle.</summary>
        [Serializable]
        public sealed class Gear
        {
            public Transform body;

            [Tooltip("Turns this many times the stretch's angle. Negative turns the other way.")]
            public float ratio = 1f;
        }

        /// <summary>One bay of the train: the parts that fall together.</summary>
        [Serializable]
        public sealed class Stretch
        {
            [Tooltip("Parent of the parts that fall together. Each direct child falls as one piece.")]
            public Transform root;

            [Tooltip("Where this stretch's rail starts and ends along X, in world units.")]
            public float left;

            public float right;

            [Tooltip("The stretch starts to strain when the collapse front reaches this X.")]
            public float breakAtFrontX;

            [Tooltip("Breaks only in the final cascade (stretches away from the run).")]
            public bool cascadeOnly;
        }

        /// <summary>Another moving part (a counterweight) that winds down with a stretch.</summary>
        [Serializable]
        public sealed class Follower
        {
            public MachineMotion motion;

            [Tooltip("Index of the stretch it is driven from.")]
            public int stretch;
        }

        private enum Phase
        {
            Running,
            Straining,
            Falling
        }

        private sealed class PartRuntime
        {
            public Transform body;
            public Vector3 restPosition;
            public Quaternion restRotation;
            public Vector3 velocity;
            public Vector3 spinAxis;
            public float spin;
            public float floor;
        }

        private sealed class StretchRuntime
        {
            public Phase phase;
            public float phaseStart;
            public float fallAt = -1f;
            public float angle;
            public float drive = 1f;
            public float driveFrom = 1f;
            public float driveTo = 1f;
            public float driveStart;
            public float driveSeconds;
            public float shiverUntil;
            public float shiver;
            public Vector3 restPosition;
            public bool landed;            // Its first part has reached the bottom and the far crash has sounded.
            public readonly List<PartRuntime> parts = new List<PartRuntime>();
        }

        private sealed class GearRuntime
        {
            public Quaternion restRotation;
            public int stretch = -1;
        }

        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The bridge's collapse, which this follows.")]
        [SerializeField] private BridgeCollapse collapse;

        [Tooltip("The overhead line driven by the train.")]
        [SerializeField] private TransportLine line;

        //==================== TRAIN =====================
        [Header("Train")]
        [Tooltip("The bays of the train, left to right.")]
        [SerializeField] private List<Stretch> stretches = new List<Stretch>();

        [Tooltip("Every cog of the train. Each must sit under one stretch's root.")]
        [SerializeField] private List<Gear> gears = new List<Gear>();

        [Tooltip("Counterweights and other parts that wind down with a stretch.")]
        [SerializeField] private List<Follower> followers = new List<Follower>();

        [Tooltip("Degrees per second of a cog with Ratio 1 at full drive.")]
        [SerializeField] private float degreesPerSecond = 9f;

        //==================== IMPACT =====================
        [Header("Impact")]
        [SerializeField, Min(0f)] private float impactShiver = 0.07f;

        [SerializeField, Min(0f)] private float impactSeconds = 1.1f;

        [Tooltip("Drive the train drops to as the impact hits it, before it recovers.")]
        [SerializeField, Range(0f, 1f)] private float labourDrive = 0.4f;

        [Tooltip("Game seconds the train labours after the impact.")]
        [SerializeField, Min(0f)] private float labourSeconds = 1.4f;

        //==================== FAILURE =====================
        [Header("Failure")]
        [Tooltip("Seconds a stretch strains (shudders and races) before it breaks.")]
        [SerializeField, Min(0f)] private float strainSeconds = 0.8f;

        [SerializeField, Min(0f)] private float strainShiver = 0.1f;

        [Tooltip("Seconds a stretch takes to grind to a stop once its drive is gone.")]
        [SerializeField, Min(0.01f)] private float windDownSeconds = 2.5f;

        [Tooltip("Seconds the line takes to stop when the train first breaks.")]
        [SerializeField, Min(0.01f)] private float lineStopSeconds = 1.4f;

        [Tooltip("Game seconds between stretches in the final cascade.")]
        [SerializeField, Min(0f)] private float cascadeStagger = 0.2f;

        //==================== FALL =====================
        [Header("Fall")]
        [SerializeField, Min(0f)] private float fallGravity = 20f;

        [Tooltip("A falling part is hidden once it is this far below where it stood. Keep it well below the bottom of every camera's frame (the observation view sees down to about y -46), so nothing vanishes in view.")]
        [SerializeField, Min(1f)] private float hideBelow = 110f;

        [Tooltip("Sideways scatter of falling parts, in units per second.")]
        [SerializeField, Min(0f)] private float scatter = 1.2f;

        [Tooltip("How fast falling parts drift towards the bridge, in units per second, so they fall clear of the back wall right behind the train instead of sinking into it. They stay far behind the route.")]
        [SerializeField, Min(0f)] private float drift = 0.8f;

        [Tooltip("How far a falling part tumbles out of the wall's plane. Small, so long girders do not swing into the pilasters.")]
        [SerializeField, Range(0f, 0.5f)] private float tumbleTilt = 0.08f;

        [Tooltip("Seed of the scatter and spin, so every attempt falls the same way.")]
        [SerializeField] private int seed = 11;

        //==================== FEEDBACK =====================
        [Header("Feedback")]
        [Tooltip("Camera shake as a stretch breaks (the bridge's fall impulse works).")]
        [SerializeField] private CinemachineImpulseSource impulse;

        [SerializeField, Min(0f)] private float breakForce = 0.3f;

        [SerializeField] private ParticleSystem sparks;

        [SerializeField, Min(0)] private int sparksOnBreak = 30;

        [SerializeField] private ParticleSystem debris;

        [SerializeField, Min(0)] private int debrisOnBreak = 24;

        //==================== SOUND =====================
        [Header("Sound")]
        [Tooltip("The impact jolting the whole train. Empty: silent.")]
        [SerializeField] private AudioClip labourClip;

        [Tooltip("One is played as a stretch starts to strain. Empty: silent.")]
        [SerializeField] private AudioClip[] strainClips = new AudioClip[0];

        [Tooltip("One is played as a stretch breaks away. Empty: silent.")]
        [SerializeField] private AudioClip[] breakClips = new AudioClip[0];

        [Tooltip("One is played far below, where a broken stretch's first part reaches the bottom. Empty: silent.")]
        [SerializeField] private AudioClip[] landClips = new AudioClip[0];

        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        [Tooltip("Volume of the far crash below.")]
        [SerializeField, Range(0f, 1f)] private float landVolume = 0.7f;

        [Tooltip("Game seconds before another sound of the same kind may start, so the final cascade does not pile them up.")]
        [SerializeField, Min(0f)] private float soundGap = 0.3f;

        [Tooltip("Distance at which the machinery's sounds have faded out. The listener is on the camera, about 55 m from the train.")]
        [SerializeField, Min(1f)] private float hearingDistance = 220f;

        [Tooltip("How much the machinery's sounds come from where they happen (1) rather than from everywhere (0).")]
        [SerializeField, Range(0f, 1f)] private float spatial = 0.6f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [SerializeField] private bool logFailure;

        [ReadOnly, SerializeField] private int broken;
        [ReadOnly, SerializeField] private int soundsPlayed;

        private readonly List<StretchRuntime> runtime = new List<StretchRuntime>();
        private readonly List<GearRuntime> gearRuntime = new List<GearRuntime>();
        private readonly List<int> order = new List<int>();
        private float labourUntil = -1f;
        private bool lineStopped;
        private bool captured;
        private AudioSource voice;
        private AudioSource fallVoice;
        private float lastStrainSound = -100f;
        private float lastBreakSound = -100f;
        private float lastLandSound = -100f;
        private int soundPick;

        public int StretchCount => stretches.Count;

        public int Broken => broken;

        /// <summary>Sounds the machinery has played (labour, strain, break and far crash), across attempts.</summary>
        public int SoundsPlayed => soundsPlayed;

        public bool IsBroken(int index) => Runtime(index).phase == Phase.Falling;

        public bool IsStraining(int index) => Runtime(index).phase == Phase.Straining;

        public float DriveOf(int index) => Runtime(index).drive;

        public float AngleOf(int index) => Runtime(index).angle;

        public Transform RootOf(int index) => stretches[index].root;

        public float LeftOf(int index) => stretches[index].left;

        public float RightOf(int index) => stretches[index].right;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (collapse == null)
            {
                collapse = FindAnyObjectByType<BridgeCollapse>();
            }

            voice = AddVoice("Machinery Sound");
            fallVoice = AddVoice("Machinery Fall Sound");
        }

        private void Start()
        {
            Capture();
            if (collapse != null)
            {
                collapse.Began += OnBegan;
                collapse.CascadeStarted += OnCascade;
                collapse.Restored += Restore;
            }
        }

        private void OnDestroy()
        {
            if (collapse != null)
            {
                collapse.Began -= OnBegan;
                collapse.CascadeStarted -= OnCascade;
                collapse.Restored -= Restore;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || !captured)
            {
                return;
            }

            float now = Time.time;
            if (labourUntil > 0f && now >= labourUntil)
            {
                labourUntil = -1f;
                for (int i = 0; i < runtime.Count; i++)
                {
                    if (runtime[i].phase == Phase.Running && runtime[i].driveTo > 0f)
                    {
                        SetDrive(runtime[i], 1f, RecoverSeconds, now);
                    }
                }

                if (line != null && !lineStopped)
                {
                    line.SetDrive(1f, RecoverSeconds);
                }
            }

            bool collapsing = collapse != null && collapse.State == BridgeCollapse.CollapseState.Collapsing && collapse.FrontMoving;
            for (int i = 0; i < stretches.Count; i++)
            {
                StretchRuntime r = runtime[i];
                if (stretches[i].root == null)
                {
                    continue;
                }

                if (r.phase == Phase.Falling)
                {
                    FallParts(r, dt);
                    continue;
                }

                if (r.fallAt >= 0f && now >= r.fallAt)
                {
                    Break(i, now);
                    continue;
                }

                if (r.phase == Phase.Running && collapsing && !stretches[i].cascadeOnly && collapse.FrontX >= stretches[i].breakAtFrontX)
                {
                    StartStrain(i, now);
                }

                if (r.phase == Phase.Straining && r.fallAt < 0f && now - r.phaseStart >= strainSeconds)
                {
                    Break(i, now);
                    continue;
                }

                Turn(i, r, now, dt);
            }
        }

        //==================== THE TRAIN =====================
        private void Turn(int index, StretchRuntime r, float now, float dt)
        {
            if (r.driveSeconds > 0f)
            {
                float t = Mathf.Clamp01((now - r.driveStart) / r.driveSeconds);
                r.drive = Mathf.Lerp(r.driveFrom, r.driveTo, Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f)
                {
                    r.driveSeconds = 0f;
                }
            }

            r.angle += degreesPerSecond * r.drive * dt;
            float shake = now < r.shiverUntil ? r.shiver : 0f;
            Vector3 offset = Vector3.zero;
            if (shake > 0f)
            {
                float t = now * 37f;
                offset = new Vector3(Mathf.PerlinNoise(t, index * 3.7f) - 0.5f, Mathf.PerlinNoise(index * 3.7f, t) - 0.5f, 0f) * (2f * shake);
            }

            stretches[index].root.localPosition = r.restPosition + offset;
            for (int g = 0; g < gears.Count; g++)
            {
                if (gearRuntime[g].stretch == index && gears[g].body != null)
                {
                    gears[g].body.localRotation = gearRuntime[g].restRotation * Quaternion.AngleAxis(r.angle * gears[g].ratio, Vector3.forward);
                }
            }
        }

        private void OnBegan()
        {
            float now = Time.time;
            for (int i = 0; i < runtime.Count; i++)
            {
                StretchRuntime r = runtime[i];
                r.shiver = impactShiver;
                r.shiverUntil = now + impactSeconds;
                SetDrive(r, labourDrive, LabourEaseSeconds, now);
            }

            foreach (Follower follower in followers)
            {
                if (follower.motion != null)
                {
                    follower.motion.Tremble(impactShiver, impactSeconds);
                }
            }

            if (line != null)
            {
                line.SetDrive(labourDrive, LabourEaseSeconds);
            }

            labourUntil = now + labourSeconds;
            PlayAt(voice, labourClip, NearestCentre(), volume);
            Log("the impact shakes the train");
        }

        private void StartStrain(int index, float now)
        {
            StretchRuntime r = runtime[index];
            r.phase = Phase.Straining;
            r.phaseStart = now;
            r.shiver = strainShiver;
            r.shiverUntil = now + strainSeconds;
            SetDrive(r, RaceDrive, strainSeconds * 0.5f, now);
            if (now - lastStrainSound >= soundGap)
            {
                lastStrainSound = now;
                PlayAt(voice, Pick(strainClips), GantryPoint(index), volume);
            }

            Log($"'{stretches[index].root.name}' strains");
        }

        private void Break(int index, float now)
        {
            Stretch stretch = stretches[index];
            StretchRuntime r = runtime[index];
            r.phase = Phase.Falling;
            r.phaseStart = now;
            r.fallAt = -1f;
            r.landed = false;
            broken++;
            stretch.root.localPosition = r.restPosition;

            var random = new System.Random(seed * 997 + index * 31);
            float spinOfGears = degreesPerSecond * Mathf.Max(r.drive, 0.3f);
            foreach (PartRuntime part in r.parts)
            {
                if (part.body == null)
                {
                    continue;
                }

                part.velocity = new Vector3(Range(random, -scatter, scatter), Range(random, 0.2f, 1.6f), -Range(random, drift * 0.4f, drift));
                float gearRatio = GearRatioOf(part.body);
                if (gearRatio != 0f)
                {
                    part.spinAxis = part.body.forward;
                    part.spin = spinOfGears * gearRatio * Range(random, 3f, 6f);
                }
                else
                {
                    part.spinAxis = new Vector3(Range(random, -tumbleTilt, tumbleTilt), Range(random, -tumbleTilt, tumbleTilt), 1f).normalized;
                    part.spin = Range(random, -70f, 70f);
                }
            }

            // The drive comes in from the right: everything to the left of the break grinds to a stop.
            for (int i = 0; i < index; i++)
            {
                if (runtime[i].phase != Phase.Falling)
                {
                    SetDrive(runtime[i], 0f, windDownSeconds, now);
                }
            }

            foreach (Follower follower in followers)
            {
                if (follower.motion != null && follower.stretch <= index)
                {
                    follower.motion.SetDrive(0f, windDownSeconds);
                }
            }

            if (line != null)
            {
                if (!lineStopped)
                {
                    lineStopped = true;
                    line.SetDrive(0f, lineStopSeconds);
                }

                line.Break(stretch.left, stretch.right);
            }

            if (now - lastBreakSound >= soundGap)
            {
                lastBreakSound = now;
                PlayAt(voice, Pick(breakClips), GantryPoint(index), volume);
            }

            if (impulse != null && breakForce > 0f)
            {
                impulse.GenerateImpulseWithForce(breakForce);
            }

            Vector3 at = new Vector3((stretch.left + stretch.right) * 0.5f, stretch.root.position.y, stretch.root.position.z);
            foreach (Gear gear in gears)
            {
                if (gear.body != null && gear.body.IsChildOf(stretch.root))
                {
                    at = gear.body.position;
                    break;
                }
            }

            if (sparks != null && sparksOnBreak > 0)
            {
                sparks.Emit(new ParticleSystem.EmitParams { position = at, applyShapeToPosition = true }, sparksOnBreak);
            }

            if (debris != null && debrisOnBreak > 0)
            {
                var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
                for (int k = 0; k < debrisOnBreak; k++)
                {
                    emit.position = at + new Vector3(Range(random, -4f, 4f), Range(random, -2f, 2f), Range(random, -1f, 1f));
                    debris.Emit(emit, 1);
                }
            }

            Log($"'{stretch.root.name}' breaks away");
        }

        private void OnCascade(int from)
        {
            if (collapse == null)
            {
                return;
            }

            float now = Time.time;
            float centre = (collapse.LeftOf(from) + collapse.RightOf(from)) * 0.5f;
            order.Clear();
            for (int i = 0; i < stretches.Count; i++)
            {
                if (stretches[i].root != null && runtime[i].phase != Phase.Falling && runtime[i].fallAt < 0f)
                {
                    order.Add(i);
                }
            }

            order.Sort((a, b) => Mathf.Abs(Centre(a) - centre).CompareTo(Mathf.Abs(Centre(b) - centre)));
            for (int rank = 0; rank < order.Count; rank++)
            {
                StretchRuntime r = runtime[order[rank]];
                r.fallAt = now + cascadeStagger * (rank + 1);
                r.shiver = strainShiver;
                r.shiverUntil = r.fallAt;
            }

            Log($"the final leap: {order.Count} stretches follow");
        }

        /// <summary>The whole machine back in place and turning, the line whole and running.</summary>
        public void Restore()
        {
            if (!captured)
            {
                return;
            }

            for (int i = 0; i < stretches.Count; i++)
            {
                StretchRuntime r = runtime[i];
                if (stretches[i].root == null)
                {
                    continue;
                }

                r.phase = Phase.Running;
                r.fallAt = -1f;
                r.landed = false;
                r.angle = 0f;
                r.drive = r.driveFrom = r.driveTo = 1f;
                r.driveSeconds = 0f;
                r.shiverUntil = 0f;
                stretches[i].root.localPosition = r.restPosition;
                foreach (PartRuntime part in r.parts)
                {
                    if (part.body == null)
                    {
                        continue;
                    }

                    part.body.gameObject.SetActive(true);
                    part.body.SetLocalPositionAndRotation(part.restPosition, part.restRotation);
                }
            }

            for (int g = 0; g < gears.Count; g++)
            {
                if (gears[g].body != null)
                {
                    gears[g].body.localRotation = gearRuntime[g].restRotation;
                }
            }

            foreach (Follower follower in followers)
            {
                if (follower.motion != null)
                {
                    follower.motion.StopTrembling();
                    follower.motion.SetDrive(1f, 0f);
                }
            }

            if (line != null)
            {
                line.Restore();
            }

            broken = 0;
            labourUntil = -1f;
            lineStopped = false;
            lastStrainSound = lastBreakSound = lastLandSound = -100f;
            soundPick = 0;
            if (voice != null)
            {
                voice.Stop();
            }

            if (fallVoice != null)
            {
                fallVoice.Stop();
            }

            Log("the machine is back");
        }

        //==================== FALLING =====================
        private void FallParts(StretchRuntime r, float dt)
        {
            foreach (PartRuntime part in r.parts)
            {
                if (part.body == null || !part.body.gameObject.activeSelf)
                {
                    continue;
                }

                part.velocity += Vector3.down * (fallGravity * dt);
                part.body.position += part.velocity * dt;
                part.body.Rotate(part.spinAxis, part.spin * dt, Space.World);
                if (part.body.position.y < part.floor)
                {
                    part.body.gameObject.SetActive(false);
                    if (!r.landed)
                    {
                        r.landed = true;
                        float now = Time.time;
                        if (now - lastLandSound >= soundGap)
                        {
                            lastLandSound = now;
                            PlayAt(fallVoice, Pick(landClips), part.body.position, volume * landVolume);
                        }
                    }
                }
            }
        }

        private float GearRatioOf(Transform body)
        {
            foreach (Gear gear in gears)
            {
                if (gear.body == body)
                {
                    return gear.ratio;
                }
            }

            return 0f;
        }

        private float Centre(int index)
        {
            return (stretches[index].left + stretches[index].right) * 0.5f;
        }

        private static void SetDrive(StretchRuntime r, float value, float seconds, float now)
        {
            r.driveFrom = r.drive;
            r.driveTo = Mathf.Max(0f, value);
            r.driveStart = now;
            r.driveSeconds = Mathf.Max(0.01f, seconds);
        }

        private static float Range(System.Random random, float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        //==================== SOUND =====================
        private void PlayAt(AudioSource source, AudioClip clip, Vector3 at, float level)
        {
            if (source == null || clip == null)
            {
                return;
            }

            source.transform.position = at;
            source.PlayOneShot(clip, level);
            soundsPlayed++;
        }

        // The clips take turns, so the same one is never heard twice in a row; every attempt hears the same order.
        private AudioClip Pick(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            return clips[soundPick++ % clips.Length];
        }

        // Where a stretch's sound comes from: its first cog, or the middle of its rail.
        private Vector3 GantryPoint(int index)
        {
            Stretch stretch = stretches[index];
            foreach (Gear gear in gears)
            {
                if (gear.body != null && gear.body.IsChildOf(stretch.root))
                {
                    return gear.body.position;
                }
            }

            return new Vector3((stretch.left + stretch.right) * 0.5f, stretch.root.position.y, stretch.root.position.z);
        }

        // The stretch nearest the camera (where the player is), for the impact's sound.
        private Vector3 NearestCentre()
        {
            Camera cam = Camera.main;
            float x = cam != null ? cam.transform.position.x : (collapse != null ? collapse.FrontX : 0f);
            int best = -1;
            for (int i = 0; i < stretches.Count; i++)
            {
                if (stretches[i].root != null && (best < 0 || Mathf.Abs(Centre(i) - x) < Mathf.Abs(Centre(best) - x)))
                {
                    best = i;
                }
            }

            return best >= 0 ? GantryPoint(best) : transform.position;
        }

        // A source in the Sound Effects group, so the settings slider applies.
        private AudioSource AddVoice(string name)
        {
            var owner = new GameObject(name);
            owner.transform.SetParent(transform, false);
            AudioChannel channel = owner.AddComponent<AudioChannel>();
            AudioSource source = channel.Source;
            source.playOnAwake = false;
            source.spatialBlend = spatial;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 30f;
            source.maxDistance = hearingDistance;
            source.dopplerLevel = 0f;
            channel.Refresh();
            return source;
        }

        private void Log(string message)
        {
            if (logFailure)
            {
                Debug.Log($"[{nameof(FailingMachinery)}] {message}.", this);
            }
        }

        //==================== SETUP =====================
        private StretchRuntime Runtime(int index)
        {
            if (!captured)
            {
                Capture();
            }

            return runtime[index];
        }

        private void Capture()
        {
            runtime.Clear();
            foreach (Stretch stretch in stretches)
            {
                var r = new StretchRuntime();
                if (stretch.root != null)
                {
                    r.restPosition = stretch.root.localPosition;
                    foreach (Transform child in stretch.root)
                    {
                        r.parts.Add(new PartRuntime
                        {
                            body = child,
                            restPosition = child.localPosition,
                            restRotation = child.localRotation,
                            floor = child.position.y - hideBelow
                        });
                    }

                    foreach (Collider part in stretch.root.GetComponentsInChildren<Collider>(true))
                    {
                        part.enabled = false;
                    }
                }

                runtime.Add(r);
            }

            gearRuntime.Clear();
            foreach (Gear gear in gears)
            {
                var g = new GearRuntime();
                if (gear.body != null)
                {
                    g.restRotation = gear.body.localRotation;
                    for (int i = 0; i < stretches.Count; i++)
                    {
                        if (stretches[i].root != null && gear.body.IsChildOf(stretches[i].root))
                        {
                            g.stretch = i;
                            break;
                        }
                    }
                }

                gearRuntime.Add(g);
            }

            captured = true;
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            if (!GeneratedRoom.ShowsGizmos(this))
            {
                return;
            }

            foreach (Stretch stretch in stretches)
            {
                if (stretch.root == null)
                {
                    continue;
                }

                Gizmos.color = stretch.cascadeOnly ? new Color(0.6f, 0.6f, 0.6f, 0.6f) : new Color(0.9f, 0.45f, 0.2f, 0.9f);
                float y = stretch.root.position.y;
                float z = stretch.root.position.z;
                Gizmos.DrawLine(new Vector3(stretch.left, y, z), new Vector3(stretch.right, y, z));
                Gizmos.DrawWireSphere(new Vector3(stretch.breakAtFrontX, 0f, 0f), 0.4f);
            }
        }
    }
}
