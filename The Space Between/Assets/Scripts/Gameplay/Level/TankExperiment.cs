using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// One containment tank of the Central Core, with the displacement experiment still running on its figure. Every few
    /// seconds a pulse of electricity travels down the tank's rod; as it reaches the tank, a few sparks jump and the figure
    /// splits into the two pale silhouettes of the player's own swap, closes up again and is left standing a little
    /// differently. Each tank keeps its own time, so they never go off together.
    ///
    /// Decoration only: the figure cannot be swapped with and nothing here touches the swap itself. It needs the machine:
    /// once the tank's Machine Motion has stopped (the core's shutdown), the rod and the figure stay dead. Game time.
    ///
    /// When the housing it belongs to leaves its cradle, the Core Shutdown breaks the tank away: the rod snaps, its broken
    /// end keeps sparking, the tank falls and its glass breaks where it lands. A room restart hangs it back up.
    /// </summary>
    public sealed class TankExperiment : MonoBehaviour
    {
        private const float StoppedDrive = 0.05f;

        private static readonly int PulsePositionId = Shader.PropertyToID("_PulsePosition");
        private static readonly int CableLengthId = Shader.PropertyToID("_CableLength");

        //==================== PARTS =====================
        [Header("Parts")]
        [Tooltip("The figure in the tank.")]
        [SerializeField] private Animator figure;

        [Tooltip("The rod the tank hangs from. Its material shows the pulse (Cable Pulse, a Shader Graph).")]
        [SerializeField] private Renderer rod;

        [Tooltip("Optional: the sparks where the rod meets the tank. Play On Enable off: this calls each burst.")]
        [SerializeField] private ElectricSparks sparks;

        [Tooltip("The tank's own movement. The experiment stops when it does.")]
        [SerializeField] private MachineMotion machine;

        [Tooltip("The tank hanging from the rod, with the figure inside. It falls when its housing leaves the cradle.")]
        [SerializeField] private Transform tank;

        [Tooltip("The tank's glass panes, broken (hidden) when the tank lands.")]
        [SerializeField] private List<Renderer> glass = new List<Renderer>();

        //==================== SOUND =====================
        [Header("Sound")]
        [Tooltip("3D source at the foot of the rod: the pulse, and the rod snapping. Silent when empty.")]
        [SerializeField] private AudioSource rodSound;

        [Tooltip("A quiet fizz that follows the pulse down the rod and snaps as it reaches the tank. One is picked each time.")]
        [SerializeField] private AudioClip[] pulseClips;

        [Tooltip("3D source on the tank itself, falling with it: the landing and the glass.")]
        [SerializeField] private AudioSource tankSound;

        //==================== TIMING =====================
        [Header("Timing")]
        [Tooltip("Shortest and longest time from one displacement to the next, in seconds.")]
        [SerializeField] private Vector2 every = new Vector2(3f, 5f);

        [Tooltip("Seconds the pulse takes down the rod.")]
        [SerializeField, Min(0.05f)] private float pulseSeconds = 0.7f;

        [Tooltip("Seconds the figure is split for.")]
        [SerializeField, Min(0.05f)] private float splitSeconds = 0.55f;

        [Tooltip("How far the figure may be turned from its first facing afterwards, in degrees.")]
        [SerializeField, Range(0f, 90f)] private float turnRange = 25f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private int displacements;

        private DisplacementRenderer split;
        private DisplacementRenderer.Look look;
        private MaterialPropertyBlock block;
        private Quaternion firstFacing;
        private float nextAt;
        private float turnAt;
        private bool turned = true;
        private bool pulseHeard;
        private Transform sparksHome;
        private Vector3 sparksLocalPosition;
        private Quaternion sparksLocalRotation;

        /// <summary>How many times the figure has been displaced.</summary>
        public int Displacements => displacements;

        /// <summary>Where the pulse is on the rod, from 0 (top) to 1 (the tank). Outside that there is none.</summary>
        public float PulsePosition { get; private set; } = -1f;

        public bool IsSplit => split != null && split.IsPlaying;

        public Transform Tank => tank;

        /// <summary>True from the rod snapping until the room is restarted.</summary>
        public bool IsBroken { get; private set; }

        /// <summary>True once the fallen tank's glass has broken.</summary>
        public bool GlassBroken { get; private set; }

        /// <summary>How many pulse sounds have played, for checking they follow the pulses.</summary>
        public int PulsesHeard { get; private set; }

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            split = new DisplacementRenderer();
            block = new MaterialPropertyBlock();
            firstFacing = figure.transform.localRotation;
            if (sparks != null)
            {
                sparksHome = sparks.transform.parent;
                sparksLocalPosition = sparks.transform.localPosition;
                sparksLocalRotation = sparks.transform.localRotation;
            }
        }

        // The very same look as the player's swap. The rods differ in length, so each tells the shared material its own.
        private void Start()
        {
            rod.GetPropertyBlock(block);
            block.SetFloat(CableLengthId, rod.localBounds.size.y);
            block.SetFloat(PulsePositionId, PulsePosition);
            rod.SetPropertyBlock(block);

            SwapFeedback feedback = FindAnyObjectByType<SwapFeedback>();
            if (feedback == null)
            {
                enabled = false;
                return;
            }

            look = feedback.DisplacementLook;
        }

        private void OnEnable()
        {
            nextAt = Time.time + Random.Range(pulseSeconds, every.y);
        }

        private void OnDestroy()
        {
            split?.Dispose();
        }

        private void Update()
        {
            split.Draw(look);
            if (!turned && Time.time >= turnAt)
            {
                Settle();
            }

            if (IsBroken || (machine != null && machine.Drive < StoppedDrive))
            {
                ShowPulse(-1f);
                nextAt = Time.time + every.x;
                return;
            }

            float untilNext = nextAt - Time.time;
            ShowPulse(untilNext < pulseSeconds ? 1f - Mathf.Max(untilNext, 0f) / pulseSeconds : -1f);

            // The fizz starts with the pulse, so its snap lands as the pulse reaches the tank and the sparks jump.
            if (untilNext < pulseSeconds && !pulseHeard)
            {
                pulseHeard = true;
                PlayPulseSound();
            }

            if (untilNext <= 0f)
            {
                Displace();
                pulseHeard = false;
                nextAt = Time.time + Random.Range(every.x, every.y);
            }
        }

        //==================== BREAKING AWAY =====================
        /// <summary>
        /// The rod snaps above the tank: the sparks stay on the rod's broken end and keep falling from it, the experiment
        /// stops. The Core Shutdown drops the tank itself.
        /// </summary>
        public void BreakAway(AudioClip snap)
        {
            if (IsBroken)
            {
                return;
            }

            IsBroken = true;
            ShowPulse(-1f);
            split.Stop();
            if (rodSound != null && snap != null)
            {
                rodSound.PlayOneShot(snap);
            }

            if (sparks != null)
            {
                sparks.transform.SetParent(rod != null ? rod.transform : transform, true);
                sparks.Burst();
                sparks.Play();
            }
        }

        /// <summary>The fallen tank has hit the ground: the glass breaks.</summary>
        public void Land(AudioClip hit, AudioClip glassBreaking)
        {
            GlassBroken = true;
            foreach (Renderer pane in glass)
            {
                if (pane != null)
                {
                    pane.enabled = false;
                }
            }

            if (tankSound != null)
            {
                if (hit != null)
                {
                    tankSound.PlayOneShot(hit);
                }

                if (glassBreaking != null)
                {
                    tankSound.PlayOneShot(glassBreaking, 0.8f);
                }
            }
        }

        /// <summary>The power is gone: the broken rod stops sparking.</summary>
        public void PowerDown()
        {
            if (sparks != null && IsBroken)
            {
                sparks.Stop();
            }
        }

        /// <summary>The room restart: the rod is whole again and the tank (put back by the Core Shutdown) has its glass.</summary>
        public void Restore()
        {
            IsBroken = false;
            GlassBroken = false;
            pulseHeard = false;
            nextAt = Time.time + Random.Range(pulseSeconds, every.y);
            foreach (Renderer pane in glass)
            {
                if (pane != null)
                {
                    pane.enabled = true;
                }
            }

            if (sparks != null && sparksHome != null)
            {
                sparks.Stop();
                sparks.transform.SetParent(sparksHome, false);
                sparks.transform.SetLocalPositionAndRotation(sparksLocalPosition, sparksLocalRotation);
            }
        }

        private void PlayPulseSound()
        {
            if (rodSound == null || pulseClips == null || pulseClips.Length == 0)
            {
                return;
            }

            AudioClip clip = pulseClips[Random.Range(0, pulseClips.Length)];
            if (clip != null)
            {
                PulsesHeard++;
                rodSound.pitch = Random.Range(0.94f, 1.06f);
                rodSound.PlayOneShot(clip);
            }
        }

        //==================== THE EXPERIMENT =====================
        private void Displace()
        {
            displacements++;
            split.Begin(figure, Vector3.right, splitSeconds);
            turnAt = Time.time + (splitSeconds * 0.5f);
            turned = false;
            if (sparks != null)
            {
                sparks.Burst();
            }
        }

        // Hidden in the middle of the split: another moment of the idle, turned a little another way.
        private void Settle()
        {
            turned = true;
            figure.transform.localRotation = Quaternion.AngleAxis(Random.Range(-turnRange, turnRange), Vector3.up) * firstFacing;
            figure.Play(figure.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, Random.value);
        }

        private void ShowPulse(float position)
        {
            if (Mathf.Approximately(position, PulsePosition) && position < 0f)
            {
                return;
            }

            PulsePosition = position;
            rod.GetPropertyBlock(block);
            block.SetFloat(PulsePositionId, position);
            rod.SetPropertyBlock(block);
        }
    }
}
