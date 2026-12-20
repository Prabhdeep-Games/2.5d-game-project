using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// One of the Central Core's anchors: a swap housing held in a cradle. The anchor counts as displaced the moment the
    /// housing leaves the cradle's Box Collider, which in practice means the player swapped with it. It stays displaced
    /// until the room is restarted, which puts the housing back and the anchor with it.
    /// Its light stays on when the anchor is displaced: the Core Shutdown switches every light off together, once the last
    /// anchor is out.
    /// The collider should be a trigger on the Ignore Raycast layer, around the housing's resting place.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CoreAnchor : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Tooltip("The housing held in this cradle.")]
        [SerializeField] private Swappable anchor;

        [Tooltip("Lit until the core goes down. Optional.")]
        [SerializeField] private Renderer indicator;

        [Tooltip("The indicator's colour while the core runs: the restrained security amber.")]
        [SerializeField] private Color holdingColor = new Color(0.827f, 0.631f, 0.302f);

        [Tooltip("The indicator's colour once the core is down.")]
        [SerializeField] private Color releasedColor = new Color(0.145f, 0.176f, 0.196f);

        [ReadOnly, SerializeField] private bool released;

        private BoxCollider cradle;
        private MaterialPropertyBlock block;
        private RoomReset room;

        public bool Released => released;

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

        /// <summary>Switches the anchor's light on or off.</summary>
        public void SetLit(bool lit)
        {
            IsLit = lit;
            Show(lit ? holdingColor : releasedColor, lit ? 3f : 0f);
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
            }
        }

        private void Show(Color color, float glow)
        {
            if (indicator == null)
            {
                return;
            }

            block ??= new MaterialPropertyBlock();
            indicator.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            block.SetColor(EmissionColorId, color * glow);
            indicator.SetPropertyBlock(block);
        }
    }
}
