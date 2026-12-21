using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;

namespace TheSpaceBetween
{
    /// <summary>
    /// The Central Core going down, one anchor at a time. Each housing that leaves its cradle is felt at once: the view
    /// shakes briefly, the rods of that anchor's two containment tanks snap (their broken ends keep sparking) and the
    /// tanks fall and break, the two great wheels turn faster and strain, and the cradle's light and wire turn green.
    ///
    /// Once every anchor is out, a short camera-only sequence: control is held, the view settles on the core, the wheels
    /// break off and fall, the machine winds down, and the lights go off one by one: the core's strips from the top down,
    /// the anchors' lights and wires, then the room's lights, each with a relay's clunk. The emergency light comes up and
    /// the sealed exit opens; the protagonist is left facing it. A consequence of the puzzle, not an explosion. No
    /// dialogue.
    ///
    /// Everything that falls lands on whatever is under it (found with a cast against the level's colliders), so nothing
    /// sinks into the floor. Restarting the room puts all of it back: tanks, wheels, lights, machine, exit and camera, to
    /// be taken apart again.
    /// </summary>
    public sealed class CoreShutdown : MonoBehaviour
    {
        private const float WheelLeanLimit = 30f;
        private const float SettleBounce = 0.12f;

        [Header("Core")]
        [Tooltip("Every anchor that must be displaced. Each lists the containment tanks its release drops.")]
        [SerializeField] private List<CoreAnchor> anchors = new List<CoreAnchor>();

        [Tooltip("Powered when the core is down, such as the chamber's sealed exit door.")]
        [SerializeField] private List<Mechanism> exitDoors = new List<Mechanism>();

        [Tooltip("Switched off the moment the shutdown starts, such as the core's security camera.")]
        [SerializeField] private List<Mechanism> switchedOffAtStart = new List<Mechanism>();

        [Header("Each Housing Out")]
        [Tooltip("Shaken briefly as each housing leaves its cradle. The cameras need a Cinemachine Impulse Listener.")]
        [SerializeField] private CinemachineImpulseSource shake;

        [Tooltip("Strength of the shake for each housing.")]
        [SerializeField, Min(0f)] private float shakeForce = 0.35f;

        [Tooltip("The machine's two great wheels: each housing out makes them turn faster; after the last one they break off and fall.")]
        [SerializeField] private List<MachineMotion> wheels = new List<MachineMotion>();

        [Tooltip("How much faster the wheels turn with each housing out, as a share of their speed at the start (1.5: 2.5, 4 and 5.5 times).")]
        [SerializeField, Min(0f)] private float wheelSpeedUp = 1.5f;

        [Tooltip("Real seconds the wheels take to reach each new speed.")]
        [SerializeField, Min(0.1f)] private float stepSeconds = 1.4f;

        [Tooltip("Game seconds between an anchor's first tank falling and its second.")]
        [SerializeField, Min(0f)] private float secondTankAfter = 0.35f;

        [Tooltip("Optional: glass shards thrown where each tank lands (a Particle System that only emits when asked).")]
        [SerializeField] private ParticleSystem glassShards;

        [Header("Sequence")]
        [Tooltip("The still view of the core held during the shutdown. Off until then.")]
        [SerializeField] private CinemachineCamera coreView;

        [Tooltip("The core's own light strips. They go dark one by one, from the top down.")]
        [SerializeField] private List<Renderer> coreLights = new List<Renderer>();

        [Tooltip("The machine's moving parts: they wind down once the core fails.")]
        [SerializeField] private List<MachineMotion> machine = new List<MachineMotion>();

        [Tooltip("The protagonist, turned to face the exit at the end. Found in the scene when left empty.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The exit the protagonist faces once the core is down.")]
        [SerializeField] private Transform exitPoint;

        [Tooltip("Real seconds the wheels race and strain in the core view before they break off.")]
        [SerializeField, Min(0f)] private float wheelsBreakAfter = 0.9f;

        [Tooltip("Real seconds between the first wheel breaking off and the second.")]
        [SerializeField, Min(0f)] private float secondWheelAfter = 0.3f;

