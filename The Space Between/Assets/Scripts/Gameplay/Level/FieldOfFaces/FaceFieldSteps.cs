using System;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Hears the protagonist on the Field of Faces: each footstep, each jump and each landing there, with where it
    /// happened, for the ghosts, the skulls and the chamber's sounds. It only reads what the player already does and changes nothing about them:
    /// - A footstep is counted by Player Sounds (Steps Played goes up as each foot comes down), so the steps heard here
    ///   are exactly the footsteps that sound. Running is the controller's Is Running at that moment.
    /// - A landing is the controller's Landed event, with the height of the fall (Last Fall Height, from the top of the
    ///   jump or the edge walked off). A fall of at least Heavy Fall Height is a heavy landing. A plain jump on flat
    ///   ground falls 1.8 units, so heavy landings come from the drops between the terraces. A landing also says whether
    ///   the fall began with a jump, so walking off an edge can be told apart from jumping.
    /// - A jump is the controller's Jumped event for a jump from the ground (not a mid-air jump).
    /// Only steps and landings between From X and To X count. It runs on game time.
    /// </summary>
    public sealed class FaceFieldSteps : MonoBehaviour
    {
        private const float GroundProbeUp = 0.6f;
        private const float GroundProbeDown = 2.5f;

        /// <summary>A footstep on the field.</summary>
        public readonly struct Step
        {
            public readonly Vector3 Point;
            public readonly bool Running;

            public Step(Vector3 point, bool running)
            {
                Point = point;
                Running = running;
            }
        }

        /// <summary>A landing on the field.</summary>
        public readonly struct Landing
        {
            public readonly Vector3 Point;
            public readonly float FallHeight;
            public readonly float Speed;
            public readonly bool Heavy;
            public readonly bool FromJump;

            public Landing(Vector3 point, float fallHeight, float speed, bool heavy, bool fromJump)
            {
                Point = point;
                FallHeight = fallHeight;
                Speed = speed;
                Heavy = heavy;
                FromJump = fromJump;
            }
        }

        //==================== HEARING =====================
        [Header("Hearing")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The player's footstep sounds, whose step count marks each footstep. Empty means the one on the player.")]
        [SerializeField] private PlayerSounds playerSounds;

        [Tooltip("Steps and landings count from this X (world)...")]
        [SerializeField] private float fromX;

        [Tooltip("...to this X (world).")]
        [SerializeField] private float toX = 100f;

        //==================== LANDINGS =====================
        [Header("Landings")]
        [Tooltip("Landings from a fall lower than this, in units, are not heard (stepping off a small lip).")]
        [SerializeField, Min(0f)] private float minFallHeight = 0.5f;

        [Tooltip("A fall at least this high, in units, is a heavy landing. A plain jump on flat ground falls 1.8.")]
        [SerializeField, Min(0.5f)] private float heavyFallHeight = 2.5f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private int steps;
        [ReadOnly, SerializeField] private int jumps;
        [ReadOnly, SerializeField] private int landings;
        [ReadOnly, SerializeField] private int heavyLandings;

        private int lastStepCount;
        private CharacterController body;
        private bool jumpedSinceGround;

        /// <summary>A footstep on the field.</summary>
        public event Action<Step> Stepped;

        /// <summary>A jump from the ground on the field, from here (the feet at take-off).</summary>
        public event Action<Vector3> Jumped;

        /// <summary>A landing on the field.</summary>
        public event Action<Landing> Landed;

        public int Steps => steps;

        public int Jumps => jumps;

        public int Landings => landings;

        public int HeavyLandings => heavyLandings;

        public float FromX => fromX;

        public float ToX => toX;

        public float HeavyFallHeight => heavyFallHeight;

        public Transform Player => player != null ? player.transform : null;

        /// <summary>Whether a point is along the field.</summary>
        public bool Covers(Vector3 point) => point.x >= fromX && point.x <= toX;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (playerSounds == null && player != null)
            {
                playerSounds = player.GetComponentInChildren<PlayerSounds>();
            }

            if (player != null)
            {
                body = player.GetComponent<CharacterController>();
            }
        }

        private void OnEnable()
        {
            if (player != null)
            {
                player.Landed += OnLanded;
                player.Jumped += OnJumped;
            }

            jumpedSinceGround = false;
            lastStepCount = playerSounds != null ? playerSounds.StepsPlayed : 0;
        }

        private void OnDisable()
        {
            if (player != null)
            {
                player.Landed -= OnLanded;
                player.Jumped -= OnJumped;
            }
        }

        private void Update()
        {
            if (playerSounds == null || player == null)
            {
                return;
            }

            int count = playerSounds.StepsPlayed;
            if (count == lastStepCount)
            {
                return;
            }

            lastStepCount = count;
            Vector3 point = GroundPoint();
            if (!Covers(point))
            {
                return;
            }

            steps++;
            Stepped?.Invoke(new Step(point, player.IsRunning));
        }

        private void OnJumped(bool fromGround)
        {
            if (!fromGround)
            {
                return;
            }

            // Any jump from the ground marks the fall that follows, even one that starts just before the field.
            jumpedSinceGround = true;
            Vector3 point = GroundPoint();
            if (!isActiveAndEnabled || !Covers(point))
            {
                return;
            }

            jumps++;
            Jumped?.Invoke(point);
        }

        private void OnLanded(float downwardSpeed)
        {
            bool fromJump = jumpedSinceGround;
            jumpedSinceGround = false;
            float fall = player.LastFallHeight;
            Vector3 point = GroundPoint();
            if (!isActiveAndEnabled || fall < minFallHeight || !Covers(point))
            {
                return;
            }

            bool heavy = fall >= heavyFallHeight;
            landings++;
            if (heavy)
            {
                heavyLandings++;
            }

            Landed?.Invoke(new Landing(point, fall, downwardSpeed, heavy, fromJump));
        }

        // Where the player's feet are on the ground, or the bottom of their collider when nothing is found below. Measured
        // from the collider, not the transform, so it holds wherever the collider sits on the player.
        private Vector3 GroundPoint()
        {
            Vector3 at = player.transform.position;
            if (body != null)
            {
                Bounds bounds = body.bounds;
                at = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }

            if (Physics.Raycast(at + Vector3.up * GroundProbeUp, Vector3.down, out RaycastHit hit, GroundProbeDown, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return new Vector3(at.x, hit.point.y, at.z);
            }

            return at;
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.85f, 0.85f, 0.8f, 0.7f);
            float y = transform.position.y;
            Gizmos.DrawLine(new Vector3(fromX, y - 10f, 0f), new Vector3(fromX, y + 10f, 0f));
            Gizmos.DrawLine(new Vector3(toX, y - 10f, 0f), new Vector3(toX, y + 10f, 0f));
            Gizmos.DrawLine(new Vector3(fromX, y, 0f), new Vector3(toX, y, 0f));
        }
    }
}
