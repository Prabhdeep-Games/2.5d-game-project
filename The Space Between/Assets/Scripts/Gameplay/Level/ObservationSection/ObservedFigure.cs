using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The figure in the observed chamber. With an Observation Point it reacts to being observed: it stands still for Still
    /// Seconds of continuous observing, then fades, slowly, over Fade Seconds, never in one step; leaving observation stops
    /// the fade where it is. Without one, it reacts to the player arriving: once the player is within Reach Distance of it
    /// (along the route), it stands still for Still Seconds and then fades out completely. Once it has faded completely it stays gone for the rest of the
    /// playthrough, so a second look shows an empty room and the player cannot be sure it was ever there.
    ///
    /// Its renderers use a transparent material (rendered just before the glass in front of it, so the two never fight),
    /// and only that material's alpha changes. Optional storytelling: nothing depends on it.
    /// </summary>
    public sealed class ObservedFigure : MonoBehaviour
    {
        [Tooltip("Optional: the Observation Point that looks into this chamber. Empty: the figure fades when the player arrives.")]
        [SerializeField] private ObservationPoint point;

        [Tooltip("Without an Observation Point: how close along the route, in world units, the player comes before it starts.")]
        [SerializeField, Min(0f)] private float reachDistance = 6f;

        [Tooltip("Real seconds of observing during which the figure simply stands still.")]
        [SerializeField, Min(0f)] private float stillSeconds = 3f;

        [Tooltip("Real seconds the fade takes, from fully there to gone.")]
        [SerializeField, Min(0.1f)] private float fadeSeconds = 2.5f;

        [ReadOnly, SerializeField] private float watched;
        [ReadOnly, SerializeField, Range(0f, 1f)] private float presence = 1f;

        private Transform player;
        private bool arrived;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private readonly List<Material> materials = new List<Material>();
        private readonly List<float> startAlpha = new List<float>();

        /// <summary>1 while fully there, 0 once gone.</summary>
        public float Presence => presence;

        public bool Gone => presence <= 0f;

        /// <summary>Real seconds of observing before the fade starts, as set on the component.</summary>
        public float StillSeconds => stillSeconds;

        /// <summary>Real seconds the fade takes, as set on the component.</summary>
        public float FadeSeconds => fadeSeconds;

        private void Awake()
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.materials)
                {
                    materials.Add(m);
                    startAlpha.Add(m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId).a : 1f);
                }
            }
        }

        private void Start()
        {
            PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
            player = controller != null ? controller.transform : null;
        }

        // Observed through its point, or (without one) the player has reached it, after which it plays out to the end.
        private bool Watching()
        {
            if (point != null)
            {
                return point.IsObserving;
            }

            arrived |= player != null && Mathf.Abs(player.position.x - transform.position.x) <= reachDistance;
            return arrived;
        }

        private void Update()
        {
            if (Gone || !Watching())
            {
                return;
            }

            // One slow frame (a hitch while a room is switched on) never counts for more than a tenth of a second, so it
            // cannot eat the standing-still time or make the figure jump to faded.
            watched += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (watched <= stillSeconds)
            {
                return;
            }

            presence = Mathf.Clamp01(1f - (watched - stillSeconds) / fadeSeconds);
            float eased = Mathf.SmoothStep(0f, 1f, presence);
            for (int i = 0; i < materials.Count; i++)
            {
                if (materials[i].HasProperty(BaseColorId))
                {
                    Color c = materials[i].GetColor(BaseColorId);
                    c.a = startAlpha[i] * eased;
                    materials[i].SetColor(BaseColorId, c);
                }
            }

            if (Gone)
            {
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = false;
                }
            }
        }
    }
}
