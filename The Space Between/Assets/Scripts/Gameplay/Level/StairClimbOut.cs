using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The end of L06: near the top of the spiral stair the protagonist is taken over and climbs on by themselves while
    /// the camera stays where it is. They walk on up, round behind the column and out at the top, and as they reach the
    /// Level Exit at the top L07 starts loading, with the protagonist still walking on under the fade. In L07, WalkIn
    /// continues the same walk out of the tower and the door shuts behind them.
    ///
    /// 1. Starts when the player is on the stair, at least Start At Turns from its foot, on the ground and in control, and
    ///    the Facility UI is free (not returning, paused, leaving, ending or in another cutscene).
    /// 2. The camera stays: Hold Camera (a Cinemachine Camera with no Follow target) takes the exact pose and lens of the
    ///    gameplay camera and keeps them, so the change cannot be seen and the frame simply stops following.
    /// 3. The climb goes through the stair's own steering, as a held key would, so the walk, the facing round the column
    ///    and the steps' sound are those of normal play. The pace eases from whatever the player came up at to Walk Speed.
    /// 4. Off the top of the stair they walk on toward Walk To. Once they are inside the Level Exit's box the cutscene
    ///    ends, so the Level Exit loads the next scene; the walk carries on (stopping at Walk To) until the scene goes.
    ///
    /// The player controller is switched off while this moves the body, as in WalkIn and ExitIntoDaylight, so the
    /// controller and its values are unchanged. Real time throughout. Plays once per load.
    /// </summary>
    public sealed class StairClimbOut : MonoBehaviour
    {
        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The spiral stair the protagonist climbs out by.")]
        [SerializeField] private SpiralStair stair;

        [Tooltip("The Level Exit at the top. The cutscene ends (and the exit loads the next scene) once the player is inside its box.")]
        [SerializeField] private LevelExit exit;

        [Tooltip("A Cinemachine Camera with no Follow or Look At target, left disabled. When the cutscene starts it takes the gameplay camera's exact pose and lens and holds them, so the camera stays while the protagonist walks on. Empty: the camera keeps following.")]
        [SerializeField] private CinemachineCamera holdCamera;

        //==================== START =====================
        [Header("Start")]
        [Tooltip("How far up the stair, in turns from its foot, the cutscene takes over. The stair's top is its Turns (4 on L06's stair); one turn is about 9.4 m of walking. Lower starts earlier, so the protagonist walks further away from the still camera.")]
        [SerializeField, Min(0f)] private float startAtTurns = 3f;

        //==================== WALK =====================
        [Header("Walk")]
        [Tooltip("Where the walk heads after the stair, at the feet, beyond the top landing. The protagonist stops here if the next scene has not taken over yet.")]
        [SerializeField] private Transform walkTo;

        [Tooltip("The walk, in units per second. 1.58 is the Walking clip's own speed; the Animator gets the real speed, so the clip matches the feet.")]
        [SerializeField, Min(0.5f)] private float walkSpeed = 1.58f;

        [Tooltip("How quickly the pace changes to the walk, in units per second squared: coming up at a run it slows by this much, from standing it starts by this much.")]
        [SerializeField, Min(0.5f)] private float easing = 3f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private CharacterController body;
        private PlayerAnimationDriver driver;
        private Animator animator;
        private CharacterFacing facing;
        private BoxCollider exitArea;
        private int upKey = 1;
        private float pace;

        /// <summary>Whether the climb out has started.</summary>
        public bool Played { get; private set; }

        /// <summary>Whether it has handed over to the Level Exit.</summary>
        public bool Finished { get; private set; }

        public string Stage => stage;

        public float StartAtTurns => startAtTurns;

        public CinemachineCamera HoldCamera => holdCamera;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (player != null)
            {
                body = player.GetComponent<CharacterController>();
                driver = player.GetComponent<PlayerAnimationDriver>();
                animator = player.GetComponentInChildren<Animator>();
                facing = player.GetComponentInChildren<CharacterFacing>();
            }

            exitArea = exit != null ? exit.GetComponent<BoxCollider>() : null;
            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }
        }

        private void Update()
        {
            if (stage == "Waiting" && CanStart())
            {
                StartCoroutine(Play());
            }
        }

        //==================== SEQUENCE =====================
        private bool CanStart()
        {
            if (player == null || body == null || stair == null || walkTo == null || exitArea == null || !player.enabled || !body.enabled)
            {
                return false;
            }

            FacilityUI ui = FacilityUI.Current;
            if (ui != null && (ui.IsReturning || ui.IsPaused || ui.IsLeaving || ui.IsEnding || ui.IsCutscene))
            {
                return false;
            }

            return stair.Steering && stair.TurnsClimbed >= startAtTurns && player.IsGrounded;
        }

        private IEnumerator Play()
        {
            stage = "Climbing";
            Played = true;
            FacilityUI ui = FacilityUI.Current;
            ui?.SetCutscene(true);
            HoldTheCamera();

            Vector3 v = player.Velocity;
            pace = new Vector2(v.x, v.z).magnitude;
            if (driver != null)
            {
                driver.enabled = false;
            }

            player.enabled = false;
            if (animator != null)
            {
                animator.SetBool("IsGrounded", true);
                animator.SetFloat("VerticalSpeed", 0f);
                animator.SetFloat("Speed", pace);
            }

            // A key let go: the stair forgets any way the player was holding, so the first step is picked afresh (up).
            stair.Steer(player.transform.position, Vector3.zero, Time.unscaledDeltaTime);
            upKey = UpKey(upKey);

            // The brain starts its usual blend to the still camera on its next update; a blend from the moving gameplay
            // camera would drift on for a while, so it is finished at once. Both start at the same pose: no visible cut.
            yield return null;
            CutToTheHold();

            // 1-3. Up the rest of the stair, as a held key would take them, easing to the walk. The camera stays.
            float until = Time.unscaledTime + 30f;
            while (Time.unscaledTime < until && stair.Steering)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                pace = Mathf.MoveTowards(pace, walkSpeed, easing * dt);
                upKey = UpKey(upKey);
                Vector3 velocity = stair.Steer(player.transform.position, new Vector3(upKey * pace, -2f, 0f), dt);
                body.Move(velocity * dt);
                SetSpeed(pace);
                CheckForTheExit(ui);
                yield return null;
            }

            // 4. Off the top of the stair, walking on toward Walk To. Reaching the exit hands over to it, and the walk
            // carries on under the loading screen until the next scene takes over (or they reach Walk To and stop).
            stage = Finished ? "Leaving" : "Walking Out";
            float sign = walkTo.position.x >= player.transform.position.x ? 1f : -1f;
            if (facing != null)
            {
                facing.Hold(sign);
            }

            until = Time.unscaledTime + 30f;
            while (Time.unscaledTime < until)
            {
                float left = (walkTo.position.x - player.transform.position.x) * sign;
                if (left <= 0.02f)
                {
                    break;
                }

                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float wanted = Mathf.Min(walkSpeed, Mathf.Sqrt(2f * easing * left) + 0.3f);
                pace = Mathf.MoveTowards(pace, wanted, easing * dt);
                body.Move(new Vector3(Mathf.Min(pace * dt, left) * sign, -2f * dt, 0f));
                SetSpeed(pace);
                CheckForTheExit(ui);
                yield return null;
            }

            SetSpeed(0f);
            if (!Finished)
            {
                // Walk To short of the exit: hand over anyway, standing.
                stage = "Leaving";
                Finished = true;
                ui?.SetCutscene(false);
            }
        }

        // Inside the exit's box (measured as the Level Exit measures it), the cutscene ends so the exit can load.
        private void CheckForTheExit(FacilityUI ui)
        {
            if (Finished || !exitArea.bounds.Contains(player.transform.position + Vector3.up))
            {
                return;
            }

            stage = "Leaving";
            Finished = true;
            ui?.SetCutscene(false);
        }

        // The still camera starts exactly where the gameplay camera is, with its lens, so the change cannot be seen.
        private void HoldTheCamera()
        {
            Camera view = Camera.main;
            if (holdCamera == null || view == null)
            {
                return;
            }

            holdCamera.Follow = null;
            holdCamera.LookAt = null;
            holdCamera.transform.SetPositionAndRotation(view.transform.position, view.transform.rotation);
            LensSettings lens = holdCamera.Lens;
            lens.FieldOfView = view.fieldOfView;
            lens.NearClipPlane = view.nearClipPlane;
            lens.FarClipPlane = view.farClipPlane;
            holdCamera.Lens = lens;
            holdCamera.enabled = true;
            holdCamera.Prioritize();
        }

        // Finishes the brain's blend into the still camera (Cinemachine's documented way: Active Blend set to null).
        private void CutToTheHold()
        {
            Camera view = Camera.main;
            CinemachineBrain brain = view != null ? view.GetComponent<CinemachineBrain>() : null;
            if (holdCamera == null || !holdCamera.enabled || brain == null)
            {
                return;
            }

            CinemachineBlend blend = brain.ActiveBlend;
            if (blend != null && ReferenceEquals(blend.CamB, holdCamera))
            {
                brain.ActiveBlend = null;
            }
        }

        // The key that goes up the stair where the body is now: the screen decides, except near the ends of a turn (where
        // the stair runs straight into or out of the screen), where the last key is kept, as a player holding it would.
        private int UpKey(int current)
        {
            Vector3 position = player.transform.position + Flat(player.transform.TransformVector(body.center));
            Vector3 fromAxis = Flat(position - stair.Axis);
            if (fromAxis.sqrMagnitude < 0.0001f)
            {
                return current;
            }

            Vector3 outward = fromAxis.normalized;
            float upX = -outward.z;
            return Mathf.Abs(upX) > 0.02f ? (upX > 0f ? 1 : -1) : current;
        }

        private void SetSpeed(float speed)
        {
            if (animator != null)
            {
                animator.SetFloat("Speed", speed);
            }
        }

        private static Vector3 Flat(Vector3 v)
        {
            return new Vector3(v.x, 0f, v.z);
        }

        private void OnDrawGizmos()
        {
            if (walkTo == null)
            {
                return;
            }

            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.8f);
            Gizmos.DrawWireSphere(walkTo.position, 0.25f);
            Gizmos.DrawLine(walkTo.position, walkTo.position + Vector3.up * 2f);
        }
    }
}
