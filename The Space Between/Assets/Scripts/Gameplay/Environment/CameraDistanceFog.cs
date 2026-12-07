using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Keeps the scene's linear fog measured from the play line rather than from the camera, so a camera zone that pulls
    /// the view far back (a monumental hall) does not push the whole room into the fog. The fog set by the Procedural
    /// Room Generator is tuned for the usual camera distance; when the camera is further out, the fog starts that much
    /// further out too and its depth grows in proportion, so near things stay clear and the far wall still fades.
    ///
    /// Opt-in, one per scene (on the level's profile object). Linear fog only; it puts the scene's own values back when
    /// it is switched off.
    /// </summary>
    public sealed class CameraDistanceFog : MonoBehaviour
    {
        [Tooltip("The camera distance from the play line that the scene's fog was set up for.")]
        [SerializeField, Min(1f)] private float baseDistance = 24f;

        [Tooltip("Depth (z) of the play line.")]
        [SerializeField] private float playLineZ;

        private float baseStart;
        private float baseEnd;
        private bool recorded;

        /// <summary>How far the fog has been pushed back now, in world units.</summary>
        public float Offset { get; private set; }

        private void OnEnable()
        {
            baseStart = RenderSettings.fogStartDistance;
            baseEnd = RenderSettings.fogEndDistance;
            recorded = true;
        }

        private void OnDisable()
        {
            if (recorded)
            {
                RenderSettings.fogStartDistance = baseStart;
                RenderSettings.fogEndDistance = baseEnd;
                recorded = false;
            }
        }

        private void LateUpdate()
        {
            Camera view = Camera.main;
            if (view == null || RenderSettings.fogMode != FogMode.Linear)
            {
                return;
            }

            float distance = Mathf.Abs(view.transform.position.z - playLineZ);
            Offset = Mathf.Max(0f, distance - baseDistance);
            float scale = Mathf.Max(1f, distance / baseDistance);
            RenderSettings.fogStartDistance = baseStart + Offset;
            RenderSettings.fogEndDistance = baseStart + Offset + (baseEnd - baseStart) * scale;
        }
    }
}
