using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The ghosts of the Field of Faces. They appear only when the protagonist lands from a jump there:
    /// - a small ghost (the protagonist's shape) rises where each jump comes down;
    /// - with a Large Prefab, a large ghost also rises behind a heavy landing (a jump down a terrace drop), at most one per
    ///   Large Cooldown. Level 7 leaves it empty, so there are only small ones.
    /// Taking off, walking or running, and walking off an edge without jumping, raise nothing.
    /// They are only seen: they rise out of the plates a little behind the route, hang and fade, and never move towards
    /// the player, touch them or stand in their way.
    ///
    /// There is a fixed number of each (Small Pool, Large Pool), made when the level starts and reused; when all are
    /// showing, a step or landing raises nothing. So the number of ghosts and of their smoke never grows. The prefabs are
    /// placeholders: set your own (with a Face Ghost on its root) and it is used the same way. It runs on game time.
    /// </summary>
    public sealed class FaceFieldGhosts : MonoBehaviour
    {
        //==================== HEARING =====================
        [Header("Hearing")]
        [Tooltip("Hears the steps and landings on the field.")]
        [SerializeField] private FaceFieldSteps steps;

        [Tooltip("The plates, so a ghost rises from their surface. Empty means from the ground where the player is.")]
        [SerializeField] private FaceField field;

        //==================== SMALL GHOSTS =====================
        [Header("Small Ghosts (landings from a jump)")]
        [Tooltip("The small ghost. It needs a Face Ghost on its root.")]
        [SerializeField] private FaceGhost smallPrefab;

        [Tooltip("How many small ghosts there are. When all are showing, a landing raises none.")]
        [SerializeField, Range(1, 8)] private int smallPool = 4;

        [Tooltip("How far behind the route a small ghost rises, in units of depth (Z).")]
        [SerializeField] private Vector2 smallDepth = new Vector2(1.2f, 3f);

        [Tooltip("Where along X a small ghost rises, from the landing, in units (negative is behind the player).")]
        [SerializeField] private Vector2 smallAlong = new Vector2(-0.8f, 1.2f);

        [Tooltip("Size of a small ghost.")]
        [SerializeField] private Vector2 smallScale = new Vector2(0.85f, 1.05f);

        //==================== LARGE GHOSTS =====================
        [Header("Large Ghosts (heavy landings from a jump)")]
        [Tooltip("The large, open-mouthed ghost. It needs a Face Ghost on its root. Empty means no large ghosts.")]
        [SerializeField] private FaceGhost largePrefab;

        [Tooltip("How many large ghosts there are.")]
        [SerializeField, Range(1, 4)] private int largePool = 2;

        [Tooltip("Least time between large ghosts, in seconds.")]
        [SerializeField, Min(0f)] private float largeCooldown = 3f;

        [Tooltip("How far behind the route a large ghost rises, in units of depth (Z).")]
        [SerializeField] private Vector2 largeDepth = new Vector2(4.5f, 7f);

        [Tooltip("Where along X a large ghost rises, from the landing, in units.")]
        [SerializeField] private Vector2 largeAlong = new Vector2(1f, 3.5f);

        [Tooltip("Size of a large ghost.")]
        [SerializeField] private Vector2 largeScale = new Vector2(1f, 1.15f);

        //==================== FACING =====================
        [Header("Facing")]
        [Tooltip("Ghosts face the camera, turned up to this many degrees either way.")]
        [SerializeField, Range(0f, 90f)] private float turnRange = 30f;

        //==================== RESET =====================
        [Header("Reset")]
        [Tooltip("A reset of any of these rooms clears the ghosts.")]
        [SerializeField] private List<RoomReset> resetWith = new List<RoomReset>();

        [Tooltip("The same seed gives the same choices.")]
        [SerializeField] private int seed = 11;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private int smallRisen;
        [ReadOnly, SerializeField] private int largeRisen;
        [ReadOnly, SerializeField] private int mostAtOnce;

        private readonly List<FaceGhost> small = new List<FaceGhost>();
        private readonly List<FaceGhost> large = new List<FaceGhost>();
        private float lastLarge = float.NegativeInfinity;
        private System.Random random;

        /// <summary>A small ghost rose, here.</summary>
        public event Action<Vector3> SmallGhostRose;

        /// <summary>A large ghost rose, here.</summary>
        public event Action<Vector3> LargeGhostRose;

        public int SmallRisen => smallRisen;

        public int LargeRisen => largeRisen;

        /// <summary>The most ghosts that have shown at the same time.</summary>
        public int MostAtOnce => mostAtOnce;

        public int SmallPoolSize => small.Count;

        public int LargePoolSize => large.Count;

        /// <summary>How many ghosts are showing now.</summary>
        public int Showing
        {
            get
            {
                int n = 0;
                foreach (FaceGhost g in small)
                {
                    n += g.IsShowing ? 1 : 0;
                }

                foreach (FaceGhost g in large)
                {
                    n += g.IsShowing ? 1 : 0;
                }

                return n;
            }
        }

        /// <summary>Every ghost, small first, for tests.</summary>
        public IEnumerable<FaceGhost> All
        {
            get
            {
                foreach (FaceGhost g in small)
                {
                    yield return g;
                }

                foreach (FaceGhost g in large)
                {
                    yield return g;
                }
            }
        }

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            random = new System.Random(seed);
            Fill(small, smallPrefab, smallPool, "Small Ghost");
            Fill(large, largePrefab, largePool, "Large Ghost");
        }

        private void OnEnable()
        {
            if (steps != null)
            {
                steps.Landed += OnLanded;
            }

            foreach (RoomReset room in resetWith)
            {
                if (room != null)
                {
                    room.WasReset += ResetGhosts;
                }
            }
        }

        private void OnDisable()
        {
            if (steps != null)
            {
                steps.Landed -= OnLanded;
            }

            foreach (RoomReset room in resetWith)
            {
                if (room != null)
                {
                    room.WasReset -= ResetGhosts;
                }
            }
        }

        private void Fill(List<FaceGhost> pool, FaceGhost prefab, int count, string label)
        {
            if (prefab == null)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                FaceGhost ghost = Instantiate(prefab, transform);
                ghost.name = label + " " + (i + 1);
                ghost.gameObject.SetActive(false);
                pool.Add(ghost);
            }
        }

        //==================== RESPONSES =====================
        private void OnLanded(FaceFieldSteps.Landing landing)
        {
            if (!landing.FromJump)
            {
                return;
            }

            RaiseSmall(landing.Point);
            if (landing.Heavy && Time.time - lastLarge >= largeCooldown)
            {
                RaiseLarge(landing.Point);
            }
        }

        private void RaiseSmall(Vector3 landed)
        {
            FaceGhost ghost = Free(small);
            if (ghost == null)
            {
                return;
            }

            Vector3 at = Place(landed, smallAlong, smallDepth);
            ghost.Show(at, Facing(), Range(smallScale), (float)random.NextDouble());
            smallRisen++;
            Count();
            SmallGhostRose?.Invoke(at);
        }

        private void RaiseLarge(Vector3 landed)
        {
            FaceGhost ghost = Free(large);
            if (ghost == null)
            {
                return;
            }

            Vector3 at = Place(landed, largeAlong, largeDepth);
            ghost.Show(at, Facing(), Range(largeScale), (float)random.NextDouble());
            lastLarge = Time.time;
            largeRisen++;
            Count();
            LargeGhostRose?.Invoke(at);
        }

        /// <summary>Clears every ghost.</summary>
        public void ResetGhosts()
        {
            foreach (FaceGhost ghost in All)
            {
                if (ghost.IsShowing)
                {
                    ghost.Hide();
                }
            }

            lastLarge = float.NegativeInfinity;
        }

        private static FaceGhost Free(List<FaceGhost> pool)
        {
            foreach (FaceGhost ghost in pool)
            {
                if (!ghost.IsShowing)
                {
                    return ghost;
                }
            }

            return null;
        }

        // Behind the route, on the surface of the plates there.
        private Vector3 Place(Vector3 from, Vector2 along, Vector2 depth)
        {
            var at = new Vector3(from.x + Range(along), from.y, from.z + Range(depth));
            if (field != null && field.TrySurfaceHeight(at, out float top))
            {
                at.y = top;
            }

            return at;
        }

        private Quaternion Facing() => Quaternion.Euler(0f, 180f + (Range(new Vector2(-1f, 1f)) * turnRange), 0f);

        private float Range(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)random.NextDouble());

        private void Count()
        {
            mostAtOnce = Mathf.Max(mostAtOnce, Showing);
        }
    }
}
