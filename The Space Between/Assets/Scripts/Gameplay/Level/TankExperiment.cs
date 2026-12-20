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

        /// <summary>How many times the figure has been displaced.</summary>
        public int Displacements => displacements;

        /// <summary>Where the pulse is on the rod, from 0 (top) to 1 (the tank). Outside that there is none.</summary>
        public float PulsePosition { get; private set; } = -1f;

        public bool IsSplit => split != null && split.IsPlaying;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            split = new DisplacementRenderer();
            block = new MaterialPropertyBlock();
            firstFacing = figure.transform.localRotation;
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

            if (machine != null && machine.Drive < StoppedDrive)
            {
                ShowPulse(-1f);
                nextAt = Time.time + every.x;
                return;
            }

            float untilNext = nextAt - Time.time;
            ShowPulse(untilNext < pulseSeconds ? 1f - Mathf.Max(untilNext, 0f) / pulseSeconds : -1f);
            if (untilNext <= 0f)
            {
                Displace();
                nextAt = Time.time + Random.Range(every.x, every.y);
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