        [Tooltip("Strength of the shake when a wheel hits the ground.")]
        [SerializeField, Min(0f)] private float wheelShakeForce = 0.9f;

        [Tooltip("Strength of the shake once all the housings are out, as the core view settles and before the wheels break.")]
        [SerializeField, Min(0f)] private float allOutShakeForce = 1.2f;

        [Tooltip("Real seconds the camera may take to settle on the core view before that shake (the camera blend).")]
        [SerializeField, Min(0f)] private float viewSettleSeconds = 2.2f;

        [Tooltip("Called once as the shutdown begins, after the last housing (the level's music fades out with the power).")]
        [SerializeField] private UnityEvent poweringDown = new UnityEvent();

        [Header("Sound")]
        [Tooltip("Plays the core's own sounds: the steps, the shutdown, the wheels and the relays.")]
        [SerializeField] private AudioSource audioSource;

        [Tooltip("Played as each anchor's step begins. Optional.")]
        [SerializeField] private AudioClip stepClip;

        [Tooltip("Played as the core finally goes down. Optional.")]
        [SerializeField] private AudioClip shutdownClip;

        [Tooltip("A rod snapping, played at its broken end. One is picked each time.")]
        [SerializeField] private AudioClip[] rodSnapClips;

        [Tooltip("A fallen tank hitting the ground. One is picked each time.")]
        [SerializeField] private AudioClip[] tankHitClips;

        [Tooltip("The tank's glass breaking as it lands.")]
        [SerializeField] private AudioClip glassBreakClip;

        [Tooltip("A wheel crashing down.")]
        [SerializeField] private AudioClip wheelCrashClip;

        [Tooltip("A relay throwing as each light goes off. One is picked each time.")]
        [SerializeField] private AudioClip[] lightOffClips;

        [Header("Lights")]
        [Tooltip("Room lights that go off one by one, down to the given fraction.")]
        [SerializeField] private List<Light> roomLights = new List<Light>();

        [Tooltip("How much of the room light is left after the shutdown.")]
        [SerializeField, Range(0f, 1f)] private float remainingLight = 0.25f;

        [Tooltip("Switched on when the power fails: the emergency lighting.")]
        [SerializeField] private GameObject emergencyLights;

        [Tooltip("Real seconds before the view moves to the core.")]
        [SerializeField, Min(0f)] private float settleSeconds = 0.6f;

        [Tooltip("Real seconds the machine takes to wind down once the wheels have gone.")]
        [SerializeField, Min(0.1f)] private float failSeconds = 3f;

        [Tooltip("Real seconds between one of the core's strips going off and the next (they go from the top down).")]
        [SerializeField, Min(0f)] private float stripInterval = 0.18f;

        [Tooltip("Real seconds between one room light (or anchor light) going off and the next.")]
        [SerializeField, Min(0f)] private float lightInterval = 0.45f;

        [Tooltip("Real seconds held in emergency light before control returns.")]
        [SerializeField, Min(0f)] private float holdSeconds = 2.2f;

        [ReadOnly, SerializeField] private string stage = "Running";

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // Something that broke loose and fell: where it hung, so a restart can put it back.
        private sealed class Fallen
        {
            public Transform Body;
            public Transform Parent;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public MachineMotion Motion;
            public TankExperiment Tank;
            public bool Landed;
        }

        private readonly List<Fallen> fallen = new List<Fallen>();
        private readonly List<CoreAnchor> stepped = new List<CoreAnchor>();
        private bool started;
        private float[] lightStart;
        private float[] driveStart;
        private float[] wheelStart;
        private RoomReset room;

        public string Stage => stage;

        public bool IsDown => stage == "Down";

