using System.Collections;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A restrained flicker for one light: it holds its normal brightness, and every few seconds dips briefly and unevenly,
    /// a few quick steps down and back, as a tired fixture does. It never goes fully dark for long and never changes colour,
    /// so it adds unease without becoming a strobe. Only the intensity of this one light changes, so it costs nothing to run.
    ///
    /// Put it on the Light. The light's intensity in the scene is the normal brightness. An optional Panel (the fixture's
    /// glowing face) dims with it, so the fixture itself is seen to fail.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public sealed class LightFlicker : MonoBehaviour
    {
        [Tooltip("Shortest wait between two flickers, in seconds.")]
        [SerializeField, Min(0.2f)] private float minimumGap = 4f;

        [Tooltip("Longest wait between two flickers, in seconds.")]
        [SerializeField, Min(0.2f)] private float maximumGap = 10f;

        [Tooltip("How many quick dips one flicker has, at most. Each flicker picks between 2 and this.")]
        [SerializeField, Range(2, 8)] private int maximumSteps = 5;

        [Tooltip("How dark a dip gets, as a share of the normal brightness. Each dip picks a value between these two.")]
        [SerializeField] private Vector2 dipRange = new Vector2(0.35f, 0.7f);

        [Tooltip("Seconds each dip lasts, at most.")]
        [SerializeField, Min(0.01f)] private float stepSeconds = 0.06f;

        [Tooltip("Optional: the fixture's glowing panel; its emission dims with the light.")]
        [SerializeField] private Renderer panel;

        [Tooltip("Random seed, so lights next to each other do not flicker together. 0 picks one from the object's position.")]
        [SerializeField] private int seed;

        [ReadOnly, SerializeField] private int flickers;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        private Light target;
        private float normal;
        private Color panelEmission;
        private MaterialPropertyBlock block;
        private System.Random random;

        /// <summary>How many flickers this light has played, for tests.</summary>
        public int Flickers => flickers;

        private void Awake()
        {
            target = GetComponent<Light>();
            normal = target.intensity;
            if (panel != null && panel.sharedMaterial != null && panel.sharedMaterial.HasProperty(EmissionId))
            {
                block = new MaterialPropertyBlock();
                panelEmission = panel.sharedMaterial.GetColor(EmissionId);
            }
            int s = seed != 0 ? seed : Mathf.RoundToInt(transform.position.x * 31f + transform.position.y * 17f + transform.position.z * 7f);
            random = new System.Random(s);
        }

        private void OnEnable()
        {
            StartCoroutine(Run());
        }

        private void OnDisable()
        {
            // Never left dim when its room is switched off.
            if (target != null)
            {
                SetLevel(1f);
            }
        }

        private IEnumerator Run()
        {
            while (true)
            {
                yield return new WaitForSeconds(Range(minimumGap, Mathf.Max(minimumGap, maximumGap)));
                int steps = random.Next(2, maximumSteps + 1);
                for (int i = 0; i < steps; i++)
                {
                    SetLevel(Range(dipRange.x, dipRange.y));
                    yield return new WaitForSeconds(Range(stepSeconds * 0.4f, stepSeconds));
                    SetLevel(1f);
                    yield return new WaitForSeconds(Range(stepSeconds * 0.3f, stepSeconds));
                }

                flickers++;
            }
        }

        private void SetLevel(float level)
        {
            target.intensity = normal * level;
            if (block != null)
            {
                panel.GetPropertyBlock(block);
                block.SetColor(EmissionId, panelEmission * level);
                panel.SetPropertyBlock(block);
            }
        }

        private float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
    }
}
