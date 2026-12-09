using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A cog wheel for background machinery, built from a few numbers instead of a model: teeth, radius, tooth depth,
    /// thickness, rim, spokes and hub. It turns about its local Z axis, so in the side view it is seen face on. Turn it
    /// with a MachineMotion (Spin about Z). Two cogs that mesh turn the opposite way at speeds in the inverse ratio of
    /// their tooth counts, so a 12-tooth cog beside a 24-tooth one turns twice as fast.
    ///
    /// The faces are flat shaded, so it reads as cut steel at a distance. Decoration only: it has no collider. The shape
    /// is rebuilt whenever a value changes, so it can be tuned in the Inspector. Keep the object's scale at 1.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CogWheel : MonoBehaviour
    {
        private const int HubSegments = 20;

        //==================== SHAPE =====================
        [Header("Shape")]
        [Tooltip("Number of teeth.")]
        [SerializeField, Range(6, 64)] private int teeth = 16;

        [Tooltip("Radius to the tips of the teeth, in world units.")]
        [SerializeField, Min(0.2f)] private float radius = 2f;

        [Tooltip("How far the teeth stand out from the rim, in world units.")]
        [SerializeField, Min(0.05f)] private float toothDepth = 0.35f;

        [Tooltip("Width of a tooth's flat top, as a fraction of the distance from one tooth to the next.")]
        [SerializeField, Range(0.1f, 0.45f)] private float toothTop = 0.3f;

        [Tooltip("Thickness of the wheel along Z, in world units.")]
        [SerializeField, Min(0.05f)] private float thickness = 0.35f;

        [Tooltip("Width of the ring inside the teeth, in world units. Spokes join it to the hub.")]
        [SerializeField, Min(0.05f)] private float rimWidth = 0.4f;

        [Tooltip("Number of spokes. 0 makes a solid disc.")]
        [SerializeField, Range(0, 12)] private int spokes = 5;

        [Tooltip("Width of a spoke, in world units.")]
        [SerializeField, Min(0.05f)] private float spokeWidth = 0.3f;

        [Tooltip("Radius of the hub, in world units.")]
        [SerializeField, Min(0.05f)] private float hubRadius = 0.45f;

        [Tooltip("How far the hub stands out from each face, in world units.")]
        [SerializeField, Min(0f)] private float hubDepth = 0.12f;

        [Tooltip("How many world units one repeat of the texture covers.")]
        [SerializeField, Min(0.1f)] private float textureWorldSize = 4f;

        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        private readonly List<Vector2> outline = new List<Vector2>();
        private Mesh mesh;

        public int Teeth => teeth;

        public float Radius => radius;

        /// <summary>Radius where the teeth of two meshing cogs meet: halfway up the teeth.</summary>
        public float PitchRadius => radius - toothDepth * 0.5f;

        //==================== LIFECYCLE =====================
        private void OnEnable()
        {
            Rebuild();
        }

        private void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null)
                {
                    Rebuild();
                }
            };
