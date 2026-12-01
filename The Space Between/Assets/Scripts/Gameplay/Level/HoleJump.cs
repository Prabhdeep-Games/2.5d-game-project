using System.Collections;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheSpaceBetween
{
    /// <summary>
    /// The way out of a level through a hole in the floor, played as a short cutscene so the drop reads as the
    /// protagonist's choice and not as a fall that kills:
    /// 1. Control is taken and a held camera frames the edge. The protagonist carries on to the edge without stopping, at
    ///    the pace they came in with (never slower than a walk).
    /// 2. Out of that stride, the jump out over the hole (an optional beat looking down first, off by default).
    /// 3. The drop, straight down into the dark and out of the frame.
    /// 4. The view goes black and the next level loads, where a Hole Landing shows them land unhurt.
    ///
    /// The Box Collider covers the last stretch of floor before the hole and the hole itself. Standing in it starts the
    /// cutscene; a player who is already dropping into the hole (a running jump straight over the edge) is taken on into
    /// the next level the same way, from the drop. The Facility UI holds it as a cutscene, so nothing can pause it or
    /// call it "position lost". The player is moved by this script with the player controller switched off, as in the
    /// other cutscenes, so the controller is unchanged. Real time throughout.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class HoleJump : MonoBehaviour
    {
        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        //==================== THE HOLE =====================
        [Header("The Hole")]
        [Tooltip("Where the protagonist stops at the edge of the hole, at the feet. Its height is the floor's.")]
        [SerializeField] private Transform edge;

        [Tooltip("Where the jump carries the protagonist, clear of the edge, before the drop goes straight down.")]
        [SerializeField] private Transform dropLine;

        [Tooltip("The slowest the protagonist goes on to the edge, in units per second. They keep the pace they came in with (up to a run), so the jump comes out of their stride. 1.58 is the Walking clip's own speed.")]
        [SerializeField, Min(0.5f)] private float walkSpeed = 1.58f;

        [Tooltip("Real seconds the protagonist stands at the edge, looking down, before jumping. 0 (the default): no stop at all.")]
        [SerializeField, Min(0f)] private float lookDownSeconds;

        [Tooltip("How high the jump off the edge rises, in metres. A full jump is 1.8.")]
        [SerializeField, Min(0.1f)] private float jumpHeight = 0.5f;

        [Tooltip("Pull of gravity on the jump and the drop. The player's own is 25.")]
        [SerializeField, Min(1f)] private float gravity = 25f;

        //==================== CAMERA =====================
        [Header("Camera")]
        [Tooltip("The held camera of the cutscene, framing the edge and the top of the hole. Left switched off in the scene.")]
        [SerializeField] private CinemachineCamera holdCamera;

        //==================== FALL =====================
        [Header("Fall")]
        [Tooltip("Real seconds of the drop, from leaving the floor's height to a black view.")]
        [SerializeField, Min(0.2f)] private float fallSeconds = 1.3f;

        [Tooltip("Real seconds the view takes to go black, at the end of the drop.")]
        [SerializeField, Min(0f)] private float fadeSeconds = 0.5f;

        [Tooltip("Real seconds of black before the next level starts loading.")]
        [SerializeField, Min(0f)] private float blackSeconds = 0.8f;

        //==================== NEXT SCENE =====================
        [Header("Next Scene")]
        [Tooltip("The level the hole leads to. It must be in Build Settings, and should open with a Hole Landing.")]
        [SerializeField] private string nextScene = "L04_ContainmentWing";

        [Tooltip("The line on the loading screen. Empty shows no text.")]
        [SerializeField] private string loadingMessage = "WHAT IS GOING ON?";

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private const float MaxFallSpeed = 30f;

        // The player's own run.
        private const float MaxPace = 7.6f;

        private BoxCollider area;
        private CharacterController body;
        private bool started;

        public string Stage => stage;

        public bool Started => started;

        /// <summary>True once the protagonist has dropped below the edge.</summary>
        public bool Dropped { get; private set; }

        public string NextScene => nextScene;

        public string LoadingMessage => loadingMessage;

        private void Reset()
        {
            GetComponent<BoxCollider>().isTrigger = true;
            gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        }

        private void Awake()
        {
            area = GetComponent<BoxCollider>();
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            body = player != null ? player.GetComponent<CharacterController>() : null;
            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }
        }

        private float FloorHeight => edge != null ? edge.position.y : transform.position.y;

        private float Feet => body != null ? player.transform.position.y + body.center.y - body.height * 0.5f : player.transform.position.y;

        private void Update()
        {
            if (started || player == null || body == null || !area.bounds.Contains(player.transform.position + Vector3.up))
            {
                return;
            }

            FacilityUI ui = FacilityUI.Current;
            if (ui != null && (ui.IsReturning || ui.IsPaused || ui.IsLeaving || ui.IsEnding || ui.IsCutscene))
            {
                return;
            }

            // In the air above the floor it waits for where they come down: on the floor (the walk to the edge) or into
            // the hole (taken on from the drop).
            bool dropping = !player.IsGrounded && Feet < FloorHeight - 0.3f;
            if (!player.IsGrounded && !dropping)
            {
                return;
            }

            started = true;
            StartCoroutine(Play(ui, dropping));
        }

        private IEnumerator Play(FacilityUI ui, bool dropping)
        {
            stage = "Held";
            Vector3 velocity = player.Velocity;
            ui?.SetCutscene(true);
            Animator animator = player.GetComponentInChildren<Animator>();
            PlayerAnimationDriver driver = player.GetComponent<PlayerAnimationDriver>();
            if (driver != null)
            {
                driver.enabled = false;
            }

            // The script moves the player from here, as the other cutscenes do.
            player.enabled = false;
            if (holdCamera != null)
            {
                holdCamera.enabled = true;
                holdCamera.Prioritize();
            }

            float lineX = dropLine != null ? dropLine.position.x : (edge != null ? edge.position.x + 1.6f : transform.position.x);
            float sign = lineX >= player.transform.position.x ? 1f : -1f;
            CharacterFacing facing = player.GetComponentInChildren<CharacterFacing>();
            float vx;
            float vy;

            if (!dropping)
            {
                if (facing != null)
                {
                    facing.SnapTo(sign);
                }

                // 1. On to the edge without stopping, at the pace the player came in with (never slower than a walk).
                stage = "To The Edge";
                Set(animator, "IsGrounded", true);
                SetF(animator, "VerticalSpeed", 0f);
                float pace = Mathf.Clamp(Mathf.Abs(velocity.x), walkSpeed, MaxPace);
                float edgeX = edge != null ? edge.position.x : player.transform.position.x;
                float until = Time.unscaledTime + 6f;
                while ((edgeX - player.transform.position.x) * sign > 0.02f && Time.unscaledTime < until)
                {
                    float dt = Step();
                    float move = Mathf.Min(pace * dt, Mathf.Abs(edgeX - player.transform.position.x));
                    body.Move(new Vector3(move * sign, -2f * dt, 0f));
                    SetF(animator, "Speed", pace);
                    yield return null;
                }

                // 2. Optional beat looking down into the dark (0: no stop, the jump comes straight out of the stride).
                if (lookDownSeconds > 0f)
                {
                    SetF(animator, "Speed", 0f);
                    stage = "Looking Down";
                    yield return WaitReal(lookDownSeconds);
                    pace = walkSpeed;
                }

                // 3. The jump out over the hole, carrying the pace on: back at the floor's height at the drop line or beyond.
                stage = "Jumping";
                vy = Mathf.Sqrt(2f * gravity * jumpHeight);
                float air = 2f * vy / gravity;
                vx = sign * Mathf.Max(pace, Mathf.Abs(lineX - player.transform.position.x) / Mathf.Max(air, 0.1f));
                Set(animator, "IsGrounded", false);
                SetF(animator, "Speed", Mathf.Abs(vx));
                if (animator != null)
                {
                    animator.CrossFadeInFixedTime("Jump", 0.08f);
                }
            }
            else
            {
                // Already over the hole: the drop carries on from where it is.
                vx = velocity.x;
                vy = Mathf.Min(velocity.y, 0f);
                Set(animator, "IsGrounded", false);
            }

            // 4. The drop. Past the drop line it goes straight down, clear of both sides of the hole.
            float droppedAt = -1f;
            bool fading = false;
            while (droppedAt < 0f || Time.unscaledTime - droppedAt < fallSeconds)
            {
                float dt = Step();
                vy = Mathf.Max(vy - gravity * dt, -MaxFallSpeed);
                if ((lineX - player.transform.position.x) * sign <= 0f)
                {
                    vx = Mathf.MoveTowards(vx, 0f, 20f * dt);
                }

                body.Move(new Vector3(vx * dt, vy * dt, 0f));
                SetF(animator, "VerticalSpeed", vy);
                SetF(animator, "Speed", Mathf.Abs(vx));

                if (droppedAt < 0f && vy < 0f && Feet < FloorHeight)
                {
                    droppedAt = Time.unscaledTime;
                    Dropped = true;
                    stage = "Falling";
                    if (animator != null && !animator.GetCurrentAnimatorStateInfo(0).IsName("Fall"))
                    {
                        animator.CrossFadeInFixedTime("Fall", 0.2f);
                    }
                }

                if (droppedAt >= 0f && !fading && Time.unscaledTime - droppedAt >= fallSeconds - fadeSeconds)
                {
                    fading = true;
                    ui?.FadeToDark(fadeSeconds);
                }

                yield return null;
            }

            // 5. Black, then the next level.
            stage = "Black";
            if (!fading)
            {
                ui?.FadeToDark(0f);
            }

            yield return WaitReal(blackSeconds);
            stage = "Loading";
            if (ui != null)
            {
                ui.SetCutscene(false);
                ui.LoadScene(nextScene, loadingMessage ?? string.Empty, 0);
            }
            else
            {
                SceneManager.LoadScene(nextScene);
            }
        }

        private static float Step()
        {
            return Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        }

        private static IEnumerator WaitReal(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                yield return null;
            }
        }

        private static void Set(Animator animator, string parameter, bool value)
        {
            if (animator != null)
            {
                animator.SetBool(parameter, value);
            }
        }

        private static void SetF(Animator animator, string parameter, float value)
        {
            if (animator != null)
            {
                animator.SetFloat(parameter, value);
            }
        }

        private void OnDrawGizmos()
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box == null)
            {
                return;
            }

            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
