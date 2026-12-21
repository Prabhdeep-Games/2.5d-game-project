using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;

namespace TheSpaceBetween
{
    /// <summary>
    /// The Central Core memory. The first time the protagonist reaches the containment chamber, control is taken away for
    /// about twelve seconds (never more than Max Seconds): the machine strains and the lights dip, the protagonist's
    /// outline splits in the swap's cyan, and the room is shown as it once was, still in the same side view. A figure in
    /// the chamber raises an open hand to the glass and the protagonist raises theirs; behind them a silhouette on the
    /// displacement bay is swapped with a box by the swap itself and flickers, unstable. Then a hard cut back to the
    /// present, the hand comes down and control returns.
    ///
    /// Nothing is said or written. The past is one group of objects (Memory State) switched on for the memory and off
    /// again, plus a graded Volume, brighter lights and a faster machine; everything is recorded first and put back after,
    /// also when the sequence is cut short or the scene is left. It plays once per scene load and is skipped when the
    /// player is found already past it. When it ends (or is skipped) it powers the puzzle: the Core Eye and the shutters.
    /// </summary>
    public sealed class CoreFlashback : MonoBehaviour
    {
        private const float WatchdogMargin = 0.25f;

        [Header("Cast")]
        [Tooltip("The protagonist. Found in the scene when left empty.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("Where the trigger starts, at floor level. The memory begins once the protagonist stands on the floor between here and Zone Length further on.")]
        [SerializeField] private Transform startAt;

        [SerializeField, Min(0.5f)] private float zoneLength = 4f;

        [Tooltip("Where the protagonist is walked to and stops, facing the chamber glass.")]
        [SerializeField] private Transform standAt;

        [Tooltip("Walking pace into the stand point, metres per second.")]
        [SerializeField, Min(0.5f)] private float walkSpeed = 2.6f;

        [Header("Camera")]
        [Tooltip("A held side-on camera, closer than the follow camera. Live for the memory only, never turning.")]
        [SerializeField] private CinemachineCamera holdCamera;

        [Header("The past")]
        [Tooltip("Everything that exists only in the memory: the figure, the gallery, the experiment. Off in the present.")]
        [SerializeField] private GameObject memoryState;

        [Tooltip("Things that exist only in the present (dust, damage, the empty chamber's look). Hidden during the memory.")]
        [SerializeField] private GameObject[] presentOnly = new GameObject[0];

        [Tooltip("The memory's grade: weight 0 in the present, raised over the split and dropped at the cut.")]
        [SerializeField] private Volume memoryVolume;

        [Tooltip("Room lights that dip as the machine strains and burn brighter and cooler in the past.")]
        [SerializeField] private Light[] roomLights = new Light[0];

        [SerializeField, Min(0f)] private float memoryLightScale = 1.35f;

        [SerializeField] private Color memoryLightColor = new Color(0.86f, 0.93f, 1f, 1f);

        [Tooltip("Glowing strips of the machine (unlit light panels), burning brighter in the past.")]
        [SerializeField] private Renderer[] glowRenderers = new Renderer[0];

        [Tooltip("The strips' colour in the past. Warm white: cyan is kept for the swap alone.")]
        [SerializeField, ColorUsage(false, true)] private Color memoryGlow = new Color(1f, 0.96f, 0.88f, 1f) * 1.8f;

        [Tooltip("The machine's moving parts. They shiver as it strains and run faster in the past.")]
        [SerializeField] private MachineMotion[] machine = new MachineMotion[0];

        [SerializeField, Range(0f, 1.5f)] private float memoryDrive = 1.3f;

        [SerializeField, Min(0f)] private float trembleStrength = 0.03f;

        [Header("The figure")]
        [Tooltip("The figure in the containment chamber, with its own Reach Pose (the arm nearest the camera).")]
        [SerializeField] private ReachPose figure;

        [Tooltip("The point on the chamber glass both hands reach for.")]
        [SerializeField] private Transform glassPoint;

        [Header("The experiment")]
        [Tooltip("The silhouette on the displacement bay. Its own swap ability trades it with the box.")]
        [SerializeField] private SwapAbility subject;

        [SerializeField] private Swappable box;

        [Header("Afterwards")]
        [Tooltip("Mechanisms powered when the memory ends or is skipped: the Core Eye and the cradle shutters.")]
        [SerializeField] private Mechanism[] powerWhenDone = new Mechanism[0];

        [Header("Sound (silent until clips are supplied)")]
        [SerializeField] private AudioSource audioSource;

        [SerializeField] private AudioClip strainClip;

        [SerializeField] private AudioClip memoryInClip;

        [SerializeField] private AudioClip experimentClip;

        [SerializeField] private AudioClip returnClip;

        [Header("Timing (real seconds, from the moment control is taken)")]
        [SerializeField, Min(0f)] private float strainSeconds = 1.5f;

        [SerializeField, Min(0.1f)] private float splitSeconds = 1.2f;

        [SerializeField, Min(0f)] private float figureReachAfter = 0.9f;

        [SerializeField, Min(0f)] private float answerAfter = 0.8f;

        [SerializeField, Min(0f)] private float touchSeconds = 2f;

        [SerializeField, Min(0f)] private float experimentAfter = 0.6f;

        [SerializeField, Min(0f)] private float unstableAfter = 0.9f;

        [SerializeField, Min(0.1f)] private float unstableSeconds = 1.6f;

        [SerializeField, Min(0f)] private float lowerSeconds = 1.2f;

        [SerializeField, Min(0f)] private float settleSeconds = 1.5f;

        [Tooltip("Control always returns by this time, whatever happens.")]
        [SerializeField, Range(5f, 20f)] private float maxSeconds = 18f;

        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        [ReadOnly, SerializeField] private float elapsed;

        private readonly List<LightState> lightStates = new List<LightState>();
        private readonly List<GlowState> glowStates = new List<GlowState>();
        private readonly List<float> drives = new List<float>();
        private readonly List<bool> presentStates = new List<bool>();
        private DisplacementRenderer splitRenderer;
        private DisplacementRenderer experimentRenderer;
        private DisplacementRenderer.Look look;
        private Swappable playerBody;
        private Swappable subjectBody;
        private SwapFeedback playerFeedback;
        private ReachPose playerReach;
        private CharacterFacing heldFacing;
        private Animator playerAnimator;
        private PlayerAnimationDriver playerDriver;
        private FacilityUI ui;
        private Vector3 subjectHome;
        private Vector3 boxHome;
        private float lightDip = 1f;
        private float lightBlend;
        private bool started;
        private bool playing;
        private bool inMemory;
        private bool recorded;
        private bool cutShort;

        private struct LightState
        {
            public Light Light;
            public float Intensity;
            public Color Color;
        }

        private struct GlowState
        {
            public Renderer Renderer;
            public MaterialPropertyBlock Block;
            public bool HadBlock;
        }

        public string Stage => stage;

        /// <summary>Real seconds from the moment control was taken until it was given back (or until now while playing).</summary>
        public float Elapsed => elapsed;

        public bool Played { get; private set; }

        public bool Finished { get; private set; }

        public bool IsPlaying => playing;

        /// <summary>Whether the past is showing right now.</summary>
        public bool InMemory => inMemory;

        /// <summary>Whether the experiment's swap went through in the memory.</summary>
        public bool ExperimentSwapped { get; private set; }

        /// <summary>Whether the watchdog had to end it early.</summary>
        public bool CutShort => cutShort;

        public float MaxSeconds => maxSeconds;

        public GameObject MemoryState => memoryState;

        public ReachPose Figure => figure;

        public ReachPose PlayerReach => playerReach;

        public float MemoryWeight => memoryVolume != null ? memoryVolume.weight : 0f;

        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (player != null)
            {
                playerBody = player.GetComponent<Swappable>();
                playerFeedback = player.GetComponent<SwapFeedback>();
                playerAnimator = player.GetComponentInChildren<Animator>();
                playerDriver = player.GetComponent<PlayerAnimationDriver>();
            }

            subjectBody = subject != null ? subject.GetComponent<Swappable>() : null;
            subjectHome = subject != null ? subject.transform.position : Vector3.zero;
            boxHome = box != null ? box.transform.position : Vector3.zero;

            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }

            if (memoryState != null)
            {
                memoryState.SetActive(false);
            }

            if (memoryVolume != null)
            {
                memoryVolume.weight = 0f;
            }

            splitRenderer = new DisplacementRenderer();
            experimentRenderer = new DisplacementRenderer();
        }