#endif
        }

        private void OnDestroy()
        {
            if (mesh == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(mesh);
            }
            else
            {
                DestroyImmediate(mesh);
            }
        }

        //==================== BUILD =====================
        /// <summary>Creates the wheel again from the current settings.</summary>
        public void Rebuild()
        {
            if (mesh == null)
            {
                mesh = new Mesh { name = "Cog Wheel", hideFlags = HideFlags.DontSave };
            }

            vertices.Clear();
            normals.Clear();
            uvs.Clear();
            triangles.Clear();

            float tip = radius;
            float root = Mathf.Max(radius - toothDepth, 0.1f);
            float inner = spokes > 0 ? Mathf.Max(root - rimWidth, hubRadius + 0.05f) : 0f;
            float front = -thickness * 0.5f;
            float back = thickness * 0.5f;

            BuildOutline(tip, root);
            BuildRing(inner, front, back);
            BuildHub(front - hubDepth, back + hubDepth);
            if (spokes > 0)
            {
                BuildSpokes(inner, front * 0.7f, back * 0.7f);
            }

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        // The edge of the teeth, counter-clockwise: for each tooth a rise, a flat top, a fall and a flat root.
        private void BuildOutline(float tip, float root)
        {
            outline.Clear();
            float pitch = Mathf.PI * 2f / teeth;
            float topHalf = toothTop * pitch * 0.5f;
            for (int k = 0; k < teeth; k++)
            {
                float start = k * pitch;
                float centre = start + pitch * 0.25f;
                outline.Add(Polar(start, root));
                outline.Add(Polar(centre - topHalf, tip));
                outline.Add(Polar(centre + topHalf, tip));
                outline.Add(Polar(start + pitch * 0.5f, root));
                outline.Add(Polar(start + pitch * 0.75f, root));
            }
        }

        // The toothed ring: front and back faces, the toothed outer wall and, with spokes, the inner wall.
        private void BuildRing(float inner, float front, float back)
        {
            int count = outline.Count;
            for (int k = 0; k < count; k++)
            {
                Vector2 a = outline[k];
                Vector2 b = outline[(k + 1) % count];
                Vector2 ia = inner > 0f ? a.normalized * inner : Vector2.zero;
                Vector2 ib = inner > 0f ? b.normalized * inner : Vector2.zero;

                AddQuad(V(a, front), V(b, front), V(ib, front), V(ia, front), Vector3.back);
                AddQuad(V(a, back), V(b, back), V(ib, back), V(ia, back), Vector3.forward);

                Vector2 edge = b - a;
                Vector3 outward = new Vector3(edge.y, -edge.x, 0f).normalized;
                AddQuad(V(a, front), V(b, front), V(b, back), V(a, back), outward);

                if (inner > 0f)
                {
                    Vector2 innerEdge = ib - ia;
                    Vector3 inward = new Vector3(-innerEdge.y, innerEdge.x, 0f).normalized;
                    AddQuad(V(ia, front), V(ib, front), V(ib, back), V(ia, back), inward);
                }
            }
        }

        private void BuildHub(float front, float back)
        {
            for (int k = 0; k < HubSegments; k++)
            {
                Vector2 a = Polar(k * Mathf.PI * 2f / HubSegments, hubRadius);
                Vector2 b = Polar((k + 1) * Mathf.PI * 2f / HubSegments, hubRadius);
                AddTriangle(V(Vector2.zero, front), V(a, front), V(b, front), Vector3.back);
                AddTriangle(V(Vector2.zero, back), V(a, back), V(b, back), Vector3.forward);
                Vector2 edge = b - a;
                AddQuad(V(a, front), V(b, front), V(b, back), V(a, back), new Vector3(edge.y, -edge.x, 0f).normalized);
            }
        }

        // Straight spokes from the hub to the ring, a little thinner than the ring so they read as set back.
        private void BuildSpokes(float inner, float front, float back)
        {
            float from = hubRadius * 0.8f;
            float to = inner + Mathf.Min(rimWidth * 0.5f, 0.1f);
            float half = spokeWidth * 0.5f;
            for (int s = 0; s < spokes; s++)
            {
                float angle = s * Mathf.PI * 2f / spokes + Mathf.PI * 0.5f;
                Vector2 along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 side = new Vector2(-along.y, along.x) * half;
                Vector2 a = along * from - side;
                Vector2 b = along * to - side;
                Vector2 c = along * to + side;
                Vector2 d = along * from + side;

                AddQuad(V(a, front), V(b, front), V(c, front), V(d, front), Vector3.back);
                AddQuad(V(a, back), V(b, back), V(c, back), V(d, back), Vector3.forward);
                Vector3 right = new Vector3(-side.x, -side.y, 0f).normalized;
                AddQuad(V(a, front), V(b, front), V(b, back), V(a, back), right);
                AddQuad(V(d, front), V(c, front), V(c, back), V(d, back), -right);
            }
        }

        //==================== FACES =====================
        // A flat quad seen from the side its normal points to, whatever order the corners were given in.
        private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f)
            {
                (b, d) = (d, b);
            }

            int start = vertices.Count;
            AddVertex(a, normal);
            AddVertex(b, normal);
            AddVertex(c, normal);
            AddVertex(d, normal);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 3);
        }

        private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f)
            {
                (b, c) = (c, b);
            }

            int start = vertices.Count;
            AddVertex(a, normal);
            AddVertex(b, normal);
            AddVertex(c, normal);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }

        // Texture position from where the corner is, projected along the face's own direction.
        private void AddVertex(Vector3 position, Vector3 normal)
        {
            vertices.Add(position);
            normals.Add(normal);
            Vector2 uv = Mathf.Abs(normal.z) > 0.5f
                ? new Vector2(position.x, position.y)
                : new Vector2(position.x * -normal.y + position.y * normal.x, position.z);
            uvs.Add(uv / textureWorldSize);
        }

        private static Vector2 Polar(float angle, float distance)
        {
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
        }

        private static Vector3 V(Vector2 p, float z)
        {
            return new Vector3(p.x, p.y, z);
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            if (!GeneratedRoom.ShowsGizmos(this))
            {
                return;
            }

            Gizmos.color = new Color(0.83f, 0.63f, 0.3f, 0.7f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireSphere(Vector3.zero, PitchRadius);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
