using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The search in the Glass Gallery (Containment Breach, L05): halfway through the chase the drones overshoot and lose
    /// the player, and hiding becomes the challenge, with the cover the player knows from the Containment Wing.
    /// 1. Overshoot: once the player passes Start At, the chase drones are taken over (SecurityDrone.BeginScripted) and
    ///    fly on over the player's head to their search posts, ahead.
    /// 2. Searching: each drone hovers about its post and sweeps its light along the floor. Anyone standing in a light,
    ///    in clear view of the drone (overhangs and walls hide), for Notice Seconds is spotted: that drone dives at them
    ///    and the room fails with CONTAINED. After a restart the drones are back at their posts and search again.
    /// 3. Once the player has stayed unseen for Search Seconds, or got past End At, the drones give up: they fly off along
    ///    the Leave Points (up through the gallery window and on behind the wall, out of view) and are gone for the rest of
    ///    the level.
    /// A player who starts past End At (Continue) never meets them.
    /// </summary>
    public sealed class DroneSearchBeat : MonoBehaviour
    {
        private const string CaughtTitle = "CONTAINED";

        //==================== REFERENCES =====================
        [Header("References")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The chase drones, which this beat takes over.")]
        [SerializeField] private SecurityDrone[] drones = new SecurityDrone[0];

        [Tooltip("One search post per drone: the point each hovers about.")]
        [SerializeField] private Transform[] posts = new Transform[0];

        [Tooltip("The way the drones leave when they give up, in order. The last point should be out of view.")]
        [SerializeField] private Transform[] leavePoints = new Transform[0];

        //==================== WHEN =====================
        [Header("When")]
        [Tooltip("The search starts once the player passes this x...")]
        [SerializeField] private float startAt = 182.6f;

        [Tooltip("...and ends early once the player is past this x.")]
        [SerializeField] private float endAt = 204.5f;

        //==================== SEARCH =====================
        [Header("Search")]
        [Tooltip("Seconds the drones take to fly past the player to their posts.")]
        [SerializeField, Min(0.1f)] private float overshootSeconds = 1.7f;

        [Tooltip("Seconds at the posts (and after a restart) before anyone can be spotted.")]
        [SerializeField, Min(0f)] private float graceSeconds = 1.2f;

        [Tooltip("Seconds unseen until the drones give up.")]
        [SerializeField, Min(0.5f)] private float searchSeconds = 8f;

        [Tooltip("How far each drone drifts either side of its post.")]
        [SerializeField, Min(0f)] private float hoverWidth = 2.6f;

        [SerializeField, Min(0.5f)] private float hoverPeriod = 7f;

        [Tooltip("How far the light swings either side of straight down, in degrees.")]
        [SerializeField, Range(0f, 60f)] private float sweepAngle = 32f;

        [SerializeField, Min(0.5f)] private float sweepPeriod = 2.8f;

        //==================== SEEING =====================
        [Header("Seeing")]
        [Tooltip("The light finds the player within this share of its cone (1 = the cone's edge).")]
        [SerializeField, Range(0.2f, 1f)] private float coneShare = 0.85f;

        [Tooltip("The light reaches this far, in world units.")]
        [SerializeField, Min(1f)] private float lightRange = 18f;

        [Tooltip("Seconds in a light, in clear view, before the player is spotted.")]
        [SerializeField, Min(0f)] private float noticeSeconds = 0.35f;

        [Tooltip("Seconds the dive at a spotted player takes before the room fails.")]
        [SerializeField, Min(0f)] private float diveSeconds = 0.6f;

        [SerializeField, Min(0.1f)] private float leaveSeconds = 2.6f;

        [Header("Debug")]
        [SerializeField] private bool logBeat;

        [ReadOnly, SerializeField] private string stage = "Waiting";
        [ReadOnly, SerializeField] private float unseenSeconds;
        [ReadOnly, SerializeField] private int spotted;

        private readonly List<Vector3> flightFrom = new List<Vector3>();
        private readonly List<Vector3> leavePath = new List<Vector3>();
        private float stageSeconds;
        private float lookSeconds;
        private float clock;
        private int spotter = -1;
        private Collider body;
        private Vector3 diveFrom;
        private bool playerInLight;

        /// <summary>Waiting, Overshoot, Searching, Spotted, Leaving, Done.</summary>
        public string Stage => stage;

        public bool IsDone => stage == "Done";

        /// <summary>True while the search is on and can spot the player (past the grace).</summary>
        public bool IsWatching => stage == "Searching" && stageSeconds >= graceSeconds;

        /// <summary>True this frame while a drone's light is on the player with a clear view.</summary>
        public bool PlayerInLight => playerInLight;

        /// <summary>How many times the player has been spotted.</summary>
        public int Spotted => spotted;

        public float UnseenSeconds => unseenSeconds;

        public float SearchSeconds => searchSeconds;

        public float StartAt => startAt;

        public float EndAt => endAt;

        public SecurityDrone[] Drones => drones;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            body = player != null ? player.GetComponent<Collider>() : null;
        }

        private void Start()
        {
            foreach (RoomReset room in FindObjectsByType<RoomReset>(FindObjectsSortMode.None))
            {
                room.WasReset += OnRoomReset;
            }

            // Continue past the gallery: the drones are long gone.
            if (player != null && player.transform.position.x > endAt)
            {
                DismissAll();
                SetStage("Done");
            }
        }

        private void Update()
        {
            if (player == null || stage == "Done")
            {
                return;
            }

            FacilityUI ui = FacilityUI.Current;
            float dt = ui != null && (ui.IsReturning || ui.IsLeaving || ui.IsPaused) ? 0f : Time.deltaTime;
            stageSeconds += dt;
            clock += dt;
            playerInLight = false;
            Vector3 at = player.transform.position;

            switch (stage)
            {
                case "Waiting":
                    if (at.x > startAt && at.x < endAt)
                    {
                        Overshoot();
                    }
                    else if (at.x >= endAt)
                    {
                        // Past the gallery without the search (only by a jump in position): the drones, far behind, are gone.
                        DismissAll();
                        SetStage("Done");
                    }

                    break;
                case "Overshoot":
                    Fly();
                    break;
                case "Searching":
                    Search(dt);
                    break;
                case "Spotted":
                    Dive();
                    break;
                case "Leaving":
                    Leave();
                    break;
            }
        }

        //==================== STAGES =====================
        // The drones fly on past the player to their posts: they have lost them.
        private void Overshoot()
        {
            flightFrom.Clear();
            Vector3 at = player.transform.position;
            for (int i = 0; i < drones.Length; i++)
            {
                SecurityDrone drone = drones[i];
                if (drone == null)
                {
                    flightFrom.Add(Vector3.zero);
                    continue;
                }

                drone.BeginScripted();
                if (drone.Model != null)
                {
                    drone.Model.gameObject.SetActive(true);
                }

                // A drone far off (a Continue start) comes from just behind the player instead.
                Vector3 from = drone.transform.position;
                if ((from - at).magnitude > 25f)
                {
                    from = at + new Vector3(-12f - 3f * i, 6f, 0f);
                }

                flightFrom.Add(from);
            }

            unseenSeconds = 0f;
            SetStage("Overshoot");
        }

        private void Fly()
        {
            float t = Mathf.Clamp01(stageSeconds / overshootSeconds);
            float eased = t * t * (3f - 2f * t);
            for (int i = 0; i < drones.Length; i++)
            {
                if (drones[i] == null || i >= posts.Length || posts[i] == null)
                {
                    continue;
                }

                Vector3 from = flightFrom[i];
                Vector3 to = HoverPoint(i);
                Vector3 p = Vector3.Lerp(from, to, eased) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 2.5f;
                Vector3 heading = to - from;
                Put(i, p, heading.x, new Vector3(Mathf.Sign(heading.x + 0.001f) * 0.6f, -1f, 0f));
            }

            if (t >= 1f)
            {
                SetStage("Searching");
            }
        }

        private void Search(float dt)
        {
            bool watching = stageSeconds >= graceSeconds;
            int seenBy = -1;
            for (int i = 0; i < drones.Length; i++)
            {
                if (drones[i] == null || i >= posts.Length || posts[i] == null)
                {
                    continue;
                }

                float swing = Mathf.Sin((clock + i * 1.3f) * Mathf.PI * 2f / sweepPeriod) * sweepAngle * Mathf.Deg2Rad;
                Vector3 look = new Vector3(Mathf.Sin(swing), -Mathf.Cos(swing), 0f);
                Vector3 hover = HoverPoint(i);
                Put(i, Vector3.Lerp(drones[i].transform.position, hover, 1f - Mathf.Exp(-5f * dt)), look.x, look);
                if (seenBy < 0 && Sees(drones[i]))
                {
                    seenBy = i;
                }
            }

            playerInLight = seenBy >= 0;
            if (!watching)
            {
                lookSeconds = 0f;
                return;
            }

            if (seenBy >= 0)
            {
                lookSeconds += dt;
                if (lookSeconds >= noticeSeconds)
                {
                    spotter = seenBy;
                    diveFrom = drones[seenBy].transform.position;
                    spotted++;
                    SetStage("Spotted");
                }

                return;
            }

            lookSeconds = 0f;
            unseenSeconds += dt;
            if (unseenSeconds >= searchSeconds || player.transform.position.x > endAt)
            {
                StartLeaving();
            }
        }

        // The drone that saw the player dives at them, light fixed on them; then the room fails.
        private void Dive()
        {
            Vector3 target = player.transform.position + Vector3.up * 2.6f;
            float t = diveSeconds > 0f ? Mathf.Clamp01(stageSeconds / diveSeconds) : 1f;
            if (spotter >= 0 && spotter < drones.Length && drones[spotter] != null)
            {
                Vector3 look = player.transform.position + Vector3.up - drones[spotter].transform.position;
                Put(spotter, Vector3.Lerp(diveFrom, target, t * t), target.x - diveFrom.x, look);
            }

            if (t < 1f)
            {
                return;
            }

            SetStage("Caught");
            SlowMotionMoment.CancelActive();
            RoomReset room = RoomReset.FindContaining(player.transform.position + Vector3.up);
            if (room != null)
            {
                room.Fail(CaughtTitle);
            }
            else
            {
                BackToPosts();
            }
        }

        private void StartLeaving()
        {
            flightFrom.Clear();
            foreach (SecurityDrone drone in drones)
            {
                flightFrom.Add(drone != null ? drone.transform.position : Vector3.zero);
            }

            SetStage("Leaving");
        }

        private void Leave()
        {
            float t = Mathf.Clamp01(stageSeconds / leaveSeconds);
            for (int i = 0; i < drones.Length; i++)
            {
                if (drones[i] == null)
                {
                    continue;
                }

                // Along the leave points from where the drone was, the second drone a little behind and above.
                Vector3 offset = new Vector3(-3f * i, 0.4f * i, 0f);
                leavePath.Clear();
                leavePath.Add(flightFrom[i]);
                foreach (Transform point in leavePoints)
                {
                    if (point != null)
                    {
                        leavePath.Add(point.position + offset);
                    }
                }

                if (leavePath.Count == 1)
                {
                    leavePath.Add(flightFrom[i] + new Vector3(20f, 12f, 0f));
                }

                Vector3 p = AlongPath(leavePath, t * t, out Vector3 heading);
                Put(i, p, heading.x, new Vector3(0.7f, -1f, 0f));
            }

            if (t < 1f)
            {
                return;
            }

            DismissAll();
            SetStage("Done");
        }

        private void DismissAll()
        {
            foreach (SecurityDrone drone in drones)
            {
                if (drone != null)
                {
                    drone.Dismiss();
                }
            }
        }

        // After a restart (the view is dark), the drones are at their posts again and the search starts over.
        private void OnRoomReset()
        {
            if (stage == "Waiting" || stage == "Leaving" || stage == "Done")
            {
                return;
            }

            BackToPosts();
        }

        private void BackToPosts()
        {
            for (int i = 0; i < drones.Length; i++)
            {
                if (drones[i] != null && i < posts.Length && posts[i] != null)
                {
                    Put(i, HoverPoint(i), 1f, Vector3.down);
                }
            }

            unseenSeconds = 0f;
            lookSeconds = 0f;
            spotter = -1;
            SetStage("Searching");
        }

        private static Vector3 AlongPath(List<Vector3> path, float share, out Vector3 heading)
        {
            float total = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                total += Vector3.Distance(path[i - 1], path[i]);
            }

            float left = share * total;
            for (int i = 1; i < path.Count; i++)
            {
                float length = Vector3.Distance(path[i - 1], path[i]);
                heading = path[i] - path[i - 1];
                if (left <= length || i == path.Count - 1)
                {
                    return Vector3.Lerp(path[i - 1], path[i], length > 0f ? Mathf.Clamp01(left / length) : 1f);
                }

                left -= length;
            }

            heading = Vector3.right;
            return path[path.Count - 1];
        }

        //==================== SEEING (LIGHTS) =====================
        // In the drone's light (within Cone Share of the cone and Light Range) with nothing in between, at the chest or head.
        private bool Sees(SecurityDrone drone)
        {
            Light light = drone.SearchLight;
            Vector3 eye = light != null ? light.transform.position : drone.transform.position;
            Vector3 forward = light != null ? light.transform.forward : Vector3.down;
            float halfCone = (light != null && light.type == LightType.Spot ? light.spotAngle : 60f) * 0.5f * coneShare;
            Vector3 chest = player.transform.position;
            Vector3 head = chest + Vector3.up * 0.6f;
            if (body != null && body.enabled)
            {
                Bounds b = body.bounds;
                chest = b.center;
                head = new Vector3(b.center.x, b.max.y - 0.2f, b.center.z);
            }

            return Clear(eye, forward, halfCone, chest) || Clear(eye, forward, halfCone, head);
        }

        private bool Clear(Vector3 eye, Vector3 forward, float halfCone, Vector3 point)
        {
            Vector3 to = point - eye;
            if (to.magnitude > lightRange || Vector3.Angle(forward, to) > halfCone)
            {
                return false;
            }

            if (!Physics.Linecast(eye, point, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            return hit.collider.transform.IsChildOf(player.transform);
        }

        //==================== LOOK =====================
        private Vector3 HoverPoint(int i)
        {
            float drift = Mathf.Sin((clock + i * 2.1f) * Mathf.PI * 2f / hoverPeriod) * hoverWidth;
            float bob = Mathf.Sin((clock + i) * 2.4f) * 0.12f;
            return posts[i].position + new Vector3(drift, bob, 0f);
        }

        private void Put(int i, Vector3 position, float headingX, Vector3 look)
        {
            SecurityDrone drone = drones[i];
            drone.transform.position = position;
            if (drone.Model != null)
            {
                Quaternion wanted = Quaternion.Euler(8f, headingX >= 0f ? 90f : -90f, 0f);
                drone.Model.rotation = Quaternion.Slerp(drone.Model.rotation, wanted, 1f - Mathf.Exp(-6f * Time.deltaTime));
            }

            if (drone.SearchLight != null && look.sqrMagnitude > 0.001f)
            {
                drone.SearchLight.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.forward);
            }
        }

        private void SetStage(string next)
        {
            if (logBeat && next != stage)
            {
                Debug.Log($"[{nameof(DroneSearchBeat)}] {stage} -> {next} (unseen {unseenSeconds:F1} s).", this);
            }

            stage = next;
            stageSeconds = 0f;
        }
    }
}