        private void OnDisable()
        {
            if (playing)
            {
                StopAllCoroutines();
                Restore();
                PowerPuzzle();
                playing = false;
                stage = "Stopped (restored)";
                Finished = true;
            }
        }

        private void OnDestroy()
        {
            splitRenderer?.Dispose();
            experimentRenderer?.Dispose();
        }

        private void Update()
        {
            if (playing)
            {
                elapsed += Paused() ? 0f : Time.unscaledDeltaTime;
                if (elapsed >= maxSeconds - WatchdogMargin && !cutShort)
                {
                    // Never longer than the limit: put everything back and give control back now.
                    cutShort = true;
                    StopAllCoroutines();
                    Restore();
                    PowerPuzzle();
                    playing = false;
                    stage = "Done (cut short)";
                    Finished = true;
                }

                return;
            }

            if (started || player == null || startAt == null || standAt == null)
            {
                return;
            }

            ui = FacilityUI.Current;
            if (ui != null && (ui.IsArriving || ui.IsPaused || ui.IsReturning || ui.IsLeaving || ui.IsEnding || ui.IsCutscene))
            {
                return;
            }

            if (!player.enabled || !player.IsGrounded)
            {
                return;
            }

            float along = player.transform.position.x - startAt.position.x;
            float feet = playerBody != null ? playerBody.Anchor.y : player.transform.position.y;
            bool onTheFloor = feet < startAt.position.y + 1f;
            if (along >= 0f && along <= zoneLength && onTheFloor)
            {
                started = true;
                StartCoroutine(Play());
            }
            else if (along > zoneLength || (along >= 0f && !onTheFloor))
            {
                started = true;
                PowerPuzzle();
                stage = "Skipped (already past)";
                Finished = true;
            }
        }

