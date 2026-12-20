using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The vertical escape at the end of Sector Pursuit: the first wall run, the first wall jump, the continuous climb
    /// between opposing curved walls, the fall recovery and the arrival on the upper platform. The climbing itself is
    /// entirely the player controller's own wall run and wall jump on real geometry; this only stages it:
    ///
    /// - The ascent camera takes over in the tunnel. The first wall contact pushes in, then pulls back to show the height
    ///   (and the drones below). The first wall jump pushes in slowly, holds after the catch, and eases back.
    ///   (Slow motion is the SlowMotionMoment boxes' job, so time is only ever changed in one place.)
    /// - The [W] WALL JUMP prompt is wanted only while the player wall runs inside the first transfer box, until the
    ///   transfer has worked (TutorialGuide asks through IHintCondition).
    /// - A fall (landing anywhere below the exit after the climb began) fades out, puts the player back in front of the
    ///   first wall, runs them up to it in slow motion and then freezes time with HOLD RUN + RIGHT TO CONTINUE until
    ///   exactly that is held. Nothing can fall while frozen; pausing is respected; normal time always comes back.
    /// - The drones hunt all the way up: being reached by one fails the room (CONTAINED) like anywhere else in the chase,
    ///   and the climb starts over at the first wall. Every attempt gets its slow motion back, after a fall or a catch.
    /// - The backdrop starts with the climb and stops at the platform.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class WallRunAscent : MonoBehaviour, TutorialGuide.IHintCondition
    {
        /// <summary>Where the climb is.</summary>
        public enum AscentState
        {
            Waiting,
            Approach,
            Climbing,
            Recovering,
            Frozen,
            Done
        }

        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The camera of the climb. It takes over once the player passes Camera From.")]
        [SerializeField] private CinemachineCamera ascentCamera;

        [Tooltip("The drones, put back behind the player after a fall.")]
        [SerializeField] private List<SecurityDrone> drones = new List<SecurityDrone>();

        [Tooltip("At the first wall contact, drones further back than this (and out of view) come up to it, so they are glimpsed below.")]
        [SerializeField, Min(0f)] private float glimpseGap = 7f;

        [Tooltip("The moving backdrop behind the shaft.")]
        [SerializeField] private VerticalBackdrop backdrop;

        [Tooltip("The tutorial, so its prompts can show again after a fall.")]
        [SerializeField] private TutorialGuide guide;

        //==================== PLACES =====================
        [Header("Places")]
        [Tooltip("The ascent camera takes over once the player passes this along X (the tunnel).")]
        [SerializeField] private Transform cameraFrom;

        [Tooltip("The first wall's face. Its X decides which side of the shaft the player is on.")]
        [SerializeField] private Transform shaftCenter;

        [Tooltip("The upper platform's floor. Standing at this height again ends the climb.")]
        [SerializeField] private Transform exitLevel;

        [Tooltip("Where a fall puts the player back (feet), facing the first wall.")]
        [SerializeField] private Transform recoveryStart;

        [Tooltip("Where the slow-motion run up stops and waits for the keys (feet), just before the first wall's curve.")]
        [SerializeField] private Transform recoveryHold;

        [Tooltip("The first transfer: while the player wall runs inside this box, the wall jump prompt shows.")]
        [SerializeField] private BoxCollider firstTransfer;

        [Tooltip("Which way the first wall is, along X: +1 to the right. The recovery asks for that direction key.")]
        [SerializeField] private float wallSign = 1f;

        //==================== SLOW MOTION =====================
        [Header("Slow Motion")]
        [Tooltip("The Wall Run Start moment at the first wall. Once per attempt.")]
        [SerializeField] private SlowMotionMoment firstContactMoment;

        [Tooltip("The Before Wall Jump moment at the first transfer. Once per attempt.")]
        [SerializeField] private SlowMotionMoment firstJumpMoment;

        [Tooltip("The moment off the top of the last wall. Once per attempt.")]
        [SerializeField] private SlowMotionMoment offTheTopMoment;

        [Tooltip("Game speed of the slow-motion run up after a fall.")]
        [SerializeField, Range(0.1f, 1f)] private float recoveryScale = 0.3f;

        [Tooltip("Speed of the run up after a fall, in units per second: the player's run.")]
        [SerializeField, Min(1f)] private float runUpSpeed = 7.6f;

        //==================== CAMERA =====================
        [Header("Camera")]
        [Tooltip("First contact: how far the camera pushes in (negative), then how far it pulls back to show the height.")]
        [SerializeField] private float contactPushIn = -3f;

        [SerializeField] private float contactPullBack = 7f;

        [Tooltip("First wall jump: how far the camera pushes in during the jump.")]
        [SerializeField] private float jumpPushIn = -4f;

        [Tooltip("First wall jump: real seconds what is left of the first-contact pull back takes to ease away, so the jump's push in takes over instead of being cancelled by it.")]
        [SerializeField, Min(0.01f)] private float jumpTakeOverSeconds = 0.5f;

        //==================== HINT NAMES =====================
        [Header("Hint Names")]
        [SerializeField] private string wallJumpHint = "Wall Jump";

        [SerializeField] private string recoveryHint = "Hold To Continue";

        //==================== DEBUG =====================
        [Header("Debug")]
        [SerializeField] private bool logAscent;

        [ReadOnly, SerializeField] private AscentState state = AscentState.Waiting;
        [ReadOnly, SerializeField] private bool firstContactDone;
        [ReadOnly, SerializeField] private bool firstTransferDone;
        [ReadOnly, SerializeField] private int falls;
        [ReadOnly, SerializeField] private int wallTransfers;

        private CameraWallRunFraming framing;
        private CharacterFacing facing;
        private PlayerAnimationDriver driver;
        private Animator animator;
        private CharacterController body;
        private float normalFixedDeltaTime;
        private bool wasWallRunning;
        private bool jumpedFromFirstTransfer;
        private float lastWallSide;

        public AscentState State => state;

        public bool FirstTransferDone => firstTransferDone;

        public int Falls => falls;

        /// <summary>Wall jumps that reached the opposite wall during the climb.</summary>
        public int WallTransfers => wallTransfers;

        public float ExitY => exitLevel != null ? exitLevel.position.y : float.PositiveInfinity;

        public Transform RecoveryHold => recoveryHold;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (player != null)
            {
                facing = player.GetComponentInChildren<CharacterFacing>();
                driver = player.GetComponentInChildren<PlayerAnimationDriver>();
                animator = player.GetComponentInChildren<Animator>();
                body = player.GetComponent<CharacterController>();
            }

            if (ascentCamera != null)
            {
                framing = ascentCamera.GetComponent<CameraWallRunFraming>();
                ascentCamera.enabled = false;
            }

            normalFixedDeltaTime = Time.fixedDeltaTime;
        }

        private void OnEnable()
        {
            if (player != null)
            {
                player.WallJumped += OnWallJumped;
            }
        }

        private void OnDisable()
        {
            if (player != null)
            {
                player.WallJumped -= OnWallJumped;
            }

            // Never leave the game frozen or slowed.
            if (state == AscentState.Frozen || state == AscentState.Recovering)
            {
                RestoreTime();
            }
        }

        private void Start()
        {
            foreach (RoomReset room in FindObjectsByType<RoomReset>(FindObjectsSortMode.None))
            {
                room.WasReset += OnRoomReset;
            }
        }

        private void Update()
        {
            if (player == null)
            {
                return;
            }

            KeepFrozen();
            UpdateCamera();

            bool wallRunning = player.IsWallRunning;
            switch (state)
            {
                case AscentState.Waiting:
                case AscentState.Approach:
                    state = InShaftArea() ? AscentState.Approach : AscentState.Waiting;
                    if (wallRunning && InShaftArea())
                    {
                        BeginClimb();
                    }

                    break;
                case AscentState.Climbing:
                    if (wallRunning && !wasWallRunning)
                    {
                        OnCaughtWall();
                    }

                    if (player.IsGrounded && !wallRunning)
                    {
                        if (player.transform.position.y >= ExitY - 0.6f)
                        {
                            Arrive();
                        }
                        else if (player.isActiveAndEnabled)
                        {
                            StartCoroutine(Recover());
                        }
                    }

                    break;
            }

            wasWallRunning = wallRunning;
        }

        private void LateUpdate()
        {
            KeepFrozen();
        }

        //==================== CLIMB =====================
        private bool InShaftArea()
        {
            return cameraFrom != null && player.transform.position.x >= cameraFrom.position.x && state != AscentState.Done;
        }

        private float SideOf(Vector3 position)
        {
            return shaftCenter != null ? Mathf.Sign(position.x - shaftCenter.position.x) : 1f;
        }

        private void BeginClimb()
        {
            state = AscentState.Climbing;
            lastWallSide = SideOf(player.transform.position);
            if (backdrop != null)
            {
                backdrop.Begin();
            }

            if (!firstContactDone)
            {
                firstContactDone = true;

                // The glimpse: drones still out of view come up behind, into the tunnel mouth, for the pull back to find.
                foreach (SecurityDrone drone in drones)
                {
                    if (drone != null && drone.Gap > glimpseGap && !drone.IsVisible() && drone.State != SecurityDrone.DroneState.Dormant)
                    {
                        drone.PlaceBehindPlayer(glimpseGap);
                    }
                }

                if (framing != null)
                {
                    framing.Pulse(contactPushIn, 0f, 0.25f, 0.9f, 0.6f);
                    framing.Pulse(contactPullBack, 1.1f, 1.2f, 1.6f, 1.8f);
                }
            }

            Log("climb began");
        }

        private void OnWallJumped()
        {
            if (state != AscentState.Climbing)
            {
                return;
            }

            // The first wall jump of the climb is the first transfer, wherever exactly it was made from.
            jumpedFromFirstTransfer = !firstTransferDone;
            if (jumpedFromFirstTransfer && framing != null)
            {
                // The climb can reach the first transfer while the first-contact pull back is still out. Ease that away
                // so the camera moves in for the jump, instead of the two cancelling out until the wall is caught.
                framing.ReleasePulses(jumpTakeOverSeconds);
                framing.Pulse(jumpPushIn, 0f, 1.2f, 1.3f, 1.1f);
            }
        }

        // A wall caught after a wall jump, on the other side of the shaft, is a transfer.
        private void OnCaughtWall()
        {
            float side = SideOf(player.transform.position);
            if (side != lastWallSide)
            {
                wallTransfers++;
                firstTransferDone = true;

                Log($"transfer {wallTransfers} caught");
            }

            jumpedFromFirstTransfer = false;
            lastWallSide = side;
        }

        private void Arrive()
        {
            state = AscentState.Done;
            if (backdrop != null)
            {
                backdrop.Finish();
            }

            // The drones keep after the protagonist across the platform until the endpoint takes over.
            Log("on the upper platform");
        }

        //==================== RECOVERY =====================
        private IEnumerator Recover()
        {
            state = AscentState.Recovering;
            falls++;
            Log($"fell (fall {falls}); back to the first wall");
            SlowMotionMoment.CancelActive();
            if (framing != null)
            {
                framing.ClearPulses();
            }

            FacilityUI ui = FacilityUI.Current;
            player.enabled = false;
            if (driver != null)
            {
                driver.enabled = false;
            }

            if (ui != null)
            {
                ui.FadeToDark(0.25f);
            }

            yield return WaitReal(0.3f);

            // In the dark: back to the start, facing the wall, the drones back behind.
            Place(recoveryStart.position);
            player.ResetMotion();
            if (facing != null)
            {
                facing.enabled = false;
                facing.SnapTo(wallSign);
            }

            if (ascentCamera != null)
            {
                ascentCamera.PreviousStateIsValid = false;
            }

            foreach (SecurityDrone drone in drones)
            {
                if (drone != null)
                {
                    drone.PlaceBehindPlayer(9f);
                }
            }

            RearmMoments();
            if (guide != null)
            {
                guide.Rearm(wallJumpHint);
            }

            // The run up, in slow motion, to just before the curve.
            SetScale(recoveryScale);
            if (ui != null)
            {
                ui.FadeFromDark(0.35f);
            }

            if (animator != null)
            {
                animator.SetBool("IsGrounded", true);
                animator.SetFloat("Speed", runUpSpeed);
                animator.CrossFadeInFixedTime("Locomotion", 0.1f);
            }

            float holdX = recoveryHold.position.x;
            while ((holdX - player.transform.position.x) * wallSign > 0.02f)
            {
                float step = Mathf.Min(runUpSpeed * Time.deltaTime, Mathf.Abs(holdX - player.transform.position.x));
                if (body != null && body.enabled)
                {
                    body.Move(new Vector3(step * wallSign, -2f * Time.deltaTime, 0f));
                }

                if (animator != null)
                {
                    animator.SetFloat("Speed", runUpSpeed);
                }

                yield return null;
            }

            // Frozen mid-stride until run and the direction toward the wall are held.
            state = AscentState.Frozen;
            SetScale(0f);
            player.RunAction.Enable();
            player.MoveAction.Enable();
            Log("waiting for run + direction");
            while (!RecoveryKeysHeld())
            {
                yield return null;
            }

            RestoreTime();
            if (driver != null)
            {
                driver.enabled = true;
            }

            if (facing != null)
            {
                facing.SnapTo(wallSign);
                facing.enabled = true;
            }

            player.enabled = true;
            state = AscentState.Approach;
            wasWallRunning = false;
            Log("resumed");
        }

        private bool RecoveryKeysHeld()
        {
            FacilityUI ui = FacilityUI.Current;
            if (ui != null && ui.IsPaused)
            {
                return false;
            }

            return player.RunAction.IsPressed() && player.MoveAction.ReadValue<float>() * wallSign > 0.5f;
        }

        // A pause sets time back to normal when it ends; while waiting for the keys, time stays stopped.
        private void KeepFrozen()
        {
            if (state != AscentState.Frozen)
            {
                return;
            }

            FacilityUI ui = FacilityUI.Current;
            if ((ui == null || !ui.IsPaused) && Time.timeScale != 0f)
            {
                Time.timeScale = 0f;
            }
        }

        private void SetScale(float scale)
        {
            Time.timeScale = scale;
            Time.fixedDeltaTime = normalFixedDeltaTime * Mathf.Max(scale, 0.01f);
        }

        private void RestoreTime()
        {
            Time.timeScale = 1f;
            Time.fixedDeltaTime = normalFixedDeltaTime;
        }

        private void Place(Vector3 feet)
        {
            bool wasEnabled = body != null && body.enabled;
            if (body != null)
            {
                body.enabled = false;
            }

            player.transform.position = feet + Vector3.up * (player.transform.position.y - FeetY());
            if (body != null)
            {
                body.enabled = wasEnabled;
            }
        }

        // The height of the player's feet: the bottom of the controller capsule.
        private float FeetY()
        {
            if (body == null)
            {
                return player.transform.position.y;
            }

            return player.transform.position.y + body.center.y - body.height * 0.5f;
        }

        // The restart key in the shaft: the room's own reset has put the player back; the climb starts over.
        private void OnRoomReset()
        {
            if (state == AscentState.Climbing || state == AscentState.Approach)
            {
                SlowMotionMoment.CancelActive();
                if (framing != null)
                {
                    framing.ClearPulses();
                }

                RearmMoments();
                state = AscentState.Waiting;
            }
        }

        // A new attempt: every slow motion of the climb may play once more.
        private void RearmMoments()
        {
            foreach (SlowMotionMoment moment in new[] { firstContactMoment, firstJumpMoment, offTheTopMoment })
            {
                if (moment != null)
                {
                    moment.Rearm();
                }
            }
        }

        //==================== CAMERA =====================
        private void UpdateCamera()
        {
            if (ascentCamera == null)
            {
                return;
            }

            bool wanted = cameraFrom != null && player.transform.position.x >= cameraFrom.position.x - (ascentCamera.enabled ? 1.5f : 0f);
            if (wanted && !ascentCamera.enabled)
            {
                ascentCamera.enabled = true;
                ascentCamera.Prioritize();
            }
            else if (!wanted && ascentCamera.enabled)
            {
                ascentCamera.enabled = false;
            }
        }

        //==================== HINTS =====================
        public bool IsHintWanted(string hintName)
        {
            if (hintName == recoveryHint)
            {
                return state == AscentState.Frozen;
            }

            if (hintName == wallJumpHint)
            {
                return state == AscentState.Climbing && !firstTransferDone && player.IsWallRunning && player.SurfaceSpeed > 0f
                       && firstTransfer != null && firstTransfer.bounds.Contains(player.transform.position + Vector3.up * 0.5f);
            }

            return true;
        }

        private static IEnumerator WaitReal(float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until)
            {
                yield return null;
            }
        }

        private void Log(string message)
        {
            if (logAscent)
            {
                Debug.Log($"[{nameof(WallRunAscent)}] {message}.", this);
            }
        }
    }
}
