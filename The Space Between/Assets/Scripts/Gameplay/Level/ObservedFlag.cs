using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Remembers that the player looked through an Observation Point, as a narrative flag kept with the saved progress, or
    /// (with no point and a Pass Distance) that the player walked past this object. The Containment Wing's lit cell uses
    /// it to set SawOccupiedCell, which the exterior reads (ShowWhenFlag).
    /// </summary>
    public sealed class ObservedFlag : MonoBehaviour
    {
        [Tooltip("The Observation Point that counts. Empty means the one on this object.")]
        [SerializeField] private ObservationPoint point;

        [Tooltip("The flag set the first time the player observes through it.")]
        [SerializeField] private string flag = NarrativeFlags.SawOccupiedCell;

        [Tooltip("Without an Observation Point: the flag is set once the player comes this close along the route. 0 turns it off.")]
        [SerializeField, Min(0f)] private float passDistance;

        private Transform playerBody;

        public string Flag => flag;

        private void Awake()
        {
            if (point == null)
            {
                point = GetComponent<ObservationPoint>();
            }

            PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
            playerBody = controller != null ? controller.transform : null;
        }

        private void Update()
        {
            bool passed = point == null && passDistance > 0f && playerBody != null && Mathf.Abs(playerBody.position.x - transform.position.x) <= passDistance;
            if ((point != null && point.IsObserving || passed) && !string.IsNullOrEmpty(flag))
            {
                NarrativeFlags.Set(flag);
                enabled = false;
            }
        }
    }
}