        private void LateUpdate()
        {
            splitRenderer.Draw(look);
            experimentRenderer.Draw(look);

            if (!playing || !recorded)
            {
                return;
            }

            foreach (LightState state in lightStates)
            {
                if (state.Light == null)
                {
                    continue;
                }

                float past = Mathf.Lerp(1f, memoryLightScale, lightBlend);
                state.Light.intensity = state.Intensity * past * lightDip;
                state.Light.color = Color.Lerp(state.Color, state.Color * memoryLightColor, lightBlend);
            }
        }

        private bool Paused()
        {
            return ui != null && ui.IsPaused;
        }

        // Real time that stands still while the game is paused.
        private IEnumerator Wait(float seconds)
        {
            float left = seconds;
            while (left > 0f)
            {
                yield return null;
                left -= Paused() ? 0f : Time.unscaledDeltaTime;
            }
        }

        private IEnumerator Play()
        {
            playing = true;
            Played = true;
            elapsed = 0f;
            stage = "Taken";
            Record();

            ui = FacilityUI.Current;
            ui?.SetCutscene(true);
            if (playerFeedback != null)
            {
                look = playerFeedback.DisplacementLook;
                playerFeedback.enabled = false;
            }

            Play(strainClip);
            foreach (MachineMotion part in machine)
            {
                if (part != null)
                {
                    part.Tremble(trembleStrength, strainSeconds + splitSeconds);
                }
            }

            // 1. The machine strains; the protagonist is brought to the glass and stops.
            float strainEnd = elapsed + strainSeconds;
            yield return WalkToGlass();
            while (elapsed < strainEnd)
            {
                lightDip = Dip(0.35f);
                yield return null;
            }

            // 2. The outline splits in the swap's cyan and the present gives way.
            stage = "Splitting";
            if (holdCamera != null)
            {
                holdCamera.enabled = true;
                holdCamera.Prioritize();
            }

            Play(memoryInClip);
            float splitStart = elapsed;
            float nextSplit = 0f;
            while (elapsed - splitStart < splitSeconds)
            {
                float t = (elapsed - splitStart) / splitSeconds;
                if (elapsed - splitStart >= nextSplit && playerBody != null)
                {
                    splitRenderer.Begin(playerBody, playerBody, 0.32f);
                    nextSplit += 0.4f;
                }

                lightDip = Dip(0.5f * (1f - t));
                if (memoryVolume != null)
                {
                    memoryVolume.weight = Mathf.SmoothStep(0f, 1f, t);
                }

                yield return null;
            }

            // 3. The past: the same room, running at full, watched.
            stage = "Memory";
            ShowPast(true);
            yield return Wait(figureReachAfter);
            if (figure != null && glassPoint != null)
            {
                figure.ReachTo(glassPoint.position);
            }

            yield return Wait(answerAfter);
            if (playerAnimator != null && glassPoint != null)
            {
                playerReach = playerAnimator.GetComponent<ReachPose>();
                if (playerReach == null)
                {
                    playerReach = playerAnimator.gameObject.AddComponent<ReachPose>();
                }

                playerReach.ReachTo(glassPoint.position);
            }

            yield return Wait(touchSeconds);

            // 4. Behind them, the experiment: the swap, done to someone else.
            stage = "Experiment";
            yield return Wait(experimentAfter);
            yield return Experiment();
            yield return Wait(unstableAfter);

            stage = "Unstable";
            float unstableStart = elapsed;
            float nextFlicker = 0f;
            foreach (MachineMotion part in machine)
            {
                if (part != null)
                {
                    part.Tremble(trembleStrength * 1.6f, unstableSeconds);
                }
            }

            while (elapsed - unstableStart < unstableSeconds)
            {
                if (elapsed - unstableStart >= nextFlicker && subjectBody != null && subjectBody.isActiveAndEnabled)
                {
                    experimentRenderer.Begin(subjectBody, subjectBody, 0.26f);
                    nextFlicker += Random.Range(0.28f, 0.42f);
                }

                lightDip = Dip(0.55f);
                yield return null;
            }

            // 5. Hard cut back to the present. The hand comes down slowly; then control returns.
            stage = "Returning";
            ShowPast(false);
            splitRenderer.Stop();
            experimentRenderer.Stop();
            lightDip = 1f;
            Play(returnClip);
            if (memoryVolume != null)
            {
                memoryVolume.weight = 0f;
            }

            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }

