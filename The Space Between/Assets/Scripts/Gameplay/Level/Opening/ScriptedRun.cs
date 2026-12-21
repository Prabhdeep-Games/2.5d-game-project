using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace TheSpaceBetween
{
    /// <summary>
    /// The Run: the end of the opening. When the player's middle enters this object's Box Collider, control is taken and the
    /// protagonist runs on by themselves, deeper into the passage, as its lights fade. A run camera follows for a few
    /// seconds, then gives way to a still camera placed where it is: the view slows and stops, and the protagonist runs
    /// on out of the frame. The camera holds on the empty corridor, a mechanical sound echoes, the view cuts to black,
    /// and the next scene loads (with an optional loading line).
    ///
    /// Also the end of Sector Pursuit: there the empty frame is when the security drones come up the route the
    /// protagonist escaped through (the Empty Frame event).
    ///
    /// Should something block the way, such as a door that has not opened, the ending goes on after a moment instead of
    /// waiting for ever.
    ///
    /// It plays once and cannot be interrupted: the Facility UI treats it as a cutscene (no pause, no restart). It moves the
    /// player the way the drone cutscene does, with the player controller switched off, so the controller is unchanged.
    /// Real time throughout.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ScriptedRun : MonoBehaviour
    {
        private const float BlockedSeconds = 4f;    // Real seconds without getting any further before the ending goes on.
        private const float BlockedStep = 0.05f;

        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        //==================== RUN =====================
        [Header("Run")]
        [Tooltip("How fast the protagonist runs once control is taken, in units per second. The player's own run is 7.6.")]
        [SerializeField, Min(1f)] private float runSpeed = 7.6f;

        [Tooltip("Where the protagonist stops running, well out of the still camera's view: the distant opening.")]
        [SerializeField] private Transform runTo;

        //==================== CAMERA =====================
        [Header("Camera")]
        [Tooltip("The camera that follows the run.")]
        [SerializeField] private CinemachineCamera runCamera;

        [Tooltip("The camera that is left behind. Put where the run camera is when the follow ends; it slows to a stop there.")]
        [SerializeField] private CinemachineCamera stillCamera;

        [Tooltip("Real seconds the run camera follows before the view slows and stops.")]
        [SerializeField, Min(0f)] private float followSeconds = 3.5f;

        [Tooltip("Real seconds the view holds on the empty corridor before the cut.")]
        [SerializeField, Min(0f)] private float emptySeconds = 2.6f;

        [Tooltip("Off: the empty hold (and the Empty Frame event) starts once the protagonist reaches Run To. On: it starts the moment they leave the still camera's view, while they run on out of sight, so what follows them arrives sooner.")]
        [SerializeField] private bool emptyWhenOutOfView;

        [Tooltip("Real seconds into the empty hold when the mechanical sound plays.")]
        [SerializeField, Min(0f)] private float soundAt = 0.8f;

        [Tooltip("Real seconds of black before the next scene starts loading.")]
        [SerializeField, Min(0f)] private float blackSeconds = 1.2f;

        //==================== SLOW MOTION =====================
        [Header("Slow Motion")]
        [Tooltip("Real seconds of slow motion held as control is taken, before the camera lets go. 0 plays the run at normal speed.")]
        [SerializeField, Min(0f)] private float slowSeconds;

        [Tooltip("Game speed during that slow motion. 1 is normal.")]
        [SerializeField, Range(0.1f, 1f)] private float slowScale = 0.35f;

        [Tooltip("Real seconds to slow down (from whatever speed time is at, so a slow motion already playing flows into this one).")]
        [SerializeField, Min(0.01f)] private float slowEaseIn = 0.15f;

        [Tooltip("Real seconds to return to normal speed.")]
        [SerializeField, Min(0.01f)] private float slowEaseOut = 0.5f;

        //==================== LIGHT =====================
        [Header("Light")]
        [Tooltip("The passage's lights. They fade towards Remaining Light over the run, so the passage grows darker.")]
        [SerializeField] private List<Light> passageLights = new List<Light>();

        [Tooltip("How much of each light is left by the end of the run.")]
        [SerializeField, Range(0f, 1f)] private float remainingLight = 0.15f;

        //==================== NEXT SCENE =====================
        [Header("Next Scene")]
        [Tooltip("The scene to load after the cut to black. It must be in Build Settings.")]
        [SerializeField] private string nextScene = "L01_SectorPursuit";

        [Tooltip("The line on the loading screen. Empty shows no text.")]
        [SerializeField] private string loadingMessage = "";

        //==================== SOUND SLOTS =====================
        [Header("Sound Slots (empty until the final sounds are supplied)")]
        [SerializeField] private AudioSource mechanicalSound;

        //==================== EVENTS =====================
        [Header("Events")]
        [Tooltip("Invoked once when control is taken and the run begins.")]
        [SerializeField] private UnityEvent runStarted;

        [Tooltip("Invoked once when the protagonist has left the frame and the view holds on the empty space, for example to send the drones through it.")]
        [SerializeField] private UnityEvent emptyFrame;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private BoxCollider area;
        private bool started;
        private float normalFixedDeltaTime = 0.02f;
        private bool slowing;
        private bool soundPlayed;

        public string Stage => stage;

        public bool Started => started;

        public string NextScene => nextScene;

        public float EmptySeconds => emptySeconds;

        public string LoadingMessage => loadingMessage;

        public float SlowSeconds => slowSeconds;

        /// <summary>Real seconds the whole slow motion takes (in, held, out). 0 when there is none.</summary>
        public float SlowTotalSeconds => slowSeconds > 0f ? slowEaseIn + slowSeconds + slowEaseOut : 0f;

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

            if (Time.timeScale == 1f)
            {
                normalFixedDeltaTime = Time.fixedDeltaTime;
            }
        }

        // Never leaves the game slowed.
        private void OnDisable()
        {
            if (slowing)
            {
                SetTime(1f);
                slowing = false;
            }
        }

        private void SetTime(float scale)
        {
            Time.timeScale = scale;
            Time.fixedDeltaTime = normalFixedDeltaTime * Mathf.Max(scale, 0.01f);
        }

        // The slow motion's game speed at a moment of the run, in real seconds since control was taken.
        private float SlowScaleAt(float seconds, float from)
        {
            if (seconds < slowEaseIn)
            {
                return Mathf.Lerp(from, slowScale, Mathf.SmoothStep(0f, 1f, seconds / slowEaseIn));
            }

            seconds -= slowEaseIn;
            if (seconds < slowSeconds)
            {
                return slowScale;
            }

            seconds -= slowSeconds;
            return seconds < slowEaseOut ? Mathf.Lerp(slowScale, 1f, Mathf.SmoothStep(0f, 1f, seconds / slowEaseOut)) : 1f;
        }

        private void Update()
        {
            if (started || player == null || !area.bounds.Contains(player.transform.position + Vector3.up))
            {
                return;
            }

            FacilityUI ui = FacilityUI.Current;
            if (ui != null && (ui.IsReturning || ui.IsPaused || ui.IsLeaving || ui.IsEnding || ui.IsCutscene))
            {
                return;
            }

            started = true;
            StartCoroutine(Play(ui));
        }

        private IEnumerator Play(FacilityUI ui)
        {
            stage = "Running";
            ui?.SetCutscene(true);
            Animator animator = player.GetComponentInChildren<Animator>();
            PlayerAnimationDriver driver = player.GetComponentInChildren<PlayerAnimationDriver>();
            CharacterController body = player.GetComponent<CharacterController>();
            if (driver != null)
            {
                driver.enabled = false;
            }

            // The script runs the player from here: the controller would otherwise slow them to a stop.
            player.enabled = false;
            runStarted?.Invoke();
            if (animator != null)
            {
                animator.SetBool("IsGrounded", true);
                animator.SetFloat("Speed", runSpeed);
                animator.CrossFadeInFixedTime("Locomotion", 0.15f);
            }

            if (runCamera != null)
            {
                runCamera.enabled = true;
                runCamera.Prioritize();
            }

            var startIntensity = new float[passageLights.Count];
            for (int i = 0; i < passageLights.Count; i++)
            {
                startIntensity[i] = passageLights[i] != null ? passageLights[i].intensity : 0f;
            }

            // A slow-motion moment still playing (the landing from the wall, say) hands its speed over to this one.
            float slowFrom = Time.timeScale;
            if (slowSeconds > 0f)
            {
                SlowMotionMoment.CancelActive();
                slowing = true;
                SetTime(slowFrom);
            }

            float began = Time.unscaledTime;
            float endX = runTo != null ? runTo.position.x : player.transform.position.x + 60f;
            float totalSeconds = Mathf.Max((endX - player.transform.position.x) / runSpeed, 0.1f);
            bool stopped = false;
            bool emptied = false;
            float emptyFrom = 0f;
            float furthest = player.transform.position.x;
            float furthestAt = began;
            while (player.transform.position.x < endX)
            {
                if (player.transform.position.x > furthest + BlockedStep)
                {
                    furthest = player.transform.position.x;
                    furthestAt = Time.unscaledTime;
                }
                else if (Time.unscaledTime - furthestAt > BlockedSeconds)
                {
                    Debug.LogWarning($"[{nameof(ScriptedRun)}] '{name}': something blocks the way at {player.transform.position}, so the ending goes on.", this);
                    break;
                }

                // Out of view early, with the camera settled: the empty hold starts now, and the run carries on unseen until
                // the hold is over.
                if (emptyWhenOutOfView && stopped && !emptied && CameraSettled() && OutOfView())
                {
                    emptied = true;
                    emptyFrom = Time.unscaledTime;
                    stage = "Empty Corridor";
                    emptyFrame?.Invoke();
                }

                if (emptied)
                {
                    PlaySoundInTheHold(emptyFrom);
                    if (Time.unscaledTime - emptyFrom >= emptySeconds)
                    {
                        break;
                    }
                }

                // The camera only lets go once the slow motion is over.
                if (slowing)
                {
                    float scale = SlowScaleAt(Time.unscaledTime - began, slowFrom);
                    SetTime(scale);
                    if (scale >= 1f && Time.unscaledTime - began > slowEaseIn)
                    {
                        slowing = false;
                    }
                }

                // Game time, so the run slows with the slow motion; at normal speed it is the same as before.
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f) * Time.timeScale;
                if (body != null && body.enabled)
                {
                    body.Move(new Vector3(runSpeed * dt, -2f * dt, 0f));
                }

                if (animator != null)
                {
                    animator.SetFloat("Speed", runSpeed);
                }

                float darkening = Mathf.Clamp01((Time.unscaledTime - began) / totalSeconds);
                for (int i = 0; i < passageLights.Count; i++)
                {
                    if (passageLights[i] != null)
                    {
                        passageLights[i].intensity = Mathf.Lerp(startIntensity[i], startIntensity[i] * remainingLight, darkening);
                    }
                }

                // The camera lets go: the still camera takes the run camera's place and the blend slows it to a stop.
                if (!stopped && Time.unscaledTime - began >= SlowTotalSeconds + followSeconds)
                {
                    stopped = true;
                    stage = "Camera Stopping";
                    if (stillCamera != null && runCamera != null)
                    {
                        stillCamera.transform.SetPositionAndRotation(runCamera.State.GetFinalPosition(), runCamera.State.GetFinalOrientation());
                        stillCamera.Lens = runCamera.State.Lens;
                        stillCamera.enabled = true;
                        stillCamera.Prioritize();
                    }
                }

                yield return null;
            }

            if (slowing)
            {
                SetTime(1f);
                slowing = false;
            }

            // Gone from view: the protagonist stops in the dark beyond the frame.
            stage = "Empty Corridor";
            if (animator != null)
            {
                animator.SetFloat("Speed", 0f);
            }

            if (!emptied)
            {
                emptyFrom = Time.unscaledTime;
                emptyFrame?.Invoke();
            }

            while (Time.unscaledTime - emptyFrom < emptySeconds)
            {
                PlaySoundInTheHold(emptyFrom);
                yield return null;
            }

            PlaySoundInTheHold(emptyFrom);

            // Cut to black.
            stage = "Black";
            ui?.FadeToDark(0f);
            float blackFrom = Time.unscaledTime;
            while (Time.unscaledTime - blackFrom < blackSeconds)
            {
                yield return null;
            }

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

        // The mechanical sound, once, Sound At seconds into the empty hold.
        private void PlaySoundInTheHold(float emptyFrom)
        {
            if (soundPlayed || Time.unscaledTime - emptyFrom < Mathf.Min(soundAt, emptySeconds))
            {
                return;
            }

            soundPlayed = true;
            if (mechanicalSound != null && mechanicalSound.clip != null)
            {
                mechanicalSound.Play();
            }
        }

        // The still camera has finished slowing to a stop (no blend left), so the empty frame really holds.
        private static bool CameraSettled()
        {
            Camera view = Camera.main;
            CinemachineBrain brain = view != null ? view.GetComponent<CinemachineBrain>() : null;
            return brain == null || !brain.IsBlending;
        }

        // The protagonist's whole body is past the edge of the view (on either side).
        private bool OutOfView()
        {
            Camera view = Camera.main;
            if (view == null)
            {
                return false;
            }

            const float halfBody = 0.6f;
            Vector3 position = player.transform.position;
            float behind = view.WorldToViewportPoint(position - Vector3.right * halfBody).x;
            float ahead = view.WorldToViewportPoint(position + Vector3.right * halfBody).x;
            return behind > 1f || ahead < 0f;
        }

        private void OnDrawGizmos()
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box == null)
            {
                return;
            }

            Gizmos.color = new Color(0.83f, 0.63f, 0.3f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