        public int Displaced
        {
            get
            {
                int count = 0;
                foreach (CoreAnchor anchor in anchors)
                {
                    if (anchor != null && anchor.Released)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public int AnchorCount => anchors.Count;

        /// <summary>How many housings' steps have been shown: shake, tanks and wheels.</summary>
        public int StepsShown => stepped.Count;

        /// <summary>The machine's speed now, as a fraction of its speed at the start (1 running, 0 stopped).</summary>
        public float MachineDrive
        {
            get
            {
                if (driveStart == null)
                {
                    return 1f;
                }

                for (int i = 0; i < machine.Count; i++)
                {
                    if (machine[i] != null && driveStart[i] > 0f && !wheels.Contains(machine[i]))
                    {
                        return machine[i].Drive / driveStart[i];
                    }
                }

                return 1f;
            }
        }

        /// <summary>The wheels' speed now, as a multiple of their speed at the start.</summary>
        public float WheelDrive => wheelStart != null && wheels.Count > 0 && wheels[0] != null && wheelStart[0] > 0f
            ? wheels[0].Drive / wheelStart[0]
            : 1f;

        /// <summary>Things that have fallen so far (tanks and wheels), and how many of them have landed.</summary>
        public int FallenCount => fallen.Count;

        public int LandedCount
        {
            get
            {
                int count = 0;
                foreach (Fallen thing in fallen)
                {
                    if (thing.Landed)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>Whether both wheels have broken off.</summary>
        public bool WheelsDown { get; private set; }

        /// <summary>How many lights have gone off in the shutdown so far, one at a time.</summary>
        public int LightsGone { get; private set; }

        /// <summary>True once the last light has gone off.</summary>
        public bool LightsOut { get; private set; }

        private void Awake()
        {
            if (coreView != null)
            {
                coreView.enabled = false;
            }

            if (emergencyLights != null)
            {
                emergencyLights.SetActive(false);
            }

            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }
        }

        private void Start()
        {
            // Measured once the scene is set up, so the restart puts back the room as it was built.
            lightStart = new float[roomLights.Count];
            for (int i = 0; i < roomLights.Count; i++)
            {
                lightStart[i] = roomLights[i] != null ? roomLights[i].intensity : 0f;
            }

            driveStart = new float[machine.Count];
            for (int i = 0; i < machine.Count; i++)
            {
                driveStart[i] = machine[i] != null ? machine[i].Drive : 0f;
            }

            wheelStart = new float[wheels.Count];
            for (int i = 0; i < wheels.Count; i++)
            {
                wheelStart[i] = wheels[i] != null ? wheels[i].Drive : 0f;
            }

            room = anchors.Count > 0 && anchors[0] != null ? RoomReset.FindOwner(anchors[0].transform.position) : null;
            if (room != null)
            {
                room.WasReset += OnRoomReset;
            }
        }

        private void OnDestroy()
        {
            if (room != null)
            {
                room.WasReset -= OnRoomReset;
            }
        }

        // The restart: the core runs again, lit, at full speed, with every tank and wheel hung back up, behind a sealed exit.
        private void OnRoomReset()
        {
            bool wasDown = started;
            StopAllCoroutines();
            started = false;
            stepped.Clear();
            stage = "Running";
            PutBackWhatFell();
            SetLights(true);
            for (int i = 0; i < roomLights.Count; i++)
            {
                if (roomLights[i] != null)
                {
                    roomLights[i].intensity = lightStart[i];
                }
            }

            for (int i = 0; i < machine.Count; i++)
            {
                if (machine[i] != null)
                {
                    machine[i].SetDrive(driveStart[i], 0.5f);
                }
            }

            for (int i = 0; i < wheels.Count; i++)
            {
                if (wheels[i] != null)
                {
                    wheels[i].SetDrive(wheelStart[i], 0f);
                    wheels[i].StopTrembling();
                }
            }

            if (!wasDown)
            {
                return;
            }

            ReleaseFacing();
            if (coreView != null)
            {
                coreView.enabled = false;
            }

            if (emergencyLights != null)
            {
                emergencyLights.SetActive(false);
            }

            SetPowered(exitDoors, false);
            SetPowered(switchedOffAtStart, true);
        }

        private static void SetPowered(List<Mechanism> mechanisms, bool powered)
        {
            foreach (Mechanism mechanism in mechanisms)
            {
                if (mechanism != null)
                {
                    mechanism.SetPowered(powered);
                }
            }
        }

        private void Update()
        {
            if (started || anchors.Count == 0)
            {
                return;
            }

            // Every housing out is felt at once, the last one too.
            foreach (CoreAnchor anchor in anchors)
            {
                if (anchor != null && anchor.Released && !stepped.Contains(anchor))
                {
                    stepped.Add(anchor);
                    StartCoroutine(Step(anchor, stepped.Count));
                }
            }

            if (stepped.Count < anchors.Count)
            {
                return;
            }

            FacilityUI ui = FacilityUI.Current;
            if (ui != null && (ui.IsReturning || ui.IsPaused || ui.IsLeaving || ui.IsEnding))
            {
                return;
            }

            started = true;
            StartCoroutine(Play(ui));
        }

        //==================== EACH HOUSING OUT =====================
        // One housing out: a short shake, that anchor's tanks break away and fall, and the wheels race a step faster.
        private IEnumerator Step(CoreAnchor anchor, int step)
        {
            stage = $"Step {step} of {anchors.Count}";
            Play(stepClip);
            if (shake != null && shakeForce > 0f)
            {
                shake.GenerateImpulseWithForce(shakeForce);
            }

            float delay = 0f;
            foreach (TankExperiment tank in anchor.Drops)
            {
                if (tank != null && !tank.IsBroken)
                {
                    StartCoroutine(DropTank(tank, delay));
                    delay += secondTankAfter;
                }
            }

            for (int i = 0; i < wheels.Count; i++)
            {
                if (wheels[i] != null && wheels[i].enabled)
                {
                    wheels[i].SetDrive(wheelStart[i] * (1f + wheelSpeedUp * step), stepSeconds);
                    wheels[i].Tremble(0.02f * step, stepSeconds * 1.5f);
                }
            }

            yield return new WaitForSecondsRealtime(stepSeconds);
            if (!started)
            {
                stage = "Running";
            }
        }

        private IEnumerator DropTank(TankExperiment tank, float delay)
        {
            if (delay > 0f)
            {
                yield return new WaitForSeconds(delay);
            }

            Transform body = tank.Tank;
            if (body == null)
            {
                yield break;
            }

            tank.BreakAway(Pick(rodSnapClips));
            Fallen record = Hold(body, null, tank);
            yield return Fall(record, false);
            tank.Land(Pick(tankHitClips), glassBreakClip);
            if (glassShards != null)
            {
                glassShards.transform.position = BoundsOf(body).center;
                glassShards.Emit(40);
            }
        }

        //==================== THE SHUTDOWN =====================
        private IEnumerator Play(FacilityUI ui)
        {
            stage = "Settling";
            SetPowered(switchedOffAtStart, false);
            poweringDown.Invoke();

            if (ui != null)
            {
                ui.SetCutscene(true);
            }

            yield return new WaitForSecondsRealtime(settleSeconds);
            if (coreView != null)
            {
                coreView.enabled = true;
                coreView.Prioritize();

                // Let the camera arrive on the core first, so the shake below is seen rather than lost in the blend.
                CinemachineBrain brain = CinemachineCore.FindPotentialTargetBrain(coreView);
                float settleUntil = Time.unscaledTime + viewSettleSeconds;
                yield return null;
                while (brain != null && brain.IsBlending && Time.unscaledTime < settleUntil)
                {
                    yield return null;
                }
            }

            // All the housings are out: the whole machine jolts, then the wheels race and break off one after the other.
            stage = "Failing";
            if (shake != null && allOutShakeForce > 0f)
            {
                shake.GenerateImpulseWithForce(allOutShakeForce);
            }

            Play(shutdownClip);
            foreach (MachineMotion wheel in wheels)
            {
                if (wheel != null)
                {
                    wheel.Tremble(0.08f, wheelsBreakAfter + 0.2f);
                }
            }

            yield return new WaitForSecondsRealtime(wheelsBreakAfter);
            var wheelFalls = new List<Fallen>();
            for (int i = 0; i < wheels.Count; i++)
            {
                if (wheels[i] == null)
                {
                    continue;
                }

                Fallen record = Hold(wheels[i].transform, wheels[i], null);
                wheelFalls.Add(record);
                StartCoroutine(Fall(record, true));
                if (i < wheels.Count - 1)
                {
                    yield return new WaitForSecondsRealtime(secondWheelAfter);
                }
            }

            WheelsDown = true;
            for (int i = 0; i < machine.Count; i++)
            {
                if (machine[i] != null && !wheels.Contains(machine[i]))
                {
                    machine[i].SetDrive(0f, failSeconds * 1.4f);
                }
            }

            float until = Time.unscaledTime + 4f;
            while (!AllLanded(wheelFalls) && Time.unscaledTime < until)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.5f);

            // The lights go one by one: the core's strips from the top down, the anchors, then the room.
            stage = "Lights Out";
            var strips = new List<Renderer>(coreLights);
            strips.RemoveAll(strip => strip == null);
            strips.Sort((a, b) => b.bounds.center.y.CompareTo(a.bounds.center.y));
            foreach (Renderer strip in strips)
            {
                SwitchOff(strip);
                Play(Pick(lightOffClips), 0.55f);
                LightsGone++;
                yield return new WaitForSecondsRealtime(stripInterval);
            }

            foreach (CoreAnchor anchor in anchors)
            {
                if (anchor != null)
                {
                    anchor.SetLit(false);
                    Play(Pick(lightOffClips), 0.7f);
                    LightsGone++;
                    yield return new WaitForSecondsRealtime(lightInterval * 0.6f);
                }
            }

            var order = new List<int>();
            for (int i = 0; i < roomLights.Count; i++)
            {
                if (roomLights[i] != null)
                {
                    order.Add(i);
                }
            }

            // Nearest the core first, out to the walls.
            float coreX = transform.position.x;
            order.Sort((a, b) => Mathf.Abs(roomLights[a].transform.position.x - coreX).CompareTo(Mathf.Abs(roomLights[b].transform.position.x - coreX)));
            foreach (int i in order)
            {
                StartCoroutine(Flicker(roomLights[i], lightStart[i] * remainingLight, lightStart[i]));
                Play(Pick(lightOffClips), 1f);
                LightsGone++;
                yield return new WaitForSecondsRealtime(lightInterval);
            }

            // With the power gone the broken rods stop sparking.
            foreach (Fallen thing in fallen)
            {
                if (thing.Tank != null)
                {
                    thing.Tank.PowerDown();
                }
            }

            LightsOut = true;
            yield return new WaitForSecondsRealtime(0.4f);
            if (emergencyLights != null)
            {
                emergencyLights.SetActive(true);
            }

            SetPowered(exitDoors, true);

            stage = "Emergency";
            FaceExit();
            yield return new WaitForSecondsRealtime(holdSeconds);
            if (coreView != null)
            {
                coreView.enabled = false;
            }

            if (ui != null)
            {
                ui.SetCutscene(false);
            }

            ReleaseFacing();
            stage = "Down";
        }

        // A light stutters before it gives out: off, on, off, on, then down to what is left.
        private static IEnumerator Flicker(Light light, float down, float full)
        {
            float[] pattern = { 0.05f, 0.07f, 0.04f, 0.05f };
            for (int i = 0; i < pattern.Length; i++)
            {
                light.intensity = i % 2 == 0 ? down : full;
                yield return new WaitForSecondsRealtime(pattern[i]);
            }

            light.intensity = down;
        }

        //==================== FALLING =====================
        // Notes where something hung and frees it from the machine.
        private Fallen Hold(Transform body, MachineMotion motion, TankExperiment tank)
        {
            var record = new Fallen
            {
                Body = body,
                Parent = body.parent,
                LocalPosition = body.localPosition,
                LocalRotation = body.localRotation,
                Motion = motion,
                Tank = tank
            };

            fallen.Add(record);
            if (motion != null)
            {
                motion.enabled = false;
            }

            body.SetParent(transform, true);
            return record;
        }

        // Falls under gravity onto whatever is below, from where it hung, and comes to rest. A tank rights itself on the
        // way down and lands flat; a wheel keeps turning as it falls, lands on its rim and tips back against the wall.
        private IEnumerator Fall(Fallen thing, bool wheel)
        {
            Transform body = thing.Body;
            Bounds bounds = BoundsOf(body);
            float ground = GroundUnder(body, bounds, wheel ? 0.25f : 0.9f);
            float height = Mathf.Max(0f, bounds.min.y - ground);
            float gravity = Mathf.Abs(Physics.gravity.y);
            Quaternion from = body.rotation;
            Quaternion upright = Quaternion.FromToRotation(body.up, Vector3.up) * body.rotation;
            Vector3 spinAxis = wheel && thing.Motion != null ? body.TransformDirection(thing.Motion.Axis).normalized : Vector3.forward;
            float spin = wheel && thing.Motion != null ? thing.Motion.Speed * thing.Motion.Drive : 0f;

            float fell = 0f;
            float speed = 0f;
            while (fell < height)
            {
                float dt = Time.deltaTime;
                speed += gravity * dt;
                float step = Mathf.Min(speed * dt, height - fell);
                fell += step;
                body.position += Vector3.down * step;
                if (wheel)
                {
                    body.rotation = Quaternion.AngleAxis(spin * dt, spinAxis) * body.rotation;
                }
                else
                {
                    body.rotation = Quaternion.Slerp(from, upright, Mathf.SmoothStep(0f, 1f, height > 0f ? fell / height : 1f));
                }

                yield return null;
            }

            // Righted (or turned) on the way down, its lowest point moved a little: it rests exactly on the ground.
            body.position += Vector3.up * (ground - BoundsOf(body).min.y);
            thing.Landed = true;
            if (wheel)
            {
                Play(wheelCrashClip);
                if (shake != null && wheelShakeForce > 0f)
                {
                    shake.GenerateImpulseWithForce(wheelShakeForce);
                }
            }

            // A small bounce and settle where it hit.
            Vector3 rest = body.position;
            float bounce = Mathf.Min(SettleBounce, height * 0.05f);
            for (float t = 0f; t < 0.25f; t += Time.deltaTime)
            {
                body.position = rest + Vector3.up * (bounce * Mathf.Sin(Mathf.PI * t / 0.25f));
                yield return null;
            }

            body.position = rest;
            if (wheel)
            {
                yield return TipBack(body);
            }
        }

        // A wheel on its rim does not stay up: it tips back about the point it stands on until its top meets what is behind.
        private IEnumerator TipBack(Transform body)
        {
            Bounds bounds = BoundsOf(body);
            Vector3 pivot = new Vector3(bounds.center.x, bounds.min.y, bounds.max.z);
            float tall = bounds.size.y;
            float lean = WheelLeanLimit;
            Vector3 top = new Vector3(bounds.center.x, bounds.max.y - 0.3f, bounds.max.z);
            if (FirstHit(top, Vector3.forward, tall, body, out RaycastHit wall))
            {
                lean = Mathf.Min(WheelLeanLimit, Mathf.Asin(Mathf.Clamp01(wall.distance / tall)) * Mathf.Rad2Deg);
            }

            float turned = 0f;
            float rate = 0f;
            while (turned < lean)
            {
                rate += 220f * Time.deltaTime;
                float step = Mathf.Min(rate * Time.deltaTime, lean - turned);
                body.RotateAround(pivot, Vector3.right, step);
                turned += step;
                yield return null;
            }
        }

        // The top of whatever is under the body's footprint (a share of its width, which suits a round wheel too), from the
        // level's own colliders: never the body itself, the player or anything that moves with the machine.
        private float GroundUnder(Transform body, Bounds bounds, float footprint)
        {
            var half = new Vector3(bounds.extents.x * footprint, 0.05f, bounds.extents.z * 0.9f);
            float best = float.NegativeInfinity;
            foreach (RaycastHit hit in Physics.BoxCastAll(bounds.center, half, Vector3.down, Quaternion.identity, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (Ignored(hit.collider, body) || hit.distance <= 0f)
                {
                    continue;
                }

                float surface = bounds.center.y - hit.distance - half.y;
                if (surface <= bounds.min.y + 0.05f && surface > best)
                {
                    best = surface;
                }
            }

            return float.IsNegativeInfinity(best) ? bounds.min.y : best;
        }

        private bool FirstHit(Vector3 from, Vector3 direction, float reach, Transform body, out RaycastHit first)
        {
            first = default;
            float best = float.PositiveInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(from, direction, reach, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!Ignored(hit.collider, body) && hit.distance < best)
                {
                    best = hit.distance;
                    first = hit;
                }
            }

            return best < float.PositiveInfinity;
        }

        private bool Ignored(Collider collider, Transform body)
        {
            return collider.transform.IsChildOf(body)
                || collider.GetComponentInParent<PlaceholderPlayerController>() != null
                || collider.GetComponentInParent<MachineMotion>() != null;
        }

        // The solid parts only: not sparks, arcs or the figure inside (a skinned mesh's bounds follow its animation).
        private static Bounds BoundsOf(Transform body)
        {
            bool any = false;
            Bounds bounds = new Bounds(body.position, Vector3.zero);
            foreach (Renderer part in body.GetComponentsInChildren<Renderer>())
            {
                if (part is ParticleSystemRenderer || part is LineRenderer || part is SkinnedMeshRenderer)
                {
                    continue;
                }

                if (any)
                {
                    bounds.Encapsulate(part.bounds);
                }
                else
                {
                    bounds = part.bounds;
                    any = true;
                }
            }

            return bounds;
        }

        private static bool AllLanded(List<Fallen> things)
        {
            foreach (Fallen thing in things)
            {
                if (!thing.Landed)
                {
                    return false;
                }
            }

            return true;
        }

        // The restart hangs every tank and wheel back where it was, whole, and lets the machine move them again.
        private void PutBackWhatFell()
        {
            for (int i = fallen.Count - 1; i >= 0; i--)
            {
                Fallen thing = fallen[i];
                if (thing.Body != null)
                {
                    thing.Body.SetParent(thing.Parent, false);
                    thing.Body.SetLocalPositionAndRotation(thing.LocalPosition, thing.LocalRotation);
                }

                if (thing.Motion != null)
                {
                    thing.Motion.enabled = true;
                }

                if (thing.Tank != null)
                {
                    thing.Tank.Restore();
                }
            }

            fallen.Clear();
            WheelsDown = false;
            LightsGone = 0;
            if (glassShards != null)
            {
                glassShards.Clear();
            }
        }

        //==================== LIGHTS =====================
        // The anchors' lights and the core's strips, all at once (the restart, and the start).
        private void SetLights(bool lit)
        {
            LightsOut = !lit;
            foreach (CoreAnchor anchor in anchors)
            {
                if (anchor != null)
                {
                    anchor.SetLit(lit);
                }
            }

            foreach (Renderer strip in coreLights)
            {
                if (strip == null)
                {
                    continue;
                }

                if (lit)
                {
                    strip.SetPropertyBlock(null);
                }
                else
                {
                    SwitchOff(strip);
                }
            }
        }

        private void OnDisable()
        {
            ReleaseFacing();
        }

        private void ReleaseFacing()
        {
            CharacterFacing facing = player != null ? player.GetComponentInChildren<CharacterFacing>() : null;
            if (facing != null && facing.IsHeld)
            {
                facing.Release();
            }
        }

        // Held, not only snapped: standing still, the character would otherwise turn back to whatever it last aimed at.
        private void FaceExit()
        {
            if (player == null || exitPoint == null)
            {
                return;
            }

            CharacterFacing facing = player.GetComponentInChildren<CharacterFacing>();
            if (facing != null)
            {
                facing.Hold(exitPoint.position.x - player.transform.position.x);
            }
        }

        private void Play(AudioClip clip, float volume = 1f)
        {
            if (audioSource != null && clip != null)
            {
                audioSource.PlayOneShot(clip, volume);
            }
        }

        private static AudioClip Pick(AudioClip[] clips)
        {
            return clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;
        }

        private static void SwitchOff(Renderer strip)
        {
            if (strip == null)
            {
                return;
            }

            var block = new MaterialPropertyBlock();
            strip.GetPropertyBlock(block);
            block.SetColor(BaseColorId, new Color(0.145f, 0.176f, 0.196f));
            block.SetColor(EmissionColorId, Color.black);
            strip.SetPropertyBlock(block);
        }
    }
}
