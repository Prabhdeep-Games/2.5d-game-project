using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace TheSpaceBetween
{
    /// <summary>
    /// Puts one puzzle room back the way it started, so a player who has made it unsolvable can try again
    /// instead of being stuck. Swapping can leave the only useful object somewhere it can no longer be
    /// reached, so every puzzle room should have one.
    ///
    /// The room is the Box Collider on this object (a trigger on the Ignore Raycast layer, so nothing collides
    /// with it or aims at it). While the player is inside it, pressing the reset action moves every listed
    /// object back to its starting position and rotation, and the player to the entry point. All of them
    /// lose their momentum.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class RoomReset : MonoBehaviour
    {
        //==================== INPUT =====================
        [Header("Input")]
        [Tooltip("Resets the room the player is in. Reads R and the gamepad Select (View) button.")]
        [SerializeField] private InputAction resetAction = new InputAction("Reset Room", InputActionType.Button);

        //==================== ROOM =====================
        [Header("Room")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private Swappable player;

        [Tooltip("Where the player is put back. Its position is the player's standing point (feet).")]
        [SerializeField] private Transform entryPoint;

        [Tooltip("Objects put back on reset. Empty means every Swappable inside the room box when the scene starts, except the player.")]
        [SerializeField] private List<Swappable> resettables = new List<Swappable>();

        //==================== EVENTS =====================
        [Header("Events")]
        [Tooltip("Invoked after the room has been reset.")]
        [SerializeField] private UnityEvent resetEvent;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Write each reset to the Console.")]
        [SerializeField] private bool logResets;

        [Tooltip("Whether the player is inside this room right now.")]
        [ReadOnly, SerializeField] private bool playerInside;

        private BoxCollider area;
        private readonly List<Pose> startPoses = new List<Pose>();

        public bool PlayerInside => playerInside;

        /// <summary>The reset action, read only, so on-screen guidance can show its real bindings.</summary>
        public InputAction ResetAction => resetAction;

        /// <summary>The room's area in world space.</summary>
        public Bounds Area => (area != null ? area : GetComponent<BoxCollider>()).bounds;

        /// <summary>Raised after the room has been reset, for things that put themselves back, such as crumbling slabs.</summary>
        public event System.Action WasReset;

        /// <summary>
        /// Set by the Facility UI to play its "position lost" return when a hazard is touched. It returns true when it
        /// takes over, and then resets the room itself once the view is dark. Empty means hazards reset at once.
        /// </summary>
        public static System.Func<RoomReset, bool> FailureHandler;

        /// <summary>
        /// Raised when any room fails, before the return starts, with the failure's title (for example "CONTAINED" when
        /// the player is caught; null for the usual "position lost"). The intercom's caught announcement listens to it.
        /// </summary>
        public static event System.Action<RoomReset, string> Failed;

        /// <summary>The first active room reset whose area contains a point, or null.</summary>
        public static RoomReset FindContaining(Vector3 point)
        {
            foreach (RoomReset room in FindObjectsByType<RoomReset>(FindObjectsSortMode.None))
            {
                BoxCollider box = room.area != null ? room.area : room.GetComponent<BoxCollider>();
                if (box != null && box.bounds.Contains(point))
                {
                    return room;
                }
            }

            return null;
        }

        /// <summary>
        /// The room a thing was built in, whether the room is switched on right now or not, or null. For parts that have to
        /// put themselves back on a restart: they look their room up once and listen to Was Reset.
        /// </summary>
        public static RoomReset FindOwner(Vector3 point)
        {
            foreach (RoomReset room in FindObjectsByType<RoomReset>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                // Worked out by hand: a collider in a switched off room has no bounds.
                BoxCollider box = room.GetComponent<BoxCollider>();
                Vector3 offset = box.transform.InverseTransformPoint(point) - box.center;
                Vector3 half = box.size * 0.5f;
                if (Mathf.Abs(offset.x) <= half.x && Mathf.Abs(offset.y) <= half.y && Mathf.Abs(offset.z) <= half.z)
                {
                    return room;
                }
            }

            return null;
        }

        //==================== LIFECYCLE =====================
        private void Reset()
        {
            resetAction = new InputAction("Reset Room", InputActionType.Button);
            AddDefaultBindings();

            area = GetComponent<BoxCollider>();
            area.isTrigger = true;
            gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        }

        private void AddDefaultBindings()
        {
            resetAction.AddBinding("<Keyboard>/r");
            resetAction.AddBinding("<Gamepad>/select");
        }

        private void Awake()
        {
            area = GetComponent<BoxCollider>();

            // A Room Reset added by a script, such as the Room Generator, starts with no bindings.
            if (resetAction.bindings.Count == 0)
            {
                AddDefaultBindings();
            }

            if (player == null)
            {
                PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
                player = controller != null ? controller.GetComponent<Swappable>() : null;
            }

            if (player == null)
            {
                Debug.LogWarning($"[{nameof(RoomReset)}] '{name}' found no player. Assign one.", this);
            }
        }

        private void Start()
        {
            // Collected in Start, so every Swappable has registered itself first.
            if (resettables.Count == 0)
            {
                Bounds room = area.bounds;
                foreach (Swappable candidate in Swappable.Active)
                {
                    if (candidate != player && room.Contains(candidate.Center))
                    {
                        resettables.Add(candidate);
                    }
                }
            }

            startPoses.Clear();
            foreach (Swappable item in resettables)
            {
                startPoses.Add(item != null ? new Pose(item.Position, item.transform.rotation) : Pose.identity);
            }
        }

        private void OnEnable()
        {
            resetAction.performed += OnResetPerformed;
            resetAction.Enable();
        }

        private void OnDisable()
        {
            resetAction.performed -= OnResetPerformed;
            resetAction.Disable();
        }

        private void Update()
        {
            playerInside = player != null && area.bounds.Contains(player.Center);
        }

        //==================== RESET =====================
        private void OnResetPerformed(InputAction.CallbackContext context)
        {
            if (GameplayHold.Active)
            {
                return;
            }

            if (player != null && area.bounds.Contains(player.Center))
            {
                ResetRoom();
            }
        }

        /// <summary>
        /// The player failed here, for example by touching a hazard. Resets the room, after the Facility UI's
        /// "position lost" return when there is one.
        /// </summary>
        public void Fail()
        {
            Fail(null);
        }

        /// <summary>
        /// The same, with the title the Facility UI shows instead of its usual "position lost", for example "CONTAINED"
        /// when the security drones catch the player. Null keeps the usual title.
        /// </summary>
        public void Fail(string title)
        {
            Failed?.Invoke(this, title);
            FailureTitle = title;
            if (FailureHandler != null && FailureHandler(this))
            {
                return;
            }

            FailureTitle = null;
            ResetRoom();
        }

        /// <summary>The title of the failure being played, set by Fail(title) until the Facility UI has shown it. Null otherwise.</summary>
        public string FailureTitle { get; private set; }

        /// <summary>Called by the Facility UI once it has read the failure title.</summary>
        public void ClearFailureTitle()
        {
            FailureTitle = null;
        }

        /// <summary>Moves every listed object back to its start and the player to the entry point.</summary>
        public void ResetRoom()
        {
            // Collider bounds lag behind a transform moved this frame, and the player's standing point is read from them.
            Physics.SyncTransforms();

            for (int i = 0; i < resettables.Count; i++)
            {
                Swappable item = resettables[i];
                if (item == null || item.IsFrozen)
                {
                    continue;
                }

                item.transform.rotation = startPoses[i].rotation;
                item.MoveTo(startPoses[i].position);
            }

            if (player != null && entryPoint != null && !player.IsFrozen)
            {
                // The entry point marks the feet, and MoveTo places the pivot, so the difference is added.
                Vector3 pivotAboveFeet = player.Position - player.Anchor;
                player.MoveTo(entryPoint.position + pivotAboveFeet);
            }

            Physics.SyncTransforms();
            WasReset?.Invoke();
            resetEvent?.Invoke();

            if (logResets)
            {
                Debug.Log($"[{nameof(RoomReset)}] '{name}' reset {resettables.Count} objects and the player.", this);
            }
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmos()
        {
            if (!GeneratedRoom.ShowsGizmos(this))
            {
                return;
            }

            BoxCollider box = GetComponent<BoxCollider>();
            if (box == null)
            {
                return;
            }

            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.25f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
            Gizmos.matrix = Matrix4x4.identity;

            if (entryPoint != null)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(entryPoint.position, 0.25f);
            }
        }
    }
}
