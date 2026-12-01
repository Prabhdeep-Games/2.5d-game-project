using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Keeps only the rooms around the player switched on: the room they are in, the rooms close ahead and the room just
    /// behind. Everything else is off, with its meshes, colliders, lights and everything in it.
    ///
    /// Rooms are listed in route order. The room the player stands in is always on.
    /// Behind: a room is switched off once the player is past the middle of the room after it, and only while no camera can
    /// see it. It is switched back on as soon as the player comes back to within Return Margin of that next room's entrance,
    /// or the moment the camera's view comes near it.
    /// Ahead: a room stays off until the player is within Ahead Margin of it (measured in the game plane, so rooms above
    /// count too), or the camera's view comes near it. Once on, it only goes off again when the player is Ahead Hysteresis
    /// further away and the camera cannot see it.
    /// So a room is always whole before it can be seen or stood on, and standing near a boundary never flickers a room.
    ///
    /// Nothing is destroyed: a room keeps its state while off (crates, doors, Room Resets), and comes back as it was left.
    /// Every room is on when the scene starts, so everything in it has run its Awake and Start before the first switch.
    /// It works from where the player is every frame, so a restart, a section key or Continue is handled the same way. It
    /// only acts in Play Mode; the saved scene always has every room on. Keep sequence objects, cameras and triggers that
    /// must keep running outside the listed rooms.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class RoomActivation : MonoBehaviour
    {
        //==================== ROOMS =====================
        [Header("Rooms")]
        [Tooltip("The rooms, in route order along X. Each is switched on and off as a whole.")]
        [SerializeField] private List<GameObject> rooms = new List<GameObject>();

        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private Transform player;

        [Tooltip("How far back towards a room the player may come before it is switched on again, measured from the next room's entrance, in units.")]
        [SerializeField, Min(0f)] private float returnMargin = 4f;

        [Tooltip("How far beyond what the camera sees a room still counts as visible, in units, so it is never seen appearing.")]
        [SerializeField, Min(0f)] private float viewMargin = 6f;

        [Tooltip("Rooms ahead stay off until the player is this close to them, in units, or the camera's view comes near them. 0 keeps every room ahead on.")]
        [SerializeField, Min(0f)] private float aheadMargin = 20f;

        [Tooltip("How much further than Ahead Margin a room ahead must be before it is switched off again, in units, so walking back and forth at the edge never flickers it.")]
        [SerializeField, Min(0f)] private float aheadHysteresis = 8f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Write each switch to the Console.")]
        [SerializeField] private bool logChanges;

        [ReadOnly, SerializeField] private int activeRooms;

        [Tooltip("The room the player is in, as its place in the list.")]
        [ReadOnly, SerializeField] private int currentRoom;

        private readonly List<Bounds> bounds = new List<Bounds>();
        private readonly Plane[] planes = new Plane[6];
        private Camera view;

        public IReadOnlyList<GameObject> Rooms => rooms;

        /// <summary>How many times a room has been switched off or on, for tests.</summary>
        public int Switches { get; private set; }

        /// <summary>The room the player is in, as its place in the list.</summary>
        public int CurrentRoom => currentRoom;

        /// <summary>How close the player must come to a room ahead before it is switched on, in units.</summary>
        public float AheadMargin => aheadMargin;

        private void Awake()
        {
            if (player == null)
            {
                PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
                player = controller != null ? controller.transform : null;
            }

            // Each room's extent is read once, while every room is still on.
            bounds.Clear();
            foreach (GameObject room in rooms)
            {
                bounds.Add(Measure(room));
            }
        }

        private void Update()
        {
            if (player == null || rooms.Count < 2)
            {
                return;
            }

            if (view == null)
            {
                view = Camera.main;
            }

            bool hasView = view != null;
            if (hasView)
            {
                GeometryUtility.CalculateFrustumPlanes(view, planes);
            }

            float x = player.position.x;
            Vector2 at = player.position;
            currentRoom = FindCurrentRoom(at);
            activeRooms = 0;
            for (int i = 0; i < rooms.Count; i++)
            {
                GameObject room = rooms[i];
                if (room == null)
                {
                    continue;
                }

                bool active = room.activeSelf;
                if (i == currentRoom)
                {
                    if (!active)
                    {
                        Switch(room, true);
                    }
                }
                else if (i > currentRoom && aheadMargin > 0f)
                {
                    bool seen = hasView && GeometryUtility.TestPlanesAABB(planes, Expanded(bounds[i]));
                    float distance = PlaneDistance(bounds[i], at);
                    if (!active && (distance <= aheadMargin || seen))
                    {
                        Switch(room, true);
                    }
                    else if (active && distance > aheadMargin + aheadHysteresis && !seen)
                    {
                        Switch(room, false);
                    }
                }
                else if (i < rooms.Count - 1)
                {
                    Bounds next = bounds[i + 1];
                    bool seen = hasView && GeometryUtility.TestPlanesAABB(planes, Expanded(bounds[i]));
                    if (active && x >= next.center.x && !seen && !Contains(bounds[i], x))
                    {
                        Switch(room, false);
                    }
                    else if (!active && (x < next.min.x + returnMargin || seen))
                    {
                        Switch(room, true);
                    }
                }
                else if (!active)
                {
                    Switch(room, true);
                }

                if (room.activeSelf)
                {
                    activeRooms++;
                }
            }
        }

        /// <summary>Switches every listed room back on, for example before a sequence that needs the whole level.</summary>
        public void ShowAll()
        {
            foreach (GameObject room in rooms)
            {
                if (room != null && !room.activeSelf)
                {
                    room.SetActive(true);
                }
            }
        }

        private void Switch(GameObject room, bool on)
        {
            room.SetActive(on);
            Switches++;
            if (logChanges)
            {
                Debug.Log($"[{nameof(RoomActivation)}] {room.name} {(on ? "on" : "off")} (player at x {player.position.x:0.0}).", this);
            }
        }

        private Bounds Expanded(Bounds b)
        {
            b.Expand(viewMargin * 2f);
            return b;
        }

        private static bool Contains(Bounds b, float x) => x >= b.min.x && x <= b.max.x;

        // Distance from a point to a room's extent in the game plane (X and Y), 0 inside it.
        private static float PlaneDistance(Bounds b, Vector2 p)
        {
            float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x);
            float dy = Mathf.Max(b.min.y - p.y, 0f, p.y - b.max.y);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // The last listed room whose extent holds the player, or the nearest one when none does (a gap between rooms).
        private int FindCurrentRoom(Vector2 p)
        {
            int nearest = 0;
            float best = float.MaxValue;
            for (int i = 0; i < bounds.Count; i++)
            {
                if (rooms[i] == null)
                {
                    continue;
                }

                float d = PlaneDistance(bounds[i], p);
                if (d <= best)
                {
                    best = d;
                    nearest = i;
                }
            }

            return nearest;
        }

        private static Bounds Measure(GameObject room)
        {
            var b = new Bounds(room.transform.position, Vector3.zero);
            bool any = false;
            foreach (Renderer r in room.GetComponentsInChildren<Renderer>(true))
            {
                if (!any)
                {
                    b = r.bounds;
                    any = true;
                }
                else
                {
                    b.Encapsulate(r.bounds);
                }
            }

            return b;
        }

        /// <summary>A room's measured extent, for tests and gizmos.</summary>
        public Bounds BoundsOf(int index) => bounds[index];
    }
}
