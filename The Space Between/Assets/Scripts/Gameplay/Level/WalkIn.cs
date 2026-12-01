using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A level that opens on the protagonist walking in, instead of simply standing there: a short cutscene.
    /// 1. A held camera frames the way in while the loading screen clears; the protagonist is already walking, from Start At
    ///    (out of the light, in the passage they arrived through).
    /// 2. They come in at a run, ease down to a walk for the last metres and stop at Stop At.
    /// 3. A moment standing, then the camera goes back to the gameplay camera and control returns.
    ///
    /// It plays once, when the level begins at its first room: loaded from the level before, by Continue at the first room,
    /// or opened directly with the player near Stop At. Loaded at a later room it is skipped, and a restart of the room
    /// afterwards never plays it again. The walk is moved by this script with the player controller switched off, as in
    /// the other cutscenes, so the controller is unchanged. Real time throughout.
    /// </summary>
    public sealed class WalkIn : MonoBehaviour
    {
        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        //==================== WALK =====================
        [Header("Walk")]
        [Tooltip("Where the walk starts, at the feet: out of view or in the dark of the way in.")]
        [SerializeField] private Transform startAt;

        [Tooltip("Where the protagonist stops, at the feet. Control returns here.")]
        [SerializeField] private Transform stopAt;

        [Tooltip("How fast the protagonist comes in, in units per second. 6 is the player's own run (the Fast Run clip at its matched speed); the Animator always gets the real speed, so the clip matches the feet.")]
        [SerializeField, Min(0.5f)] private float enterSpeed = 6f;

        [Tooltip("The walk at the end, in units per second. 1.58 is the Walking clip's own speed.")]
        [SerializeField, Min(0.5f)] private float endWalkSpeed = 1.58f;

        [Tooltip("How far before Stop At the protagonist is down to the walk, in metres. 0 runs straight to the stop.")]
        [SerializeField, Min(0f)] private float endWalkDistance = 2f;

        [Tooltip("How quickly the run slows to the walk, in units per second squared. Lower is a longer, softer slowing.")]
        [SerializeField, Min(1f)] private float slowing = 4f;

        [Tooltip("Opened directly (no loading screen), it plays when the player starts this close to Stop At, or anywhere on the way in between Start At and Stop At.")]
        [SerializeField, Min(0.5f)] private float startRadius = 8f;

        [Tooltip("Optional: a door on the way in, open at the start, that closes behind the protagonist once they are Close Behind metres past it. Shut from the start when the walk is skipped.")]
        [SerializeField] private AccessDoor doorBehind;

        [SerializeField, Min(0f)] private float closeBehind = 1.5f;

        //==================== CAMERA =====================
        [Header("Camera")]
        [Tooltip("The held camera of the cutscene, framing the way in. Left switched off in the scene. Empty: the gameplay camera follows the walk.")]
        [SerializeField] private CinemachineCamera holdCamera;

        //==================== TIMING =====================
        [Header("Timing (real seconds)")]
        [Tooltip("Standing at Stop At before control comes back.")]
        [SerializeField, Min(0f)] private float afterSeconds = 0.6f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private float watchDoorSign;

        public string Stage => stage;

        /// <summary>True once control is back (or the walk was skipped).</summary>
        public bool Finished { get; private set; }

        /// <summary>True when the walk really played (not skipped).</summary>
        public bool Played { get; private set; }

        public Transform StartAt => startAt;

        public Transform StopAt => stopAt;

        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }
        }

        private IEnumerator Start()
        {
            CharacterController body = player != null ? player.GetComponent<CharacterController>() : null;
            if (body == null || startAt == null || stopAt == null)
            {
                Skip("Skipped (missing player or points)");
                yield break;
            }

            // Loaded through the loading screen, the Facility UI says which room the level starts at; opened directly, the
            // player's own start decides.
            FacilityUI ui = FacilityUI.Current;
            bool atTheStart = ui != null && ui.IsArriving
                ? ui.ArrivalRoom <= 0
                : Vector2.Distance(player.transform.position, stopAt.position) <= startRadius || OnTheWayIn(player.transform.position.x);
            if (!atTheStart)
            {
                Skip("Skipped (started further on)");
                yield break;
            }

            stage = "Held";
            Played = true;
            ui?.SetCutscene(true);
            if (holdCamera != null)
            {
                holdCamera.enabled = true;
                holdCamera.Prioritize();
            }

            // The Facility UI puts the player at the room's start behind the loading screen; the walk starts after that.
            while (ui != null && ui.IsArriving)
            {
                yield return null;
            }

            Animator animator = player.GetComponentInChildren<Animator>();
            PlayerAnimationDriver driver = player.GetComponent<PlayerAnimationDriver>();
            if (driver != null)
            {
                driver.enabled = false;
            }

            player.enabled = false;
            float feetBelowPivot = body.center.y - body.height * 0.5f;
            body.enabled = false;
            player.transform.position = new Vector3(startAt.position.x, startAt.position.y - feetBelowPivot + body.skinWidth, player.transform.position.z);
            body.enabled = true;
            Physics.SyncTransforms();

            float sign = stopAt.position.x >= startAt.position.x ? 1f : -1f;
            CharacterFacing facing = player.GetComponentInChildren<CharacterFacing>();
            if (facing != null)
            {
                facing.SnapTo(sign);
            }

            if (animator != null)
            {
                animator.SetBool("IsGrounded", true);
                animator.SetFloat("VerticalSpeed", 0f);
                animator.SetFloat("Speed", enterSpeed);
                animator.CrossFadeInFixedTime("Locomotion", 0f);
            }

            // 1-2. In at a run, easing down to a walk for the last metres, then the stop.
            stage = "Walking In";
            float until = Time.unscaledTime + 30f;
            while (Time.unscaledTime < until)
            {
                float left = (stopAt.position.x - player.transform.position.x) * sign;
                if (left <= 0.02f)
                {
                    break;
                }

                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float walk = Mathf.Min(endWalkSpeed, enterSpeed);
                float pace = left > endWalkDistance
                    ? Mathf.Min(enterSpeed, Mathf.Sqrt(walk * walk + 2f * slowing * (left - endWalkDistance)))
                    : Mathf.Min(walk, Mathf.Sqrt(2f * slowing * left) + 0.3f);
                body.Move(new Vector3(Mathf.Min(pace * dt, left) * sign, -2f * dt, 0f));
                CloseDoorBehind(sign);
                if (animator != null)
                {
                    animator.SetFloat("Speed", pace);
                }

                yield return null;
            }

            if (animator != null)
            {
                animator.SetFloat("Speed", 0f);
            }

            // 3. Standing, then back to play. A stop short of the door's margin still leaves it shut.
            if (doorBehind != null)
            {
                doorBehind.Lock();
            }

            stage = "Standing";
            player.ResetMotion();
            player.enabled = true;
            if (driver != null)
            {
                driver.enabled = true;
            }

            yield return WaitReal(afterSeconds);
            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }

            ui?.SetCutscene(false);
            stage = "Done";
            Finished = true;
        }

        private void Skip(string why)
        {
            stage = why;
            Finished = true;
            if (doorBehind == null || player == null || startAt == null || stopAt == null)
            {
                return;
            }

            // Already past the door: it is simply shut. Still in front of it: it closes behind them once they are through.
            float sign = stopAt.position.x >= startAt.position.x ? 1f : -1f;
            if ((player.transform.position.x - doorBehind.transform.position.x) * sign > 0f)
            {
                doorBehind.LockShutNow();
            }
            else
            {
                watchDoorSign = sign;
            }
        }

        // A skipped walk with the player still in front of the door: it shuts behind them as they walk through.
        private void Update()
        {
            if (watchDoorSign == 0f)
            {
                return;
            }

            CloseDoorBehind(watchDoorSign);
            if (doorBehind.State == AccessDoor.DoorState.Closing || doorBehind.State == AccessDoor.DoorState.Closed)
            {
                watchDoorSign = 0f;
            }
        }

        // Between Start At and Stop At along X: the passage the protagonist arrives through.
        private bool OnTheWayIn(float x)
        {
            return x >= Mathf.Min(startAt.position.x, stopAt.position.x) && x <= Mathf.Max(startAt.position.x, stopAt.position.x);
        }

        // The door behind shuts once the protagonist is clear of it (it would wait anyway rather than close onto them).
        private void CloseDoorBehind(float sign)
        {
            if (doorBehind != null && doorBehind.State != AccessDoor.DoorState.Closing && doorBehind.State != AccessDoor.DoorState.Closed
                && (player.transform.position.x - doorBehind.transform.position.x) * sign >= closeBehind)
            {
                doorBehind.Lock();
            }
        }

        private static IEnumerator WaitReal(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                yield return null;
            }
        }

        private void OnDrawGizmos()
        {
            if (startAt == null || stopAt == null)
            {
                return;
            }

            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
            Gizmos.DrawLine(startAt.position + Vector3.up * 0.1f, stopAt.position + Vector3.up * 0.1f);
            Gizmos.DrawWireSphere(stopAt.position, 0.3f);
        }
    }
}