            if (playerReach != null)
            {
                playerReach.Lower();
            }

            yield return Wait(lowerSeconds);
            yield return Wait(settleSeconds);

            Restore();
            PowerPuzzle();
            playing = false;
            stage = "Done";
            Finished = true;
        }

        // Brings the protagonist to the stand point by the glass at a walk, facing it, the way Walk In does.
        private IEnumerator WalkToGlass()
        {
            stage = "Walking to the glass";
            CharacterController body = player.GetComponent<CharacterController>();
            player.ResetMotion();
            if (playerDriver != null)
            {
                playerDriver.enabled = false;
            }

            player.enabled = false;
            float sign = standAt.position.x >= player.transform.position.x ? 1f : -1f;
            CharacterFacing facing = player.GetComponentInChildren<CharacterFacing>();
            if (facing != null)
            {
                facing.SnapTo(sign);
            }

            if (playerAnimator != null)
            {
                playerAnimator.SetBool("IsGrounded", true);
                playerAnimator.SetFloat("VerticalSpeed", 0f);
            }

            // Never long: if something stops the walk short, the memory starts from wherever the protagonist stands.
            float until = elapsed + 2.5f;
            float lastX = player.transform.position.x;
            float stuck = 0f;
            while (body != null && elapsed < until)
            {
                float left = (standAt.position.x - player.transform.position.x) * sign;
                if (left <= 0.02f)
                {
                    break;
                }

                float dt = Paused() ? 0f : Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float pace = Mathf.Min(walkSpeed, Mathf.Sqrt(2f * 3f * left) + 0.3f);
                body.Move(new Vector3(Mathf.Min(pace * dt, left) * sign, -2f * dt, 0f));
                if (playerAnimator != null)
                {
                    playerAnimator.SetFloat("Speed", pace);
                }

                lightDip = Dip(0.35f);
                yield return null;

                stuck = Mathf.Abs(player.transform.position.x - lastX) < 0.001f && dt > 0f ? stuck + dt : 0f;
                lastX = player.transform.position.x;
                if (stuck > 0.15f)
                {
                    break;
                }
            }

            if (playerAnimator != null)
            {
                playerAnimator.SetFloat("Speed", 0f);
            }

            // Held, not snapped: Character Facing picks its direction again every frame (towards the nearest swap target
            // while standing still), which turned the protagonist's back on the glass with the hand still raised to it.
            if (facing != null)
            {
                facing.Hold(glassPoint != null ? glassPoint.position.x - player.transform.position.x : sign);
                heldFacing = facing;
            }

            player.ResetMotion();
            player.enabled = true;
            if (playerDriver != null)
            {
                playerDriver.enabled = true;
            }
        }

