using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A round spiral stair: steel treads around a central column, with a handrail on the outside. The player climbs it
    /// by walking round it, in front of the column and then behind it, while the keys stay left and right.
    ///
    /// The object's position is the foot of the stair, on the route: the player walks onto it there heading +X, at the
    /// front of a turn. The column stands Walk Radius behind that point. Each turn rises Rise Per Turn, and the stair ends
    /// at the front again, Turns higher, heading +X, so a landing placed there from the column's X onwards carries the
    /// route on. The object must not be rotated or scaled.
    ///
    /// Steering: holding a direction keeps going the way the player is going, round the ends of the turn and on round the
    /// back, so holding one key climbs the whole stair. Let go and the keys follow the screen again (on the back of a turn,
    /// left goes up). The player walks on an invisible helical ramp; the treads, column and handrail have no colliders.
    ///
    /// The meshes are built whenever the stair is enabled or changed, and are not saved with the scene.
    /// </summary>
    [ExecuteAlways]
    public sealed class SpiralStair : MonoBehaviour, IPlayerPath
    {
        private const float TwoPi = Mathf.PI * 2f;
        private const int SegmentsPerTurn = 48;
        private const float RampHalfWidth = 0.75f;
        private const float RampThickness = 0.15f;
        private const float MaxCorrectionSpeed = 6f;

        //==================== SHAPE =====================
        [Header("Shape")]
        [Tooltip("Distance from the column's centre to the line the player walks.")]
        [SerializeField, Min(0.8f)] private float walkRadius = 1.5f;

        [Tooltip("Radius of the steel column the treads are fixed to.")]
        [SerializeField, Min(0.05f)] private float columnRadius = 0.2f;

        [Tooltip("Distance from the column's centre to the outer end of the treads.")]
        [SerializeField, Min(1f)] private float outerRadius = 2.3f;

        [Tooltip("How much one full turn climbs. Above about 2.8 there is headroom under the turn above.")]
        [SerializeField, Min(1f)] private float risePerTurn = 3.2f;

        [Tooltip("Full turns from the foot to the top. Whole turns, so the stair ends at the front, on the route.")]
        [SerializeField, Range(1, 12)] private int turns = 4;

        [Tooltip("Treads in one full turn.")]
        [SerializeField, Range(6, 40)] private int treadsPerTurn = 16;

        [Tooltip("Thickness of a tread plate.")]
        [SerializeField, Min(0.01f)] private float treadThickness = 0.06f;

        [Tooltip("How far the column reaches above the foot. Taller than the stair lets it carry on up out of view.")]
        [SerializeField, Min(0.5f)] private float columnHeight = 16f;

        [Tooltip("Height of the handrail above the treads.")]
        [SerializeField, Min(0.3f)] private float railHeight = 1f;

        //==================== LOOK =====================
        [Header("Look")]
        [Tooltip("The treads.")]
        [SerializeField] private Material treadMaterial;

        [Tooltip("The column.")]
        [SerializeField] private Material columnMaterial;

        [Tooltip("The handrail, its posts and the outer stringer.")]
        [SerializeField] private Material railMaterial;

        //==================== STEERING =====================
        [Header("Steering")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("How close to running straight into or out of the screen the stair has to be before a held key keeps its way. "
            + "0 is only at the very ends of a turn, 1 is everywhere.")]
        [SerializeField, Range(0.05f, 0.9f)] private float holdBand = 0.4f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Whether the stair is steering the player now.")]
        [ReadOnly, SerializeField] private bool steering;

        [Tooltip("How far round the stair the player is, in turns from the foot.")]
        [ReadOnly, SerializeField] private float turnsClimbed;

        private Mesh treadMesh;
        private Mesh columnMesh;
        private Mesh railMesh;
        private Mesh rampMesh;
        private CharacterController body;
        private int heldKey;
        private int heldWay;
        private int lastWay = 1;
        private Vector3 facing;

        /// <summary>Whether the stair is steering the player now.</summary>
        public bool Steering => steering;

        /// <summary>How far round the stair the player is, in turns from the foot.</summary>
        public float TurnsClimbed => turnsClimbed;

        /// <summary>Height of the top of the stair, where the landing goes.</summary>
        public float TopHeight => transform.position.y + risePerTurn * turns;

        /// <summary>The column's centre at the foot of the stair.</summary>
        public Vector3 Axis => transform.position + Vector3.forward * walkRadius;

        public Vector3 FacingDirection => facing;

        //==================== LIFECYCLE =====================
        private void OnEnable()
        {
            Rebuild();
        }

        private void OnValidate()
        {
            outerRadius = Mathf.Max(outerRadius, walkRadius + 0.5f);
            columnRadius = Mathf.Min(columnRadius, walkRadius - 0.6f);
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

        private void OnDisable()
        {
            if (steering)
            {
                Leave();
            }
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in new[] { treadMesh, columnMesh, railMesh, rampMesh })
            {
                if (mesh != null)
                {
                    DestroyImmediate(mesh);
                }
            }
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
                if (player == null)
                {
                    return;
                }
            }

            if (body == null)
            {
                body = player.GetComponent<CharacterController>();
            }

            // On the stair from the foot (the front of the first turn) to the top (the front of the last).
            Vector3 position = player.transform.position + BodyOffset();
            float around = AroundFromFoot(position);
            Vector3 fromAxis = Flat(position - Axis);
            bool on = body != null && body.enabled && fromAxis.magnitude < outerRadius + 1f && around >= 0f && around <= TwoPi * turns;
            turnsClimbed = Mathf.Clamp(around / TwoPi, 0f, turns);

            if (on && !steering)
            {
                Enter();
            }
            else if (!on && steering)
            {
                Leave();
            }
        }

        private void Enter()
        {
            steering = true;
            heldKey = 0;
            lastWay = player.BodyFacingSign >= 0f ? 1 : -1;
            facing = Vector3.zero;
            player.MovementPath = this;
        }

        // Off the stair at its foot or its top, both on the route: whatever is left between the player and the route line
        // is taken out, so the straight route carries on exactly on it.
        private void Leave()
        {
            steering = false;
            facing = Vector3.zero;
            if (player == null)
            {
                return;
            }

            if (ReferenceEquals(player.MovementPath, this))
            {
                player.MovementPath = null;
            }

            float offRoute = transform.position.z - (player.transform.position.z + BodyOffset().z);
            if (body != null && body.enabled && Mathf.Abs(offRoute) > 0.0001f && Mathf.Abs(offRoute) < 1f)
            {
                body.Move(new Vector3(0f, 0f, offRoute));
            }
        }

        //==================== STEERING =====================
        public Vector3 Steer(Vector3 position, Vector3 velocity, float deltaTime)
        {
            // The body walks the line, not the pivot: the two differ when the collider sits off the player's pivot.
            position += BodyOffset();
            Vector3 fromAxis = Flat(position - Axis);
            float radius = fromAxis.magnitude;
            if (deltaTime <= 0f || radius < 0.01f)
            {
                return new Vector3(0f, velocity.y, 0f);
            }

            Vector3 outward = fromAxis / radius;
            Vector3 upTheStair = new Vector3(-outward.z, 0f, outward.x);
            float asked = velocity.x;
            int key = Mathf.Abs(asked) > 0.01f ? (asked > 0f ? 1 : -1) : 0;

            // Which way round: up the stair (+1) or down (-1). Away from the ends of a turn the screen decides; near the ends
            // (where the stair runs into or out of the screen) a held key keeps the way it was going, until it is let go.
            int way = 0;
            if (key == 0)
            {
                heldKey = 0;
            }
            else if (key == heldKey)
            {
                way = heldWay;
            }
            else
            {
                heldKey = 0;
                way = Mathf.Abs(upTheStair.x) > 0.02f ? key * (upTheStair.x > 0f ? 1 : -1) : lastWay;
                if (Mathf.Abs(upTheStair.x) < holdBand)
                {
                    heldKey = key;
                    heldWay = way;
                }
            }

            if (way != 0)
            {
                lastWay = way;
                facing = upTheStair * way;
            }

            // Along the walking line by the distance asked for, which also takes back any drift away from it.
            float angle = Mathf.Atan2(fromAxis.x, -fromAxis.z) + way * Mathf.Abs(asked) * deltaTime / walkRadius;
            Vector3 onLine = Axis + new Vector3(Mathf.Sin(angle), 0f, -Mathf.Cos(angle)) * walkRadius;
            Vector3 flat = Flat(onLine - position) / deltaTime;
            flat = Vector3.ClampMagnitude(flat, Mathf.Abs(asked) + MaxCorrectionSpeed);

            // Going down, the ramp drops away faster than the controller's small downward push, so the player would skim
            // off it in little hops (and lose the steps' sound). On the ramp and not jumping, follow it down instead.
            float vertical = velocity.y;
            if (way < 0 && vertical <= 0f && body != null)
            {
                float aboveRamp = body.bounds.min.y - (transform.position.y + RampHeight(AroundFromFoot(position)));
                if (aboveRamp < 0.35f)
                {
                    float slope = risePerTurn / (TwoPi * walkRadius);
                    vertical = Mathf.Min(vertical, -slope * Mathf.Abs(asked) * 1.2f - 0.5f);
                }
            }

            return new Vector3(flat.x, vertical, flat.z);
        }

        // How far round from the foot, in radians, counting whole turns: the turn is the one whose ramp is nearest the feet.
        private float AroundFromFoot(Vector3 position)
        {
            Vector3 fromAxis = Flat(position - Axis);
            float angle = Mathf.Atan2(fromAxis.x, -fromAxis.z);
            float feet = body != null ? body.bounds.min.y : position.y - 1f;
            float byHeight = (feet - transform.position.y) / risePerTurn * TwoPi;
            return angle + Mathf.Round((byHeight - angle) / TwoPi) * TwoPi;
        }

        private static Vector3 Flat(Vector3 v)
        {
            return new Vector3(v.x, 0f, v.z);
        }

        // From the player's pivot to the middle of their collider, flat. The stair steers the body round the column, so a
        // collider set off the pivot still stays on the treads and clear of the walls.
        private Vector3 BodyOffset()
        {
            if (player == null || body == null)
            {
                return Vector3.zero;
            }

            return Flat(player.transform.TransformVector(body.center));
        }

        //==================== BUILD =====================
        /// <summary>Builds the treads, column, handrail and walking ramp again from the current settings.</summary>
        public void Rebuild()
        {
            BuildTreads(Mesh(ref treadMesh, "Spiral Stair Treads"));
            BuildColumn(Mesh(ref columnMesh, "Spiral Stair Column"));
            BuildRail(Mesh(ref railMesh, "Spiral Stair Rail"));
            BuildRamp(Mesh(ref rampMesh, "Spiral Stair Ramp"));

            Show("Treads", treadMesh, treadMaterial);
            Show("Column", columnMesh, columnMaterial);
            Show("Handrail", railMesh, railMaterial != null ? railMaterial : treadMaterial);

            Transform walk = Part("Walk Surface");
            MeshCollider ramp = walk.GetComponent<MeshCollider>();
            if (ramp == null)
            {
                ramp = walk.gameObject.AddComponent<MeshCollider>();
            }

            ramp.sharedMesh = null;
            ramp.sharedMesh = rampMesh;
        }

        private static Mesh Mesh(ref Mesh mesh, string name)
        {
            if (mesh == null)
            {
                mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            }

            return mesh;
        }

        private void Show(string name, Mesh mesh, Material material)
        {
            Transform part = Part(name);
            MeshFilter filter = part.GetComponent<MeshFilter>();
            if (filter == null)
            {
                filter = part.gameObject.AddComponent<MeshFilter>();
            }

            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                renderer = part.gameObject.AddComponent<MeshRenderer>();
            }

            filter.sharedMesh = mesh;
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }
        }

        private Transform Part(string name)
        {
            Transform part = transform.Find(name);
            if (part == null)
            {
                part = new GameObject(name).transform;
                part.SetParent(transform, false);
            }

            part.localPosition = Vector3.zero;
            part.localRotation = Quaternion.identity;
            part.localScale = Vector3.one;
            return part;
        }

        // A point at a distance from the column and an angle round it (0 at the front, a quarter turn at the right), in the
        // stair's own space.
        private Vector3 At(float radius, float angle, float height)
        {
            return new Vector3(Mathf.Sin(angle) * radius, height, walkRadius - Mathf.Cos(angle) * radius);
        }

        private float RampHeight(float angle)
        {
            return risePerTurn * angle / TwoPi;
        }

        private void BuildTreads(Mesh mesh)
        {
            var b = new Builder();
            int count = turns * treadsPerTurn;
            float step = TwoPi / treadsPerTurn;
            float gap = step * 0.06f;
            const int arcs = 3;
            for (int i = 0; i < count; i++)
            {
                float a0 = i * step + gap * 0.5f;
                float a1 = (i + 1) * step - gap * 0.5f;
                float top = RampHeight((i + 0.5f) * step) + risePerTurn / treadsPerTurn * 0.5f;
                float bottom = top - treadThickness;
                for (int s = 0; s < arcs; s++)
                {
                    float b0 = Mathf.Lerp(a0, a1, s / (float)arcs);
                    float b1 = Mathf.Lerp(a0, a1, (s + 1) / (float)arcs);
                    Vector3 middle = At(walkRadius, (b0 + b1) * 0.5f, top);
                    b.Quad(At(columnRadius, b0, top), At(outerRadius, b0, top), At(outerRadius, b1, top), At(columnRadius, b1, top), Vector3.up);
                    b.Quad(At(columnRadius, b0, bottom), At(outerRadius, b0, bottom), At(outerRadius, b1, bottom), At(columnRadius, b1, bottom), Vector3.down);
                    b.Quad(At(outerRadius, b0, bottom), At(outerRadius, b1, bottom), At(outerRadius, b1, top), At(outerRadius, b0, top), Flat(middle - At(0f, 0f, top)));
                }

                Vector3 inward = At(columnRadius, (a0 + a1) * 0.5f, top) - At(walkRadius, (a0 + a1) * 0.5f, top);
                b.Quad(At(columnRadius, a0, bottom), At(columnRadius, a1, bottom), At(columnRadius, a1, top), At(columnRadius, a0, top), Flat(inward));
                Vector3 back = At(walkRadius, a0 - 0.1f, top) - At(walkRadius, a0, top);
                b.Quad(At(columnRadius, a0, bottom), At(outerRadius, a0, bottom), At(outerRadius, a0, top), At(columnRadius, a0, top), Flat(back));
                b.Quad(At(columnRadius, a1, bottom), At(outerRadius, a1, bottom), At(outerRadius, a1, top), At(columnRadius, a1, top), -Flat(back));
            }

            b.Apply(mesh);
        }

        private void BuildColumn(Mesh mesh)
        {
            var b = new Builder();
            const int sides = 16;
            float floor = -0.05f;
            for (int i = 0; i < sides; i++)
            {
                float a0 = TwoPi * i / sides;
                float a1 = TwoPi * (i + 1) / sides;
                b.Quad(At(columnRadius, a0, floor), At(columnRadius, a1, floor), At(columnRadius, a1, columnHeight), At(columnRadius, a0, columnHeight),
                    Flat(At(columnRadius, (a0 + a1) * 0.5f, 0f) - At(0f, 0f, 0f)));
                b.Triangle(At(0f, 0f, columnHeight), At(columnRadius, a0, columnHeight), At(columnRadius, a1, columnHeight), Vector3.up);

                // A base plate where the column stands.
                b.Quad(At(columnRadius * 2.2f, a0, 0.04f), At(columnRadius * 2.2f, a1, 0.04f), At(columnRadius * 2.2f, a1, floor), At(columnRadius * 2.2f, a0, floor),
                    Flat(At(1f, (a0 + a1) * 0.5f, 0f) - At(0f, 0f, 0f)));
                b.Quad(At(columnRadius, a0, 0.04f), At(columnRadius * 2.2f, a0, 0.04f), At(columnRadius * 2.2f, a1, 0.04f), At(columnRadius, a1, 0.04f), Vector3.up);
            }

            b.Apply(mesh);
        }

        // The handrail along the outer edge, a post at every tread, and a stringer under the outer ends of the treads.
        private void BuildRail(Mesh mesh)
        {
            var b = new Builder();
            float total = TwoPi * turns;
            int segments = SegmentsPerTurn * turns;
            float lift = risePerTurn / treadsPerTurn * 0.5f;
            float railRadius = outerRadius - 0.06f;
            const float bar = 0.035f;
            for (int i = 0; i < segments; i++)
            {
                float a0 = total * i / segments;
                float a1 = total * (i + 1) / segments;
                float h0 = RampHeight(a0) + lift + railHeight;
                float h1 = RampHeight(a1) + lift + railHeight;
                Tube(b, railRadius - bar, railRadius + bar, a0, a1, h0 - bar, h1 - bar, h0 + bar, h1 + bar);

                float s0 = RampHeight(a0) + lift - treadThickness;
                float s1 = RampHeight(a1) + lift - treadThickness;
                Tube(b, outerRadius, outerRadius + 0.04f, a0, a1, s0 - 0.22f, s1 - 0.22f, s0 + 0.02f, s1 + 0.02f);
            }

            float step = TwoPi / treadsPerTurn;
            int count = turns * treadsPerTurn;
            for (int i = 0; i <= count; i++)
            {
                float a = Mathf.Min(i * step + step * 0.5f, total);
                float foot = RampHeight(a) + lift;
                float head = foot + railHeight;
                Vector3 c0 = At(railRadius, a, foot);
                Vector3 c1 = At(railRadius, a, head);
                b.Box(c0, c1, 0.018f);
            }

            b.Apply(mesh);
        }

        // A bent bar between two angles: inner and outer radius, lower and upper edges at both ends.
        private void Tube(Builder b, float inner, float outer, float a0, float a1, float low0, float low1, float high0, float high1)
        {
            Vector3 mid = Flat(At(1f, (a0 + a1) * 0.5f, 0f) - At(0f, 0f, 0f));
            b.Quad(At(outer, a0, low0), At(outer, a1, low1), At(outer, a1, high1), At(outer, a0, high0), mid);
            b.Quad(At(inner, a0, low0), At(inner, a1, low1), At(inner, a1, high1), At(inner, a0, high0), -mid);
            b.Quad(At(inner, a0, high0), At(outer, a0, high0), At(outer, a1, high1), At(inner, a1, high1), Vector3.up);
            b.Quad(At(inner, a0, low0), At(outer, a0, low0), At(outer, a1, low1), At(inner, a1, low1), Vector3.down);
        }

        // The invisible ramp the player walks on: a helical strip along the walking line, with an underside.
        private void BuildRamp(Mesh mesh)
        {
            var b = new Builder();
            float total = TwoPi * turns;
            int segments = SegmentsPerTurn * turns;
            float inner = walkRadius - RampHalfWidth;
            float outer = walkRadius + RampHalfWidth;
            for (int i = 0; i < segments; i++)
            {
                float a0 = total * i / segments;
                float a1 = total * (i + 1) / segments;
                float h0 = RampHeight(a0);
                float h1 = RampHeight(a1);
                b.Quad(At(inner, a0, h0), At(outer, a0, h0), At(outer, a1, h1), At(inner, a1, h1), Vector3.up);
                b.Quad(At(inner, a0, h0 - RampThickness), At(outer, a0, h0 - RampThickness), At(outer, a1, h1 - RampThickness), At(inner, a1, h1 - RampThickness), Vector3.down);
            }

            b.Apply(mesh);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.75f, 0.2f);
            float total = TwoPi * turns;
            int segments = SegmentsPerTurn * turns;
            Vector3 last = transform.TransformPoint(At(walkRadius, 0f, 0f));
            for (int i = 1; i <= segments; i++)
            {
                float a = total * i / segments;
                Vector3 next = transform.TransformPoint(At(walkRadius, a, RampHeight(a)));
                Gizmos.DrawLine(last, next);
                last = next;
            }
        }

        //==================== MESH BUILDER =====================
        // Flat-shaded faces: every face has its own corners, wound to face the side given.
        private sealed class Builder
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int> triangles = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outside)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-12f)
                {
                    normal = Vector3.Cross(c - a, d - a);
                }

                if (Vector3.Dot(normal, outside) < 0f)
                {
                    (b, d) = (d, b);
                    normal = -normal;
                }

                normal.Normalize();
                int start = vertices.Count;
                foreach (Vector3 corner in new[] { a, b, c, d })
                {
                    vertices.Add(corner);
                    normals.Add(normal);
                    uvs.Add(Project(corner, normal));
                }

                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 3);
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outside)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(normal, outside) < 0f)
                {
                    (b, c) = (c, b);
                    normal = -normal;
                }

                normal.Normalize();
                int start = vertices.Count;
                foreach (Vector3 corner in new[] { a, b, c })
                {
                    vertices.Add(corner);
                    normals.Add(normal);
                    uvs.Add(Project(corner, normal));
                }

                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
            }

            // A square bar from one point to another.
            public void Box(Vector3 from, Vector3 to, float half)
            {
                Vector3 x = new Vector3(half, 0f, 0f);
                Vector3 z = new Vector3(0f, 0f, half);
                Quad(from - x - z, from + x - z, to + x - z, to - x - z, Vector3.back);
                Quad(from - x + z, from + x + z, to + x + z, to - x + z, Vector3.forward);
                Quad(from - x - z, from - x + z, to - x + z, to - x - z, Vector3.left);
                Quad(from + x - z, from + x + z, to + x + z, to + x - z, Vector3.right);
            }

            public void Apply(Mesh mesh)
            {
                mesh.Clear();
                mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
            }

            // Texture position from the face's own plane, half a texture per metre.
            private static Vector2 Project(Vector3 p, Vector3 n)
            {
                Vector3 a = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                if (a.y >= a.x && a.y >= a.z)
                {
                    return new Vector2(p.x, p.z) * 0.5f;
                }

                return a.x >= a.z ? new Vector2(p.z, p.y) * 0.5f : new Vector2(p.x, p.y) * 0.5f;
            }
        }
    }
}
