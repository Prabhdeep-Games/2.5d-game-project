using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A short circuit: irregular bursts of sparks, each with a brief jagged arc and a flash of light, then a pause.
    /// White-hot sparks cooling to amber (never cyan, which belongs to the swap). Nothing is heard: add a sound later if
    /// one is supplied. Game time, so it holds still while the game is paused and slows with slow motion.
    ///
    /// Put it on the FX Electric Sparks prefab (sparks particle system, Arc line, Spark Light), placed where the damage
    /// is, its Z axis (the sparks' cone) pointing the way they should fly.
    /// </summary>
    public sealed class ElectricSparks : MonoBehaviour
    {
        //==================== SPARKS =====================
        [Header("Sparks")]
        [Tooltip("The sparks. Its own emission stays at zero; each burst emits a handful.")]
        [SerializeField] private ParticleSystem sparks;

        [Tooltip("How many sparks a burst throws (smallest, largest).")]
        [SerializeField] private Vector2Int burstSize = new Vector2Int(6, 18);

        [Tooltip("Seconds between bursts (shortest, longest). Irregular, like a failing contact.")]
        [SerializeField] private Vector2 pauseSeconds = new Vector2(0.25f, 1.8f);

        [Tooltip("Chance that a burst is followed at once by a second one, a stutter.")]
        [SerializeField, Range(0f, 1f)] private float stutterChance = 0.35f;

        //==================== ARC =====================
        [Header("Arc")]
        [Tooltip("A jagged line shown for a moment with each burst. Empty: no arc.")]
        [SerializeField] private LineRenderer arc;

        [Tooltip("Where the arc jumps to. Empty: a random point within Arc Reach.")]
        [SerializeField] private Transform arcEnd;

        [SerializeField, Min(0.01f)] private float arcReach = 0.22f;

        [SerializeField, Range(3, 16)] private int arcPoints = 7;

        [Tooltip("How far each point of the arc strays from the straight line.")]
        [SerializeField, Min(0f)] private float arcJitter = 0.035f;

        [Tooltip("Seconds the arc is shown (shortest, longest).")]
        [SerializeField] private Vector2 arcSeconds = new Vector2(0.04f, 0.12f);

        //==================== LIGHT =====================
        [Header("Light")]
        [Tooltip("Flashes with each burst and dies away. Empty: no light.")]
        [SerializeField] private Light flashLight;

        [SerializeField, Min(0f)] private float flashIntensity = 6f;

        [Tooltip("Seconds the flash takes to die away.")]
        [SerializeField, Min(0.01f)] private float flashSeconds = 0.14f;

        //==================== PLAY =====================
        [Header("Play")]
        [SerializeField] private bool playOnEnable = true;

        [Tooltip("0 picks a new pattern each time; any other number repeats the same pattern.")]
        [SerializeField] private int seed;

        [Header("Debug")]
        [ReadOnly, SerializeField] private int bursts;

        private System.Random random;
        private float nextBurst;
        private float arcUntil;
        private float nextJitter;
        private float flash;
        private bool playing;

        /// <summary>Bursts so far.</summary>
        public int Bursts => bursts;

        public bool Playing => playing;

        /// <summary>The light's strength now (0 between flashes).</summary>
        public float Flash => flashLight != null ? flashLight.intensity : 0f;

        private void OnEnable()
        {
            random = seed != 0 ? new System.Random(seed) : new System.Random(System.Guid.NewGuid().GetHashCode());
            if (arc != null)
            {
                arc.positionCount = 0;
                arc.useWorldSpace = true;
            }

            if (flashLight != null)
            {
                flashLight.intensity = 0f;
            }

            if (playOnEnable)
            {
                Play();
            }
        }

        private void OnDisable()
        {
            playing = false;
            if (arc != null)
            {
                arc.positionCount = 0;
            }

            if (flashLight != null)
            {
                flashLight.intensity = 0f;
            }
        }

        public void Play()
        {
            playing = true;
            nextBurst = Time.time + Range(0.1f, pauseSeconds.y * 0.5f);
        }

        public void Stop()
        {
            playing = false;
        }

        /// <summary>One burst now: sparks, an arc and a flash.</summary>
        public void Burst()
        {
            bursts++;
            if (sparks != null)
            {
                sparks.Emit(random.Next(burstSize.x, burstSize.y + 1));
            }

            flash = Range(0.6f, 1f) * flashIntensity;
            if (arc != null)
            {
                arcUntil = Time.time + Range(arcSeconds.x, arcSeconds.y);
                DrawArc();
            }
        }

        private void Update()
        {
            if (playing && Time.time >= nextBurst)
            {
                Burst();
                bool stutter = random.NextDouble() < stutterChance;
                nextBurst = Time.time + (stutter ? Range(0.05f, 0.12f) : Range(pauseSeconds.x, pauseSeconds.y));
            }

            if (arc != null)
            {
                if (Time.time < arcUntil)
                {
                    if (Time.time >= nextJitter)
                    {
                        DrawArc();
                    }
                }
                else if (arc.positionCount > 0)
                {
                    arc.positionCount = 0;
                }
            }

            if (flashLight != null)
            {
                flashLight.intensity = flash;
                flash *= Mathf.Exp(-Time.deltaTime * 4.6f / flashSeconds);
                if (flash < 0.01f)
                {
                    flash = 0f;
                }
            }
        }

        private void DrawArc()
        {
            nextJitter = Time.time + 0.03f;
            Vector3 from = transform.position;
            Vector3 to = arcEnd != null ? arcEnd.position : from + RandomDirection() * arcReach;
            Vector3 along = to - from;
            Vector3 side = Vector3.Cross(along, Vector3.up);
            if (side.sqrMagnitude < 1e-6f)
            {
                side = Vector3.right;
            }

            side.Normalize();
            Vector3 up = Vector3.Cross(side, along).normalized;
            arc.positionCount = arcPoints;
            for (int i = 0; i < arcPoints; i++)
            {
                float t = i / (float)(arcPoints - 1);
                float stray = (i == 0 || i == arcPoints - 1) ? 0f : arcJitter;
                Vector3 offset = side * Range(-stray, stray) + up * Range(-stray, stray);
                arc.SetPosition(i, from + along * t + offset);
            }
        }

        private Vector3 RandomDirection()
        {
            // Mostly the way the sparks fly (Z), spread sideways.
            Vector3 local = new Vector3(Range(-0.8f, 0.8f), Range(-0.8f, 0.8f), Range(0.3f, 1f));
            return transform.TransformDirection(local).normalized;
        }

        private float Range(float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }
    }
}
