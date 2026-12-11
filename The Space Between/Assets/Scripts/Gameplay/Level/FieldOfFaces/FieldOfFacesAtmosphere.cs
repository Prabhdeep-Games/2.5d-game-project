using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The air of the Field of Faces: fog and a darker ambient light, blended in along the passage, thickening towards
    /// the end of the chamber, and blended out again past the end doorway.
    ///
    /// Fog and ambient light are shared by the whole scene (Render Settings), so this starts from the scene's own values,
    /// read when it is switched on, blends between those and the chamber's by where the player is along X, and puts the
    /// scene's values back when the player is out of its range or it is switched off. The Falling Bridge before it and
    /// the rooms after it are left exactly as they were.
    ///
    /// The fog is linear and measured from the play line, not the camera, like Camera Distance Fog: Clear Beyond is how
    /// far past the route the fog starts and Gone Beyond where it is complete, so a camera zone that pulls the view back
    /// never swallows the route. The plates near the route stay clear; the giant faces far behind stand in it.
    /// </summary>
    public sealed class FieldOfFacesAtmosphere : MonoBehaviour
    {
        private const float FarAway = 5000f;

        //==================== PLAYER =====================
        [Header("Player")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private Transform player;

        [Tooltip("Depth (Z) of the play line.")]
        [SerializeField] private float playLineZ;

        //==================== RANGE =====================
        [Header("Range (world X)")]
        [Tooltip("The chamber's air starts to blend in here...")]
        [SerializeField] private float blendInFromX;

        [Tooltip("...and is complete here.")]
        [SerializeField] private float blendInToX = 30f;

        [Tooltip("The fog starts to thicken here...")]
        [SerializeField] private float thickenFromX = 150f;

        [Tooltip("...and is thickest here.")]
        [SerializeField] private float thickenToX = 230f;

        [Tooltip("The scene's own air starts to come back here...")]
        [SerializeField] private float blendOutFromX = 240f;

        [Tooltip("...and is back completely here.")]
        [SerializeField] private float blendOutToX = 252f;

        //==================== FOG =====================
        [Header("Fog")]
        [Tooltip("Colour of the fog. Keep it close to what is far behind, so the faces sink into it.")]
        [SerializeField] private Color fogColor = new Color(0.17f, 0.19f, 0.21f);

        [Tooltip("In the chamber: how far past the route the fog starts and where it is complete, in units.")]
        [SerializeField] private Vector2 clearAndGone = new Vector2(12f, 170f);

        [Tooltip("At the thick end: the same, nearer.")]
        [SerializeField] private Vector2 thickClearAndGone = new Vector2(2f, 75f);

        //==================== LIGHT =====================
        [Header("Ambient Light")]
        [Tooltip("The flat ambient light in the chamber (the scene's ambient mode must be Flat; otherwise it is left alone).")]
        [SerializeField] private Color ambient = new Color(0.12f, 0.13f, 0.145f);

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private float blend;
        [ReadOnly, SerializeField] private float thickness;

        private bool recorded;
        private bool applied;
        private bool sceneFog;
        private FogMode sceneMode;
        private Color sceneFogColor;
        private float sceneStart;
        private float sceneEnd;
        private float sceneDensity;
        private Color sceneAmbient;

        /// <summary>How much of the chamber's air is in place now, 0 to 1.</summary>
        public float Blend => blend;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
                player = controller != null ? controller.transform : null;
            }
        }

        private void OnEnable()
        {
            sceneFog = RenderSettings.fog;
            sceneMode = RenderSettings.fogMode;
            sceneFogColor = RenderSettings.fogColor;
            sceneStart = RenderSettings.fogStartDistance;
            sceneEnd = RenderSettings.fogEndDistance;
            sceneDensity = RenderSettings.fogDensity;
            sceneAmbient = RenderSettings.ambientLight;
            recorded = true;
        }

        private void OnDisable()
        {
            Restore();
            recorded = false;
        }

        private void LateUpdate()
        {
            if (player == null || !recorded)
            {
                return;
            }

            float x = player.position.x;
            blend = Ramp(x, blendInFromX, blendInToX) * (1f - Ramp(x, blendOutFromX, blendOutToX));
            thickness = Ramp(x, thickenFromX, thickenToX);
            if (blend <= 0f)
            {
                Restore();
                return;
            }

            Camera view = Camera.main;
            float distance = view != null ? Mathf.Abs(view.transform.position.z - playLineZ) : 24f;
            Vector2 target = Vector2.Lerp(clearAndGone, thickClearAndGone, thickness);
            float start = distance + target.x;
            float end = distance + Mathf.Max(target.y, target.x + 1f);

            // From no fog (or the scene's own) to the chamber's.
            float fromStart = sceneFog ? sceneStart : FarAway;
            float fromEnd = sceneFog ? sceneEnd : FarAway + 1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.Lerp(sceneFog ? sceneFogColor : fogColor, fogColor, blend);
            RenderSettings.fogStartDistance = Mathf.Lerp(fromStart, start, blend);
            RenderSettings.fogEndDistance = Mathf.Lerp(fromEnd, end, blend);
            if (RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Flat)
            {
                RenderSettings.ambientLight = Color.Lerp(sceneAmbient, ambient, blend);
            }

            applied = true;
        }

        private void Restore()
        {
            if (!applied)
            {
                return;
            }

            RenderSettings.fog = sceneFog;
            RenderSettings.fogMode = sceneMode;
            RenderSettings.fogColor = sceneFogColor;
            RenderSettings.fogStartDistance = sceneStart;
            RenderSettings.fogEndDistance = sceneEnd;
            RenderSettings.fogDensity = sceneDensity;
            RenderSettings.ambientLight = sceneAmbient;
            applied = false;
        }

        private static float Ramp(float x, float from, float to)
        {
            if (Mathf.Approximately(from, to))
            {
                return x >= to ? 1f : 0f;
            }

            return Mathf.Clamp01((x - from) / (to - from));
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            float y = transform.position.y;
            Gizmos.color = new Color(0.55f, 0.6f, 0.65f, 0.8f);
            Gizmos.DrawLine(new Vector3(blendInFromX, y, 0f), new Vector3(blendInToX, y + 6f, 0f));
            Gizmos.DrawLine(new Vector3(blendInToX, y + 6f, 0f), new Vector3(blendOutFromX, y + 6f, 0f));
            Gizmos.DrawLine(new Vector3(blendOutFromX, y + 6f, 0f), new Vector3(blendOutToX, y, 0f));
            Gizmos.DrawLine(new Vector3(thickenFromX, y + 6f, 0f), new Vector3(thickenToX, y + 9f, 0f));
        }
    }
}
