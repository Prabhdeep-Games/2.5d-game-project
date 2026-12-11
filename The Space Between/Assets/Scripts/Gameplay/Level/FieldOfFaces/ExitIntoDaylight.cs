using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The end of L07: the heavy shutter at the far end of the Field of Faces opens by itself, pale daylight comes in
    /// through the doorway, the protagonist walks out into it and the camera slowly pulls back. Then the level ends
    /// through its Level Exit, placed where the walk stops.
    ///
    /// 1. When the player's middle is inside the Box Collider on this object (a trigger on the Ignore Raycast layer) and
    ///    they are on the ground, control is taken. The protagonist slows from whatever pace they came in at to a stop at
    ///    Stop At, and the door is unlocked: an AccessDoor that starts locked and opens when unlocked, so it rises at its
    ///    own speed with its own sound. Nothing has to be pressed.
    /// 2. The daylight follows the door. The listed lights fade up from nothing to their own Intensity, and the
    ///    backdrop goes from Closed Color to its material's own colour, as the door rises.
    /// 3. Once the door is open far enough, the protagonist walks out at the Walking clip's own speed to Walk To. The
    ///    walk is moved by this script with the player controller switched off, as in WalkIn, so the controller and its
    ///    values are unchanged.
    /// 4. At the same moment the Exit View camera takes over from the exact pose and lens of the gameplay camera, so the
    ///    change cannot be seen, and pulls slowly back to its final wider frame. Same angle and lens throughout.
    /// 5. After Hold Seconds standing outside, the cutscene ends and the Level Exit at Walk To takes the player on.
    ///
    /// A reset of the room (for example a section key) during the sequence puts everything back. Real time throughout.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ExitIntoDaylight : MonoBehaviour
    {
        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The heavy door. It must start locked and open when unlocked; its Open Offset sets how far it rises.")]
        [SerializeField] private AccessDoor door;

        [Tooltip("The checkpoint whose reset puts the ending back (the door shut, the light out, control returned). Empty: never put back.")]
        [SerializeField] private RoomReset room;

        //==================== WALK =====================
        [Header("Walk")]
        [Tooltip("Where the protagonist stops to watch the door open, at the feet.")]
        [SerializeField] private Transform stopAt;

        [Tooltip("Where the walk out ends, at the feet, outside. Put the Level Exit here.")]
        [SerializeField] private Transform walkTo;

        [Tooltip("How quickly the protagonist slows to the stop, in units per second squared. Coming in faster than this allows, they slow harder, so they always stop at Stop At.")]
        [SerializeField, Min(1f)] private float slowing = 4f;

        [Tooltip("The walk out, in units per second. 1.58 is the Walking clip's own speed; the Animator gets the real speed, so the clip matches the feet.")]
        [SerializeField, Min(0.5f)] private float walkSpeed = 1.58f;

        [Tooltip("How quickly the walk starts from standing, in units per second squared. Lower is a slower, more hesitant first step.")]
        [SerializeField, Min(0.5f)] private float walkAcceleration = 2.5f;

        [Tooltip("How far open the door is (0 to 1) before the protagonist starts walking.")]
        [SerializeField, Range(0f, 1f)] private float walkWhenOpen = 0.55f;

        [Tooltip("The shortest time standing at Stop At before walking, in seconds.")]
        [SerializeField, Min(0f)] private float standSeconds = 0.8f;

        [Tooltip("How far the door rises when fully open, in units. Keep it the same as the length of the door's Open Offset.")]
        [SerializeField, Min(0.1f)] private float doorRise = 8.3f;

        //==================== DAYLIGHT =====================
        [Header("Daylight")]
        [Tooltip("The daylight lights. Each fades up from nothing to the Intensity it has in the scene as the door opens.")]
        [SerializeField] private List<Light> lights = new List<Light>();

        [Tooltip("The pale backdrop beyond the doorway. It goes from Closed Color to its material's own colour as the door opens.")]
        [SerializeField] private Renderer backdrop;

        [Tooltip("The backdrop's colour while the door is shut: close to the chamber's fog, so the outside is dark until the door opens.")]
        [SerializeField] private Color closedColor = new Color(0.17f, 0.19f, 0.21f);

        [Tooltip("How far open the door is (0 to 1) when the daylight is fully in. Lower brings the light in sooner.")]
        [SerializeField, Range(0.1f, 1f)] private float fullAt = 0.75f;

        //==================== CAMERA =====================
        [Header("Camera")]
        [Tooltip("The ending's camera. Left switched off in the scene; it takes over from the gameplay camera's exact pose when the walk starts.")]
        [SerializeField] private CinemachineCamera exitCamera;

        [Tooltip("How much further back the camera ends, in units.")]
        [SerializeField, Min(0f)] private float pullBack = 12f;

        [Tooltip("The camera's world X at the end: between the doorway and Walk To, so the facility and the protagonist outside share the frame.")]
        [SerializeField] private float endX = 333f;

        [Tooltip("How much higher the camera ends, in units, showing more of the building above the doorway. The angle never changes.")]
        [SerializeField] private float raise = 2f;

        [Tooltip("How long the pull back takes, in seconds. It starts and settles gently.")]
        [SerializeField, Min(0.5f)] private float pullSeconds = 11f;

        [Tooltip("The Exit View waits until the gameplay camera's zoom (a camera zone blend) has slowed below this speed, in units per second, so the hand-over has no jolt.")]
        [SerializeField, Min(0.01f)] private float settleSpeed = 0.3f;

        [Tooltip("The longest the Exit View waits for the gameplay camera to settle, in seconds.")]
        [SerializeField, Min(0f)] private float settleWait = 4f;

        //==================== END =====================
        [Header("End")]
        [Tooltip("Seconds standing outside, in the final frame, before the level ends through its exit.")]
        [SerializeField, Min(0f)] private float holdSeconds = 3.5f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";
        [ReadOnly, SerializeField, Range(0f, 1f)] private float doorOpen;
        [ReadOnly, SerializeField, Range(0f, 1f)] private float daylight;
        [ReadOnly, SerializeField] private float pulled;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private BoxCollider area;
        private CharacterController body;
        private PlayerAnimationDriver driver;
        private Animator animator;
        private CharacterFacing facing;
        private float[] fullIntensity = new float[0];
        private MaterialPropertyBlock block;
        private int backdropColorId;
        private Color openColor = Color.white;
        private float doorClosedY;
        private float appliedDaylight = -1f;
        private bool holding;
        private Coroutine sequence;
        private Coroutine cameraPull;

        /// <summary>Where the ending is: Waiting, Stopping, Watching, Walking Out, Outside, Leaving.</summary>
        public string Stage => stage;

        /// <summary>True once the ending has taken control.</summary>
        public bool Played { get; private set; }

        /// <summary>True once the hold is over and the level can end.</summary>
        public bool Finished { get; private set; }

        /// <summary>How far open the door is, 0 shut to 1 open.</summary>
        public float DoorOpen => doorOpen;

        /// <summary>How far the daylight is in, 0 to 1.</summary>
        public float Daylight => daylight;

        /// <summary>How far back the Exit View camera has pulled from where it took over, in units.</summary>
        public float Pulled => pulled;

        public float PullBack => pullBack;

        public Transform StopAt => stopAt;

        public Transform WalkTo => walkTo;

        public AccessDoor Door => door;

        public CinemachineCamera ExitCamera => exitCamera;

        //==================== LIFECYCLE =====================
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

            if (player != null)
            {
                body = player.GetComponent<CharacterController>();
                driver = player.GetComponent<PlayerAnimationDriver>();
                animator = player.GetComponentInChildren<Animator>();
                facing = player.GetComponentInChildren<CharacterFacing>();
            }

            if (exitCamera != null)
            {
                exitCamera.enabled = false;
            }

            if (door != null)
            {
                doorClosedY = door.transform.position.y;
            }

            fullIntensity = new float[lights.Count];
            for (int i = 0; i < lights.Count; i++)
            {
                fullIntensity[i] = lights[i] != null ? lights[i].intensity : 0f;
            }

            block = new MaterialPropertyBlock();
            if (backdrop != null && backdrop.sharedMaterial != null)
            {
                Material material = backdrop.sharedMaterial;
                backdropColorId = material.HasProperty(BaseColorId) ? BaseColorId : ColorId;
                openColor = material.HasProperty(backdropColorId) ? material.GetColor(backdropColorId) : Color.white;
            }

            ApplyDaylight(0f);
        }

        private void OnEnable()
        {
            if (room != null)
            {
                room.WasReset += PutBack;
            }
        }

        private void OnDisable()
        {
            if (room != null)
            {
                room.WasReset -= PutBack;
            }
        }

        private void Update()
        {
            if (door != null)
            {
                doorOpen = door.State == AccessDoor.DoorState.Open
                    ? 1f
                    : Mathf.Clamp01((door.transform.position.y - doorClosedY) / doorRise);
            }

            float amount = Mathf.Clamp01(doorOpen / fullAt);
            ApplyDaylight(amount * amount * (3f - 2f * amount));

            if (stage == "Waiting" && CanStart())
            {
                sequence = StartCoroutine(Play());
            }
        }

        //==================== SEQUENCE =====================
        private bool CanStart()
        {
            if (player == null || body == null || stopAt == null || walkTo == null || !player.enabled)
            {
                return false;
            }

            FacilityUI ui = FacilityUI.Current;
            if (ui != null && (ui.IsReturning || ui.IsPaused || ui.IsLeaving || ui.IsEnding || ui.IsCutscene))
            {
                return false;
            }

            return player.IsGrounded && !player.IsSliding && area.bounds.Contains(player.transform.position + Vector3.up);
        }

        private IEnumerator Play()
        {
            stage = "Stopping";
            Played = true;
            FacilityUI ui = FacilityUI.Current;
            ui?.SetCutscene(true);
            if (door != null)
            {
                door.Unlock();
            }

            float sign = walkTo.position.x >= stopAt.position.x ? 1f : -1f;
            float pace = Mathf.Abs(player.Velocity.x);
            holding = true;
            if (driver != null)
            {
                driver.enabled = false;
            }

            player.enabled = false;
            if (facing != null)
            {
                facing.SnapTo(sign);
            }

            if (animator != null)
            {
                animator.SetBool("IsGrounded", true);
                animator.SetFloat("VerticalSpeed", 0f);
                animator.SetFloat("Speed", pace);
            }

            // 1. To a stop at Stop At. Coming in fast, they slow harder, so the stop is always in the same place; coming
            // in slowly, they walk on to it.
            float left = (stopAt.position.x - player.transform.position.x) * sign;
            float braking = left > 0.05f ? Mathf.Max(slowing, pace * pace / (2f * left)) : slowing;
            yield return MoveTo(stopAt.position.x, sign, pace, braking, 6f, Mathf.Max(pace, walkSpeed));
            stage = "Watching";
            float stoodAt = Time.unscaledTime;

            // 2. They stand while the door rises; the daylight follows it (Update).
            float giveUpAt = Time.unscaledTime + 20f;
            while (Time.unscaledTime < giveUpAt && ((door != null && doorOpen < walkWhenOpen) || Time.unscaledTime - stoodAt < standSeconds))
            {
                yield return null;
            }

            // 3-4. Out into the light, as the camera pulls back.
            cameraPull = StartCoroutine(PullCameraBack());
            stage = "Walking Out";
            yield return MoveTo(walkTo.position.x, sign, 0f, slowing, walkAcceleration, walkSpeed);
            stage = "Outside";

            // 5. The moment is held (and the camera allowed to settle), then the level ends through its exit.
            float until = Time.unscaledTime + holdSeconds;
            float latest = until + 3f;
            while (Time.unscaledTime < latest && (Time.unscaledTime < until || cameraPull != null))
            {
                yield return null;
            }

            stage = "Leaving";
            Finished = true;
            ui?.SetCutscene(false);
            sequence = null;
        }

        // Walks the body along X to a point on real time, easing into Top Speed and down to the stop, on the ground.
        private IEnumerator MoveTo(float x, float sign, float pace, float braking, float acceleration, float topSpeed)
        {
            float until = Time.unscaledTime + 30f;
            while (Time.unscaledTime < until)
            {
                float left = (x - player.transform.position.x) * sign;
                if (left <= 0.02f)
                {
                    break;
                }

                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float wanted = Mathf.Min(topSpeed, Mathf.Sqrt(2f * braking * left) + 0.3f);
                pace = Mathf.MoveTowards(pace, wanted, acceleration * dt);
                body.Move(new Vector3(Mathf.Min(pace * dt, left) * sign, -2f * dt, 0f));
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

        // The Exit View starts exactly where the gameplay camera is, with its lens, then eases back and settles.
        private IEnumerator PullCameraBack()
        {
            Camera view = Camera.main;
            if (exitCamera == null || view == null)
            {
                yield break;
            }

            // The gameplay camera may still be zooming out from a camera zone; taking over mid-zoom would stop it dead.
            float lastZ = view.transform.position.z;
            float stillFor = 0f;
            float waitUntil = Time.unscaledTime + settleWait;
            while (Time.unscaledTime < waitUntil && stillFor < 0.25f)
            {
                yield return null;
                float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
                float z = view.transform.position.z;
                stillFor = Mathf.Abs(z - lastZ) / dt < settleSpeed ? stillFor + dt : 0f;
                lastZ = z;
            }

            Transform cam = exitCamera.transform;
            cam.SetPositionAndRotation(view.transform.position, view.transform.rotation);
            LensSettings lens = exitCamera.Lens;
            lens.FieldOfView = view.fieldOfView;
            lens.NearClipPlane = view.nearClipPlane;
            lens.FarClipPlane = view.farClipPlane;
            exitCamera.Lens = lens;
            exitCamera.enabled = true;
            exitCamera.Prioritize();

            Vector3 from = cam.position;
            Vector3 to = new Vector3(endX, from.y + raise, from.z - pullBack);
            float started = Time.unscaledTime;
            while (true)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - started) / pullSeconds);
                float eased = t * t * t * (t * (6f * t - 15f) + 10f);
                cam.position = Vector3.LerpUnclamped(from, to, eased);
                pulled = from.z - cam.position.z;
                if (t >= 1f)
                {
                    cameraPull = null;
                    yield break;
                }

                yield return null;
            }
        }

        // A reset of the room during the sequence: the door shut, the light out, the gameplay camera and control back.
        private void PutBack()
        {
            if (Finished)
            {
                return;
            }

            if (sequence != null)
            {
                StopCoroutine(sequence);
                sequence = null;
            }

            if (cameraPull != null)
            {
                StopCoroutine(cameraPull);
                cameraPull = null;
            }

            if (exitCamera != null)
            {
                exitCamera.enabled = false;
            }

            if (holding && player != null)
            {
                player.ResetMotion();
                player.enabled = true;
                if (driver != null)
                {
                    driver.enabled = true;
                }

                FacilityUI.Current?.SetCutscene(false);
            }

            holding = false;
            if (door != null)
            {
                door.LockShutNow();
            }

            doorOpen = 0f;
            pulled = 0f;
            ApplyDaylight(0f);
            stage = "Waiting";
            Played = false;
        }

        private void ApplyDaylight(float amount)
        {
            daylight = amount;
            if (Mathf.Approximately(amount, appliedDaylight))
            {
                return;
            }

            appliedDaylight = amount;
            for (int i = 0; i < lights.Count; i++)
            {
                if (lights[i] == null)
                {
                    continue;
                }

                lights[i].intensity = fullIntensity[i] * amount;
                lights[i].enabled = amount > 0.001f;
            }

            if (backdrop != null)
            {
                backdrop.GetPropertyBlock(block);
                block.SetColor(backdropColorId, Color.Lerp(closedColor, openColor, amount));
                backdrop.SetPropertyBlock(block);
            }
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmos()
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box != null)
            {
                Gizmos.color = new Color(0.9f, 0.9f, 0.8f, 0.35f);
                Gizmos.matrix = transform.localToWorldMatrix;
                Gizmos.DrawWireCube(box.center, box.size);
                Gizmos.matrix = Matrix4x4.identity;
            }

            Gizmos.color = new Color(0.9f, 0.9f, 0.8f, 0.8f);
            if (stopAt != null)
            {
                Gizmos.DrawWireSphere(stopAt.position, 0.3f);
            }

            if (walkTo != null)
            {
                Gizmos.DrawWireSphere(walkTo.position, 0.3f);
            }

            if (stopAt != null && walkTo != null)
            {
                Gizmos.DrawLine(stopAt.position, walkTo.position);
            }
        }
    }
}
