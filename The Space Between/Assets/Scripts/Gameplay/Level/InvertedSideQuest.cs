using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The optional inverted world reached from Level 4's shaft (Room 05).
    ///
    /// The way in: swapping with the decoy crate (Reveal Crate) opens a distortion at the platform the player lands on.
    /// Walking into it turns the view over and puts the player in the inverted area, where their own gravity points up
    /// (PlaceholderPlayerController.GravityInverted). Nothing pulls the player in: the platform can be left as before.
    ///
    /// The ways out: the reset key (R), from anywhere in the area, or the second distortion at the end of its route. Both put
    /// the player back beside the first distortion with gravity, camera and sound as they were. The shaft is never touched, so
    /// its crates stay where the player left them. The reset key leaves the distortion open for another try; finishing the
    /// route closes it for good. Restarting the shaft closes it until the crate is swapped again.
    ///
    /// Falling in the area is the usual "position lost" return, to the start of the area (its own Room Reset): it has no
    /// checkpoints. The way back is shown on arrival and after every fall, and from the third fall on it stays. Only the
    /// player's gravity is turned over, never the project's physics; the area's crates carry their own upward pull.
    ///
    /// Keep this object outside the rooms that Room Activation switches. The area may stay on in the saved scene, like the rooms:
    /// it runs first and switches the area off before anything in it wakes up.
    /// </summary>
    [DefaultExecutionOrder(-300)]
    public sealed class InvertedSideQuest : MonoBehaviour, TutorialGuide.IHintCondition
    {
        public enum Stage
        {
            Closed,
            Open,
            Passing,
            Inside,
            Completed
        }

        private const float OpenAudio = 22000f;
        private const float QuarterTurn = 90f;
        private const float HeldKeyThreshold = 0.1f;
        private const float HeldKeySeconds = 2f;    // A key that is never let go cannot lock the player for longer than this.

        private static readonly int AmountId = Shader.PropertyToID("_Amount");

        //==================== THE SHAFT =====================
        [Header("The Shaft")]
        [Tooltip("Swapping with this crate, so that the player ends up beside Return Point, opens the distortion.")]
        [SerializeField] private Swappable revealCrate;

        [Tooltip("The shaft's Room Reset. Restarting it closes the distortion until the crate is swapped again.")]
        [SerializeField] private RoomReset shaftReset;

        [Tooltip("The distortion that leads into the inverted area.")]
        [SerializeField] private Renderer entryDistortion;

        [Tooltip("Where the player stands when they come back (feet), beside the distortion.")]
        [SerializeField] private Transform returnPoint;

        //==================== THE INVERTED AREA =====================
        [Header("The Inverted Area")]
        [Tooltip("Everything in the inverted area. Off until the player enters, and off again when they leave.")]
        [SerializeField] private GameObject area;

        [Tooltip("The space the area takes up. A player found outside it (restarted from the pause menu, for example) is put upright again.")]
        [SerializeField] private BoxCollider areaBounds;

        [Tooltip("The area's own Room Reset. Its entry point is where the player arrives, and it puts the area's crates back.")]
        [SerializeField] private RoomReset areaReset;

        [Tooltip("The distortion at the end of the route.")]
        [SerializeField] private Renderer exitDistortion;

        //==================== VIEW =====================
        [Header("View")]
        [SerializeField] private CinemachineCamera gameplayCamera;

        [Tooltip("A copy of the gameplay camera that frames the player the other way up. Inside the area, so it is only live there.")]
        [SerializeField] private CinemachineCamera areaCamera;

        [Tooltip("Covers the whole view and twists it while the player passes through.")]
        [SerializeField] private Renderer viewDistortion;

        //==================== TIMING =====================
        [Header("Timing")]
        [Tooltip("Seconds the distortion takes to form, and to close.")]
        [SerializeField, Min(0.1f)] private float formSeconds = 1.6f;

        [Tooltip("How close the player's middle must come to the middle of a distortion to pass through it, in units.")]
        [SerializeField, Min(0.1f)] private float passDistance = 0.55f;

        [Tooltip("Seconds of the turn on each side. Both, and the moment of dark between them, make up the whole passage.")]
        [SerializeField, Min(0.1f)] private float turnSeconds = 1.1f;

        [Tooltip("How far the camera moves in during the turn, in units.")]
        [SerializeField, Min(0f)] private float moveIn = 14f;

        [Tooltip("Seconds the way back is shown for after arriving, and after a fall.")]
        [SerializeField, Min(0f)] private float hintSeconds = 7f;

        [Tooltip("After this many falls, counted over every visit, the way back is shown and stays.")]
        [SerializeField, Min(1)] private int fallsBeforeLastingHint = 3;

        [Tooltip("The name of the Tutorial Guide hint that stays. Every other hint of this object is the one shown on arrival.")]
        [SerializeField] private string lastingHint = "Press To Return";

        //==================== SOUND =====================
        [Header("Sound")]
        [Tooltip("Plays as the distortion forms.")]
        [SerializeField] private AudioSource formSound;

        [Tooltip("Plays while the player passes through.")]
        [SerializeField] private AudioSource passSound;

        [Tooltip("A quiet, distant sound heard now and then in the inverted area.")]
        [SerializeField] private AudioSource distantSound;

        [Tooltip("Shortest and longest wait between two distant sounds, in seconds.")]
        [SerializeField] private Vector2 distantWait = new Vector2(9f, 17f);

        [Tooltip("The highest pitch let through while standing at a distortion, in the inverted area, and during the passage, in hertz. 22000 is unmuffled.")]
        [SerializeField] private Vector3 muffledTo = new Vector3(2600f, 5200f, 500f);

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private Stage stage;

        [ReadOnly, SerializeField, Range(0f, 1f)] private float formed;

        [ReadOnly, SerializeField] private int falls;

        private PlaceholderPlayerController player;
        private Swappable body;
        private SwapAbility swap;
        private CharacterFacing facing;
        private CinemachineBrain brain;
        private AudioLowPassFilter muffler;
        private MaterialPropertyBlock block;
        private float hintFrom;
        private float nextDistantSound;

        public Stage CurrentStage => stage;

        /// <summary>How far the distortion in the shaft has formed, from 0 (none) to 1 (open).</summary>
        public float Formed => formed;

        /// <summary>How often the player has fallen in the inverted area, over all their visits to it.</summary>
        public int Falls => falls;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            block = new MaterialPropertyBlock();
            player = FindAnyObjectByType<PlaceholderPlayerController>();
            if (player != null)
            {
                body = player.GetComponent<Swappable>();
                swap = player.GetComponent<SwapAbility>();
                facing = player.GetComponentInChildren<CharacterFacing>();
            }

            brain = Camera.main != null ? Camera.main.GetComponent<CinemachineBrain>() : null;
            area.SetActive(false);
            viewDistortion.gameObject.SetActive(false);

            // It covers the screen wherever it stands, so it must never be skipped as out of view.
            viewDistortion.localBounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            ShowEntry(0f);
            if (body == null || swap == null || brain == null)
            {
                Debug.LogWarning($"[{nameof(InvertedSideQuest)}] No player or no camera with a Cinemachine Brain found, so the side quest stays closed.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            swap.SwapCompleted += OnSwapped;
            shaftReset.WasReset += OnShaftReset;
            areaReset.WasReset += OnAreaReset;
        }

        private void OnDisable()
        {
            if (swap != null)
            {
                swap.SwapCompleted -= OnSwapped;
            }

            if (shaftReset != null)
            {
                shaftReset.WasReset -= OnShaftReset;
            }

            if (areaReset != null)
            {
                areaReset.WasReset -= OnAreaReset;
            }
        }

        private void Update()
        {
            UpdateEntry();
            UpdateMuffling();
            if (stage == Stage.Inside)
            {
                UpdateInside();
            }
            else if (stage == Stage.Open && formed >= 1f && !Busy && Reached(entryDistortion))
            {
                StartCoroutine(Pass(Stage.Inside));
            }
        }

        //==================== THE DISTORTION IN THE SHAFT =====================
        // Swapping back with the same crate leaves the player on the far platform, which opens nothing.
        private void OnSwapped(Swappable crate)
        {
            if (stage != Stage.Closed || crate != revealCrate || Distance(body.Position, returnPoint) > Distance(crate.Position, returnPoint))
            {
                return;
            }

            stage = Stage.Open;
            Play(formSound);
        }

        private void OnShaftReset()
        {
            if (stage == Stage.Inside)
            {
                PutUpright();
            }

            if (stage == Stage.Open)
            {
                stage = Stage.Closed;
            }
        }

        private void UpdateEntry()
        {
            bool open = stage == Stage.Open || stage == Stage.Passing || stage == Stage.Inside;
            float target = open ? 1f : 0f;
            if (!Mathf.Approximately(formed, target))
            {
                ShowEntry(Mathf.MoveTowards(formed, target, Time.deltaTime / formSeconds));
            }
        }

        private void ShowEntry(float amount)
        {
            formed = amount;
            entryDistortion.gameObject.SetActive(amount > 0f);
            SetAmount(entryDistortion, Mathf.SmoothStep(0f, 1f, amount));
        }

        //==================== IN THE INVERTED AREA =====================
        private void UpdateInside()
        {
            if (Time.time >= nextDistantSound)
            {
                nextDistantSound = Time.time + Random.Range(distantWait.x, distantWait.y);
                Play(distantSound);
            }

            if (Busy)
            {
                return;
            }

            // Moved out of the area by something else, such as a section key. A fall also leaves it for a moment, but that is
            // already on its way back to the arrival and counts as busy.
            if (!areaBounds.bounds.Contains(player.transform.position))
            {
                PutUpright();
                return;
            }

            if (areaReset.ResetAction.WasPressedThisFrame())
            {
                StartCoroutine(Pass(Stage.Open));
            }
            else if (Reached(exitDistortion))
            {
                StartCoroutine(Pass(Stage.Completed));
            }
        }

        // The area also resets once on arrival, which is part of passing through and not a fall.
        private void OnAreaReset()
        {
            if (stage == Stage.Inside)
            {
                falls++;
                hintFrom = Time.time;
            }
        }

        /// <summary>The way back is shown for a moment after arriving and after each fall, and from the third fall on it stays.</summary>
        public bool IsHintWanted(string hintName)
        {
            if (stage != Stage.Inside)
            {
                return false;
            }

            return hintName == lastingHint ? falls >= fallsBeforeLastingHint : Time.time - hintFrom < hintSeconds;
        }

        //==================== PASSING THROUGH =====================
        // Half a turn of the view with the move between the two places hidden in the middle of it. The player is turned over in
        // that moment too, so they look the same just before and just after.
        private IEnumerator Pass(Stage arriveAs)
        {
            bool entering = arriveAs == Stage.Inside;
            stage = Stage.Passing;
            FacilityUI ui = FacilityUI.Current;
            ui?.SetCutscene(true);
            player.ResetMotion();

            // Someone who leaves in mid-air hangs there while the view turns, instead of falling on.
            player.enabled = player.IsGrounded;
            Play(passSound);

            Transform centre = entering ? entryDistortion.transform : arriveAs == Stage.Completed ? exitDistortion.transform : player.transform;
            yield return Turn(entering ? gameplayCamera : areaCamera, centre.position, true, ui);

            // In the dark: one place is left and the other made ready.
            player.enabled = true;
            CinemachineBlendDefinition usualBlend = brain.DefaultBlend;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            if (entering)
            {
                area.SetActive(true);
                yield return null;
                player.GravityInverted = true;
                areaReset.ResetRoom();
                areaCamera.Prioritize();
            }
            else
            {
                LeaveArea();
                StandAt(returnPoint.position);
            }

            if (facing != null)
            {
                facing.SnapTo(player.Facing.x);
            }

            CinemachineCamera arriving = entering ? areaCamera : gameplayCamera;
            arriving.PreviousStateIsValid = false;

            // The view only opens on a player who already stands in the new place.
            float giveUp = Time.time + 1f;
            yield return null;
            while (!player.IsGrounded && Time.time < giveUp)
            {
                yield return null;
            }

            brain.DefaultBlend = usualBlend;
            yield return Turn(arriving, player.transform.position, false, ui);

            stage = arriveAs;

            // Left and right have changed places, so a direction still held from before is not followed until it is let go.
            giveUp = Time.time + HeldKeySeconds;
            while (Mathf.Abs(player.MoveAction.ReadValue<float>()) > HeldKeyThreshold && Time.time < giveUp)
            {
                yield return null;
            }

            hintFrom = Time.time;
            nextDistantSound = Time.time + distantWait.x;
            ui?.SetCutscene(false);
        }

        // One half of the turn: the view moves in, rolls a quarter turn and twists into the dark, or comes out of it.
        private IEnumerator Turn(CinemachineCamera view, Vector3 centre, bool goingIn, FacilityUI ui)
        {
            CinemachineRecomposer roll = view.GetComponent<CinemachineRecomposer>();
            CameraWallRunFraming framing = view.GetComponent<CameraWallRunFraming>();
            viewDistortion.transform.position = centre;
            viewDistortion.gameObject.SetActive(true);
            framing.ClearPulses();
            framing.Pulse(-moveIn, 0f, goingIn ? turnSeconds : 0.01f, goingIn ? 1f : 0f, goingIn ? 0.01f : turnSeconds);
            if (!goingIn)
            {
                ui?.FadeFromDark(turnSeconds * 0.5f);
            }

            bool darkening = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime / turnSeconds)
            {
                float part = goingIn ? t : 1f - t;
                roll.Dutch = part * part * (goingIn ? QuarterTurn : -QuarterTurn);
                SetAmount(viewDistortion, part * part);
                if (goingIn && !darkening && t > 0.65f)
                {
                    darkening = true;
                    ui?.FadeToDark(turnSeconds * 0.3f);
                }

                yield return null;
            }

            roll.Dutch = 0f;
            framing.ClearPulses();
            viewDistortion.gameObject.SetActive(goingIn);
            SetAmount(viewDistortion, goingIn ? 1f : 0f);
        }

        // Another room took the player, for example Restart in the pause menu. It put their standing point in the right place while
        // they were the other way up, so that point is kept and the player is stood on it the right way up.
        private void PutUpright()
        {
            Physics.SyncTransforms();
            Vector3 feet = body.Anchor;
            LeaveArea();
            StandAt(feet);
            stage = Stage.Open;
        }

        private void StandAt(Vector3 feet)
        {
            Physics.SyncTransforms();
            body.MoveTo(feet + (body.Position - body.Anchor));
        }

        private void LeaveArea()
        {
            player.GravityInverted = false;
            viewDistortion.gameObject.SetActive(false);
            area.SetActive(false);
            gameplayCamera.PreviousStateIsValid = false;
        }

        //==================== SOUND =====================
        // Everything is heard as if through something solid: a little near a distortion and in the area, strongly in between.
        private void UpdateMuffling()
        {
            float target = OpenAudio;
            if (stage == Stage.Passing)
            {
                target = muffledTo.z;
            }
            else if (stage == Stage.Inside)
            {
                target = muffledTo.y;
            }
            else if (stage == Stage.Open)
            {
                float near = Mathf.InverseLerp(6f, 1f, Distance(body.Center, entryDistortion.transform)) * formed;
                target = Mathf.Lerp(OpenAudio, muffledTo.x, Mathf.Sqrt(near));
            }

            if (muffler == null)
            {
                if (target >= OpenAudio)
                {
                    return;
                }

                // Added to the listener only once it is needed, so the level's camera is not changed.
                muffler = brain.GetComponent<AudioLowPassFilter>();
                muffler = muffler != null ? muffler : brain.gameObject.AddComponent<AudioLowPassFilter>();
                muffler.cutoffFrequency = OpenAudio;
            }

            muffler.cutoffFrequency = Mathf.Lerp(muffler.cutoffFrequency, target, 1f - Mathf.Exp(-5f * Time.deltaTime));
            muffler.enabled = target < OpenAudio || muffler.cutoffFrequency < OpenAudio * 0.98f;
        }

        private static void Play(AudioSource source)
        {
            if (source != null && source.clip != null)
            {
                source.Play();
            }
        }

        //==================== HELPERS =====================
        // The interface has the player (paused, "position lost", a cutscene), or a swap is still under way.
        private bool Busy => GameplayHold.Active || swap.IsSwapping || swap.IsGesturing;

        private bool Reached(Renderer distortion)
        {
            return Distance(body.Center, distortion.transform) < passDistance;
        }

        private static float Distance(Vector3 from, Transform to)
        {
            return Vector2.Distance(from, to.position);
        }

        private void SetAmount(Renderer target, float amount)
        {
            target.GetPropertyBlock(block);
            block.SetFloat(AmountId, amount);
            target.SetPropertyBlock(block);
        }
    }
}
