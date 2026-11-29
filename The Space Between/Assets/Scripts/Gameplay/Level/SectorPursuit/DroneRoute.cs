using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The path the security drones fly along: this object's children, in order, joined by straight lines. It runs above
    /// the floor and dips under the slide hoods, so a drone never needs to find its own way around anything; the route
    /// is the way around. Distances are measured along it, so "how far behind the player" means along the chase, not in
    /// a straight line through a wall.
    /// </summary>
    public sealed class DroneRoute : MonoBehaviour
    {
        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Draw the route in the Scene view when nothing is selected, not only when it is.")]
        [SerializeField] private bool alwaysDraw;

        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<float> distances = new List<float>();

        /// <summary>The route's whole length in world units.</summary>
        public float Length { get; private set; }

        public int PointCount => points.Count;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            Collect();
        }

        /// <summary>Reads the children again. Call after moving them at runtime.</summary>
        public void Collect()
        {
            points.Clear();
            distances.Clear();
            Length = 0f;
            foreach (Transform child in transform)
            {
                if (points.Count > 0)
                {
                    Length += Vector3.Distance(points[points.Count - 1], child.position);
                }

                points.Add(child.position);
                distances.Add(Length);
            }
        }

        //==================== QUERIES =====================
        /// <summary>The point at a distance along the route, clamped to its ends.</summary>
        public Vector3 PointAt(float distance)
        {
            if (points.Count == 0)
            {
                return transform.position;
            }

            if (distance <= 0f || points.Count == 1)
            {
                return points[0];
            }

            for (int i = 1; i < points.Count; i++)
            {
                if (distance <= distances[i])
                {
                    float span = distances[i] - distances[i - 1];
                    float t = span > 0f ? (distance - distances[i - 1]) / span : 1f;
                    return Vector3.Lerp(points[i - 1], points[i], t);
                }
            }

            return points[points.Count - 1];
        }

        /// <summary>The way the route heads at a distance along it.</summary>
        public Vector3 DirectionAt(float distance)
        {
            for (int i = 1; i < points.Count; i++)
            {
                if (distance <= distances[i] || i == points.Count - 1)
                {
                    Vector3 d = points[i] - points[i - 1];
                    return d.sqrMagnitude > 0f ? d.normalized : Vector3.right;
                }
            }

            return Vector3.right;
        }

        /// <summary>
        /// How far along the route a position is: the distance of the nearest point on the route. The search can be kept
        /// near an earlier answer (Near, within Window), so a position beside the shaft is not matched to a corridor that
        /// happens to be close in a straight line.
        /// </summary>
        public float DistanceOf(Vector3 position, float near = -1f, float window = float.PositiveInfinity)
        {
            if (points.Count < 2)
            {
                return 0f;
            }

            float best = 0f;
            float bestSqr = float.PositiveInfinity;
            for (int i = 1; i < points.Count; i++)
            {
                if (near >= 0f && (distances[i] < near - window || distances[i - 1] > near + window))
                {
                    continue;
                }

                Vector3 a = points[i - 1];
                Vector3 b = points[i];
                Vector3 ab = b - a;
                float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(position - a, ab) / ab.sqrMagnitude) : 0f;
                Vector3 closest = a + ab * t;
                float sqr = (position - closest).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = distances[i - 1] + ab.magnitude * t;
                }
            }

            // Nothing inside the window: search the whole route.
            return float.IsPositiveInfinity(bestSqr) ? DistanceOf(position) : best;
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmos()
        {
            if (alwaysDraw)
            {
                Draw();
            }
        }

        private void OnDrawGizmosSelected()
        {
            Draw();
        }

        private void Draw()
        {
            Gizmos.color = new Color(0.83f, 0.63f, 0.3f, 0.8f);
            Transform previous = null;
            foreach (Transform child in transform)
            {
                Gizmos.DrawWireSphere(child.position, 0.25f);
                if (previous != null)
                {
                    Gizmos.DrawLine(previous.position, child.position);
                }

                previous = child;
            }
        }
    }
}
