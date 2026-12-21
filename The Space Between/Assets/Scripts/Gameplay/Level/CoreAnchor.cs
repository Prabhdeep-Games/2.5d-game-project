using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// One of the Central Core's anchors: a swap housing held in a cradle. The anchor counts as displaced the moment the
    /// housing leaves the cradle's Box Collider, which in practice means the player swapped with it. It stays displaced
    /// until the room is restarted, which puts the housing back and the anchor with it.
    /// Displaced, its light (the "pad") and its wire to the core turn green, and the Core Shutdown drops the containment
    /// tanks listed here. Once the last anchor is out the shutdown switches the lights off one by one.
    /// The collider should be a trigger on the Ignore Raycast layer, around the housing's resting place.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CoreAnchor : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private const float WireGlow = 0.6f;
        private const float WireShade = 0.45f;

        [Tooltip("The housing held in this cradle.")]
        [SerializeField] private Swappable anchor;

        [Tooltip("Lit until the core goes down. Optional.")]
        [SerializeField] private Renderer indicator;

        [Tooltip("The indicator's colour while the core runs: the restrained security amber.")]
        [SerializeField] private Color holdingColor = new Color(0.827f, 0.631f, 0.302f);

        [Tooltip("The indicator's colour once the core is down.")]
        [SerializeField] private Color releasedColor = new Color(0.145f, 0.176f, 0.196f);

        [Tooltip("The indicator's and the wire's colour once the housing is out of the cradle.")]
        [SerializeField] private Color displacedColor = new Color(0.33f, 0.84f, 0.44f);

        [Tooltip("Optional: the thin wire from the cradle to the core. It glows faintly in the indicator's colour, and turns green with it.")]
        [SerializeField] private LineRenderer wire;

        [Tooltip("The containment tanks that break away when this housing leaves the cradle.")]
        [SerializeField] private List<TankExperiment> drops = new List<TankExperiment>();

        [ReadOnly, SerializeField] private bool released;

        private BoxCollider cradle;
        private MaterialPropertyBlock block;
        private RoomReset room;

        public bool Released => released;

        /// <summary>The tanks this anchor's release drops.</summary>
        public IReadOnlyList<TankExperiment> Drops => drops;

        /// <summary>The colour shown now (the indicator's, and the wire's).</summary>
        public Color ShownColor { get; private set; }

        public LineRenderer Wire => wire;

        /// <summary>Whether the anchor's light is on.</summary>
        public bool IsLit { get; private set; }

        public Swappable Anchor => anchor;

        private void Reset()
        {
            GetComponent<BoxCollider>().isTrigger = true;
            gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        }

        private void Awake()
        {
            cradle = GetComponent<BoxCollider>();
            SetLit(true);
        }

        private void Start()
        {
            room = RoomReset.FindOwner(transform.position);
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

        // The restart has put the housing back already; Update looks afresh at whether it is in the cradle.
        private void OnRoomReset()
        {
            released = false;
            SetLit(true);
        }

        /// <summary>Switches the anchor's light (and its wire) on or off.</summary>
        public void SetLit(bool lit)
        {
            IsLit = lit;
            ShowState();
        }

        private void Update()
        {
            if (released || anchor == null)
            {
                return;
            }

            if (!cradle.bounds.Contains(anchor.Center))
            {
                released = true;
                ShowState();
            }
        }

        // Amber while it holds, green once its housing is out, dark when the power has gone.
        private void ShowState()
        {
            Color color = !IsLit ? releasedColor : released ? displacedColor : holdingColor;
            ShownColor = color;
            Show(indicator, color, IsLit ? 3f : 0f);
            // The wire usually shares the light panel's unlit material, which has no glow: a holding wire is a darker
            // shade of the light, so only the light itself stands out until the housing is out and both turn green.
            Color wireColor = IsLit && !released ? color * WireShade : color;
            wireColor.a = 1f;
            Show(wire, wireColor, IsLit ? (released ? 2.2f : WireGlow) : 0f);
        }

        private void Show(Renderer target, Color color, float glow)
        {
            if (target == null)
            {
                return;
            }

            block ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            block.SetColor(EmissionColorId, color * glow);
            target.SetPropertyBlock(block);
        }
    }
}
