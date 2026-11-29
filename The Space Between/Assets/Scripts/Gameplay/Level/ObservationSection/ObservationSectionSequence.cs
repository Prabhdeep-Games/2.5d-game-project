using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The security gate of the Observation Section, from the access panels to the interception:
    /// 1. The player uses both control panels (Latch: a second press does nothing). Each answers with a mechanical slot.
    /// 2. Gate Delay seconds after the last one, the gate's lock runs and it opens; the detection camera above it switches
    ///    on at the same moment, so the protagonist is exposed while the access system works.
    /// 3. When that camera actually sees the player (its alarm), the breach: the security light turns red, the signal slot
    ///    plays and SECURITY BREACH. is shown. Once per attempt.
    /// 4. The interception, short and authored: control is taken, a wide camera centres on the protagonist, one group of
    ///    drones comes from behind and one from ahead, the gate closes again in front, and after Capture Seconds the room
    ///    fails with CONTAINED.
    /// 5. The room's reset puts everything back for the retry: panels off, gate shut and locked, camera off and its alarm
    ///    cleared, light off, drones back in their hatches.
    /// The drones are the placeholder security drones, left Dormant (so their own pursuit never runs) and moved here.
    /// </summary>
    public sealed class ObservationSectionSequence : MonoBehaviour
    {
        [Header("Cast")]
        [SerializeField] private PlaceholderPlayerController player;
        [SerializeField] private List<ControlPanel> panels = new List<ControlPanel>();
        [SerializeField] private AccessDoor gate;
        [SerializeField] private SecurityCamera detectionCamera;
        [SerializeField] private Light securityLight;
        [SerializeField] private RoomReset room;

        [Header("Interception")]
        [Tooltip("Drones that come from behind the protagonist.")]
        [SerializeField] private List<Transform> dronesBehind = new List<Transform>();

        [Tooltip("Drones that come from ahead, through the gate.")]
        [SerializeField] private List<Transform> dronesAhead = new List<Transform>();

        [Tooltip("The wide camera that shows both groups closing in. Left switched off in the scene.")]
        [SerializeField] private CinemachineCamera interceptionCamera;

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

            if (detectionCamera != null)
            {
                detectionCamera.SetPowered(false);
            }

            if (interceptionCamera != null)
            {
                interceptionCamera.enabled = false;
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
            if (detectionCamera != null)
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

            // The interception: no control, a wide view, drones from both sides, the way ahead shut.
            stage = "Interception";
            ui?.SetCutscene(true);
            player.enabled = false;
            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.SetFloat("Speed", 0f);
            }

            if (interceptionCamera != null)
            {
                interceptionCamera.transform.position = new Vector3(player.transform.position.x, player.transform.position.y + 3f, interceptionCamera.transform.position.z);
                interceptionCamera.enabled = true;
                interceptionCamera.Prioritize();
            }

            if (gate != null)
            {
                gate.Lock();
            }

            var from = new List<Vector3>();
            var to = new List<Vector3>();
            int i = 0;
            foreach (Transform d in AllDrones())
            {
                if (d == null)
                {
                    from.Add(Vector3.zero);
                    to.Add(Vector3.zero);
                    i++;
                    continue;
                }

                bool behind = i < dronesBehind.Count;
                int slot = behind ? i : i - dronesBehind.Count;
                float side = behind ? -1f : 1f;
                from.Add(d.position);
                to.Add(player.transform.position + new Vector3(side * (2.6f + slot * 1.4f), 2.2f + slot * 0.7f, 0f));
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
                        d.position = Vector3.Lerp(from[j], to[j], k) + Vector3.up * Mathf.Sin((t + j) * 2.4f) * 0.1f;
                    }

                    j++;
                }

                yield return null;
            }

            stage = "Captured";
            ui?.HideMessage(0.2f);
            ui?.SetCutscene(false);
            player.enabled = true;
            if (room != null)
            {
                room.Fail("CONTAINED");
            }
            else
            {
                ResetSection();
            }
        }

        // The retry: everything back as it was before the panels were used.
        private void ResetSection()
        {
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

            if (gate != null)
            {
                gate.Lock();
            }

            if (detectionCamera != null)
            {
                detectionCamera.ClearAlarm();
                detectionCamera.SetPowered(false);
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
                }

                k++;
            }

            gateStarted = false;
            breached = false;
            stage = "Waiting";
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
