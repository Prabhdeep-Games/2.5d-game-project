using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The story beats of Containment Breach (L05) around the chase, using only mechanics the player already knows:
    /// 1. The dark corridor: the level opens quietly. Once the player passes Distant Pass At, one drone flies a route far
    ///    behind the walls, heard but hardly seen, and is gone. Nothing else moves yet.
    /// 2. The breach: once the player passes Breach At (the fragment bolts at about the same moment), the chase drones
    ///    drop out of the ceiling behind and the hunt is on. A player who starts further on (Continue) is hunted from the
    ///    start, until the search in the gallery (DroneSearchBeat) takes the drones over.
    /// 3. The fragment: trapped at the sealed door, with the player within Hold Within of it, control is taken in
    ///    letterbox and a close camera holds on the fragment for Hold Seconds, while the gallery drones pass behind it,
    ///    lights sweeping. Then control comes back, the player catches it, and the Level Exit (inactive until then) is
    ///    switched on where the player stands, so the level ends after its own pause.
    /// </summary>
    public sealed class ContainmentBreachSequence : MonoBehaviour
    {
        //==================== REFERENCES =====================
        [Header("References")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        //==================== THE DARK CORRIDOR =====================
        [Header("The Dark Corridor")]
        [Tooltip("The far-off drone: dormant at the start of its own route, behind the walls.")]
        [SerializeField] private SecurityDrone distantDrone;

        [Tooltip("The distant drone sets off once the player passes this x.")]
        [SerializeField] private float distantPassAt = -20f;

        //==================== THE BREACH =====================
        [Header("The Breach")]
        [Tooltip("The drones that hunt the player from the breach to the gallery.")]
        [SerializeField] private SecurityDrone[] chaseDrones = new SecurityDrone[0];

        [Tooltip("The drones drop in once the player passes this x.")]
        [SerializeField] private float breachAt = -9.5f;

        [Tooltip("A player who starts between Breach At and this x (Continue) is hunted from the start.")]
        [SerializeField] private float huntedUntil = 182f;

        [Tooltip("On a Continue start, the drones wait this far behind the player.")]
        [SerializeField, Min(0f)] private float continueGap = 14f;

        //==================== THE FRAGMENT =====================
        [Header("The Fragment")]
        [SerializeField] private ChaseTarget fragment;

        [Tooltip("The close camera held on the trapped fragment. Off until the hold.")]
        [SerializeField] private CinemachineCamera holdCamera;

        [Tooltip("The drones that pass behind the fragment during the hold: dormant at the start of their own route.")]
        [SerializeField] private SecurityDrone[] galleryDrones = new SecurityDrone[0];

        [Tooltip("Seconds between the gallery drones setting off.")]
        [SerializeField, Min(0f)] private float galleryStagger = 0.7f;

        [Tooltip("The hold starts once the fragment is trapped and the player is within this distance of it.")]
        [SerializeField, Min(1f)] private float holdWithin = 9f;

        [SerializeField, Min(0.5f)] private float holdSeconds = 3.5f;

        [Tooltip("Switched on where the player stands once the fragment is caught: it ends the level after its own pause.")]
        [SerializeField] private LevelExit levelExit;

        [Header("Debug")]
        [SerializeField] private bool logSequence;

        [ReadOnly, SerializeField] private string stage = "Dark Corridor";

        private SwapAbility swap;
        private bool distantSent;
        private bool breached;
        private bool held;
        private bool caught;

        /// <summary>Dark Corridor, Distant Pass, Breach, Holding On The Fragment, Control Back, Caught.</summary>
        public string Stage => stage;

        public bool DistantSent => distantSent;

        public bool Breached => breached;

        public bool Held => held;

        public bool Caught => caught;

        public SecurityDrone DistantDrone => distantDrone;

        public SecurityDrone[] ChaseDrones => chaseDrones;

        public SecurityDrone[] GalleryDrones => galleryDrones;

        public CinemachineCamera HoldCamera => holdCamera;

        public float DistantPassAt => distantPassAt;

        public float BreachAt => breachAt;

        public float HoldSeconds => holdSeconds;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            swap = player != null ? player.GetComponent<SwapAbility>() : null;
            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }

            if (levelExit != null)
            {
                levelExit.gameObject.SetActive(false);
            }
        }

        private void Start()
        {
            if (fragment != null)
            {
                fragment.Caught += OnCaught;
            }

            if (player == null)
            {
                return;
            }

            // Continue past the corridor: no distant pass, and the hunt is already on.
            float x = player.transform.position.x;
            if (x > distantPassAt)
            {
                distantSent = true;
            }

            if (x > breachAt)
            {
                breached = true;
                stage = "Breach";
                if (x < huntedUntil)
                {
                    foreach (SecurityDrone drone in chaseDrones)
                    {
                        if (drone != null)
                        {
                            drone.Activate();
                            drone.PlaceBehindPlayer(continueGap, true);
                        }
                    }
                }
            }
        }

        private void OnDestroy()
        {
            if (fragment != null)
            {
                fragment.Caught -= OnCaught;
            }
        }

        private void Update()
        {
            if (player == null)
            {
                return;
            }

            float x = player.transform.position.x;
            if (!distantSent && x > distantPassAt)
            {
                SendDistantDrone();
            }

            if (!breached && x > breachAt)
            {
                Breach();
            }

            if (!held && fragment != null && fragment.IsTrapped && !fragment.IsCaught && player.IsGrounded
                && Mathf.Abs(fragment.transform.position.x - x) <= holdWithin && Mathf.Abs(fragment.transform.position.y - player.transform.position.y) < 3f)
            {
                StartCoroutine(HoldOnTheFragment());
            }
        }

        //==================== BEATS =====================
        private void SendDistantDrone()
        {
            distantSent = true;
            stage = "Distant Pass";
            if (distantDrone != null)
            {
                distantDrone.BeginExit();
                distantDrone.PlayHum();
            }

            Log("the distant drone passes.");
        }

        private void Breach()
        {
            breached = true;
            stage = "Breach";
            foreach (SecurityDrone drone in chaseDrones)
            {
                if (drone != null)
                {
                    drone.Activate();
                }
            }

            Log("the breach: the drones drop in.");
        }

        private IEnumerator HoldOnTheFragment()
        {
            held = true;
            stage = "Holding On The Fragment";
            Log("holding on the fragment.");
            FacilityUI ui = FacilityUI.Current;
            ui?.SetCutscene(true);
            player.ControlLocked = true;
            bool swapWasOn = swap != null && swap.enabled;
            if (swap != null)
            {
                swap.enabled = false;
            }

            if (holdCamera != null)
            {
                holdCamera.enabled = true;
                holdCamera.Prioritize();
            }

            float started = Time.time;
            for (int i = 0; i < galleryDrones.Length; i++)
            {
                while (Time.time - started < galleryStagger * i)
                {
                    yield return null;
                }

                if (galleryDrones[i] != null)
                {
                    galleryDrones[i].BeginExit();
                    galleryDrones[i].PlayHum();
                }
            }

            while (Time.time - started < holdSeconds)
            {
                yield return null;
            }

            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }

            ui?.SetCutscene(false);
            player.ControlLocked = false;
            if (swap != null && swapWasOn)
            {
                swap.enabled = true;
            }

            if (!caught)
            {
                stage = "Control Back";
            }

            Log("control is back.");
        }

        private void OnCaught()
        {
            caught = true;
            stage = "Caught";
            if (levelExit != null && player != null)
            {
                levelExit.transform.position = player.transform.position + Vector3.up;
                levelExit.gameObject.SetActive(true);
            }

            Log("the fragment is caught.");
        }

        private void Log(string what)
        {
            if (logSequence)
            {
                Debug.Log($"[{nameof(ContainmentBreachSequence)}] {what}", this);
            }
        }
    }
}
