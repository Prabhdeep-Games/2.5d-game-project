using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The overhead line of the Falling Bridge: closed carriers hang from a rail high in the shaft and move steadily
    /// along it, out of one hoist housing and into the other. Over the chasm a carrier's floor hatch swings open and a
    /// figure drops out (Falling Figures asks for this through Try Release), so the bodies are seen to come from the
    /// machine, not from the walls.
    ///
    /// Each carrier travels from Start X to End X and starts again at Start X; both ends sit inside the housings, out of
    /// sight. A carrier's hatch opens once per trip and closes when it starts the next one. Drive scales the speed (Set
    /// Drive eases it), and a change of drive sets the carriers swinging on their hangers. Break marks a stretch of rail
    /// as gone: carriers in it, or arriving in it, fall into the pit. Restore puts every carrier back where it began.
    ///
    /// A falling carrier keeps falling until it is far below every frame, then it is hidden. A hatch opening and a carrier
    /// torn off the rail each have a sound slot; empty slots are silent.
    ///
    /// Background only: keep the carriers' colliders off, or leave them without colliders. It runs on game time.
    /// </summary>
    public sealed class TransportLine : MonoBehaviour
    {
        private const float SwingDecaySeconds = 2.5f;

        /// <summary>One carrier: its body (moved along the rail) and its hatch pivot (turned to open).</summary>
        [Serializable]
        public sealed class Carrier
        {
            [Tooltip("The carrier: trolley, hanger and pod. Moved along X; it swings about its own position, so put the pivot at the trolley.")]
            public Transform body;

            [Tooltip("The hatch pivot, at the hinge edge of the pod's floor. Turned about its local Z to open.")]
            public Transform hatch;
        }

        private sealed class CarrierRuntime
        {
            public float x;
            public float startX;
            public Vector3 restLocal;
            public Quaternion restRotation;
            public Quaternion hatchRest;
            public float hatchOpen;        // 0 shut, 1 open.
            public bool hatchOpening;
            public bool released;          // Its figure has dropped this trip.
            public bool falling;
            public Vector3 velocity;
            public Vector3 spinAxis;
            public float spin;
            public float phase;
        }

        //==================== LINE =====================
        [Header("Line")]
        [Tooltip("The carriers, in any order. Their positions in the scene are where they start.")]
        [SerializeField] private List<Carrier> carriers = new List<Carrier>();

        [Tooltip("Where a carrier comes out of the first housing, along X in the line's space.")]
        [SerializeField] private float startX = -80f;

        [Tooltip("Where a carrier goes into the second housing and starts again at Start X.")]
        [SerializeField] private float endX = 98f;

        [Tooltip("Speed along the rail at full drive, in units per second.")]
        [SerializeField, Min(0f)] private float speed = 2.4f;

        [Tooltip("Speed as a fraction of full: 1 running normally, 0 stopped.")]
        [SerializeField, Range(0f, 1.5f)] private float drive = 1f;

        //==================== HATCH =====================
        [Header("Hatch")]
        [Tooltip("How far a hatch swings open, in degrees about its local Z. Negative swings it down to the right of the hinge.")]
        [SerializeField] private float hatchOpenAngle = -105f;

        [Tooltip("Seconds a hatch takes to swing open.")]
        [SerializeField, Min(0.01f)] private float hatchSeconds = 0.35f;

        [Tooltip("Where a figure leaves the carrier, from the carrier's pivot, in its local space.")]
        [SerializeField] private Vector3 releaseOffset = new Vector3(0f, -3.6f, 0f);

        //==================== SWING =====================
        [Header("Swing")]
        [Tooltip("How far a carrier sways on its hanger while running, in degrees.")]
        [SerializeField, Min(0f)] private float swayDegrees = 1.2f;

        [Tooltip("Sways per second.")]
        [SerializeField, Min(0f)] private float swayRate = 0.35f;

        [Tooltip("How far a carrier swings when the line jerks to a new speed, in degrees.")]
        [SerializeField, Min(0f)] private float jerkDegrees = 7f;

        //==================== FALL =====================
        [Header("Fall")]
        [Tooltip("Gravity of a falling carrier, in units per second squared.")]
        [SerializeField, Min(0f)] private float fallGravity = 20f;

        [Tooltip("A falling carrier is hidden once it is this far below where it hung. Keep it well below the bottom of every camera's frame, so nothing vanishes in view.")]
        [SerializeField, Min(1f)] private float hideBelow = 105f;

        //==================== SOUND =====================
        [Header("Sound")]
        [Tooltip("One is played from a carrier as its hatch opens. Empty: silent.")]
        [SerializeField] private AudioClip[] hatchClips = new AudioClip[0];

        [Tooltip("One is played from a carrier as it is torn off the broken rail. Empty: silent.")]
        [SerializeField] private AudioClip[] dropClips = new AudioClip[0];

        [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

        [Tooltip("Game seconds before another carrier's drop sound may start, so a break that takes several does not pile them up.")]
        [SerializeField, Min(0f)] private float dropSoundGap = 0.35f;

        [Tooltip("Distance at which the line's sounds have faded out. The listener is on the camera, about 50 m from the line.")]
        [SerializeField, Min(1f)] private float hearingDistance = 160f;

        [ReadOnly, SerializeField] private int released;
        [ReadOnly, SerializeField] private int fallen;
        [ReadOnly, SerializeField] private int soundsPlayed;

        private readonly List<CarrierRuntime> runtime = new List<CarrierRuntime>();
        private readonly List<Vector2> brokenRanges = new List<Vector2>();
        private float startDrive;
        private float driveFrom;
        private float driveTo;
        private float driveStart;
        private float driveSeconds;
        private float jerkStart = -100f;
        private bool captured;
        private AudioSource voice;
        private float lastDropSound = -100f;
        private int soundPick;

        public int Count => carriers.Count;

        /// <summary>World Z of the carriers (where the figures leave them).</summary>
        public float Depth => carriers.Count > 0 && carriers[0].body != null ? carriers[0].body.position.z : transform.position.z;

        public float Drive => drive;

        /// <summary>Figures released from the carriers so far, across attempts.</summary>
        public int Released => released;

        /// <summary>Carriers down since the last Restore.</summary>
        public int Fallen => fallen;

        /// <summary>Hatch and drop sounds the line has played, across attempts.</summary>
        public int SoundsPlayed => soundsPlayed;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            startDrive = drive;
            Capture();
            voice = AddVoice("Line Sound");
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || !captured)
            {
                return;
            }

            float now = Time.time;
            if (driveSeconds > 0f)
            {
                float t = Mathf.Clamp01((now - driveStart) / driveSeconds);
                drive = Mathf.Lerp(driveFrom, driveTo, Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f)
                {
                    driveSeconds = 0f;
                }
            }

            float length = Mathf.Max(1f, endX - startX);
            float jerk = jerkDegrees * Mathf.Exp(-(now - jerkStart) / (SwingDecaySeconds * 0.35f));
            for (int i = 0; i < carriers.Count; i++)
            {
                Carrier carrier = carriers[i];
                CarrierRuntime r = runtime[i];
                if (carrier.body == null)
                {
                    continue;
                }

                if (r.falling)
                {
                    Fall(carrier, r, dt);
                    continue;
                }

                r.x += speed * drive * dt;
                if (r.x > endX)
                {
                    r.x -= length;
                    r.released = false;
                    r.hatchOpening = false;
                    r.hatchOpen = 0f;
                }

                carrier.body.localPosition = new Vector3(r.x, r.restLocal.y, r.restLocal.z);
                float sway = swayDegrees * Mathf.Sin((now * swayRate + r.phase) * 2f * Mathf.PI)
                             + jerk * Mathf.Sin((now - jerkStart) * 3.1f + r.phase);
                carrier.body.localRotation = r.restRotation * Quaternion.AngleAxis(sway, Vector3.forward);

                if (InBrokenRange(carrier.body.position.x))
                {
                    StartFalling(r, now);
                }

                AnimateHatch(carrier, r, dt);
            }
        }

        //==================== RELEASE =====================
        /// <summary>
        /// Opens the hatch of a carrier whose release point is inside the given X range and that has not dropped a
        /// figure this trip, the one nearest Prefer X. Gives where and how fast the figure leaves.
        /// </summary>
        public bool TryRelease(float minX, float maxX, float preferX, out Vector3 point, out Vector3 velocity)
        {
            point = Vector3.zero;
            velocity = Vector3.zero;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < carriers.Count; i++)
            {
                CarrierRuntime r = runtime[i];
                if (carriers[i].body == null || r.falling || r.released)
                {
                    continue;
                }

                float x = ReleasePoint(i).x;
                if (x < minX || x > maxX)
                {
                    continue;
                }

                float distance = Mathf.Abs(x - preferX);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            if (best < 0)
            {
                return false;
            }

            CarrierRuntime chosen = runtime[best];
            chosen.released = true;
            chosen.hatchOpening = true;
            released++;
            PlayAt(Pick(hatchClips), carriers[best].body.position);
            point = ReleasePoint(best);
            velocity = transform.TransformDirection(Vector3.right) * (speed * drive);
            return true;
        }

        /// <summary>Where a figure leaves this carrier, in world space.</summary>
        public Vector3 ReleasePoint(int index)
        {
            Carrier carrier = carriers[index];
            return carrier.body.position + carrier.body.rotation * releaseOffset;
        }

        public bool IsFalling(int index) => runtime[index].falling;

        public bool HatchOpen(int index) => runtime[index].hatchOpen > 0.5f;

        //==================== DRIVE AND FAILURE =====================
        /// <summary>Eases the speed to this fraction of full over the given game seconds; the carriers swing.</summary>
        public void SetDrive(float value, float seconds)
        {
            driveFrom = drive;
            driveTo = Mathf.Max(0f, value);
            driveStart = Time.time;
            driveSeconds = Mathf.Max(0f, seconds);
            if (driveSeconds <= 0f)
            {
                drive = driveTo;
            }

            jerkStart = Time.time;
        }

        /// <summary>The rail between these X values (world) is gone: every carrier in it, or arriving in it, falls.</summary>
        public void Break(float minX, float maxX)
        {
            brokenRanges.Add(new Vector2(Mathf.Min(minX, maxX), Mathf.Max(minX, maxX)));
            float now = Time.time;
            for (int i = 0; i < carriers.Count; i++)
            {
                if (carriers[i].body != null && !runtime[i].falling && InBrokenRange(carriers[i].body.position.x))
                {
                    StartFalling(runtime[i], now);
                }
            }
        }

        /// <summary>Every carrier back where it started, hatches shut, the rail whole and the line at its own speed.</summary>
        public void Restore()
        {
            if (!captured)
            {
                return;
            }

            brokenRanges.Clear();
            fallen = 0;
            for (int i = 0; i < carriers.Count; i++)
            {
                Carrier carrier = carriers[i];
                CarrierRuntime r = runtime[i];
                if (carrier.body == null)
                {
                    continue;
                }

                r.x = r.startX;
                r.falling = false;
                r.released = false;
                r.hatchOpening = false;
                r.hatchOpen = 0f;
                r.velocity = Vector3.zero;
                carrier.body.gameObject.SetActive(true);
                carrier.body.localPosition = new Vector3(r.x, r.restLocal.y, r.restLocal.z);
                carrier.body.localRotation = r.restRotation;
                if (carrier.hatch != null)
                {
                    carrier.hatch.localRotation = r.hatchRest;
                }
            }

            drive = startDrive;
            driveSeconds = 0f;
            jerkStart = -100f;
            lastDropSound = -100f;
            soundPick = 0;
            if (voice != null)
            {
                voice.Stop();
            }
        }

        //==================== MOVEMENT =====================
        private void StartFalling(CarrierRuntime r, float now)
        {
            int index = runtime.IndexOf(r);
            r.falling = true;
            r.hatchOpening = true;
            r.velocity = transform.TransformDirection(Vector3.right) * (speed * drive) + Vector3.up * 0.4f;
            float seed = index * 12.9898f;
            r.spinAxis = new Vector3(Mathf.Sin(seed) * 0.3f, Mathf.Cos(seed * 1.7f) * 0.3f, 1f).normalized;
            r.spin = (index % 2 == 0 ? 1f : -1f) * (40f + 50f * Mathf.Abs(Mathf.Sin(seed * 3.1f)));
            fallen++;
            if (now - lastDropSound >= dropSoundGap)
            {
                lastDropSound = now;
                PlayAt(Pick(dropClips), carriers[index].body.position);
            }
        }

        private void Fall(Carrier carrier, CarrierRuntime r, float dt)
        {
            if (!carrier.body.gameObject.activeSelf)
            {
                return;
            }

            r.velocity += Vector3.down * (fallGravity * dt);
            carrier.body.position += r.velocity * dt;
            carrier.body.Rotate(r.spinAxis, r.spin * dt, Space.World);
            AnimateHatch(carrier, r, dt);
            if (carrier.body.localPosition.y < r.restLocal.y - hideBelow)
            {
                carrier.body.gameObject.SetActive(false);
            }
        }

        private void AnimateHatch(Carrier carrier, CarrierRuntime r, float dt)
        {
            if (carrier.hatch == null)
            {
                return;
            }

            float target = r.hatchOpening ? 1f : 0f;
            r.hatchOpen = Mathf.MoveTowards(r.hatchOpen, target, dt / hatchSeconds);
            float eased = 1f - (1f - r.hatchOpen) * (1f - r.hatchOpen);
            carrier.hatch.localRotation = r.hatchRest * Quaternion.AngleAxis(hatchOpenAngle * eased, Vector3.forward);
        }

        //==================== SOUND =====================
        private void PlayAt(AudioClip clip, Vector3 at)
        {
            if (voice == null || clip == null)
            {
                return;
            }

            voice.transform.position = at;
            voice.PlayOneShot(clip, volume);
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

        // A 3D source in the Sound Effects group, so the settings slider applies.
        private AudioSource AddVoice(string name)
        {
            var owner = new GameObject(name);
            owner.transform.SetParent(transform, false);
            AudioChannel channel = owner.AddComponent<AudioChannel>();
            AudioSource source = channel.Source;
            source.playOnAwake = false;
            source.spatialBlend = 0.8f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 25f;
            source.maxDistance = hearingDistance;
            source.dopplerLevel = 0f;
            channel.Refresh();
            return source;
        }

        private bool InBrokenRange(float x)
        {
            foreach (Vector2 range in brokenRanges)
            {
                if (x >= range.x && x <= range.y)
                {
                    return true;
                }
            }

            return false;
        }

        //==================== SETUP =====================
        private void Capture()
        {
            runtime.Clear();
            for (int i = 0; i < carriers.Count; i++)
            {
                Carrier carrier = carriers[i];
                var r = new CarrierRuntime();
                if (carrier.body != null)
                {
                    r.restLocal = carrier.body.localPosition;
                    r.restRotation = carrier.body.localRotation;
                    r.x = r.startX = r.restLocal.x;
                    r.phase = Mathf.Repeat(i * 0.618f, 1f);
                    foreach (Collider part in carrier.body.GetComponentsInChildren<Collider>(true))
                    {
                        part.enabled = false;
                    }
                }

                if (carrier.hatch != null)
                {
                    r.hatchRest = carrier.hatch.localRotation;
                }

                runtime.Add(r);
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

            Gizmos.color = new Color(0.83f, 0.63f, 0.3f, 0.9f);
            Gizmos.matrix = transform.localToWorldMatrix;
            float y = carriers.Count > 0 && carriers[0].body != null ? carriers[0].body.localPosition.y : 0f;
            float z = carriers.Count > 0 && carriers[0].body != null ? carriers[0].body.localPosition.z : 0f;
            Gizmos.DrawLine(new Vector3(startX, y, z), new Vector3(endX, y, z));
            Gizmos.DrawWireSphere(new Vector3(startX, y, z), 0.5f);
            Gizmos.DrawWireSphere(new Vector3(endX, y, z), 0.5f);
        }
    }
}
