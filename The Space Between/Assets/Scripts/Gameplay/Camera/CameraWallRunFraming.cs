using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Widens the view while the player wall runs or jumps between walls, so more of what lies ahead is visible.
    /// It pulls the camera back a little and turns on the Position Composer's look ahead, then eases both back
    /// to the normal framing when the player is on the ground again.
    ///
    /// It also adds the extra distance of any CameraZone the player is in (a vertical shaft, for example), and any
    /// authored pulse (a brief push in or pull back for a story moment, see Pulse), so this stays the only script that
    /// sets the camera distance.
    ///
    /// Put this on the CinemachineCamera object that has the Position Composer.
    /// </summary>
    [RequireComponent(typeof(CinemachineCamera), typeof(CinemachinePositionComposer))]
    public class CameraWallRunFraming : MonoBehaviour
    {
        // How strongly the look ahead target is smoothed by Cinemachine. Low values react quickly but can shake.
        private const float LookaheadSmoothing = 4f;

        //==================== TARGET =====================
        [Header("Target")]
        [Tooltip("The player to watch. Empty means the PlaceholderPlayerController on the camera's Tracking Target.")]
        [SerializeField] private PlaceholderPlayerController player;

        //==================== FRAMING =====================
        [Header("Framing")]
        [Tooltip("How much further back the camera sits while wall running, in world units. More shows more of the route ahead but makes the player smaller.")]
        [SerializeField, Min(0f)] private float zoomOut = 3f;

        [Tooltip("How far ahead of the player's movement the camera aims during a wall run, in seconds of travel. On the ground the composer's own Lookahead applies.")]
        [SerializeField, Range(0f, 1f)] private float lookAhead = 0.3f;

        [Tooltip("How quickly the camera changes to and from the wall run framing. 1 takes about a second; higher is quicker.")]
        [SerializeField, Min(0.1f)] private float blendSpeed = 2.5f;

        [Tooltip("How much further back the camera sits while a security camera, or a panel that switches one, is near the player, so its view and the way around it can be read.")]
        [SerializeField, Min(0f)] private float securityZoomOut = 4f;

        [Tooltip("How near a security camera has to be, in world units, for the camera to step back.")]
        [SerializeField, Min(0f)] private float securityRadius = 16f;

        [Tooltip("How near a panel that switches a camera has to be, in world units.")]
        [SerializeField, Min(0f)] private float cameraPanelRadius = 6f;

        [Tooltip("How quickly the camera moves to the distance of a Camera Zone the player enters or leaves, in units per second.")]
        [SerializeField, Min(0.1f)] private float zoneBlendSpeed = 8f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("0 is the normal framing, 1 is the full wall run framing.")]
        [ReadOnly, SerializeField] private float framingWeight;

        [Tooltip("Extra distance currently added by Camera Zones.")]
        [ReadOnly, SerializeField] private float zoneDistance;

        [Tooltip("Extra distance currently added by pulses. Negative is closer.")]
        [ReadOnly, SerializeField] private float pulseDistance;

        private struct PulseShape
        {
            public float Amount;
            public float Start;
            public float In;
            public float Hold;
            public float Out;
        }

        private CinemachineCamera cinemachineCamera;
        private CinemachinePositionComposer composer;
        private float baseDistance;
        private LookaheadSettings baseLookahead;
        private readonly System.Collections.Generic.List<PulseShape> pulses = new System.Collections.Generic.List<PulseShape>();

        public float FramingWeight => framingWeight;

        public float ZoneDistance => zoneDistance;

        /// <summary>Extra distance currently added by pulses. Negative is closer.</summary>
        public float PulseDistance => pulseDistance;


        /// <summary>
        /// A brief change of distance on top of everything else, on real time so slow motion does not stretch it: after
        /// Delay seconds it eases to Amount over In seconds, holds for Hold seconds, and eases back over Out seconds.
        /// Negative pushes in, positive pulls back. Pulses add up, so a push in can be followed by a pull back.
        /// </summary>
        public void Pulse(float amount, float delay, float inSeconds, float holdSeconds, float outSeconds)
        {
            pulses.Add(new PulseShape
            {
                Amount = amount,
                Start = Time.unscaledTime + Mathf.Max(delay, 0f),
                In = Mathf.Max(inSeconds, 0.01f),
                Hold = Mathf.Max(holdSeconds, 0f),
                Out = Mathf.Max(outSeconds, 0.01f)
            });
        }

        /// <summary>
        /// Eases every pulse already running (or still waiting to start) away over Seconds of real time, from wherever it is
        /// now, so a new pulse takes over instead of adding to what is left of the old ones. A pulse waiting for its delay
        /// is dropped.
        /// </summary>
        public void ReleasePulses(float seconds)
        {
            float now = Time.unscaledTime;
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                float weight = Weight(pulses[i], now);
                if (weight <= 0f)
                {
                    pulses.RemoveAt(i);
                    continue;
                }

                // Already at its current value (a tiny In that is over), no Hold, then eased out over Seconds.
                pulses[i] = new PulseShape
                {
                    Amount = pulses[i].Amount * weight,
                    Start = now - 0.01f,
                    In = 0.01f,
                    Hold = 0f,
                    Out = Mathf.Max(seconds, 0.01f)
                };
            }
        }

        /// <summary>Removes every pulse at once, for example when the player is put back after a failure.</summary>
        public void ClearPulses()
        {
            pulses.Clear();
            pulseDistance = 0f;
        }

        private float EvaluatePulses()
        {
            float total = 0f;
            float now = Time.unscaledTime;
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                PulseShape pulse = pulses[i];
                if (now - pulse.Start >= pulse.In + pulse.Hold + pulse.Out)
                {
                    pulses.RemoveAt(i);
                    continue;
                }

                total += pulse.Amount * Weight(pulse, now);
            }

            return total;
        }

        // How far a pulse is in, from 0 (not started, or over) to 1 (held).
        private static float Weight(PulseShape pulse, float now)
        {
            float t = now - pulse.Start;
            if (t < 0f)
            {
                return 0f;
            }

            if (t < pulse.In)
            {
                return Mathf.SmoothStep(0f, 1f, t / pulse.In);
            }

            if (t < pulse.In + pulse.Hold)
            {
                return 1f;
            }

            if (t < pulse.In + pulse.Hold + pulse.Out)
            {
                return Mathf.SmoothStep(1f, 0f, (t - pulse.In - pulse.Hold) / pulse.Out);
            }

            return 0f;
        }

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            cinemachineCamera = GetComponent<CinemachineCamera>();
            composer = GetComponent<CinemachinePositionComposer>();
        }

        private void OnEnable()
        {
            if (player == null && cinemachineCamera.Follow != null)
            {
                player = cinemachineCamera.Follow.GetComponent<PlaceholderPlayerController>();
            }

            if (player == null)
            {
                Debug.LogWarning($"[{nameof(CameraWallRunFraming)}] No PlaceholderPlayerController found. Assign one or set the camera's Tracking Target.", this);
            }

            baseDistance = composer.CameraDistance;
            baseLookahead = composer.Lookahead;
        }

        private void OnDisable()
        {
            // Leave the composer exactly as it was set up in the scene.
            composer.CameraDistance = baseDistance;
            composer.Lookahead = baseLookahead;
        }

        // Runs before the Cinemachine Brain's LateUpdate, so the camera uses the new values in the same frame.
        private void Update()
        {
            if (player == null)
            {
                return;
            }

            float target = player.IsWallRunning || player.IsInWallJump ? 1f : 0f;
            framingWeight = Mathf.MoveTowards(framingWeight, target, blendSpeed * Time.deltaTime);
            float eased = Mathf.SmoothStep(0f, 1f, framingWeight);

            Vector3 at = player.transform.position;
            bool watched = SecurityCamera.AnyNear(at, securityRadius) || ControlPanel.CameraPanelNear(at, cameraPanelRadius);
            float zoneTarget = Mathf.Max(CameraZone.ExtraDistanceAt(at), watched ? securityZoomOut : 0f);
            zoneDistance = Mathf.MoveTowards(zoneDistance, zoneTarget, zoneBlendSpeed * Time.deltaTime);

            pulseDistance = EvaluatePulses();
            composer.CameraDistance = Mathf.Max(baseDistance + zoomOut * eased + zoneDistance + pulseDistance, 1f);

            // From the scene's own look-ahead on the ground to the wall run's, which also leads up and down the wall.
            LookaheadSettings settings = composer.Lookahead;
            float groundTime = baseLookahead.Enabled ? baseLookahead.Time : 0f;
            settings.Time = Mathf.Lerp(groundTime, lookAhead, eased);
            settings.Enabled = settings.Time > 0f;
            settings.Smoothing = LookaheadSmoothing;
            settings.IgnoreY = eased < 0.5f && baseLookahead.IgnoreY;
            composer.Lookahead = settings;
        }
    }
}
