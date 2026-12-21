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
    /// afterwards never plays it again. Real time throughout.
    ///
    /// By default the walk is moved by this script with the player controller switched off, as in the other cutscenes.
    /// With Own Movement the controller walks the protagonist itself (its Scripted Move standing in for the keys), so the
    /// steps, the animation, the grounding and the footsteps are exactly those of play.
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

        [Tooltip("Walk with the player's own movement: the controller moves the body at the paces above, so the steps, the animation, the grounding and the footsteps are those of play. Off: this script moves the body with the controller switched off.")]
        [SerializeField] private bool ownMovement;

        //==================== DOOR =====================
        [Header("Door")]
        [Tooltip("Optional: a door on the way in that closes behind the protagonist once they are all the way through it. Shut from the start when the walk is skipped.")]
        [SerializeField] private AccessDoor doorBehind;

        [Tooltip("How far the protagonist's back must be past the far face of the door before it starts to close, in metres.")]
        [SerializeField, Min(0f)] private float closeBehind = 1.5f;

        [Tooltip("The door is shut when the level opens: it opens first, the protagonist walks through once it is open, and control returns once it has shut behind them. Off: the door is open from the start.")]
        [SerializeField] private bool doorOpensFirst;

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

        /// <summary>The door walked through, if any.</summary>
        public AccessDoor DoorBehind => doorBehind;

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

            if (doorOpensFirst && doorBehind != null)
            {
                doorBehind.LockShutNow();
            }

            // The Facility UI puts the player at the room's start behind the loading screen; the walk starts after that.
            while (ui != null && ui.IsArriving)
            {
                yield return null;
            }

            Animator animator = player.GetComponentInChildren<Animator>();
            PlayerAnimationDriver driver = player.GetComponent<PlayerAnimationDriver>();
            if (driver != null && !ownMovement)
            {
                driver.enabled = false;
            }

            player.enabled = ownMovement;
            float feetBelowPivot = body.center.y - body.height * 0.5f;
            body.enabled = false;
            player.transform.position = new Vector3(startAt.position.x, startAt.position.y - feetBelowPivot + body.skinWidth, player.transform.position.z);
            body.enabled = true;
            Physics.SyncTransforms();
            player.ResetMotion();

            float sign = stopAt.position.x >= startAt.position.x ? 1f : -1f;
            CharacterFacing facing = player.GetComponentInChildren<CharacterFacing>();
            if (facing != null)
            {
                facing.SnapTo(sign);
            }

            // The door opens first and the protagonist waits behind it, out of the light, until it is open.
            if (doorOpensFirst && doorBehind != null)
            {
                stage = "Door Opening";
                doorBehind.Unlock();
                doorBehind.Open();
                float openBy = Time.unscaledTime + doorBehind.UnlockSeconds + 6f;
                while (doorBehind.State != AccessDoor.DoorState.Open && Time.unscaledTime < openBy)
                {
                    yield return null;
                }
            }

            if (ownMovement)
            {
                yield return WalkWithOwnMovement(sign);
            }
            else
            {
                yield return WalkMoved(body, animator, sign);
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

            // The cutscene ends once the door has shut behind them, never while it is still coming down.
            if (doorOpensFirst && doorBehind != null)
            {
                float shutBy = Time.unscaledTime + 6f;
                while (doorBehind.State != AccessDoor.DoorState.Closed && Time.unscaledTime < shutBy)
                {
                    yield return null;
                }
            }

            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }

            ui?.SetCutscene(false);
            stage = "Done";
            Finished = true;
        }

        // The pace along the way in: the run, easing down to the walk for the last metres, then the stop.
        private float PaceAt(float left)
        {
            float walk = Mathf.Min(endWalkSpeed, enterSpeed);
            return left > endWalkDistance
                ? Mathf.Min(enterSpeed, Mathf.Sqrt(walk * walk + 2f * slowing * (left - endWalkDistance)))
                : Mathf.Min(walk, Mathf.Sqrt(2f * slowing * left) + 0.3f);
        }

        // 1-2. The controller walks the protagonist: the pace becomes its movement input (a part of the walk or the run).
        private IEnumerator WalkWithOwnMovement(float sign)
        {
            stage = "Walking In";
            float until = Time.unscaledTime + 30f;
            float lastX = player.transform.position.x;
            float stuck = 0f;
            while (Time.unscaledTime < until)
            {
                float left = (stopAt.position.x - player.transform.position.x) * sign;
                if (left <= 0.02f)
                {
                    break;
                }

                // Never further than what is left in one frame, so the stop lands on Stop At.
                float pace = Mathf.Min(PaceAt(left), left / Mathf.Max(Time.deltaTime, 0.001f));
                bool run = pace > player.MoveSpeed + 0.01f;
                float full = run ? player.RunSpeed : player.MoveSpeed;
                player.ScriptedRun = run;
                player.ScriptedMove = full > 0f ? sign * Mathf.Clamp01(pace / full) : 0f;
                CloseDoorBehind(sign);
                yield return null;

                stuck = Mathf.Abs(player.transform.position.x - lastX) < 0.001f && Time.deltaTime > 0f ? stuck + Time.deltaTime : 0f;
                lastX = player.transform.position.x;
                if (stuck > 1f)
                {
                    Debug.LogWarning($"[{nameof(WalkIn)}] The walk in was blocked at x {lastX:0.00}; control returns here.", this);
                    break;
                }
            }

            player.ScriptedMove = null;
            player.ScriptedRun = false;
            CloseDoorBehind(sign);
        }

        // 1-2. This script moves the body, with the controller switched off, and gives the Animator the real speed.
        private IEnumerator WalkMoved(CharacterController body, Animator animator, float sign)
        {
            if (animator != null)
            {
                animator.SetBool("IsGrounded", true);
                animator.SetFloat("VerticalSpeed", 0f);
                animator.SetFloat("Speed", enterSpeed);
                animator.CrossFadeInFixedTime("Locomotion", 0f);
            }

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
                float pace = PaceAt(left);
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

        // The door behind shuts only once the protagonist is all the way through: their back (the far side of the body)
        // Close Behind past the door's far face, so it never starts coming down while they are still in the doorway.
        private void CloseDoorBehind(float sign)
        {
            if (doorBehind == null || doorBehind.State == AccessDoor.DoorState.Closing || doorBehind.State == AccessDoor.DoorState.Closed)
            {
                return;
            }

            Collider body = player.GetComponent<CharacterController>();
            Collider door = doorBehind.GetComponentInChildren<Collider>();
            float back = body != null ? (sign > 0f ? body.bounds.min.x : body.bounds.max.x) : player.transform.position.x;
            float farFace = door != null ? (sign > 0f ? door.bounds.max.x : door.bounds.min.x) : doorBehind.transform.position.x;
            if ((back - farFace) * sign >= closeBehind)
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
