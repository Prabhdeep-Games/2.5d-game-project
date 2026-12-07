using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Fire burning along the bottom of a pit: flame sheets standing at three depths, loose tongues of flame, embers,
    /// smoke, a heat shimmer and a warm light that flickers on the pit walls. It only shows the danger; the pit's own
    /// TraversalHazard fails the player, so nothing here has a collider. Nothing is heard: add a sound later if one
    /// is supplied. Game time, so it holds still while the game is paused.
    ///
    /// Put it on the FX Pit Fire prefab, placed at the middle of the pit floor, and set Width and Depth to the pit's.
    /// The parts are fitted to that size in the Editor and again on Awake.
    /// </summary>
    public sealed class PitFire : MonoBehaviour
    {
        //==================== SIZE =====================
        [Header("Size")]
        [Tooltip("Width of the pit along X, wall to wall.")]
        [SerializeField, Min(0.5f)] private float width = 4f;

        [Tooltip("Depth of the pit along Z, front to back.")]
        [SerializeField, Min(0.5f)] private float depth = 4f;

        [Tooltip("How tall the flame sheets stand above the pit floor. The tallest tongues reach about this high.")]
        [SerializeField, Min(0.3f)] private float flameHeight = 4f;

        //==================== PARTS =====================
        [Header("Parts")]
        [Tooltip("Quads with the Fire material, standing across the pit at different depths.")]
        [SerializeField] private Transform[] flameSheets = new Transform[0];

        [Tooltip("Where each sheet stands, as a share of the depth: -0.5 is the front of the pit, 0.5 the back.")]
        [SerializeField] private float[] sheetDepths = { -0.32f, 0f, 0.3f };

        [Tooltip("Particle systems spread along the pit (tongues, embers, smoke). Their box shapes are fitted to the pit.")]
        [SerializeField] private ParticleSystem[] spreadAlongPit = new ParticleSystem[0];

        [Tooltip("For each of those, particles a second per metre of pit width, so a wide pit burns as densely as a narrow one.")]
        [SerializeField] private float[] perMetre = new float[0];

        [Tooltip("Quad with the Heat Haze material, over the flames.")]
        [SerializeField] private Transform heatHaze;

        //==================== LIGHT =====================
        [Header("Light")]
        [SerializeField] private Light fireLight;

        [Tooltip("The light's strength at rest.")]
        [SerializeField, Min(0f)] private float lightIntensity = 8f;

        [Tooltip("How far the strength wanders either way, as a share of it.")]
        [SerializeField, Range(0f, 0.9f)] private float flicker = 0.35f;

        [Tooltip("How quickly it wanders. Fire flickers several times a second, never as a strobe.")]
        [SerializeField, Min(0.1f)] private float flickerSpeed = 6f;

        [Tooltip("How far the light drifts about, in metres, as the flames sway.")]
        [SerializeField, Min(0f)] private float lightSway = 0.25f;

        [Header("Debug")]
        [ReadOnly, SerializeField] private float lightNow;

        private Vector3 lightHome;
        private float noiseSeed;

        public float Width => width;

        public float Depth => depth;

        public float FlameHeight => flameHeight;

        public Light FireLight => fireLight;

        /// <summary>The light's strength this frame.</summary>
        public float LightNow => lightNow;

        /// <summary>Sizes the fire to a pit: Width along X, Depth along Z.</summary>
        public void FitTo(float pitWidth, float pitDepth)
        {
            width = Mathf.Max(0.5f, pitWidth);
            depth = Mathf.Max(0.5f, pitDepth);
            Fit();
        }

        private void Awake()
        {
            Fit();
            noiseSeed = Mathf.Abs(transform.position.x * 3.17f + transform.position.y * 1.3f) % 100f;
        }

        private void OnValidate()
        {
            Fit();
        }

        /// <summary>Places and sizes every part for the current Width, Depth and Flame Height.</summary>
        public void Fit()
        {
            float across = Mathf.Max(0.3f, width - 0.15f);
            for (int i = 0; i < flameSheets.Length; i++)
            {
                Transform sheet = flameSheets[i];
                if (sheet == null)
                {
                    continue;
                }

                float share = i < sheetDepths.Length ? sheetDepths[i] : 0f;

                // The back sheets are a touch taller, so the fire seems to rise towards the back wall.
                float height = flameHeight * (1f + share * 0.25f);
                sheet.localPosition = new Vector3(0f, height * 0.5f, share * depth);
                sheet.localRotation = Quaternion.identity;
                sheet.localScale = new Vector3(across, height, 1f);
            }

            for (int i = 0; i < spreadAlongPit.Length; i++)
            {
                ParticleSystem system = spreadAlongPit[i];
                if (system == null)
                {
                    continue;
                }

                ParticleSystem.ShapeModule shape = system.shape;
                Vector3 scale = shape.scale;
                shape.scale = new Vector3(Mathf.Max(0.2f, width - 0.5f), scale.y, Mathf.Max(0.2f, depth * 0.7f));
                if (i < perMetre.Length && perMetre[i] > 0f)
                {
                    ParticleSystem.EmissionModule emission = system.emission;
                    emission.rateOverTime = perMetre[i] * width;
                }
            }

            if (heatHaze != null)
            {
                float hazeHeight = flameHeight + 2.4f;
                heatHaze.localPosition = new Vector3(0f, flameHeight * 0.45f + hazeHeight * 0.5f, -depth * 0.5f + 0.05f);
                heatHaze.localRotation = Quaternion.identity;
                heatHaze.localScale = new Vector3(across + 0.6f, hazeHeight, 1f);
            }

            if (fireLight != null)
            {
                fireLight.range = Mathf.Max(width, depth) + 4f;
                lightHome = new Vector3(0f, flameHeight * 0.55f, -depth * 0.15f);
                fireLight.transform.localPosition = lightHome;
            }
        }

        private void Update()
        {
            if (fireLight == null)
            {
                return;
            }

            float t = Time.time;
            float slow = Mathf.PerlinNoise(noiseSeed, t * flickerSpeed * 0.23f) - 0.5f;
            float fast = Mathf.PerlinNoise(noiseSeed + 11.3f, t * flickerSpeed) - 0.5f;
            lightNow = lightIntensity * (1f + flicker * (slow * 1.4f + fast * 0.9f));
            fireLight.intensity = lightNow;

            float swayX = Mathf.PerlinNoise(noiseSeed + 5.1f, t * flickerSpeed * 0.31f) - 0.5f;
            float swayY = Mathf.PerlinNoise(noiseSeed + 8.7f, t * flickerSpeed * 0.27f) - 0.5f;
            fireLight.transform.localPosition = lightHome + new Vector3(swayX * width * 0.5f, swayY, 0f) * lightSway * 2f;
        }
    }
}
