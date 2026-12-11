using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// One of the monumental faces that stand in the fog beyond the Field of Faces: a huge face plate, upright and facing
    /// the camera, with its eyes, nose and mouth cut through so the light behind it shows. It is static. It never moves,
    /// turns or reacts; the camera passing it gives the parallax.
    ///
    /// Placeholder: a flat face from the giant-face sheet (Sheet Columns x Sheet Rows faces), Height tall, standing on this
    /// object's position. To use your own model, set Custom Mesh: it is shown as it is, at this object's scale, instead of
    /// the sheet. Keep the object's rotation for leaning a face back or to the side.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class GiantFace : MonoBehaviour
    {
        //==================== FACE =====================
        [Header("Face")]
        [Tooltip("Height of the face, in units. Its width follows the sheet's square cells.")]
        [SerializeField, Min(1f)] private float height = 40f;

        [Tooltip("Which face of the sheet: 0 is the top left, then along the rows.")]
        [SerializeField, Min(0)] private int faceIndex;

        [Tooltip("Faces across the sheet.")]
        [SerializeField, Min(1)] private int sheetColumns = 2;

        [Tooltip("Faces down the sheet.")]
        [SerializeField, Min(1)] private int sheetRows = 2;

        [Tooltip("Show the face mirrored, so one sheet face can stand twice without looking repeated.")]
        [SerializeField] private bool mirror;

        [Header("Custom")]
        [Tooltip("Your own model of this face. When set it replaces the placeholder and is shown at this object's scale.")]
        [SerializeField] private Mesh customMesh;

        private Mesh mesh;

        public float Height => height;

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
            if (mesh != null)
            {
                DestroyImmediate(mesh);
            }
        }

        public void Rebuild()
        {
            MeshFilter filter = GetComponent<MeshFilter>();
            if (customMesh != null)
            {
                filter.sharedMesh = customMesh;
                return;
            }

            if (mesh == null)
            {
                mesh = new Mesh { name = "Giant Face", hideFlags = HideFlags.DontSave };
            }

            int count = sheetColumns * sheetRows;
            int index = ((faceIndex % count) + count) % count;
            float cw = 1f / sheetColumns;
            float ch = 1f / sheetRows;
            float u0 = (index % sheetColumns) * cw;
            float v0 = 1f - (index / sheetColumns + 1) * ch;
            float w = height * (ch > 0f ? cw / ch : 1f);
            float l = mirror ? u0 + cw : u0;
            float r = mirror ? u0 : u0 + cw;

            // Faces the camera (-Z), standing on the object's position.
            mesh.Clear();
            mesh.vertices = new[]
            {
                new Vector3(w * 0.5f, 0f, 0f), new Vector3(w * 0.5f, height, 0f),
                new Vector3(-w * 0.5f, height, 0f), new Vector3(-w * 0.5f, 0f, 0f)
            };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            mesh.uv = new[] { new Vector2(r, v0), new Vector2(r, v0 + ch), new Vector2(l, v0 + ch), new Vector2(l, v0) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;
        }
    }
}
