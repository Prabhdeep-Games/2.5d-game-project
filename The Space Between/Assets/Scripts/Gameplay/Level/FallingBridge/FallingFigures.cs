using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Background storytelling for the Falling Bridge: now and then a dark figure is pushed out of one of the chutes in
    /// the far wall and falls into the chasm. Nothing here touches the player or the route; it only shows what the
    /// facility does with the people it no longer needs.
    ///
    /// Figures are copies of one switched-off Template (the Protagonist model in the shadow material, without the player's
    /// scripts), made when the level starts and reused. While the player is inside Active Area a figure drops every
    /// Interval seconds (give or take Variation), from a chute near the player so it is seen. The order and timing come
    /// from Seed, so every visit plays the same. Drop Near drops one at once from the chute nearest a point; the
    /// observation point calls it, so the view into the pit always shows a fall.
    ///
    /// A figure falls under its own gravity, tumbling slowly, playing the Fall animation, and is put away below Put Away
    /// Below. Sound slots may be left empty, in which case the figures are silent. It runs on game time.
    /// </summary>
    public sealed class FallingFigures : MonoBehaviour
    {
        private const float StartLift = 0.6f;            // A small upward push as a figure leaves the chute.
        private const float FallingVerticalSpeed = -15f;  // What the animator is told, so it stays in the fall.

        private static readonly int IsGroundedId = Animator.StringToHash("IsGrounded");
        private static readonly int VerticalSpeedId = Animator.StringToHash("VerticalSpeed");
        private static readonly int SpeedId = Animator.StringToHash("Speed");

        // One copy of the template, falling or waiting.
        private sealed class Figure
        {
            public GameObject body;
            public Animator animator;
            public AudioSource voice;
            public Vector3 velocity;
            public Vector3 tumbleAxis;
            public float tumbleSpeed;
        }

        //==================== FIGURES =====================
        [Header("Figures")]
        [Tooltip("The dark figure every falling one is copied from: the Protagonist model in the shadow material, without the player's scripts. Keep it switched off.")]
        [SerializeField] private Animator template;

        [Tooltip("How many figures can fall at once. The copies are made when the level starts.")]
        [SerializeField, Range(1, 12)] private int poolSize = 6;

        [Tooltip("Animator state the figures play while they fall.")]
        [SerializeField] private string fallState = "Fall";

        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private Transform player;

        //==================== CHUTES =====================
        [Header("Chutes")]
        [Tooltip("Where the figures drop from. Each one's forward (blue) axis points out of the wall, the way a figure is pushed.")]
        [SerializeField] private List<Transform> chutes = new List<Transform>();

        [Tooltip("Figures drop from chutes within this distance of the player along X, so they are seen. When there are none, from any chute.")]
        [SerializeField, Min(1f)] private float nearRange = 20f;

        //==================== TIMING =====================
        [Header("Timing")]
        [Tooltip("Figures drop only while the player is inside this box. Empty means always.")]
        [SerializeField] private BoxCollider activeArea;

        [Tooltip("Game seconds after the player enters the area before the first figure drops.")]
        [SerializeField, Min(0f)] private float firstDelay = 1.5f;

        [Tooltip("Average game seconds between drops.")]
        [SerializeField, Min(0.5f)] private float interval = 5f;

        [Tooltip("How much each interval may differ from the average, in seconds either way.")]
        [SerializeField, Min(0f)] private float variation = 2f;

        [Tooltip("Seed of the drop order and timing, so every visit plays the same.")]
        [SerializeField] private int seed = 7;

        //==================== MOTION =====================
        [Header("Motion")]
        [Tooltip("Gravity of a falling figure, in units per second squared.")]
        [SerializeField, Min(0f)] private float gravity = 9.81f;

        [Tooltip("How fast a figure is pushed out of its chute, in units per second.")]
        [SerializeField, Min(0f)] private float pushSpeed = 2.2f;

        [Tooltip("How fast a figure turns over as it falls, in degrees per second.")]
        [SerializeField, Min(0f)] private float tumbleSpeed = 40f;

        [Tooltip("A figure is put away once it falls below this height.")]
        [SerializeField] private float putAwayBelow = -32f;

        //==================== SOUND =====================
        [Header("Sound")]
        [Tooltip("Played from a figure as it drops. Empty: silent.")]
        [SerializeField] private AudioClip[] dropSounds = new AudioClip[0];

        [Tooltip("Played where a figure is put away, far below. Empty: silent.")]
        [SerializeField] private AudioClip[] endSounds = new AudioClip[0];

        [SerializeField, Range(0f, 1f)] private float volume = 0.7f;

        [Tooltip("Distance at which the figures' sounds have faded out.")]
        [SerializeField, Min(1f)] private float hearingDistance = 90f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Write each drop to the Console.")]
        [SerializeField] private bool logDrops;

        [ReadOnly, SerializeField] private int dropped;
        [ReadOnly, SerializeField] private int falling;
        [ReadOnly, SerializeField] private float nextDropIn;

        private readonly List<Figure> pool = new List<Figure>();
        private readonly List<int> candidates = new List<int>();
        private System.Random random;
        private AudioSource endVoice;
        private int fallStateHash;
        private int lastChute = -1;
        private bool wasInside;

        public int Dropped => dropped;

        public int Falling => falling;

        public int PoolSize => pool.Count;

        public IReadOnlyList<Transform> Chutes => chutes;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
                player = controller != null ? controller.transform : null;
            }

            random = new System.Random(seed);
            fallStateHash = Animator.StringToHash(fallState);
            BuildPool();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            bool inside = activeArea == null || (player != null && activeArea.bounds.Contains(player.position + Vector3.up * 0.5f));
            if (inside)
            {
                if (!wasInside)
                {
                    nextDropIn = firstDelay;
                }

                nextDropIn -= dt;
                if (nextDropIn <= 0f)
                {
                    DropFrom(PickChute());
                    nextDropIn = NextInterval();
                }
            }

            wasInside = inside;

            falling = 0;
            foreach (Figure figure in pool)
            {
                if (figure.body.activeSelf)
                {
                    Move(figure, dt);
                }
            }
        }

        //==================== DROPPING =====================
        /// <summary>Drops a figure at once from the chute nearest this point along X. The observation point calls it.</summary>
        public void DropNear(Transform near)
        {
            if (near == null)
            {
                return;
            }

            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < chutes.Count; i++)
            {
                if (chutes[i] == null)
                {
                    continue;
                }

                float distance = Mathf.Abs(chutes[i].position.x - near.position.x);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            DropFrom(best);
            nextDropIn = Mathf.Max(nextDropIn, interval * 0.5f);
        }

        /// <summary>Drops a figure from one chute, if a figure is free.</summary>
        public void DropFrom(int chuteIndex)
        {
            if (chuteIndex < 0 || chuteIndex >= chutes.Count || chutes[chuteIndex] == null)
            {
                return;
            }

            Figure figure = FreeFigure();
            if (figure == null)
            {
                return;
            }

            Transform chute = chutes[chuteIndex];
            lastChute = chuteIndex;
            float pitch = Range(-15f, 15f);
            float yaw = Range(0f, 360f);
            float roll = Range(-15f, 15f);
            figure.body.transform.SetPositionAndRotation(chute.position + chute.forward * 0.3f, Quaternion.Euler(pitch, yaw, roll));
            figure.velocity = chute.forward * pushSpeed * Range(0.85f, 1.15f) + Vector3.up * StartLift;
            figure.tumbleAxis = new Vector3(Range(-1f, 1f), Range(-0.3f, 0.3f), Range(-1f, 1f)).normalized;
            if (figure.tumbleAxis == Vector3.zero)
            {
                figure.tumbleAxis = Vector3.right;
            }

            figure.tumbleSpeed = tumbleSpeed * Range(0.7f, 1.3f);
            figure.body.SetActive(true);

            // Parameters return to their defaults when the animator is switched on, so the fall is set every time.
            figure.animator.applyRootMotion = false;
            figure.animator.speed = Range(0.85f, 1.15f);
            figure.animator.SetBool(IsGroundedId, false);
            figure.animator.SetFloat(VerticalSpeedId, FallingVerticalSpeed);
            figure.animator.SetFloat(SpeedId, 0f);
            figure.animator.Play(fallStateHash, 0, Range(0f, 1f));

            AudioClip clip = Pick(dropSounds);
            if (clip != null && figure.voice != null)
            {
                figure.voice.PlayOneShot(clip, volume);
            }

            dropped++;
            if (logDrops)
            {
                Debug.Log($"[{nameof(FallingFigures)}] A figure drops from '{chute.name}'.", this);
            }
        }

        private void Move(Figure figure, float dt)
        {
            Transform body = figure.body.transform;
            figure.velocity += Vector3.down * (gravity * dt);
            body.position += figure.velocity * dt;
            body.Rotate(figure.tumbleAxis, figure.tumbleSpeed * dt, Space.World);
            if (body.position.y >= putAwayBelow)
            {
                falling++;
                return;
            }

            AudioClip clip = Pick(endSounds);
            if (clip != null && endVoice != null)
            {
                endVoice.transform.position = body.position;
                endVoice.PlayOneShot(clip, volume);
            }

            figure.body.SetActive(false);
        }

        private Figure FreeFigure()
        {
            foreach (Figure figure in pool)
            {
                if (!figure.body.activeSelf)
                {
                    return figure;
                }
            }

            return null;
        }

        // A chute near the player, not the same one twice in a row when there is a choice.
        private int PickChute()
        {
            float x = player != null ? player.position.x : transform.position.x;
            candidates.Clear();
            for (int i = 0; i < chutes.Count; i++)
            {
                if (chutes[i] != null && Mathf.Abs(chutes[i].position.x - x) <= nearRange)
                {
                    candidates.Add(i);
                }
            }

            if (candidates.Count == 0)
            {
                for (int i = 0; i < chutes.Count; i++)
                {
                    if (chutes[i] != null)
                    {
                        candidates.Add(i);
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return -1;
            }

            int pick = random.Next(candidates.Count);
            if (candidates[pick] == lastChute && candidates.Count > 1)
            {
                pick = (pick + 1) % candidates.Count;
            }

            return candidates[pick];
        }

        private float NextInterval()
        {
            return Mathf.Max(0.5f, interval + Range(-variation, variation));
        }

        private float Range(float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        private AudioClip Pick(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            return clips[random.Next(clips.Length)];
        }

        //==================== SETUP =====================
        private void BuildPool()
        {
            pool.Clear();
            if (template == null)
            {
                Debug.LogWarning($"[{nameof(FallingFigures)}] '{name}' has no Template, so no figures fall.", this);
                return;
            }

            template.gameObject.SetActive(false);
            for (int i = 0; i < poolSize; i++)
            {
                GameObject copy = Instantiate(template.gameObject, transform);
                copy.name = $"Falling Figure {i + 1}";
                copy.SetActive(false);

                Animator animator = copy.GetComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                AudioSource voice = AddVoice(copy);
                pool.Add(new Figure { body = copy, animator = animator, voice = voice });
            }

            var end = new GameObject("Fall End Sound");
            end.transform.SetParent(transform, false);
            endVoice = AddVoice(end);
        }

        // A 3D source in the Sound Effects group, so the settings slider applies.
        private AudioSource AddVoice(GameObject owner)
        {
            AudioChannel channel = owner.AddComponent<AudioChannel>();
            AudioSource voice = channel.Source;
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 10f;
            voice.maxDistance = hearingDistance;
            voice.dopplerLevel = 0f;
            channel.Refresh();
            return voice;
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            if (!GeneratedRoom.ShowsGizmos(this))
            {
                return;
            }

            Gizmos.color = new Color(0.83f, 0.63f, 0.3f, 0.9f);
            foreach (Transform chute in chutes)
            {
                if (chute == null)
                {
                    continue;
                }

                Gizmos.DrawWireSphere(chute.position, 0.4f);
                Gizmos.DrawLine(chute.position, chute.position + chute.forward * 2f);
                Gizmos.DrawLine(chute.position + chute.forward * 2f, new Vector3(chute.position.x, putAwayBelow, chute.position.z + chute.forward.z * 2f));
            }

            if (activeArea != null)
            {
                Gizmos.color = new Color(0.7f, 0.7f, 0.7f, 0.5f);
                Gizmos.DrawWireCube(activeArea.bounds.center, activeArea.bounds.size);
            }
        }
    }
}
