using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace TheSpaceBetween
{
    /// <summary>
    /// Section 01 of Sector Pursuit, Entering The Sector. It rides on the First Gate sequence, which already brings the
    /// protagonist in, shuts the gate (the mechanical impact) and plays the intercom slots, so nothing about the gate is
    /// repeated:
    /// - Once the gate is shut, the protagonist turns back towards it, unsettled (the Animator's "Unsettled" state, a
    ///   nervous look around, if it exists). The look around plays once, then the protagonist stands still.
    /// - During the intercom, mechanical movement approaches from behind (a sound slot), the security hatch opens and the
    ///   drones come down out of it, in view, so the player sees who they are running from before the chase.
    /// - When control returns, the protagonist turns to the corridor, the drones start hunting, and the chase is on.
    ///
    /// The intercom voice belongs to the First Gate's voice slot:
    /// [INTERCOM AUDIO: An anomaly has been detected moving through the sector. Security units are instructed to locate
    /// and contain it.] The recording is added later; until then the slot is silent and the timing is already right.
    ///
    /// If the First Gate is skipped (Continue from a later room), the drones are simply woken at once.
    /// </summary>
    public sealed class SectorEntry : MonoBehaviour
    {
        private const string LocomotionState = "Locomotion";

        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The First Gate sequence this rides on.")]
        [SerializeField] private FirstGateSequence gate;

        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The drones woken when control returns.")]
        [SerializeField] private List<SecurityDrone> drones = new List<SecurityDrone>();

        //==================== PERFORMANCE =====================
        [Header("Performance")]
        [Tooltip("The Animator state played while the protagonist stands facing the gate. Skipped if the Animator lacks it.")]
        [SerializeField] private string unsettledState = "Unsettled";

        [Tooltip("Real seconds after the gate shuts before the protagonist turns to it.")]
        [SerializeField, Min(0f)] private float turnDelay = 0.5f;

        [Tooltip("Real seconds the turn takes, each way.")]
        [SerializeField, Min(0.05f)] private float turnSeconds = 0.6f;

        [Tooltip("Seconds after control returns before the drones start hunting.")]
        [SerializeField, Min(0f)] private float droneDelay = 0.3f;

        //==================== SOUND SLOTS =====================
        [Header("Sound Slots (empty until the final sounds are supplied)")]
        [Tooltip("Mechanical movement approaching from behind, played this many real seconds into the intercom. The drones come down out of the hatch at the same moment.")]
        [SerializeField] private AudioSource approachSound;

        [SerializeField, Min(0f)] private float approachAt = 2f;

        [Tooltip("The security hatch opening as the drones come out.")]
        [SerializeField] private AudioSource hatchSound;

        //==================== EVENTS =====================
        [Header("Events")]
        [Tooltip("Invoked once when control returns and the chase begins.")]
        [SerializeField] private UnityEvent chaseBegins;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private Transform body;
        private CharacterFacing facing;
        private Animator animator;
        private bool chaseStarted;
        private bool dronesRevealed;

        public string Stage => stage;

        public bool ChaseStarted => chaseStarted;

        public bool DronesRevealed => dronesRevealed;

        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (player != null)
            {
                facing = player.GetComponentInChildren<CharacterFacing>();
                animator = player.GetComponentInChildren<Animator>();
                body = facing != null ? facing.transform : animator != null ? animator.transform : null;
            }
        }

        private void Start()
        {
            StartCoroutine(Play());
        }

        private IEnumerator Play()
        {
            // Wait for the gate's own sequence to decide what happens.
            yield return null;
            if (gate == null || gate.Stage == "Skipped")
            {
                BeginChase(0f);
                yield break;
            }

            while (gate.Stage != "Shut" && gate.Stage != "Skipped")
            {
                yield return null;
            }

            if (gate.Stage == "Skipped")
            {
                BeginChase(0f);
                yield break;
            }

            // The gate is shut. A beat, then the protagonist turns back to it.
            stage = "Turning To The Gate";
            yield return Wait(turnDelay);
            if (facing != null)
            {
                facing.enabled = false;
            }

            if (animator != null && HasState(unsettledState))
            {
                animator.CrossFadeInFixedTime(unsettledState, 0.35f);
                StartCoroutine(SettleAfterOneLook());
            }

            yield return Turn(1f, -1f);
            stage = "Unsettled";

            // The intercom: the First Gate plays its slots; the approach is heard from behind.
            while (gate.Stage != "Intercom" && !gate.Finished)
            {
                yield return null;
            }

            stage = "Intercom";
            float intercomFrom = Time.unscaledTime;
            bool approached = false;
            while (!gate.Finished)
            {
                if (!approached && Time.unscaledTime - intercomFrom >= approachAt)
                {
                    approached = true;
                    RevealDrones();
                }

                yield return null;
            }

            if (!approached)
            {
                RevealDrones();
            }

            // Control is back: the protagonist turns to the corridor, back into the normal movement and animation.
            stage = "Turning To The Corridor";
            if (animator != null)
            {
                animator.CrossFadeInFixedTime(LocomotionState, 0.3f);
            }

            yield return Turn(-1f, 1f);
            if (facing != null)
            {
                facing.enabled = true;
            }

            BeginChase(droneDelay);
        }

        private void BeginChase(float delay)
        {
            if (chaseStarted)
            {
                return;
            }

            chaseStarted = true;
            stage = "Chase";
            StartCoroutine(WakeDrones(delay));
            chaseBegins?.Invoke();
        }

        // Mechanical movement from behind: the hatch opens and the drones come down into view, not hunting yet.
        private void RevealDrones()
        {
            if (dronesRevealed)
            {
                return;
            }

            dronesRevealed = true;
            Play(approachSound);
            Play(hatchSound);
            foreach (SecurityDrone drone in drones)
            {
                if (drone != null)
                {
                    drone.Reveal();
                }
            }
        }

        // The nervous look around plays once; then the protagonist simply stands, still facing the gate.
        private IEnumerator SettleAfterOneLook()
        {
            int stateId = Animator.StringToHash(unsettledState);
            float waitedFrom = Time.unscaledTime;
            while (Time.unscaledTime - waitedFrom < 15f)
            {
                AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
                if (info.shortNameHash == stateId && !animator.IsInTransition(0) && info.normalizedTime >= 0.94f)
                {
                    animator.SetFloat("Speed", 0f);
                    animator.CrossFadeInFixedTime(LocomotionState, 0.5f);
                    yield break;
                }

                // The look was cut short (control came back): nothing to settle.
                if (stage == "Turning To The Corridor" || stage == "Chase")
                {
                    yield break;
                }

                yield return null;
            }
        }

        private IEnumerator WakeDrones(float delay)
        {
            yield return new WaitForSeconds(delay);
            if (!dronesRevealed)
            {
                Play(hatchSound);
            }

            foreach (SecurityDrone drone in drones)
            {
                if (drone != null)
                {
                    drone.Activate();
                }
            }
        }

        // Turns the visible body from one side to the other, through facing the camera, the way the character always turns.
        private IEnumerator Turn(float fromSign, float toSign)
        {
            if (body == null)
            {
                yield break;
            }

            float from = fromSign > 0f ? 90f : 270f;
            float to = toSign > 0f ? 90f : 270f;
            float t = 0f;
            while (t < 1f)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f) / turnSeconds;
                body.localRotation = Quaternion.Euler(0f, Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t)), 0f);
                yield return null;
            }
        }

        private bool HasState(string stateName)
        {
            return animator != null && animator.runtimeAnimatorController != null && animator.HasState(0, Animator.StringToHash(stateName));
        }

        private static void Play(AudioSource source)
        {
            if (source != null && source.clip != null)
            {
                source.Play();
            }
        }

        private static IEnumerator Wait(float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until)
            {
                yield return null;
            }
        }
    }
}
