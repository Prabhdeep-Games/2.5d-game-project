using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace TheSpaceBetween
{
    /// <summary>
    /// Pale skulls that rise from the plates of the Field of Faces as the protagonist walks or runs across them. The first
    /// footstep on the field, and then every Steps Per Wave footsteps, raises a short row of small skulls just off the floor
    /// beside the feet: the ones nearest the feet in the same frame as the step, the others one after another, in a wave.
    /// Each skull's height follows one sine line laid along the floor (Wave Height, Wave Length), so the rows of successive
    /// steps join into one wavy line across the field. They drift up a little, sway and fade. Jumps and landings raise no
    /// skulls. The wave is only where the skulls are placed and how they move: there is no distortion shader.
    ///
    /// Waved is raised in the same moment, and the field's screams answer it (Field Of Faces Audio), so a face is never
    /// seen without its scream.
    ///
    /// While the player is on the field it also keeps the player's own jump and landing dust (Quiet On Field) from
    /// showing, by turning off those particle systems' renderers, and turns them on again, cleared, when the player
    /// leaves. Nothing on the player is changed for good, and their other effects (wall-run sparks, slide drag) are left
    /// alone.
    ///
    /// The skulls are one particle system that emits a set number per wave, so they can never grow past its Max
    /// Particles. A reset of a room in Reset With clears them and starts counting steps again. The look is in the
    /// particle system and its material; this only says when and where. It runs on game time.
    /// </summary>
    public sealed class FaceFieldSkulls : MonoBehaviour
    {
        //==================== HEARING =====================
        [Header("Hearing")]
        [Tooltip("Hears the steps on the field and where the player is.")]
        [SerializeField] private FaceFieldSteps steps;

        //==================== SKULLS =====================
        [Header("Skulls")]
        [Tooltip("The skulls. World space; it emits only when told to.")]
        [FormerlySerializedAs("stepPuff")]
        [SerializeField] private ParticleSystem skulls;

        [Tooltip("The first footstep on the field raises a wave of skulls, and after it every this many footsteps another: 3 is every third step. Running steps count too. The step screams come with the waves.")]
        [FormerlySerializedAs("stepsPerPuff")]
        [SerializeField, Range(1, 8)] private int stepsPerWave = 2;

        [Tooltip("How many skulls one wave has, from the least to the most.")]
        [SerializeField] private Vector2Int skullsPerWave = new Vector2Int(4, 5);

        [Tooltip("Distance between the skulls of a row, along X, in units.")]
        [SerializeField, Min(0.1f)] private float spacing = 0.45f;

        [Tooltip("Seconds between one skull of a row and the next, so the row ripples out from the feet.")]
        [SerializeField, Min(0f)] private float ripple = 0.07f;

        [Tooltip("How far the wave line goes up and down, in units.")]
        [SerializeField, Min(0f)] private float waveHeight = 0.2f;

        [Tooltip("Length of one whole wave along the floor (X), in units.")]
        [SerializeField, Min(0.2f)] private float waveLength = 1.8f;

        [Tooltip("How far above the ground the lowest point of the wave is, in units.")]
        [SerializeField, Min(0f)] private float lift = 0.15f;

        [Tooltip("How far behind the feet the row is, in units of depth (Z), so the skulls rise beside the protagonist rather than in front.")]
        [SerializeField] private float depthOffset = 0.35f;

        [Tooltip("How fast a skull drifts up, in units per second: the least and the most.")]
        [SerializeField] private Vector2 riseSpeed = new Vector2(0.1f, 0.25f);

        //==================== QUIET ON FIELD =====================
        [Header("Quiet On Field")]
        [Tooltip("The player's own jump and landing dust. Hidden while the player is on the field, shown again (cleared) when they leave.")]
        [SerializeField] private List<ParticleSystem> quietOnField = new List<ParticleSystem>();

        //==================== RESET =====================
        [Header("Reset")]
        [Tooltip("A reset of any of these rooms clears the skulls and starts counting steps again.")]
        [SerializeField] private List<RoomReset> resetWith = new List<RoomReset>();

        [Tooltip("The same seed gives the same counts.")]
        [SerializeField] private int seed = 23;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private int stepsCounted;
        [ReadOnly, SerializeField] private int waves;
        [ReadOnly, SerializeField] private int lastWaveSkulls;
        [ReadOnly, SerializeField] private bool playerDustQuiet;

        private readonly struct Pending
        {
            public readonly Vector3 At;
            public readonly float Rise;
            public readonly float Due;

            public Pending(Vector3 at, float rise, float due)
            {
                At = at;
                Rise = rise;
                Due = due;
            }
        }

        private readonly List<Pending> pending = new List<Pending>();
        private System.Random random;

        /// <summary>A wave of skulls started here (the feet), in this moment: its first skulls are already out.</summary>
        public event Action<Vector3> Waved;

        /// <summary>Footsteps on the field since the start or the last reset.</summary>
        public int StepsCounted => stepsCounted;

        public int Waves => waves;

        public int StepsPerWave => stepsPerWave;

        /// <summary>How many skulls the last wave had.</summary>
        public int LastWaveSkulls => lastWaveSkulls;

        /// <summary>Skulls of the last wave not yet out.</summary>
        public int PendingSkulls => pending.Count;

        public ParticleSystem Skulls => skulls;

        public bool PlayerDustQuiet => playerDustQuiet;

        public IReadOnlyList<ParticleSystem> QuietOnField => quietOnField;

        /// <summary>Height of the wave line above the ground at this X, in units.</summary>
        public float WaveAt(float x) => lift + waveHeight * (0.5f + 0.5f * Mathf.Sin(x / waveLength * Mathf.PI * 2f));

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            random = new System.Random(seed);
        }

        private void OnEnable()
        {
            if (steps != null)
            {
                steps.Stepped += OnStepped;
            }

            foreach (RoomReset room in resetWith)
            {
                if (room != null)
                {
                    room.WasReset += ResetSkulls;
                }
            }
        }

        private void OnDisable()
        {
            if (steps != null)
            {
                steps.Stepped -= OnStepped;
            }

            foreach (RoomReset room in resetWith)
            {
                if (room != null)
                {
                    room.WasReset -= ResetSkulls;
                }
            }

            pending.Clear();
            SetPlayerDustQuiet(false);
        }

        private void Update()
        {
            Transform player = steps != null ? steps.Player : null;
            bool onField = player != null && steps.Covers(player.position);
            if (onField != playerDustQuiet)
            {
                SetPlayerDustQuiet(onField);
            }

            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].Due > Time.time)
                {
                    continue;
                }

                EmitSkull(pending[i]);
                pending.RemoveAt(i);
                i--;
            }
        }

        //==================== RESPONSES =====================
        private void OnStepped(FaceFieldSteps.Step step)
        {
            stepsCounted++;
            if (skulls == null || (stepsCounted - 1) % stepsPerWave != 0)
            {
                return;
            }

            int count = random.Next(skullsPerWave.x, Mathf.Max(skullsPerWave.x, skullsPerWave.y) + 1);
            float middle = (count - 1) * 0.5f;
            float nearest = middle - Mathf.Floor(middle);
            Vector3 feet = step.Point;
            for (int i = 0; i < count; i++)
            {
                float x = feet.x + (i - middle) * spacing;
                var at = new Vector3(x, feet.y + WaveAt(x), feet.z + depthOffset);
                float rise = Mathf.Lerp(riseSpeed.x, riseSpeed.y, (float)random.NextDouble());
                // Out from the middle of the row to its ends, so the wave spreads from the feet. The nearest come at once.
                float delay = (Mathf.Abs(i - middle) - nearest) * ripple;
                var skull = new Pending(at, rise, Time.time + delay);
                if (delay <= 0f)
                {
                    EmitSkull(skull);
                }
                else
                {
                    pending.Add(skull);
                }
            }

            waves++;
            lastWaveSkulls = count;
            Waved?.Invoke(feet);
        }

        /// <summary>Clears the skulls and starts counting steps again.</summary>
        public void ResetSkulls()
        {
            stepsCounted = 0;
            pending.Clear();
            if (skulls != null)
            {
                skulls.Clear(true);
            }
        }

        // The system simulates in world space, so each skull stays where it was let out.
        private void EmitSkull(Pending skull)
        {
            if (skulls == null)
            {
                return;
            }

            var emit = new ParticleSystem.EmitParams
            {
                position = skull.At,
                velocity = new Vector3(0f, skull.Rise, 0f),
                applyShapeToPosition = false
            };
            skulls.Emit(emit, 1);
        }

        private void SetPlayerDustQuiet(bool quiet)
        {
            playerDustQuiet = quiet;
            foreach (ParticleSystem system in quietOnField)
            {
                if (system == null)
                {
                    continue;
                }

                if (!quiet)
                {
                    system.Clear(true);
                }

                if (system.TryGetComponent(out ParticleSystemRenderer view))
                {
                    view.enabled = !quiet;
                }
            }
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            if (steps == null)
            {
                return;
            }

            // The wave line along the first stretch of the field, at the height of this object.
            Gizmos.color = new Color(0.9f, 0.9f, 0.95f, 0.8f);
            float y = transform.position.y;
            Vector3 last = Vector3.zero;
            for (int i = 0; i <= 80; i++)
            {
                float x = steps.FromX + i * 0.25f;
                var point = new Vector3(x, y + WaveAt(x), depthOffset);
                if (i > 0)
                {
                    Gizmos.DrawLine(last, point);
                }

                last = point;
            }
        }
    }
}
