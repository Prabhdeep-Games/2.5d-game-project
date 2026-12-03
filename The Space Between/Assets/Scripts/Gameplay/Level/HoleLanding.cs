using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The other half of a Hole Jump: the level opens on the protagonist dropping in from above and landing in the
    /// landing roll, unhurt, as a short cutscene, so it is clear the drop did them no harm. Then control comes back.
    /// 1. A held camera shows the empty floor while the loading screen clears.
    /// 2. The protagonist drops in from above the frame (still falling from the last level) and lands at Land At.
    /// 3. The landing roll, with the ordinary landing dust and sound, and they come up standing.
    /// 4. A moment standing. With Walk On Seconds, they then walk on a few steps (glancing at Glance At on the way, if set:
    ///    a brief turn of the head, nothing more), then the camera goes back to the gameplay camera and control returns.
    ///
    /// It plays once, when the level begins at its first room: loaded from the Hole Jump, by Continue at the first room,
    /// or opened directly with the player near Land At. Loaded at a later room it is skipped, and a restart of the room
    /// afterwards never plays it again. The fall is moved by this script with the player controller switched off; at
    /// touchdown the controller takes over again (still held by the cutscene lock), so the roll travels with the player's
    /// own movement, exactly like a hard landing in play. Real time throughout.
    /// </summary>
    public sealed class HoleLanding : MonoBehaviour
    {
        private const string RollState = "Roll";

        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        //==================== LANDING =====================
        [Header("Landing")]
        [Tooltip("Where the feet touch down, on the floor. The roll then carries the protagonist on the way they face.")]
        [SerializeField] private Transform landAt;

        [Tooltip("The way the protagonist faces as they land and roll: +1 along +X, -1 along -X.")]
        [SerializeField] private float facing = 1f;

        [Tooltip("How far above Land At the drop starts, in metres: well above the top of the frame, so they fall into view.")]
        [SerializeField, Min(2f)] private float dropHeight = 9f;

        [Tooltip("How fast the protagonist is already falling as the drop starts, in units per second (they come from the last level's drop).")]
        [SerializeField, Min(0f)] private float startSpeed = 6f;

        [Tooltip("Pull of gravity on the drop. The player's own is 25.")]
        [SerializeField, Min(1f)] private float gravity = 25f;

        [Tooltip("Opened directly (no loading screen), it plays only when the player starts this close to Land At.")]
        [SerializeField, Min(0.5f)] private float startRadius = 8f;

        //==================== CAMERA =====================
        [Header("Camera")]
        [Tooltip("The held camera of the cutscene, framing the landing. Left switched off in the scene.")]
        [SerializeField] private CinemachineCamera holdCamera;

        //==================== TIMING =====================
        [Header("Timing (real seconds)")]
        [Tooltip("The empty floor, from the loading screen starting to clear to the drop.")]
        [SerializeField, Min(0f)] private float emptySeconds = 1f;

        [Tooltip("The longest the landing roll is waited for.")]
        [SerializeField, Min(0.5f)] private float rollLimit = 2.5f;

        [Tooltip("Standing after the roll, before control comes back.")]
        [SerializeField, Min(0f)] private float afterSeconds = 0.6f;

        //==================== WALK ON =====================
        [Header("Walk On (optional)")]
        [Tooltip("Seconds the protagonist walks on after getting up, before control returns. 0 hands control back standing.")]
        [SerializeField, Min(0f)] private float walkOnSeconds;

        [Tooltip("Pace of that walk, in units per second. 1.58 is the Walking clip's own speed.")]
        [SerializeField, Min(0.5f)] private float walkOnSpeed = 1.58f;

        [Tooltip("Optional: something the protagonist glances at while walking on, such as a wreck by the wall. Only the head turns.")]
        [SerializeField] private Transform glanceAt;

        [Tooltip("Seconds the glance lasts, from turning to it to looking ahead again.")]
        [SerializeField, Min(0.2f)] private float glanceSeconds = 1.3f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private const float MaxFallSpeed = 30f;

        public string Stage => stage;

        /// <summary>True once control is back (or the landing was skipped).</summary>
        public bool Finished { get; private set; }

        /// <summary>True when the landing really played (not skipped).</summary>
        public bool Played { get; private set; }

        /// <summary>True from the moment the feet touch the floor.</summary>
        public bool Landed { get; private set; }

        /// <summary>True when the landing roll was seen playing.</summary>
        public bool Rolled { get; private set; }

        /// <summary>The downward speed at touchdown, in units per second.</summary>
        public float ImpactSpeed { get; private set; }

        public Transform LandAt => landAt;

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
            if (body == null || landAt == null)
            {
                Skip("Skipped (missing player or Land At)");
                yield break;
            }

            // Loaded through the loading screen, the Facility UI says which room the level starts at; opened directly, the
            // player's own start decides.
            FacilityUI ui = FacilityUI.Current;
            bool atTheStart = ui != null && ui.IsArriving
                ? ui.ArrivalRoom <= 0
                : Vector2.Distance(player.transform.position, landAt.position) <= startRadius;
            if (!atTheStart)
            {
                Skip("Skipped (started further on)");
                yield break;
            }

            // Held from the first frame, on the empty floor, so nothing else is ever seen.
            stage = "Held";
            Played = true;
            ui?.SetCutscene(true);
            if (holdCamera != null)
            {
                holdCamera.enabled = true;
                holdCamera.Prioritize();
            }

            // The Facility UI puts the player at the room's start behind the loading screen; the drop starts after that.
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
            body.enabled = false;
            float feetBelowPivot = body.center.y - body.height * 0.5f;
            float landY = landAt.position.y;
            Vector3 at = new Vector3(landAt.position.x, landY - feetBelowPivot + dropHeight, player.transform.position.z);
            player.transform.position = at;
            CharacterFacing turn = player.GetComponentInChildren<CharacterFacing>();
            if (turn != null)
            {
                turn.SnapTo(facing);
            }

            if (animator != null)
            {
                animator.SetBool("IsGrounded", false);
                animator.SetFloat("Speed", 0f);
                animator.SetFloat("VerticalSpeed", -startSpeed);
                animator.CrossFadeInFixedTime("Fall", 0f);
            }

            // 1. The empty floor while the loading screen clears.
            stage = "Empty Floor";
            yield return WaitReal(emptySeconds);

            // 2. The drop, into the frame from above.
            stage = "Falling";
            float speed = startSpeed;
            float touchdownPivot = landY - feetBelowPivot + body.skinWidth;
            while (at.y > touchdownPivot)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                speed = Mathf.Min(speed + gravity * dt, MaxFallSpeed);
                at.y = Mathf.Max(at.y - speed * dt, touchdownPivot);
                player.transform.position = at;
                if (animator != null)
                {
                    animator.SetFloat("VerticalSpeed", -speed);
                }

                yield return null;
            }

            // 3. Touchdown: the player's own movement takes over (still held), and the landing roll carries them on.
            stage = "Landing";
            Landed = true;
            ImpactSpeed = speed;
            body.enabled = true;
            Physics.SyncTransforms();
            player.ResetMotion();
            player.enabled = true;
            if (driver != null)
            {
                driver.enabled = true;
            }

            if (animator != null)
            {
                animator.SetBool("IsGrounded", true);
                animator.CrossFadeInFixedTime(RollState, 0.05f);
            }

            TraversalEffects effects = player.GetComponent<TraversalEffects>();
            if (effects != null)
            {
                effects.PlayLanding(speed);
            }

            PlayerSounds sounds = player.GetComponentInChildren<PlayerSounds>();
            if (sounds != null)
            {
                sounds.PlayLanding(speed);
            }

            yield return null;
            float until = Time.unscaledTime + rollLimit;
            while (animator != null && InRoll(animator) && Time.unscaledTime < until)
            {
                Rolled = true;
                yield return null;
            }

            // 4. Up on their feet, a moment, then back to play.
            stage = "Standing";
            yield return WaitReal(afterSeconds);
            if (walkOnSeconds > 0f)
            {
                yield return WalkOn(body, animator, driver);
            }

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
        }

        /// <summary>How far the head is turned towards Glance At right now: 0 looking ahead, 1 fully turned.</summary>
        public float GlanceWeight { get; private set; }

        // A few steps on, with the glance on the way; the body is moved here, as in the other cutscenes.
        private IEnumerator WalkOn(CharacterController body, Animator animator, PlayerAnimationDriver driver)
        {
            stage = "Walking On";
            player.enabled = false;
            if (driver != null)
            {
                driver.enabled = false;
            }

            glanceHead = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            glanceBody = animator != null ? animator.transform : null;
            float t = 0f;
            float glanceFrom = Mathf.Max(0f, (walkOnSeconds - glanceSeconds) * 0.35f);
            while (t < walkOnSeconds)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                t += dt;
                float ease = Mathf.Clamp01((walkOnSeconds - t) / 0.35f) * Mathf.Clamp01(t / 0.3f);
                body.Move(new Vector3(facing * walkOnSpeed * ease * dt, -2f * dt, 0f));
                if (animator != null)
                {
                    animator.SetFloat("Speed", walkOnSpeed * ease);
                }

                float g = (t - glanceFrom) / glanceSeconds;
                GlanceWeight = glanceAt != null && g > 0f && g < 1f ? Mathf.Sin(g * Mathf.PI) : 0f;
                yield return null;
            }

            GlanceWeight = 0f;
            if (animator != null)
            {
                animator.SetFloat("Speed", 0f);
            }

            player.ResetMotion();
            player.enabled = true;
            if (driver != null)
            {
                driver.enabled = true;
            }
        }

        private Transform glanceHead;
        private Transform glanceBody;

        // After the Animator has posed the body: the head turns towards Glance At, by at most 50 degrees.
        private void LateUpdate()
        {
            if (GlanceWeight <= 0f || glanceHead == null || glanceBody == null || glanceAt == null)
            {
                return;
            }

            Vector3 ahead = glanceBody.forward;
            Vector3 toTarget = glanceAt.position - glanceHead.position;
            Quaternion turn = Quaternion.FromToRotation(ahead, toTarget.normalized);
            turn = Quaternion.RotateTowards(Quaternion.identity, turn, 50f);
            glanceHead.rotation = Quaternion.Slerp(Quaternion.identity, turn, GlanceWeight) * glanceHead.rotation;
        }

        private static bool InRoll(Animator animator)
        {
            return animator.GetCurrentAnimatorStateInfo(0).IsName(RollState)
                   || (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName(RollState));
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
            if (landAt == null)
            {
                return;
            }

            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
            Vector3 top = landAt.position + Vector3.up * dropHeight;
            Gizmos.DrawLine(top, landAt.position);
            Gizmos.DrawWireSphere(landAt.position, 0.3f);
        }
    }
}
