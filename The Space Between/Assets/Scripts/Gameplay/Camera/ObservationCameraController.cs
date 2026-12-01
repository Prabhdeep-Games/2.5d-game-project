using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Moves the view to an ObservationPoint and back, and keeps the player safe while it does.
    ///
    /// The points only supply data: where the camera stands, what it looks at, how long the blends take. This is the one
    /// place that runs the transition, so there is one shared observation camera however many points a level has.
    /// It is a CinemachineCamera with no follow target, switched on while observing. Its high priority makes the
    /// Cinemachine Brain blend to it, and switching it off blends back to the gameplay camera, which keeps following the
    /// player and is left untouched.
    ///
    /// While observing, player movement is locked and the swap is switched off. Control only returns when the blend
    /// back has finished, so nothing can happen while the player cannot see their own surroundings.
    ///
    /// With Dramatic Move on, the camera does not simply cut across: it starts above and behind the point's anchor, comes
    /// down onto it during the blend, and keeps creeping towards what it looks at while the player watches, the lens
    /// tightening a little. It starts above the anchor and ends just in front of it, so where it goes is decided by the
    /// anchor alone; an anchor placed above the floor keeps the whole move above the floor.
    ///
    /// Put this on the CinemachineCamera used for observing. Leave that component switched off in the scene.
    /// </summary>
    [RequireComponent(typeof(CinemachineCamera))]
    public class ObservationCameraController : MonoBehaviour
    {
        private enum ObservationState
        {
            Idle,
            Entering,
            Observing,
            Returning
        }

        private const string BuiltinFontName = "LegacyRuntime.ttf";
        private const int PromptFontSize = 64;

        //==================== REFERENCES =====================
        [Header("References")]
        [Tooltip("The player to lock while observing. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The brain that does the blending. Empty means the one on the main camera.")]
        [SerializeField] private CinemachineBrain brain;

        //==================== EXIT PROMPT =====================
        [Header("Exit Prompt")]
        [Tooltip("How far below the middle of the screen the exit prompt sits: 0 is the middle, 1 is the bottom edge. It stays there whatever field of view a point uses.")]
        [SerializeField, Range(0f, 1f)] private float promptScreenHeight = 0.88f;

        [Tooltip("How far in front of the observation camera the exit prompt is drawn, in world units. Close, so nothing in the view can cover it.")]
        [SerializeField, Min(0.5f)] private float promptDistance = 2f;

        [Tooltip("Size of the prompt text in world units per font pixel.")]
        [SerializeField, Min(0.0001f)] private float promptSize = 0.0045f;

        [Tooltip("Colour of the prompt text. Neutral, so it is not mistaken for the swap or a security warning.")]
        [SerializeField] private Color promptColor = new Color(0.88f, 0.9f, 0.88f, 1f);

        [Tooltip("Font of the prompt. Empty means Unity's built-in font; the levels use the game's interface font.")]
        [SerializeField] private Font promptFont;

        //==================== DRAMATIC MOVE =====================
        [Header("Dramatic Move")]
        [Tooltip("Bring the camera down onto each point from above and behind, then push in slowly while observing. Off: the camera goes straight to the anchor and holds still.")]
        [SerializeField] private bool dramaticMove;

        [Tooltip("How much higher than the anchor the camera starts, in world units.")]
        [SerializeField, Min(0f)] private float startHeight = 2.5f;

        [Tooltip("How much further back than the anchor the camera starts, along its line of sight, in world units.")]
        [SerializeField, Min(0f)] private float startDistance = 4f;

        [Tooltip("How far past the anchor, towards what it looks at, the camera has crept by the end of the move, in world units.")]
        [SerializeField, Min(0f)] private float pushIn = 1.5f;

        [Tooltip("Seconds the whole move takes, from pressing Observe. It slows down towards the end, so the last part is a slow creep.")]
        [SerializeField, Min(0.5f)] private float moveSeconds = 7f;

        [Tooltip("How many degrees the field of view narrows over the move.")]
        [SerializeField, Range(0f, 20f)] private float lensTighten = 5f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [Tooltip("Write each change of state to the Console.")]
        [SerializeField] private bool logChanges;

        [Tooltip("What the observation camera is doing right now.")]
        [ReadOnly, SerializeField] private ObservationState state = ObservationState.Idle;

        [Tooltip("The point being observed. Empty when not observing.")]
        [ReadOnly, SerializeField] private ObservationPoint currentPoint;

        private CinemachineCamera observationCamera;
        private CinemachineBlendDefinition gameplayBlend;
        private Behaviour[] lockedAbilities = new Behaviour[0];
        private TextMesh exitPrompt;
        private float stateEndsAt;

        // The dramatic move: where it starts and ends, what it looks at, and when it began.
        private Vector3 moveFrom;
        private Vector3 moveTo;
        private Vector3 moveLookAt;
        private float moveStartedAt;
        private float moveFieldOfView;
        private bool moving;

        /// <summary>True from entering until control is back with the player.</summary>
        public bool IsBusy => state != ObservationState.Idle;

        /// <summary>The point being observed, or null.</summary>
        public ObservationPoint CurrentPoint => currentPoint;

        /// <summary>The prompt shown while observing, or empty when it is hidden.</summary>
        public string ExitPromptText => exitPrompt != null && exitPrompt.gameObject.activeSelf ? exitPrompt.text : string.Empty;

        public PlaceholderPlayerController Player => player;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            observationCamera = GetComponent<CinemachineCamera>();
            observationCamera.enabled = false;

            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (brain == null && Camera.main != null)
            {
                brain = Camera.main.GetComponent<CinemachineBrain>();
            }

            if (player == null || brain == null)
            {
                Debug.LogWarning($"[{nameof(ObservationCameraController)}] '{name}' needs a player and a Cinemachine Brain. Assign them.", this);
            }
            else
            {
                gameplayBlend = brain.DefaultBlend;
                lockedAbilities = new Behaviour[]
                {
                    player.GetComponent<SwapAbility>(),
                    player.GetComponent<SwapFeedback>()
                };
            }

            exitPrompt = CreatePrompt();
        }

        private void OnDisable()
        {
            // Never leave the player locked, whatever ends this.
            if (IsBusy)
            {
                FinishReturning();
            }
        }

        // Uses real time, so a change of game speed can never leave the player stuck here.
        private void Update()
        {
            if (moving)
            {
                UpdateMove();
            }

            if (Time.unscaledTime < stateEndsAt)
            {
                return;
            }

            if (state == ObservationState.Entering)
            {
                SetState(ObservationState.Observing);
                exitPrompt.text = currentPoint != null ? currentPoint.ExitPrompt : string.Empty;
                exitPrompt.gameObject.SetActive(!string.IsNullOrEmpty(exitPrompt.text));
            }
            else if (state == ObservationState.Returning)
            {
                FinishReturning();
            }
        }

        //==================== PUBLIC API =====================
        /// <summary>Starts observing the given point. Refused while a transition is running. Returns true when it started.</summary>
        public bool Enter(ObservationPoint point)
        {
            if (IsBusy || point == null || player == null || brain == null || point.CameraAnchor == null)
            {
                return false;
            }

            currentPoint = point;
            SetPlayerLocked(point.LockPlayerControl);

            Vector3 anchor = point.CameraAnchor.position;
            Vector3 toTarget = point.LookTarget != null ? point.LookTarget.position - anchor : point.CameraAnchor.forward;
            transform.position = anchor;
            transform.rotation = Quaternion.LookRotation(toTarget, Vector3.up);
            SetFieldOfView(point.FieldOfView);

            moving = dramaticMove;
            if (moving)
            {
                Vector3 along = toTarget.normalized;
                moveLookAt = anchor + toTarget;
                moveFrom = anchor - along * startDistance + Vector3.up * startHeight;
                moveTo = anchor + along * Mathf.Min(pushIn, toTarget.magnitude * 0.5f);
                moveFieldOfView = point.FieldOfView;
                moveStartedAt = Time.unscaledTime;
                UpdateMove();
            }

            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, point.EnterTransitionDuration);
            observationCamera.enabled = true;

            stateEndsAt = Time.unscaledTime + point.EnterTransitionDuration;
            SetState(ObservationState.Entering);
            return true;
        }

        /// <summary>Starts the blend back to the gameplay camera. Control returns to the player when it has finished.</summary>
        public void Exit()
        {
            if (state != ObservationState.Entering && state != ObservationState.Observing)
            {
                return;
            }

            exitPrompt.gameObject.SetActive(false);

            // The camera holds where the move had got to, and the blend carries the view back from there.
            moving = false;
            float seconds = currentPoint != null ? currentPoint.ExitTransitionDuration : gameplayBlend.Time;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, seconds);
            observationCamera.enabled = false;

            stateEndsAt = Time.unscaledTime + seconds;
            SetState(ObservationState.Returning);
        }

        //==================== PRIVATE =====================
        // Down from above and behind onto the anchor, then a slow creep past it. Smooth at the start, slowing to a stop.
        private void UpdateMove()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - moveStartedAt) / moveSeconds);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            float settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 3f));

            // The height comes off quickly (during the blend), the distance more slowly, so it reads as a crane down and
            // then a push in, never as a slide.
            Vector3 position = Vector3.Lerp(moveFrom, moveTo, eased);
            position.y = Mathf.Lerp(moveFrom.y, moveTo.y, Mathf.Max(settle, eased));
            transform.position = position;
            transform.rotation = Quaternion.LookRotation(moveLookAt - position, Vector3.up);
            SetFieldOfView(moveFieldOfView - lensTighten * eased);

            if (t >= 1f)
            {
                moving = false;
            }
        }

        // The lens, with the exit prompt kept at the same place on screen whatever the field of view.
        private void SetFieldOfView(float fieldOfView)
        {
            LensSettings lens = observationCamera.Lens;
            lens.FieldOfView = fieldOfView;
            observationCamera.Lens = lens;

            float halfHeight = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * promptDistance;
            exitPrompt.transform.localPosition = new Vector3(0f, -halfHeight * promptScreenHeight, promptDistance);
        }

        private void FinishReturning()
        {
            moving = false;
            SetPlayerLocked(false);
            observationCamera.enabled = false;
            if (exitPrompt != null)
            {
                exitPrompt.gameObject.SetActive(false);
            }

            if (brain != null)
            {
                brain.DefaultBlend = gameplayBlend;
            }

            currentPoint = null;
            SetState(ObservationState.Idle);
        }

        private void SetPlayerLocked(bool locked)
        {
            if (player == null)
            {
                return;
            }

            player.ControlLocked = locked;
            foreach (Behaviour ability in lockedAbilities)
            {
                if (ability != null)
                {
                    ability.enabled = !locked;
                }
            }
        }

        private void SetState(ObservationState next)
        {
            state = next;
            if (logChanges)
            {
                Debug.Log($"[{nameof(ObservationCameraController)}] {next}" + (currentPoint != null ? $" '{currentPoint.name}'" : string.Empty), this);
            }
        }

        private TextMesh CreatePrompt()
        {
            var holder = new GameObject("Exit Prompt");
            holder.transform.SetParent(transform, false);
            holder.transform.localPosition = Vector3.forward * promptDistance;
            holder.layer = LayerMask.NameToLayer("Ignore Raycast");

            TextMesh text = holder.AddComponent<TextMesh>();
            Font font = promptFont != null ? promptFont : Resources.GetBuiltinResource<Font>(BuiltinFontName);
            text.font = font;
            holder.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            text.fontSize = PromptFontSize;
            text.characterSize = promptSize;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = promptColor;

            holder.SetActive(false);
            return text;
        }
    }
}
