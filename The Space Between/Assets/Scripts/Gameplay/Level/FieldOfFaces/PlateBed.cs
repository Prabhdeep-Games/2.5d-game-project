using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// One area of the Field of Faces that the Face Field above it covers with face plates: a box on this object's own
    /// floor plane (X along the route, Z into the scene). It can be a flat walkway, a bank that rises behind the route
    /// (Rise Across Z), or, turned with the object, a spill of plates down a drop.
    ///
    /// The bed holds no plates itself. The Face Field builds the plates of every bed into a few combined meshes, so there
    /// is no object, collider or script per plate. Walking is on the plain colliders under the plates, never on the
    /// plates. Change a value and the field rebuilds; the same Seed always gives the same heap.
    /// </summary>
    public sealed class PlateBed : MonoBehaviour
    {
        //==================== AREA =====================
        [Header("Area")]
        [Tooltip("X along the route and Z into the scene: the bed's floor, in units, centred on this object. Y is how deep the heap is: plates are stacked through it.")]
        [SerializeField] private Vector3 size = new Vector3(20f, 0.08f, 4f);

        [Tooltip("Height of the bed's surface across its depth, in units: 0 is the near edge (towards the camera), 1 the far edge. A rising curve makes a bank behind the route.")]
        [SerializeField] private AnimationCurve riseAcrossZ = AnimationCurve.Constant(0f, 1f, 0f);

        //==================== PLATES =====================
        [Header("Plates")]
        [Tooltip("Plates per square unit. More than one plate's worth per square unit gives the overlapping heap.")]
        [SerializeField, Min(0f)] private float density = 3f;

        [Tooltip("Size of a plate across, in units: the smallest and largest.")]
        [SerializeField] private Vector2 plateSize = new Vector2(0.55f, 0.95f);

        [Tooltip("The least and most a plate leans out of the bed's surface, in degrees. A little lean keeps overlapping plates from flickering.")]
        [SerializeField] private Vector2 tilt = new Vector2(2f, 16f);

        [Tooltip("How many of the plates are kept along the bed's X: 0 is the start, 1 the end. A falling curve thins the plates out towards the end.")]
        [SerializeField] private AnimationCurve densityAlongX = AnimationCurve.Constant(0f, 1f, 1f);

        [Tooltip("How many of the plates are kept across the bed's Z: 0 is the near edge, 1 the far edge.")]
        [SerializeField] private AnimationCurve densityAcrossZ = AnimationCurve.Constant(0f, 1f, 1f);

        [Tooltip("Adds this bed's own number to the field's seed, so two beds of the same size are not the same heap.")]
        [SerializeField] private int seed;

        //==================== UNDERLAY =====================
        [Header("Underlay")]
        [Tooltip("Lay a dark surface under the plates, following Rise Across Z, so nothing shows through the gaps.")]
        [SerializeField] private bool underlay = true;

        public Vector3 Size => size;

        public float Density => density;

        public Vector2 PlateSize => plateSize;

        public Vector2 Tilt => tilt;

        public int Seed => seed;

        public bool Underlay => underlay;

        /// <summary>Height of the bed's surface (bottom of the heap) at a depth 0 (near edge) to 1 (far edge), in local units.</summary>
        public float RiseAt(float z01) => riseAcrossZ.Evaluate(Mathf.Clamp01(z01));

        /// <summary>The share of plates kept at a place on the bed, 0 to 1 along X and across Z.</summary>
        public float KeepAt(float x01, float z01) =>
            Mathf.Clamp01(densityAlongX.Evaluate(Mathf.Clamp01(x01))) * Mathf.Clamp01(densityAcrossZ.Evaluate(Mathf.Clamp01(z01)));

        /// <summary>
        /// The world height of the top of the heap at a point, when the point lies over this bed. Used to stand the ghosts
        /// on the plates.
        /// </summary>
        public bool TryTopAt(Vector3 world, out float top)
        {
            Vector3 local = transform.InverseTransformPoint(world);
            top = 0f;
            if (Mathf.Abs(local.x) > size.x * 0.5f || Mathf.Abs(local.z) > size.z * 0.5f)
            {
                return false;
            }

            float z01 = local.z / size.z + 0.5f;
            top = transform.TransformPoint(new Vector3(local.x, RiseAt(z01) + size.y, local.z)).y;
            return true;
        }

        private void OnValidate()
        {
            size = Vector3.Max(size, new Vector3(0.1f, 0f, 0.1f));
            plateSize = new Vector2(Mathf.Max(0.05f, plateSize.x), Mathf.Max(plateSize.x, plateSize.y));
            tilt = new Vector2(Mathf.Clamp(tilt.x, 0f, 90f), Mathf.Clamp(tilt.y, tilt.x, 90f));
            FaceField field = GetComponentInParent<FaceField>();
            if (field != null)
            {
                field.RequestRebuild();
            }
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.8f, 0.8f, 0.75f, 0.6f);
            const int Steps = 8;
            for (int i = 0; i < Steps; i++)
            {
                float z0 = (float)i / Steps;
                float z1 = (float)(i + 1) / Steps;
                float a = (z0 - 0.5f) * size.z;
                float b = (z1 - 0.5f) * size.z;
                foreach (float x in new[] { -size.x * 0.5f, size.x * 0.5f })
                {
                    Gizmos.DrawLine(new Vector3(x, RiseAt(z0), a), new Vector3(x, RiseAt(z1), b));
                }
            }

            Gizmos.DrawLine(new Vector3(-size.x * 0.5f, RiseAt(0f), -size.z * 0.5f), new Vector3(size.x * 0.5f, RiseAt(0f), -size.z * 0.5f));
            Gizmos.DrawLine(new Vector3(-size.x * 0.5f, RiseAt(1f), size.z * 0.5f), new Vector3(size.x * 0.5f, RiseAt(1f), size.z * 0.5f));
        }
    }
}
