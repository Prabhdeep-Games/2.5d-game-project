using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TheSpaceBetween
{
    /// <summary>
    /// One ghost of the Field of Faces: a pale, smoky figure that rises out of the plates where the protagonist stepped
    /// or landed, hangs for a moment and fades. It is only seen. It has no collider (any found under it is removed when it
    /// is made), never moves towards the player and cannot be touched, so it can never chase, hurt or block anyone.
    /// Face Field Ghosts keeps a fixed number of these and reuses them.
    ///
    /// Ready for a wavy look. Every renderer under the ghost gets these values each frame through a MaterialPropertyBlock,
    /// so a shader can read them without any change here:
    ///   _GhostFade  0 to 1, how visible the ghost is now (also multiplied into _BaseColor's alpha)
    ///   _GhostAge   seconds since it began to rise
    ///   _GhostLife  0 to 1 through the whole appearance
    ///   _GhostSeed  a number from 0 to 1, different for each appearance, to offset the waves
    /// To use your own ghost, put this component on your model's root (or swap Body's material) and set it as the prefab in
    /// Face Field Ghosts. The motion below is only the placeholder's rise; it can be turned down if your effect moves the
    /// figure itself.
    /// </summary>
    public sealed class FaceGhost : MonoBehaviour
    {
        private static readonly int FadeId = Shader.PropertyToID("_GhostFade");
        private static readonly int AgeId = Shader.PropertyToID("_GhostAge");
        private static readonly int LifeId = Shader.PropertyToID("_GhostLife");
        private static readonly int SeedId = Shader.PropertyToID("_GhostSeed");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        //==================== FIGURE =====================
        [Header("Figure")]
        [Tooltip("The renderers of the figure. Empty means every renderer under this object.")]
        [SerializeField] private Renderer[] bodies = new Renderer[0];

        [Tooltip("Smoke that drifts off the figure while it shows. Optional.")]
        [SerializeField] private ParticleSystem[] smoke = new ParticleSystem[0];

        //==================== MOTION =====================
        [Header("Motion")]
        [Tooltip("How far below the plates the figure starts, in units (times the ghost's size).")]
        [SerializeField, Min(0f)] private float startDepth = 1.1f;

        [Tooltip("How far it rises, in units (times the ghost's size).")]
        [SerializeField, Min(0f)] private float riseHeight = 1.5f;

        [Tooltip("Seconds to rise out of the plates.")]
        [SerializeField, Min(0.1f)] private float riseSeconds = 1.6f;

        [Tooltip("Seconds it hangs at the top.")]
        [SerializeField, Min(0f)] private float holdSeconds = 1.1f;

        [Tooltip("Seconds to fade away. It keeps drifting up while it fades.")]
        [SerializeField, Min(0.1f)] private float fadeSeconds = 1.5f;

        [Tooltip("How much taller the figure stretches while it rises, as a fraction of its size.")]
        [SerializeField, Range(0f, 0.5f)] private float stretch = 0.12f;

        [Tooltip("A slow sideways sway, in units.")]
        [SerializeField, Min(0f)] private float sway = 0.08f;

        //==================== LOOK =====================
        [Header("Look")]
        [Tooltip("The most opaque the placeholder gets, as alpha of its material's Base Color.")]
        [SerializeField, Range(0f, 1f)] private float maxAlpha = 1f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private bool showing;
        [ReadOnly, SerializeField] private float age;

        private MaterialPropertyBlock block;
        private Color[] baseColors = new Color[0];
        private Vector3 origin;
        private Quaternion facing;
        private float size = 1f;
        private float seed01;

        public bool IsShowing => showing;

        /// <summary>How visible it is now, 0 to 1.</summary>
        public float Fade { get; private set; }

        /// <summary>Seconds a whole appearance lasts.</summary>
        public float Duration => riseSeconds + holdSeconds + fadeSeconds;

        /// <summary>Raised when an appearance ends and the ghost is free again.</summary>
        public event Action<FaceGhost> Finished;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            // Only ever seen: nothing under a ghost may collide or be pushed.
            foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            {
                Destroy(collider);
            }

            foreach (Rigidbody body in GetComponentsInChildren<Rigidbody>(true))
            {
                Destroy(body);
            }

            if (bodies == null || bodies.Length == 0)
            {
                var all = new System.Collections.Generic.List<Renderer>();
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is ParticleSystemRenderer))
                    {
                        all.Add(r);
                    }
                }

                bodies = all.ToArray();
            }

            baseColors = new Color[bodies.Length];
            for (int i = 0; i < bodies.Length; i++)
            {
                bodies[i].shadowCastingMode = ShadowCastingMode.Off;
                Material material = bodies[i].sharedMaterial;
                baseColors[i] = material != null && material.HasProperty(BaseColorId) ? material.GetColor(BaseColorId) : Color.white;
            }

            block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            if (!showing)
            {
                return;
            }

            age += Time.deltaTime;
            float rise = Mathf.Clamp01(age / riseSeconds);
            float eased = 1f - (1f - rise) * (1f - rise);
            float afterHold = age - riseSeconds - holdSeconds;
            float fadeOut = Mathf.Clamp01(afterHold / fadeSeconds);
            Fade = Mathf.Clamp01(rise / 0.45f) * (1f - fadeOut);
            float drift = Mathf.Max(0f, afterHold) * 0.35f;

            float y = (-startDepth + riseHeight * eased) * size + drift * size;
            float side = Mathf.Sin((age + seed01 * 10f) * 1.3f) * sway * size;
            transform.SetPositionAndRotation(origin + new Vector3(side, y, 0f), facing);
            float tall = 1f + stretch * Mathf.Sin(rise * Mathf.PI * 0.5f) + fadeOut * stretch * 0.5f;
            transform.localScale = new Vector3(size * (1f - (tall - 1f) * 0.35f), size * tall, size);

            Apply();
            if (age >= Duration)
            {
                Hide();
            }
            else if (afterHold >= 0f)
            {
                SetSmoke(false);
            }
        }

        //==================== CONTROL =====================
        /// <summary>Starts an appearance: rising out of the plates at a point, at a size.</summary>
        public void Show(Vector3 at, Quaternion turnedTo, float scale, float randomSeed01)
        {
            origin = at;
            facing = turnedTo;
            size = Mathf.Max(0.05f, scale);
            seed01 = randomSeed01;
            age = 0f;
            Fade = 0f;
            showing = true;
            gameObject.SetActive(true);
            transform.SetPositionAndRotation(origin + Vector3.up * (-startDepth * size), facing);
            transform.localScale = Vector3.one * size;
            Apply();
            SetSmoke(true);
        }

        /// <summary>Ends the appearance at once and frees the ghost.</summary>
        public void Hide()
        {
            bool was = showing;
            showing = false;
            Fade = 0f;
            SetSmoke(false);
            foreach (ParticleSystem system in smoke)
            {
                if (system != null)
                {
                    system.Clear(true);
                }
            }

            gameObject.SetActive(false);
            if (was)
            {
                Finished?.Invoke(this);
            }
        }

        private void Apply()
        {
            float life = Mathf.Clamp01(age / Duration);
            for (int i = 0; i < bodies.Length; i++)
            {
                Renderer body = bodies[i];
                if (body == null)
                {
                    continue;
                }

                body.GetPropertyBlock(block);
                block.SetFloat(FadeId, Fade);
                block.SetFloat(AgeId, age);
                block.SetFloat(LifeId, life);
                block.SetFloat(SeedId, seed01);
                Color color = baseColors[i];
                color.a *= Fade * maxAlpha;
                block.SetColor(BaseColorId, color);
                body.SetPropertyBlock(block);
            }
        }

        private void SetSmoke(bool on)
        {
            foreach (ParticleSystem system in smoke)
            {
                if (system == null)
                {
                    continue;
                }

                if (on)
                {
                    system.Play(true);
                }
                else if (system.isEmitting)
                {
                    system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }
    }
}