        private IEnumerator Experiment()
        {
            if (subject == null || box == null || !subject.isActiveAndEnabled)
            {
                yield break;
            }

            Play(experimentClip);
            subject.Swapped += OnExperimentSwapped;
            subject.HoldAim(box.Center - subject.Origin);
            bool accepted = subject.TrySwap();
            if (!accepted)
            {
                Debug.LogWarning($"[{nameof(CoreFlashback)}] The experiment's swap was refused ({subject.LastResult}).", this);
            }

            float until = Time.unscaledTime + 2f;
            while (subject.IsSwapping && Time.unscaledTime < until)
            {
                yield return null;
            }

            subject.Swapped -= OnExperimentSwapped;
            subject.ReleaseAim();
            ExperimentSwapped = accepted && subject.LastResult == SwapRejection.None;
        }

        private void OnExperimentSwapped(Swappable other)
        {
            if (subjectBody != null && other != null)
            {
                experimentRenderer.Begin(subjectBody, other, subject.TotalDuration > 0f ? subject.TotalDuration : 0.3f);
            }
        }

        private void ShowPast(bool past)
        {
            inMemory = past;
            if (memoryState != null)
            {
                memoryState.SetActive(past);
            }

            for (int i = 0; i < presentOnly.Length; i++)
            {
                if (presentOnly[i] != null)
                {
                    presentOnly[i].SetActive(!past && presentStates[i]);
                }
            }

            lightBlend = past ? 1f : 0f;
            for (int i = 0; i < machine.Length; i++)
            {
                if (machine[i] != null)
                {
                    machine[i].SetDrive(past ? memoryDrive : drives[i], 0f);
                }
            }

            foreach (GlowState glow in glowStates)
            {
                if (glow.Renderer == null)
                {
                    continue;
                }

                if (past)
                {
                    MaterialPropertyBlock block = new MaterialPropertyBlock();
                    glow.Renderer.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", memoryGlow);
                    glow.Renderer.SetPropertyBlock(block);
                }
                else
                {
                    glow.Renderer.SetPropertyBlock(glow.HadBlock ? glow.Block : null);
                }
            }

            if (!past)
            {
                if (figure != null)
                {
                    figure.Clear();
                }

                if (subject != null)
                {
                    subject.transform.position = subjectHome;
                }

                if (box != null)
                {
                    box.transform.position = boxHome;
                }
            }
        }

