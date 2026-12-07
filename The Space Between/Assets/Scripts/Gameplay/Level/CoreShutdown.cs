using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The Central Core going down, one anchor at a time. Each released anchor is a step down: its share of the core's
    /// light strips goes dark, the machine slows by a share and the room lights sag a step, so the player sees the
    /// machine lose its hold as they work. Once every anchor is displaced, a short camera-only sequence (about six
    /// seconds): control is held, the view settles on the core, the last strips fail, the machine winds down to a stop,
    /// the room drops to emergency light and the sealed exit opens; the protagonist is left facing it. A consequence of
    /// the puzzle, not an explosion. No dialogue.
    /// </summary>
    public sealed class CoreShutdown : MonoBehaviour
    {
        [Header("Core")]
        [Tooltip("Every anchor that must be displaced.")]
        [SerializeField] private List<CoreAnchor> anchors = new List<CoreAnchor>();

        [Tooltip("Powered when the core is down, such as the chamber's sealed exit door.")]
        [SerializeField] private List<Mechanism> exitDoors = new List<Mechanism>();

        [Tooltip("Switched off the moment the shutdown starts, such as the core's security camera.")]
        [SerializeField] private List<Mechanism> switchedOffAtStart = new List<Mechanism>();

        [Header("Sequence")]
        [Tooltip("The still view of the core held during the shutdown. Off until then.")]
        [SerializeField] private CinemachineCamera coreView;

        [Tooltip("The core's own light strips, switched off one after another.")]
        [SerializeField] private List<Renderer> coreLights = new List<Renderer>();

        [Tooltip("The machine's moving parts: each released anchor slows them by a share, the last one stops them.")]
        [SerializeField] private List<MachineMotion> machine = new List<MachineMotion>();

        [Tooltip("The protagonist, turned to face the exit at the end. Found in the scene when left empty.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The exit the protagonist faces once the core is down.")]
        [SerializeField] private Transform exitPoint;

        [Tooltip("Real seconds each anchor's step down takes (strips, machine and lights).")]
        [SerializeField, Min(0.1f)] private float stepSeconds = 1.4f;

        [Header("Sound (silent until clips are supplied)")]
        [SerializeField] private AudioSource audioSource;

        [Tooltip("Played as each anchor's step down begins.")]
        [SerializeField] private AudioClip stepClip;

        [Tooltip("Played as the core finally goes down.")]
        [SerializeField] private AudioClip shutdownClip;

        [Header("Lights")]
        [Tooltip("Room lights that fade down to the given fraction.")]
        [SerializeField] private List<Light> roomLights = new List<Light>();

        [Tooltip("How much of the room light is left after the shutdown.")]
        [SerializeField, Range(0f, 1f)] private float remainingLight = 0.25f;

        [Tooltip("Switched on when the power fails: the emergency lighting.")]
        [SerializeField] private GameObject emergencyLights;

        [Tooltip("Real seconds before the view moves to the core.")]
        [SerializeField, Min(0f)] private float settleSeconds = 0.6f;

        [Tooltip("Real seconds over which the lights fail.")]
        [SerializeField, Min(0.1f)] private float failSeconds = 3f;

        [Tooltip("Real seconds held in emergency light before control returns.")]
        [SerializeField, Min(0f)] private float holdSeconds = 2.2f;

        [ReadOnly, SerializeField] private string stage = "Running";

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private bool started;
        private int stepsShown;
        private float[] lightStart;
        private float[] driveStart;
        private Coroutine stepping;

        public string Stage => stage;

        public bool IsDown => stage == "Down";

        public int Displaced
        {
            get
            {
                int count = 0;
                foreach (CoreAnchor anchor in anchors)
                {
                    if (anchor != null && anchor.Released)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public int AnchorCount => anchors.Count;

        /// <summary>How many anchors' steps down have been shown (the last anchor's is the shutdown itself).</summary>
        public int StepsShown => stepsShown;

        /// <summary>The machine's speed now, as a fraction of its speed at the start (1 running, 0 stopped).</summary>
        public float MachineDrive
        {
            get
            {
                if (driveStart == null)
                {
                    return 1f;
                }

                for (int i = 0; i < machine.Count; i++)
                {
                    if (machine[i] != null && driveStart[i] > 0f)
                    {
                        return machine[i].Drive / driveStart[i];
                    }
                }

                return 1f;
            }
        }

        /// <summary>How many of the core's light strips are dark.</summary>
        public int StripsDark { get; private set; }

        private void Awake()
        {
            if (coreView != null)
            {
                coreView.enabled = false;
            }

            if (emergencyLights != null)
            {
                emergencyLights.SetActive(false);
            }

            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }
        }

        private void Start()
        {
            // Measured once the scene is set up, so every step is a share of the room as it was built.
            lightStart = new float[roomLights.Count];
            for (int i = 0; i < roomLights.Count; i++)
            {
                lightStart[i] = roomLights[i] != null ? roomLights[i].intensity : 0f;
            }

            driveStart = new float[machine.Count];
            for (int i = 0; i < machine.Count; i++)
            {
                driveStart[i] = machine[i] != null ? machine[i].Drive : 0f;
            }
        }

        private void Update()
        {
            if (started || anchors.Count == 0)
            {
                return;
            }

            int displaced = Displaced;
            if (displaced < anchors.Count)
            {
                if (displaced > stepsShown && stepping == null)
                {
                    stepping = StartCoroutine(Step(++stepsShown));
                }

                return;
            }

            if (stepping != null)
            {
                return;
            }

            FacilityUI ui = FacilityUI.Current;
            if (ui != null && (ui.IsReturning || ui.IsPaused || ui.IsLeaving || ui.IsEnding))
            {
                return;
            }

            started = true;
            StartCoroutine(Play(ui));
        }

        private IEnumerator Play(FacilityUI ui)
        {
            stage = "Settling";
            foreach (Mechanism mechanism in switchedOffAtStart)
            {
                if (mechanism != null)
                {
                    mechanism.SetPowered(false);
                }
            }

            if (ui != null)
            {
                ui.SetCutscene(true);
            }

            yield return new WaitForSecondsRealtime(settleSeconds);
            if (coreView != null)
            {
                coreView.enabled = true;
                coreView.Prioritize();
            }

            stage = "Failing";
            Play(shutdownClip);
            var start = new float[roomLights.Count];
            for (int i = 0; i < roomLights.Count; i++)
            {
                start[i] = roomLights[i] != null ? roomLights[i].intensity : 0f;
            }

            float[] fullLight = lightStart ?? start;
            for (int i = 0; i < machine.Count; i++)
            {
                if (machine[i] != null)
                {
                    machine[i].SetDrive(0f, failSeconds * 1.4f);
                }
            }

            int firstLit = StripsDark;
            float began = Time.unscaledTime;
            while (Time.unscaledTime - began < failSeconds)
            {
                float t = (Time.unscaledTime - began) / failSeconds;
                for (int i = 0; i < roomLights.Count; i++)
                {
                    if (roomLights[i] != null)
                    {
                        roomLights[i].intensity = Mathf.Lerp(start[i], fullLight[i] * remainingLight, t);
                    }
                }

                int due = firstLit + Mathf.FloorToInt(t * (coreLights.Count - firstLit + 1));
                SwitchOffUpTo(due);
                yield return null;
            }

            SwitchOffUpTo(coreLights.Count);

            if (emergencyLights != null)
            {
                emergencyLights.SetActive(true);
            }

            foreach (Mechanism door in exitDoors)
            {
                if (door != null)
                {
                    door.SetPowered(true);
                }
            }

            stage = "Emergency";
            FaceExit();
            yield return new WaitForSecondsRealtime(holdSeconds);
            if (coreView != null)
            {
                coreView.enabled = false;
            }

            if (ui != null)
            {
                ui.SetCutscene(false);
            }

            ReleaseFacing();
            stage = "Down";
        }

        // One anchor's step down: its share of the strips goes dark, the machine slows a share and the lights sag a step.
        private IEnumerator Step(int step)
        {
            int count = anchors.Count;
            stage = $"Step {step} of {count}";
            Play(stepClip);
            float share = (float)step / count;
            for (int i = 0; i < machine.Count; i++)
            {
                if (machine[i] != null)
                {
                    machine[i].SetDrive(driveStart[i] * (1f - share), stepSeconds * 1.5f);
                }
            }

            var from = new float[roomLights.Count];
            for (int i = 0; i < roomLights.Count; i++)
            {
                from[i] = roomLights[i] != null ? roomLights[i].intensity : 0f;
            }

            // The lights keep their last step for the shutdown itself, so it still has somewhere to fall to.
            float lightShare = Mathf.Lerp(1f, remainingLight, (float)step / (count + 1));
            int stripsDue = Mathf.FloorToInt(coreLights.Count * share);
            int firstDark = StripsDark;
            float began = Time.unscaledTime;
            while (Time.unscaledTime - began < stepSeconds)
            {
                float t = (Time.unscaledTime - began) / stepSeconds;
                for (int i = 0; i < roomLights.Count; i++)
                {
                    if (roomLights[i] != null)
                    {
                        roomLights[i].intensity = Mathf.Lerp(from[i], lightStart[i] * lightShare, Mathf.SmoothStep(0f, 1f, t));
                    }
                }

                SwitchOffUpTo(firstDark + Mathf.FloorToInt(t * (stripsDue - firstDark + 1)));
                yield return null;
            }

            SwitchOffUpTo(stripsDue);
            stage = "Running";
            stepping = null;
        }

        // Strips go dark from the bottom of the list up, never relit.
        private void SwitchOffUpTo(int count)
        {
            count = Mathf.Min(count, coreLights.Count);
            while (StripsDark < count)
            {
                SwitchOff(coreLights[StripsDark++]);
            }
        }

        private void OnDisable()
        {
            ReleaseFacing();
        }

        private void ReleaseFacing()
        {
            CharacterFacing facing = player != null ? player.GetComponentInChildren<CharacterFacing>() : null;
            if (facing != null && facing.IsHeld)
            {
                facing.Release();
            }
        }

        // Held, not only snapped: standing still, the character would otherwise turn back to whatever it last aimed at.
        private void FaceExit()
        {
            if (player == null || exitPoint == null)
            {
                return;
            }

            CharacterFacing facing = player.GetComponentInChildren<CharacterFacing>();
            if (facing != null)
            {
                facing.Hold(exitPoint.position.x - player.transform.position.x);
            }
        }

        private void Play(AudioClip clip)
        {
            if (audioSource != null && clip != null)
            {
                audioSource.PlayOneShot(clip);
            }
        }

        private static void SwitchOff(Renderer strip)
        {
            if (strip == null)
            {
                return;
            }

            var block = new MaterialPropertyBlock();
            strip.GetPropertyBlock(block);
            block.SetColor(BaseColorId, new Color(0.145f, 0.176f, 0.196f));
            block.SetColor(EmissionColorId, Color.black);
            strip.SetPropertyBlock(block);
        }
    }
}
