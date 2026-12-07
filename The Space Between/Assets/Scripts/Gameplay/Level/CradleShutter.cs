using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A shutter over one of the Central Core's anchor cradles. It is a mechanism: open while active, it drops shut while
    /// a security camera holds it in lockdown (or while it is unpowered), so a swap cannot reach the housing inside, and
    /// rises again once the camera lets go. Its panels are solid, on the Default layer, so they block the swap's line of
    /// sight. While shut it also locks the housing (Can Swap off), because in the Central Core's climb every housing is
    /// reached from below, through the cradle's open floor, where the panels do not reach. Once its anchor is displaced it
    /// stays open: there is nothing left to guard.
    /// </summary>
    public sealed class CradleShutter : Mechanism
    {
        [Header("Shutter")]
        [Tooltip("Open from the start. Off: shut until a control panel or a script powers it.")]
        [SerializeField] private bool startsPowered = true;

        [Tooltip("The moving part: the panels, with their solid colliders. Placed where they stand when shut.")]
        [SerializeField] private Transform panels;

        [Tooltip("Where the panels wait when open, from their shut place, in local units.")]
        [SerializeField] private Vector3 openOffset = new Vector3(0f, 2.2f, 0f);

        [Tooltip("Seconds the shutter takes to drop shut.")]
        [SerializeField, Min(0.01f)] private float closeSeconds = 0.3f;

        [Tooltip("Seconds the shutter takes to rise open again.")]
        [SerializeField, Min(0.01f)] private float openSeconds = 0.8f;

        [Tooltip("The anchor in this cradle. Once it is displaced the shutter stays open.")]
        [SerializeField] private CoreAnchor anchor;

        [ReadOnly, SerializeField, Range(0f, 1f)] private float shut;

        private Vector3 shutPosition;
        private Collider[] colliders = new Collider[0];

        /// <summary>1 when fully shut, 0 when fully open.</summary>
        public float Shut => shut;

        public bool IsShut => shut >= 0.99f;

        public bool IsOpen => shut <= 0.01f;

        public CoreAnchor Anchor => anchor;

        protected override bool StartsPowered => startsPowered;

        protected override void OnActiveChanged(bool active)
        {
            Log(active ? "opening" : "shutting");
        }

        protected override void Awake()
        {
            base.Awake();
            if (panels != null)
            {
                shutPosition = panels.localPosition;
                colliders = panels.GetComponentsInChildren<Collider>(true);
            }

            shut = WantsShut() ? 1f : 0f;
            Apply();
        }

        private bool WantsShut()
        {
            return !IsActive && (anchor == null || !anchor.Released);
        }

        private void Update()
        {
            bool wanted = WantsShut();
            float target = wanted ? 1f : 0f;
            if (Mathf.Approximately(shut, target))
            {
                return;
            }

            shut = Mathf.MoveTowards(shut, target, Time.deltaTime / (wanted ? closeSeconds : openSeconds));
            Apply();
        }

        private void Apply()
        {
            if (panels == null)
            {
                return;
            }

            panels.localPosition = shutPosition + openOffset * (1f - Mathf.SmoothStep(0f, 1f, shut));
            bool solid = shut > 0.5f;
            foreach (Collider c in colliders)
            {
                if (c != null)
                {
                    c.enabled = solid;
                }
            }

            if (anchor != null && anchor.Anchor != null)
            {
                anchor.Anchor.CanSwap = !solid;
            }
        }
    }
}
