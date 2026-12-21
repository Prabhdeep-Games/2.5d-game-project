using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The security gate of the Observation Section, from the access panels to the interception:
    /// 1. The detection camera over the gate watches the floor in front of it from the start, panels included (Camera On
    ///    From Start). A Watcher Switch outside its view, wired to it, switches it off: the way to avoid being seen.
    /// 2. The player uses both access panels (Latch: a second press does nothing). Each answers with a mechanical slot.
    ///    Gate Delay seconds after the last one, the gate's lock runs and it opens, and the route continues.
    /// 3. If the camera keeps the player in view for Camera Detection Seconds while it is on (its cone warms from yellow to
    ///    red meanwhile, and cools down again out of view), the breach: the security light turns red, the signal slot plays,
    ///    SECURITY BREACH. is shown and the gate locks. Once per attempt.
    /// 4. The interception, short and authored: control is taken (once the protagonist is on the ground) and they keep
    ///    walking forward for Walk Before Drones seconds, a beat of tension; then the drones are deployed, a wide camera
    ///    centres on the protagonist, one group closes in from behind and one from ahead, and after Capture Seconds the room
    ///    fails with CONTAINED.
    /// 5. The room's reset puts everything back for the retry: panels and switch off, gate shut and locked, camera back on
    ///    with its alarm cleared, light off, drones back in their hatches.
    /// With Camera On From Start off it behaves as first built: the camera only switches on as the gate opens.
    ///
    /// Also the answer to any other security camera that spots the player (the Lockdown Annex, the Core Eye): without panels
    /// and gate only parts 3 to 5 are left, one sequence per camera. With Leave Camera Power on, the retry does not touch the
    /// camera's switch, for a camera that a panel or another sequence turns on and off.
    /// The drones are the placeholder security drones, left Dormant (so their own pursuit never runs) and moved here.
    /// </summary>
    public sealed class ObservationSectionSequence : MonoBehaviour
    {
        [Header("Cast")]
        [SerializeField] private PlaceholderPlayerController player;
        [SerializeField] private List<ControlPanel> panels = new List<ControlPanel>();
        [SerializeField] private AccessDoor gate;
        [SerializeField] private SecurityCamera detectionCamera;

        [Tooltip("The camera watches from the start, so it has to be switched off (or avoided) before the panels are used. Off: it only switches on as the gate opens, so the player is always seen.")]
        [SerializeField] private bool cameraOnFromStart = true;

        [Tooltip("The retry only clears the camera's alarm and leaves its power alone, for a camera that something else switches.")]
        [SerializeField] private bool leaveCameraPower;

        [Tooltip("Optional: the panel, outside the camera's view, that switches the camera off. Put back to off by the retry.")]
        [SerializeField] private ControlPanel watcherSwitch;
        [SerializeField] private Light securityLight;
        [SerializeField] private RoomReset room;

        [Header("Interception")]
        [Tooltip("Drones that come from behind the protagonist.")]
        [SerializeField] private List<Transform> dronesBehind = new List<Transform>();

        [Tooltip("Drones that come from ahead, through the gate.")]
        [SerializeField] private List<Transform> dronesAhead = new List<Transform>();

        [Tooltip("Where the drones come into view from, measured from their place at the player: metres out to their own side, up, and towards the camera. Zero: they come from where they stand in the scene. For rooms with walls and ceilings in the way.")]
        [SerializeField] private Vector3 flyInFrom;

        [Tooltip("The wide camera that shows both groups closing in. Left switched off in the scene.")]
        [SerializeField] private CinemachineCamera interceptionCamera;

        [Tooltip("Seconds any camera in this level has to keep the player in view before its alarm goes off, so walking into a cone for a moment is forgiven. Applied to every Security Camera in the scene at the start.")]
        [SerializeField, Min(0f)] private float cameraDetectionSeconds = 2f;

        [Tooltip("Seconds the protagonist keeps walking forward once control is taken, before the drones are deployed.")]
        [SerializeField, Min(0f)] private float walkBeforeDrones = 1.5f;

        [Tooltip("Pace of that walk, in units per second. 1.58 is the Walking clip's own speed.")]
        [SerializeField, Min(0.5f)] private float walkSpeed = 1.58f;

        [SerializeField, Min(0f)] private float gateDelay = 1.5f;
        [SerializeField, Min(0.5f)] private float approachSeconds = 2.2f;
        [SerializeField, Min(0.5f)] private float captureSeconds = 3.2f;
        [SerializeField] private string breachText = "SECURITY BREACH.";

        [Header("Sound Slots (empty until the final sounds are supplied)")]
        [SerializeField] private AudioSource panelSound;
        [SerializeField] private AudioSource gateSound;
        [SerializeField] private AudioSource signalSound;

        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private readonly List<Vector3> homes = new List<Vector3>();
        private readonly List<bool> panelWasOn = new List<bool>();
        private bool gateStarted;
        private bool breached;
        private Color lightCalm;

        public string Stage => stage;

        public bool Breached => breached;

        public bool GateStarted => gateStarted;

        /// <summary>How many access panels the gate needs.</summary>
        public int PanelCount => panels.Count;

        private IEnumerable<Transform> AllDrones()
        {
            foreach (Transform d in dronesBehind) yield return d;
            foreach (Transform d in dronesAhead) yield return d;
        }

        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            foreach (Transform d in AllDrones())
            {
                homes.Add(d != null ? d.position : Vector3.zero);
            }

            foreach (ControlPanel p in panels)
            {
                panelWasOn.Add(false);
            }

            if (securityLight != null)
            {
                lightCalm = securityLight.color;
                securityLight.enabled = false;
            }
        }

        private void Start()
        {
            if (room != null)
            {
                room.WasReset += ResetSection;
            }

            if (detectionCamera != null && !cameraOnFromStart && !leaveCameraPower)
            {
                detectionCamera.SetPowered(false);
            }

            if (interceptionCamera != null)
            {
                interceptionCamera.enabled = false;
            }

            foreach (SecurityCamera watcher in FindObjectsByType<SecurityCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (watcher.gameObject.scene == gameObject.scene)
                {
                    watcher.DetectionSeconds = cameraDetectionSeconds;
                }
            }
        }

        private void Update()
        {
            // Each panel answers when it is switched on.
            bool all = panels.Count > 0;
            for (int i = 0; i < panels.Count; i++)
            {
                bool on = panels[i] != null && panels[i].IsOn;
                if (on && !panelWasOn[i])
                {
                    Play(panelSound);
                }

                panelWasOn[i] = on;
                all &= on;
            }

            if (all && !gateStarted)
            {
                gateStarted = true;
                StartCoroutine(OpenGate());
            }

            if (!breached && detectionCamera != null && detectionCamera.IsAlarmed)
            {
                breached = true;
                StartCoroutine(Breach());
            }
        }

        private IEnumerator OpenGate()
        {
            stage = "Access Responding";
            yield return Wait(gateDelay);
            stage = "Gate Opening";
            Play(gateSound);
            if (detectionCamera != null && !cameraOnFromStart)
            {
                detectionCamera.SetPowered(true);
            }

            if (gate != null)
            {
                gate.Unlock();
            }
        }

        private IEnumerator Breach()
        {
            stage = "Breach";
            FacilityUI ui = FacilityUI.Current;
            if (securityLight != null)
            {
                securityLight.enabled = true;
                securityLight.color = new Color(0.85f, 0.12f, 0.1f);
            }

            Play(signalSound);
            ui?.ShowMessage(breachText, null, 0.2f, false);
            if (gate != null)
            {
                gate.Lock();
            }

            // Control is taken as soon as the protagonist is on the ground (a breach mid-jump or mid-swap ends first). A fall
            // that ends in a hazard instead fails the room by itself, and its reset stops this.
            SwapAbility swap = player.GetComponent<SwapAbility>();
            float waitFrom = Time.unscaledTime;
            while ((!player.IsGrounded && Time.unscaledTime - waitFrom < 1.5f) || (swap != null && (swap.IsSwapping || swap.IsGesturing)))
            {
                yield return null;
            }

            // Switched off in that moment, by its panel or with the core: the breach is called off.
            if (leaveCameraPower && detectionCamera != null && !detectionCamera.IsActive)
            {
                CallOff(ui);
                yield break;
            }

            TakeControl(ui);

            // A beat of tension: the protagonist walks on, alone, before the drones come.
            stage = "Walking On";
            CharacterController body = player.GetComponent<CharacterController>();
            Animator animator = player.GetComponentInChildren<Animator>();
            float facing = Mathf.Sign(player.Facing.x == 0f ? 1f : player.Facing.x);
            float walked = 0f;
            while (walked < walkBeforeDrones)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                walked += dt;
                float ease = Mathf.Clamp01((walkBeforeDrones - walked) / 0.35f);

                // On a narrow ledge they stop at its edge instead of walking off.
                float pace = FloorAhead(facing) ? walkSpeed * ease : 0f;
                if (body != null && body.enabled)
                {
                    body.Move(new Vector3(facing * pace * dt, -2f * dt, 0f));
                }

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

            // The drones are deployed and close in from both sides, seen from the wide camera.
            stage = "Interception";
            if (interceptionCamera != null)
            {
                interceptionCamera.transform.position = new Vector3(player.transform.position.x, player.transform.position.y + 3f, interceptionCamera.transform.position.z);
                interceptionCamera.enabled = true;
                interceptionCamera.Prioritize();
            }

            var from = new List<Vector3>();
            var offsets = new List<Vector3>();
            int i = 0;
            foreach (Transform d in AllDrones())
            {
                bool behind = i < dronesBehind.Count;
                int slot = behind ? i : i - dronesBehind.Count;
                float side = behind ? -1f : 1f;
                var offset = new Vector3(side * (2.6f + slot * 1.4f), 2.2f + slot * 0.7f, 0f);
                offsets.Add(offset);
                if (d != null && flyInFrom != Vector3.zero)
                {
                    d.position = player.transform.position + offset + new Vector3(side * flyInFrom.x, flyInFrom.y, -flyInFrom.z);
                }

                from.Add(d != null ? d.position : Vector3.zero);
                SetHum(d, true);
                i++;
            }

            float t = 0f;
            while (t < captureSeconds)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / approachSeconds));
                int j = 0;
                foreach (Transform d in AllDrones())
                {
                    if (d != null)
                    {
                        d.position = Vector3.Lerp(from[j], player.transform.position + offsets[j], k) + Vector3.up * Mathf.Sin((t + j) * 2.4f) * 0.1f;
                    }

                    j++;
                }

                yield return null;
            }

            stage = "Captured";
            ui?.HideMessage(0.2f);
            ui?.SetCutscene(false);
            GiveControlBack();
            if (room != null)
            {
                room.Fail("CONTAINED");
            }
            else
            {
                ResetSection();
            }
        }

        private void CallOff(FacilityUI ui)
        {
            ui?.HideMessage(0.2f);
            if (securityLight != null)
            {
                securityLight.color = lightCalm;
                securityLight.enabled = false;
            }

            stage = "Waiting";
            breached = false;
        }

        // Whether there is something to stand on a step further along.
        private bool FloorAhead(float facing)
        {
            Vector3 from = player.transform.position + new Vector3(facing * 0.6f, 0f, 0f);
            return Physics.Raycast(from, Vector3.down, 1.8f, ~LayerMask.GetMask("Ignore Raycast", "UI"), QueryTriggerInteraction.Ignore);
        }

        // The cutscene takes over: no control, and the body is moved by the sequence (the animation would otherwise keep the
        // last stride, running on the spot).
        private void TakeControl(FacilityUI ui)
        {
            stage = "Control Taken";
            ui?.SetCutscene(true);
            player.enabled = false;
            PlayerAnimationDriver driver = player.GetComponentInChildren<PlayerAnimationDriver>();
            if (driver != null)
            {
                driver.enabled = false;
            }

            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.SetFloat("Speed", 0f);
                animator.SetBool("IsGrounded", true);
                animator.CrossFadeInFixedTime("Locomotion", 0.25f);
            }

        }

        private void GiveControlBack()
        {
            player.enabled = true;
            PlayerAnimationDriver driver = player.GetComponentInChildren<PlayerAnimationDriver>();
            if (driver != null)
            {
                driver.enabled = true;
            }
        }

        // The retry: everything back as it was before the panels were used.
        private void ResetSection()
        {
            if (stage == "Control Taken" || stage == "Walking On" || stage == "Interception")
            {
                FacilityUI.Current?.SetCutscene(false);
                GiveControlBack();
            }
            else if (stage == "Breach")
            {
                // Restarted before control was taken, so nothing else takes the breach text down.
                FacilityUI.Current?.HideMessage(0.2f);
            }

            StopAllCoroutines();
            foreach (ControlPanel p in panels)
            {
                if (p != null)
                {
                    p.SetOn(false);
                }
            }

            for (int i = 0; i < panelWasOn.Count; i++)
            {
                panelWasOn[i] = false;
            }

            if (watcherSwitch != null)
            {
                watcherSwitch.SetOn(false);
            }

            if (gate != null)
            {
                gate.Lock();
            }

            if (detectionCamera != null)
            {
                detectionCamera.ClearAlarm();
                if (!leaveCameraPower)
                {
                    detectionCamera.SetPowered(cameraOnFromStart);
                }
            }

            if (securityLight != null)
            {
                securityLight.color = lightCalm;
                securityLight.enabled = false;
            }

            if (interceptionCamera != null)
            {
                interceptionCamera.enabled = false;
            }

            int k = 0;
            foreach (Transform d in AllDrones())
            {
                if (d != null)
                {
                    d.position = homes[k];
                    SetHum(d, false);
                }

                k++;
            }

            gateStarted = false;
            breached = false;
            stage = "Waiting";
        }

        // The drones' own hum, heard while they fly in and silent again once they are back in their hatches.
        private static void SetHum(Transform drone, bool on)
        {
            SecurityDrone security = drone != null ? drone.GetComponent<SecurityDrone>() : null;
            if (security == null)
            {
                return;
            }

            if (on)
            {
                security.PlayHum();
            }
            else
            {
                security.StopHum();
            }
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
