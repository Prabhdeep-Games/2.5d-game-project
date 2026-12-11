using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TheSpaceBetween
{
    /// <summary>
    /// The Field of Faces (L07): thousands of overlapping metal plates, built from the Plate Beds under this object
    /// into a few combined meshes, one per Chunk Length of the route. There is no object, collider or script per plate:
    /// the plates are only seen, and the player walks on the plain colliders under them.
    ///
    /// The plates are placeholders until the final art is made:
    /// - Placeholder Sheet: one material whose texture holds Sheet Columns x Sheet Rows shapes; every plate is a flat
    ///   square showing one of them, cut out by the texture's alpha. The current sheet has cast skulls in its top rows and
    ///   protagonist shapes in its bottom rows; Sheet Row Scales draws each row at its own size.
    /// - Custom Plates: your own plate meshes (each about 1 unit across, lying flat with the face up, +Y), each with its
    ///   material and how often it is used. When any are set they replace the placeholder sheet. Rebuild to see them.
    ///
    /// Everything comes from Seed, so the heap is the same on every visit. The meshes are built when the field is first
    /// switched on (as the level loads) and kept while its room is switched off and on again, so walking never rebuilds
    /// them. In the Editor it rebuilds whenever a value here or in a bed changes.
    /// </summary>
    [ExecuteAlways]
    public sealed class FaceField : MonoBehaviour
    {
        private const string ChunkPrefix = "Plates ";
        private const int MaxPlatesPerBed = 60000;

        /// <summary>One face plate of your own.</summary>
        [Serializable]
        public struct PlateVariant
        {
            [Tooltip("The plate, about 1 unit across, lying flat with its face up (+Y).")]
            public Mesh mesh;

            [Tooltip("Its material.")]
            public Material material;

            [Tooltip("How often it is used compared with the others.")]
            [Min(0f)] public float weight;
        }

        //==================== PLATES =====================
        [Header("Placeholder Sheet")]
        [Tooltip("The placeholder plate sheet. Used while Custom Plates is empty.")]
        [SerializeField] private Material sheetMaterial;

        [Tooltip("Shapes across the sheet.")]
        [SerializeField, Min(1)] private int sheetColumns = 8;

        [Tooltip("Shapes down the sheet.")]
        [SerializeField, Min(1)] private int sheetRows = 8;

        [Tooltip("How big each row of the sheet is drawn, from the top row down, times the bed's Plate Size. Rows not listed are drawn at 1.")]
        [SerializeField] private float[] sheetRowScales = new float[0];

        [Tooltip("How often each row of the sheet is used compared with the others, from the top row down. Rows not listed are 1; 0 leaves a row out.")]
        [SerializeField] private float[] sheetRowWeights = new float[0];

        [Header("Custom Plates")]
        [Tooltip("Your own plates. When any are set they replace the placeholder sheet.")]
        [SerializeField] private PlateVariant[] customPlates = new PlateVariant[0];

        [Header("Underlay")]
        [Tooltip("The dark surface laid under beds that ask for one, so nothing shows through the gaps between plates.")]
        [SerializeField] private Material underlayMaterial;

        //==================== BUILD =====================
        [Header("Build")]
        [Tooltip("The heap is the same for the same seed.")]
        [SerializeField] private int seed = 7;

        [Tooltip("The plates are combined into one mesh per this many units along X, so the camera only draws what it can see.")]
        [SerializeField, Min(4f)] private float chunkLength = 20f;

        [Tooltip("Whether the plates cast shadows from lights that have them.")]
        [SerializeField] private bool castShadows = true;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private int plateCount;
        [ReadOnly, SerializeField] private int chunkCount;
        [ReadOnly, SerializeField] private int vertexCount;

        private readonly List<Mesh> meshes = new List<Mesh>();
        private bool built;
        private bool rebuildQueued;

        public int PlateCount => plateCount;

        public int ChunkCount => chunkCount;

        public bool UsesCustomPlates => HasCustomPlates();

        //==================== LIFECYCLE =====================
        private void OnEnable()
        {
            if (!built)
            {
                Rebuild();
            }
        }

        private void OnValidate()
        {
            RequestRebuild();
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in meshes)
            {
                if (mesh != null)
                {
                    DestroyImmediate(mesh);
                }
            }

            meshes.Clear();
        }

        /// <summary>Rebuilds once, after the current change, in the Editor outside Play Mode.</summary>
        public void RequestRebuild()
        {
#if UNITY_EDITOR
            if (Application.isPlaying || rebuildQueued)
            {
                return;
            }

            rebuildQueued = true;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                rebuildQueued = false;
                if (this != null)
                {
                    Rebuild();
                }
            };
#endif
        }

        /// <summary>The height of the top of the plates at a point (the highest bed under it).</summary>
        public bool TrySurfaceHeight(Vector3 world, out float height)
        {
            height = float.NegativeInfinity;
            bool any = false;
            foreach (PlateBed bed in GetComponentsInChildren<PlateBed>())
            {
                if (bed.TryTopAt(world, out float top) && top > height)
                {
                    height = top;
                    any = true;
                }
            }

            return any;
        }

        //==================== BUILD =====================
        private sealed class Chunk
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector4> Tangents = new List<Vector4>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<List<int>> Triangles = new List<List<int>>();
        }

        private struct Source
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Vector4[] Tangents;
            public Vector2[] Uvs;
            public int[] Triangles;
            public int Submesh;
            public Rect UvRect;
            public float Weight;
            public float Scale;
        }

        [ContextMenu("Rebuild Plates")]
        public void Rebuild()
        {
            built = true;
            List<Material> materials = new List<Material>();
            List<Source> sources = BuildSources(materials);
            int underlaySubmesh = -1;
            if (underlayMaterial != null)
            {
                underlaySubmesh = materials.Count;
                materials.Add(underlayMaterial);
            }

            var chunks = new SortedDictionary<int, Chunk>();
            plateCount = 0;
            float totalWeight = 0f;
            foreach (Source source in sources)
            {
                totalWeight += source.Weight;
            }

            Matrix4x4 toField = transform.worldToLocalMatrix;
            if (sources.Count > 0 && totalWeight > 0f)
            {
                foreach (PlateBed bed in GetComponentsInChildren<PlateBed>())
                {
                    ScatterBed(bed, sources, totalWeight, materials.Count, toField, chunks);
                    if (bed.Underlay && underlaySubmesh >= 0)
                    {
                        AddUnderlay(bed, underlaySubmesh, materials.Count, toField, chunks);
                    }
                }
            }

            ApplyChunks(chunks, materials);
        }

        private bool HasCustomPlates()
        {
            foreach (PlateVariant plate in customPlates)
            {
                if (plate.mesh != null && plate.material != null && plate.weight > 0f)
                {
                    return true;
                }
            }

            return false;
        }

        // The plate shapes to scatter: the faces of the placeholder sheet, or the custom meshes.
        private List<Source> BuildSources(List<Material> materials)
        {
            var sources = new List<Source>();
            if (HasCustomPlates())
            {
                foreach (PlateVariant plate in customPlates)
                {
                    if (plate.mesh == null || plate.material == null || plate.weight <= 0f || !plate.mesh.isReadable)
                    {
                        continue;
                    }

                    int submesh = materials.IndexOf(plate.material);
                    if (submesh < 0)
                    {
                        submesh = materials.Count;
                        materials.Add(plate.material);
                    }

                    Mesh m = plate.mesh;
                    Vector3[] normals = m.normals;
                    Vector4[] tangents = m.tangents;
                    sources.Add(new Source
                    {
                        Vertices = m.vertices,
                        Normals = normals.Length == m.vertexCount ? normals : null,
                        Tangents = tangents.Length == m.vertexCount ? tangents : null,
                        Uvs = m.uv,
                        Triangles = m.triangles,
                        Submesh = submesh,
                        UvRect = new Rect(0f, 0f, 1f, 1f),
                        Weight = plate.weight,
                        Scale = 1f
                    });
                }

                return sources;
            }

            if (sheetMaterial == null)
            {
                return sources;
            }

            materials.Add(sheetMaterial);
            var quad = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
            var up = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            var right = new[] { new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f) };
            var uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            var tris = new[] { 0, 1, 2, 0, 2, 3 };
            float cw = 1f / sheetColumns;
            float ch = 1f / sheetRows;
            for (int row = 0; row < sheetRows; row++)
            {
                float rowWeight = RowValue(sheetRowWeights, row);
                if (rowWeight <= 0f)
                {
                    continue;
                }

                for (int column = 0; column < sheetColumns; column++)
                {
                    // Row 0 is the top of the sheet; texture coordinates start at the bottom.
                    sources.Add(new Source
                    {
                        Vertices = quad,
                        Normals = up,
                        Tangents = right,
                        Uvs = uv,
                        Triangles = tris,
                        Submesh = 0,
                        UvRect = new Rect(column * cw, 1f - (row + 1) * ch, cw, ch),
                        Weight = rowWeight,
                        Scale = Mathf.Max(0.01f, RowValue(sheetRowScales, row))
                    });
                }
            }

            return sources;
        }

        // A row's value from a per-row list; rows the list does not reach are 1.
        private static float RowValue(float[] values, int row)
        {
            return values != null && row < values.Length ? values[row] : 1f;
        }

        private void ScatterBed(PlateBed bed, List<Source> sources, float totalWeight, int submeshCount, Matrix4x4 toField, SortedDictionary<int, Chunk> chunks)
        {
            Vector3 size = bed.Size;
            var random = new System.Random(unchecked(seed * 7919 + bed.Seed * 104729 + 17));
            int count = Mathf.Min(Mathf.RoundToInt(size.x * size.z * bed.Density), MaxPlatesPerBed);
            Matrix4x4 bedToField = toField * bed.transform.localToWorldMatrix;
            for (int i = 0; i < count; i++)
            {
                float x01 = (float)random.NextDouble();
                float z01 = (float)random.NextDouble();
                float keep = (float)random.NextDouble();
                float h01 = (float)random.NextDouble();
                float yaw = (float)random.NextDouble() * 360f;
                float lean = Mathf.Lerp(bed.Tilt.x, bed.Tilt.y, (float)random.NextDouble());
                float leanAxis = (float)random.NextDouble() * 360f;
                float scale = Mathf.Lerp(bed.PlateSize.x, bed.PlateSize.y, (float)random.NextDouble());
                double pick = random.NextDouble() * totalWeight;
                if (keep > bed.KeepAt(x01, z01))
                {
                    continue;
                }

                Source source = sources[sources.Count - 1];
                foreach (Source candidate in sources)
                {
                    pick -= candidate.Weight;
                    if (pick <= 0)
                    {
                        source = candidate;
                        break;
                    }
                }

                // Stacked into the heap no higher than the plate's lean lowers its low side, so every plate's low edge
                // is at or under the surface: none hangs over the heap with a gap beneath it.
                float seat = 0.5f * scale * source.Scale * Mathf.Sin(lean * Mathf.Deg2Rad);
                var local = new Vector3((x01 - 0.5f) * size.x, bed.RiseAt(z01) + Mathf.Min(h01 * size.y, seat), (z01 - 0.5f) * size.z);
                // Lean along the slope of the bank as well, so plates on a rise lie on it.
                float dz = 0.02f;
                float slope = Mathf.Atan2(bed.RiseAt(z01 + dz) - bed.RiseAt(z01 - dz), 2f * dz * size.z) * Mathf.Rad2Deg;
                Quaternion rotation = Quaternion.Euler(-slope, 0f, 0f) * Quaternion.AngleAxis(lean, Quaternion.Euler(0f, leanAxis, 0f) * Vector3.right) * Quaternion.Euler(0f, yaw, 0f);
                Matrix4x4 m = bedToField * Matrix4x4.TRS(local, rotation, Vector3.one * scale * source.Scale);

                Vector3 centre = m.MultiplyPoint3x4(Vector3.zero);
                Chunk chunk = ChunkAt(chunks, centre.x, submeshCount);
                AddShape(chunk, source, m);
                plateCount++;
            }
        }

        // A strip under the bed that follows its rise, in the underlay material.
        private void AddUnderlay(PlateBed bed, int submesh, int submeshCount, Matrix4x4 toField, SortedDictionary<int, Chunk> chunks)
        {
            const int Steps = 12;
            Vector3 size = bed.Size;
            Matrix4x4 bedToField = toField * bed.transform.localToWorldMatrix;
            int pieces = Mathf.Max(1, Mathf.CeilToInt(size.x / chunkLength));
            for (int p = 0; p < pieces; p++)
            {
                float x0 = -size.x * 0.5f + size.x * p / pieces;
                float x1 = -size.x * 0.5f + size.x * (p + 1) / pieces;
                Chunk chunk = ChunkAt(chunks, bedToField.MultiplyPoint3x4(new Vector3((x0 + x1) * 0.5f, 0f, 0f)).x, submeshCount);
                int start = chunk.Vertices.Count;
                for (int s = 0; s <= Steps; s++)
                {
                    float z01 = (float)s / Steps;
                    float y = bed.RiseAt(z01) - 0.02f;
                    float z = (z01 - 0.5f) * size.z;
                    foreach (float x in new[] { x0, x1 })
                    {
                        chunk.Vertices.Add(bedToField.MultiplyPoint3x4(new Vector3(x, y, z)));
                        chunk.Normals.Add(bedToField.MultiplyVector(Vector3.up).normalized);
                        chunk.Tangents.Add(new Vector4(1f, 0f, 0f, 1f));
                        chunk.Uvs.Add(new Vector2(x * 0.25f, z * 0.25f));
                    }
                }

                List<int> tris = chunk.Triangles[submesh];
                for (int s = 0; s < Steps; s++)
                {
                    int a = start + s * 2;
                    tris.Add(a);
                    tris.Add(a + 2);
                    tris.Add(a + 3);
                    tris.Add(a);
                    tris.Add(a + 3);
                    tris.Add(a + 1);
                }
            }
        }

        private Chunk ChunkAt(SortedDictionary<int, Chunk> chunks, float x, int submeshCount)
        {
            int index = Mathf.FloorToInt(x / chunkLength);
            if (!chunks.TryGetValue(index, out Chunk chunk))
            {
                chunk = new Chunk();
                for (int s = 0; s < submeshCount; s++)
                {
                    chunk.Triangles.Add(new List<int>());
                }

                chunks.Add(index, chunk);
            }

            return chunk;
        }

        private static void AddShape(Chunk chunk, Source source, Matrix4x4 m)
        {
            int start = chunk.Vertices.Count;
            Matrix4x4 normalMatrix = m.inverse.transpose;
            for (int v = 0; v < source.Vertices.Length; v++)
            {
                chunk.Vertices.Add(m.MultiplyPoint3x4(source.Vertices[v]));
                Vector3 n = source.Normals != null ? normalMatrix.MultiplyVector(source.Normals[v]).normalized : Vector3.up;
                chunk.Normals.Add(n);
                Vector4 t = source.Tangents != null ? source.Tangents[v] : new Vector4(1f, 0f, 0f, 1f);
                Vector3 tw = m.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized;
                chunk.Tangents.Add(new Vector4(tw.x, tw.y, tw.z, t.w));
                Vector2 uv = source.Uvs != null && source.Uvs.Length > v ? source.Uvs[v] : Vector2.zero;
                chunk.Uvs.Add(new Vector2(source.UvRect.x + uv.x * source.UvRect.width, source.UvRect.y + uv.y * source.UvRect.height));
            }

            List<int> tris = chunk.Triangles[source.Submesh];
            foreach (int index in source.Triangles)
            {
                tris.Add(start + index);
            }
        }

        // One child object per chunk, kept between rebuilds so the scene keeps the same objects.
        private void ApplyChunks(SortedDictionary<int, Chunk> chunks, List<Material> materials)
        {
            var existing = new List<Transform>();
            foreach (Transform child in transform)
            {
                if (child.name.StartsWith(ChunkPrefix, StringComparison.Ordinal) && child.GetComponent<MeshFilter>() != null)
                {
                    existing.Add(child);
                }
            }

            int used = 0;
            vertexCount = 0;
            Material[] shared = materials.ToArray();
            foreach (KeyValuePair<int, Chunk> pair in chunks)
            {
                Chunk chunk = pair.Value;
                if (chunk.Vertices.Count == 0)
                {
                    continue;
                }

                Transform target;
                if (used < existing.Count)
                {
                    target = existing[used];
                }
                else
                {
                    target = new GameObject(ChunkPrefix + used.ToString("00"), typeof(MeshFilter), typeof(MeshRenderer)).transform;
                    target.SetParent(transform, false);
                    existing.Add(target);
                }

                target.name = ChunkPrefix + used.ToString("00");
                target.localPosition = Vector3.zero;
                target.localRotation = Quaternion.identity;
                target.localScale = Vector3.one;

                Mesh mesh = used < meshes.Count ? meshes[used] : null;
                if (mesh == null)
                {
                    mesh = new Mesh { name = "Face Field " + name + " " + used.ToString("00"), hideFlags = HideFlags.DontSave };
                    if (used < meshes.Count)
                    {
                        meshes[used] = mesh;
                    }
                    else
                    {
                        meshes.Add(mesh);
                    }
                }

                mesh.Clear();
                mesh.indexFormat = chunk.Vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(chunk.Vertices);
                mesh.SetNormals(chunk.Normals);
                mesh.SetTangents(chunk.Tangents);
                mesh.SetUVs(0, chunk.Uvs);
                mesh.subMeshCount = shared.Length;
                for (int s = 0; s < shared.Length; s++)
                {
                    mesh.SetTriangles(s < chunk.Triangles.Count ? chunk.Triangles[s] : new List<int>(), s, false);
                }

                mesh.RecalculateBounds();
                vertexCount += chunk.Vertices.Count;

                target.GetComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = target.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = shared;
                renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                used++;
            }

            chunkCount = used;
            // Chunks no longer needed: removed in the Editor, emptied in Play Mode.
            for (int i = existing.Count - 1; i >= used; i--)
            {
                if (Application.isPlaying)
                {
                    existing[i].GetComponent<MeshFilter>().sharedMesh = null;
                }
                else
                {
                    DestroyImmediate(existing[i].gameObject);
                }
            }
        }
    }
}