        private void Record()
        {
            lightStates.Clear();
            foreach (Light l in roomLights)
            {
                if (l != null)
                {
                    lightStates.Add(new LightState { Light = l, Intensity = l.intensity, Color = l.color });
                }
            }

            glowStates.Clear();
            foreach (Renderer r in glowRenderers)
            {
                if (r == null)
                {
                    continue;
                }

                MaterialPropertyBlock block = new MaterialPropertyBlock();
                bool had = r.HasPropertyBlock();
                if (had)
                {
                    r.GetPropertyBlock(block);
                }

                glowStates.Add(new GlowState { Renderer = r, Block = block, HadBlock = had });
            }

            drives.Clear();
            foreach (MachineMotion part in machine)
            {
                drives.Add(part != null ? part.Drive : 1f);
            }

            presentStates.Clear();
            foreach (GameObject thing in presentOnly)
            {
                presentStates.Add(thing != null && thing.activeSelf);
            }

            recorded = true;
        }

        // Puts the present back exactly as it was and gives control back.
        private void Restore()
        {
            if (recorded)
            {
                ShowPast(false);
                foreach (LightState state in lightStates)
                {
                    if (state.Light != null)
                    {
                        state.Light.intensity = state.Intensity;
                        state.Light.color = state.Color;
                    }
                }

                foreach (MachineMotion part in machine)
                {
                    if (part != null)
                    {
                        part.StopTrembling();
                    }
                }

                recorded = false;
            }

            inMemory = false;
            lightDip = 1f;
            lightBlend = 0f;
            splitRenderer?.Stop();
            experimentRenderer?.Stop();
            if (memoryVolume != null)
            {
                memoryVolume.weight = 0f;
            }

            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }

            if (playerReach != null)
            {
                Destroy(playerReach);
                playerReach = null;
            }

            if (heldFacing != null)
            {
                heldFacing.Release();
                heldFacing = null;
            }

            if (player != null)
            {
                if (playerDriver != null)
                {
                    playerDriver.enabled = true;
                }

                player.enabled = true;
            }

            if (playerFeedback != null)
            {
                playerFeedback.enabled = true;
            }

            if (ui != null)
            {
                ui.SetCutscene(false);
            }
        }

        private void PowerPuzzle()
        {
            foreach (Mechanism mechanism in powerWhenDone)
            {
                if (mechanism != null)
                {
                    mechanism.SetPowered(true);
                }
            }
        }

        private void Play(AudioClip clip)
        {
            if (audioSource != null && clip != null)
            {
                audioSource.PlayOneShot(clip);
            }
        }

        // A random sag in the lights, down to 1 - depth.
        private static float Dip(float depth)
        {
            float noise = Mathf.PerlinNoise(Time.unscaledTime * 9f, 0.37f);
            return 1f - depth * Mathf.Clamp01(noise * 1.6f - 0.3f);
        }

        private void OnDrawGizmos()
        {
            if (startAt == null)
            {
                return;
            }

            Gizmos.color = new Color(0.66f, 0.86f, 0.88f, 0.7f);
            Vector3 a = startAt.position;
            Gizmos.DrawLine(a, a + Vector3.right * zoneLength);
            Gizmos.DrawLine(a, a + Vector3.up * 2f);
            Gizmos.DrawLine(a + Vector3.right * zoneLength, a + Vector3.right * zoneLength + Vector3.up * 2f);
            if (standAt != null)
            {
                Gizmos.DrawWireSphere(standAt.position, 0.25f);
            }
        }
    }
}
