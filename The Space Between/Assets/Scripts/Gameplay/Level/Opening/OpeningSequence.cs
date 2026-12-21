using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The first two beats of the game, with no player control: The Transport and The Awakening.
    ///
    /// The Transport: the view starts black, a hum rises, and containment chambers glide past in the dark on their carriage,
    /// side-on, the camera travelling with them. For a moment the protagonist's chamber is lit in the foreground. Then black,
    /// an impact, silence, a crash and breaking glass; a few shards fall in the dark.
    ///
    /// After the impact the glass creaks, then smashes (the Glass Creak and Glass slots).
    ///
    /// The Awakening: the moment the tank breaks, the protagonist starts to crawl out through its broken front, in the black.
    /// An emergency strip fades up on the damaged chamber, seen from low down, on them already crawling towards the service
    /// corridor; they stop for a still moment on the floor and get up, the whole clip, then the gameplay camera takes over and walking is handed to the player
    /// (Opening Controls), which brings up the move prompt. Movement and its animation stay off until that hand-over.
    ///
    /// The crawl and the getting up play only when the Protagonist's Animator has the states named below. Until those clips
    /// exist, the crawl happens out of sight: the low camera holds on the broken chamber, and the protagonist is first seen
    /// standing at the corridor's threshold. No other pose stands in for them.
    ///
    /// Sound slots with no clip stay silent, so the final hum, impact and glass can be dropped in later. Everything runs on
    /// real time. A player who continues the game from a later room skips the sequence.
    /// </summary>
    public sealed class OpeningSequence : MonoBehaviour
    {
        //==================== CAST =====================
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The abilities handed over in the opening. Walking is allowed when the awakening ends.")]
        [SerializeField] private OpeningControls controls;

        [Tooltip("The sequence plays only when the player starts within this distance of the Crawl Start, so Continue from a later room skips it.")]
        [SerializeField, Min(0.5f)] private float startRadius = 6f;

        //==================== THE TRANSPORT =====================
        [Header("The Transport")]
        [Tooltip("Everything that rides the transport: the chambers and the camera's focus. Moved along X at a constant speed.")]
        [SerializeField] private Transform carriage;

        [Tooltip("Units per second the carriage moves.")]
        [SerializeField, Min(0f)] private float transportSpeed = 1.6f;

        [Tooltip("The side-on camera that travels with the transport.")]
        [SerializeField] private CinemachineCamera transportCamera;

        [Tooltip("The transport hall. Switched off once the transport has gone, as nothing returns to it.")]
        [SerializeField] private GameObject transportHall;

        [Tooltip("The faint lights that slowly make the chambers' silhouettes readable. They rise from 0 to their own intensity.")]
        [SerializeField] private List<Light> revealLights = new List<Light>();

        [Tooltip("The light that shows the protagonist's chamber for a moment.")]
        [SerializeField] private Light protagonistLight;

        [Tooltip("Real seconds of full black before anything is seen.")]
        [SerializeField, Min(0f)] private float blackSeconds = 2f;

        [Tooltip("Real seconds the view takes to come up from black.")]
        [SerializeField, Min(0.1f)] private float revealSeconds = 7f;

        [Tooltip("Real seconds from the start until the protagonist's chamber is lit.")]
        [SerializeField, Min(0f)] private float protagonistMomentAt = 11f;

        [Tooltip("Real seconds the protagonist's chamber light takes to rise, holds, and takes to fall.")]
        [SerializeField] private Vector3 protagonistMomentSeconds = new Vector3(1.2f, 1.6f, 1.4f);

        [Tooltip("Real seconds from the start until the view starts going to black.")]
        [SerializeField, Min(0f)] private float blackoutAt = 17f;

        [Tooltip("Real seconds the view takes to go to black.")]
        [SerializeField, Min(0.1f)] private float blackoutSeconds = 2.5f;

        //==================== THE ACCIDENT =====================
        [Header("The Accident")]
        [Tooltip("Real seconds in the black before the impact.")]
        [SerializeField, Min(0f)] private float impactDelay = 0.4f;

        [Tooltip("Real seconds between the impact and the crash. The glass creaks through them when the Glass Creak slot has a clip.")]
        [SerializeField, Min(0f)] private float silenceSeconds = 1.4f;

        [Tooltip("Small pieces of glass that fall and scatter at the crash. They come to rest and stop colliding, so they never block the player.")]
        [SerializeField] private List<Rigidbody> shards = new List<Rigidbody>();

        [Tooltip("Real seconds the shards are free to fall before they settle for good.")]
        [SerializeField, Min(0.2f)] private float shardSettleSeconds = 2.5f;

        //==================== THE AWAKENING =====================
        [Header("The Awakening")]
        [Tooltip("The low, still camera on the damaged chamber.")]
        [SerializeField] private CinemachineCamera chamberCamera;

        [Tooltip("The close camera that follows the protagonist out of the chamber.")]
        [SerializeField] private CinemachineCamera crawlCamera;

        [Tooltip("The emergency strip: lights that rise from 0 to their own intensity.")]
        [SerializeField] private List<Light> emergencyLights = new List<Light>();

        [Tooltip("Real seconds in the dark after the crash before the emergency strip comes on.")]
        [SerializeField, Min(0f)] private float darkAfterCrashSeconds = 2f;

        [Tooltip("Real seconds the emergency strip takes to come up.")]
        [SerializeField, Min(0.1f)] private float emergencySeconds = 5f;

        [Tooltip("Where the protagonist lies inside the chamber (feet).")]
        [SerializeField] private Transform crawlStart;

        [Tooltip("Where the protagonist gets up, on the corridor floor (feet).")]
        [SerializeField] private Transform standPoint;

        [Tooltip("The Animator state of the crawl. Used only if the Protagonist's Animator has it.")]
        [SerializeField] private string crawlState = "Crawl";

        [Tooltip("The Animator state of getting up. Used only if the Protagonist's Animator has it.")]
        [SerializeField] private string getUpState = "GetUp";

        [Tooltip("Units per second the protagonist crawls.")]
        [SerializeField, Min(0.1f)] private float crawlSpeed = 0.7f;

        [Tooltip("Without the crawl clips only: real seconds the low camera holds on the chamber once the light is up. With them, the crawl starts as the tank breaks and there is no hold.")]
        [SerializeField, Min(0f)] private float chamberHoldSeconds = 2.5f;

        [Tooltip("Real seconds after the light starts to come up that the close camera takes over the crawl from the low chamber camera.")]
        [SerializeField, Min(0f)] private float crawlCameraDelay = 1.5f;

        [Tooltip("Real seconds the crawl takes to come to a stop at the Stand Point: the body and its clip slow down together.")]
        [SerializeField, Min(0.05f)] private float crawlStopSeconds = 0.8f;

        [Tooltip("Real seconds from resting on all fours up into the crouch the getting-up clip starts in.")]
        [SerializeField, Min(0.05f)] private float riseBlendSeconds = 1.1f;

        [Tooltip("Real seconds the end of getting up settles into standing.")]
        [SerializeField, Min(0.05f)] private float settleBlendSeconds = 0.5f;

        [Tooltip("Real seconds the protagonist pauses on the corridor floor before getting up.")]
        [SerializeField, Min(0f)] private float pauseSeconds = 1.2f;

        [Tooltip("Real seconds on the protagonist standing before control is handed over.")]
        [SerializeField, Min(0f)] private float standSeconds = 1.6f;

        //==================== SOUND SLOTS =====================
        [Header("Sound Slots (empty until the final sounds are supplied)")]
        [SerializeField] private AudioSource hum;
        [SerializeField, Range(0f, 1f)] private float humVolume = 0.5f;
        [SerializeField, Min(0.1f)] private float humFadeSeconds = 6f;
        [SerializeField] private AudioSource impact;

        [Tooltip("The glass straining after the impact, until it smashes.")]
        [SerializeField] private AudioSource creak;
        [SerializeField] private AudioSource crash;
        [SerializeField] private AudioSource glass;

        [Tooltip("Real seconds of the Glass clip that play before it fades out, so only the first smash of a longer recording is heard. 0 plays the whole clip.")]
        [SerializeField, Min(0f)] private float glassSeconds = 0f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private readonly List<float> revealTargets = new List<float>();
        private readonly List<float> emergencyTargets = new List<float>();
        private float protagonistTarget;
        private bool moveCarriage;
        private bool skipped;
        private readonly List<(Transform bone, Quaternion rotation, Vector2 window)> heldPose = new List<(Transform, Quaternion, Vector2)>();
        private readonly List<Transform> floorJoints = new List<Transform>();
        private Transform heldHips;
        private float heldLowest;
        private Vector3 heldHipsPosition;
        private float heldFrom;
        private float heldSeconds;
        private readonly List<(Renderer renderer, bool enabled)> hiddenRenderers = new List<(Renderer, bool)>();

        public string Stage => stage;

        /// <summary>True once control has been handed over, or the sequence was skipped.</summary>
        public bool Finished => stage == "Done";

        public bool Skipped => skipped;

        /// <summary>True when the Protagonist's Animator has both the crawl and the getting-up states.</summary>
        public bool HasCrawlAnimation { get; private set; }

        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (controls == null)
            {
                controls = FindAnyObjectByType<OpeningControls>();
            }

            Capture(revealLights, revealTargets);
            Capture(emergencyLights, emergencyTargets);
            protagonistTarget = protagonistLight != null ? protagonistLight.intensity : 0f;
            if (protagonistLight != null)
            {
                protagonistLight.intensity = 0f;
            }

            foreach (Rigidbody shard in shards)
            {
                if (shard != null)
                {
                    shard.gameObject.SetActive(false);
                }
            }
        }

        private void Start()
        {
            // The level's own start is the chamber; a player put anywhere else (Continue, a section key) has had the opening.
            if (!NearStart())
            {
                Skip();
                return;
            }

            StartCoroutine(Play());
        }

        private void Update()
        {
            if (moveCarriage && carriage != null)
            {
                carriage.position += Vector3.right * (transportSpeed * Time.unscaledDeltaTime);
            }
        }

        //==================== SEQUENCE =====================
        private IEnumerator Play()
        {
            FacilityUI ui = FacilityUI.Current;
            stage = "Black";
            ui?.SetCutscene(true);
            ui?.FadeToDark(0f);
            HidePlayer(true);
            Animator animator = player.GetComponentInChildren<Animator>();
            PlayerAnimationDriver driver = player.GetComponentInChildren<PlayerAnimationDriver>();
            HasCrawlAnimation = animator != null && HasState(animator, crawlState) && HasState(animator, getUpState);
            Place(crawlStart.position);
            Show(transportCamera);
            Set(emergencyLights, emergencyTargets, 0f);
            Set(revealLights, revealTargets, 0f);

            // The loading screen from the menu comes down first; the sequence starts in the black behind it.
            while (ui != null && ui.LoadingVisible)
            {
                yield return null;
            }

            // Continue from a later room: the arrival has put the player there, so the opening is over for them.
            if (!NearStart())
            {
                HidePlayer(false);
                Skip();
                ui?.SetCutscene(false);
                ui?.FadeFromDark(0.5f);
                yield break;
            }

            float began = Time.unscaledTime;
            moveCarriage = true;
            SetHum(0f);
            PlaySlot(hum);

            // The Transport.
            yield return WaitUntilTime(began, blackSeconds, () => FadeHum(began, humVolume));
            stage = "Transport";
            ui?.FadeFromDark(revealSeconds);
            float revealFrom = Time.unscaledTime;
            float protagonistFrom = began + protagonistMomentAt;
            while (Time.unscaledTime - began < blackoutAt)
            {
                FadeHum(began, humVolume);
                Set(revealLights, revealTargets, Mathf.Clamp01((Time.unscaledTime - revealFrom) / revealSeconds));
                if (protagonistLight != null)
                {
                    protagonistLight.intensity = protagonistTarget * Moment(Time.unscaledTime - protagonistFrom);
                }

                if (Time.unscaledTime >= protagonistFrom && stage == "Transport")
                {
                    stage = "Protagonist";
                }

                yield return null;
            }

            stage = "Blackout";
            ui?.FadeToDark(blackoutSeconds);
            float blackoutFrom = Time.unscaledTime;
            while (Time.unscaledTime - blackoutFrom < blackoutSeconds)
            {
                float t = (Time.unscaledTime - blackoutFrom) / blackoutSeconds;
                SetHum(humVolume * (1f - t));

                yield return null;
            }

            // The accident, in the black.
            moveCarriage = false;
            if (hum != null)
            {
                hum.Stop();
            }

            yield return Wait(impactDelay);
            stage = "Impact";
            PlaySlot(impact);
            PlaySlot(creak);
            yield return Wait(silenceSeconds);
            stage = "Crash";
            if (creak != null)
            {
                StartCoroutine(FadeOut(creak, 0.15f));
            }

            PlaySlot(crash);
            PlaySlot(glass);
            if (glass != null && glass.clip != null && glassSeconds > 0f)
            {
                StartCoroutine(FadeOut(glass, 0.25f, glassSeconds));
            }

            DropShards();
            if (transportHall != null)
            {
                transportHall.SetActive(false);
            }

            // The Awakening.
            Show(chamberCamera);
            Hide(transportCamera);

            // As the tank breaks the protagonist is put in the broken chamber and starts to crawl at once, in the black, so
            // the light comes up on them already dragging themselves out and nothing appears out of nowhere.
            bool crawling = false;
            if (HasCrawlAnimation)
            {
                if (driver != null)
                {
                    driver.enabled = false;
                }

                player.enabled = false;

                // At the height the body rests at (the controller's skin above the floor); placed lower, it rose a few
                // centimetres on the first crawl step.
                CharacterController skin = player.GetComponent<CharacterController>();
                Place(crawlStart.position + Vector3.up * (skin != null ? skin.skinWidth : 0f));
                animator.Play(crawlState, 0, 0f);
                animator.speed = 1f;
                animator.Update(0f);
                HidePlayer(false);
                crawling = true;
                StartCoroutine(Crawl(() => crawling = false));
            }

            yield return Wait(darkAfterCrashSeconds);
            stage = "Emergency Light";
            ui?.FadeFromDark(emergencySeconds * 0.8f);
            float lightFrom = Time.unscaledTime;
            while (Time.unscaledTime - lightFrom < emergencySeconds)
            {
                Set(emergencyLights, emergencyTargets, Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - lightFrom) / emergencySeconds));
                yield return null;
            }

            Set(emergencyLights, emergencyTargets, 1f);
            if (!HasCrawlAnimation)
            {
                yield return Wait(chamberHoldSeconds);
            }

            if (driver != null)
            {
                driver.enabled = false;
            }

            if (HasCrawlAnimation)
            {
                // The rest of the crawl, if the light came up before the protagonist reached the corridor floor.
                stage = "Crawl";
                while (crawling)
                {
                    yield return null;
                }

                // A still moment on the floor: the crawl stops with the body, instead of crawling on the spot.
                stage = "Pause";
                animator.speed = 0f;
                yield return Wait(pauseSeconds);
                animator.speed = 1f;

                // Getting up plays to its end before it settles into standing. (It used to be cut after the crawl clip's
                // length, two thirds of the way up, and the rest was a blend that slid the body sideways with no step.)
                // The clip starts in a crouch, so the way there from all fours is an eased blend, with the clip gathering
                // speed under it: a short crossfade threw the body up in a few frames.
                stage = "Getting Up";
                BlendFromHeldPose(animator, riseBlendSeconds, true);
                animator.Play(getUpState, 0, 0f);
                animator.Update(0f);
                int getUp = Animator.StringToHash(getUpState);
                float riseFrom = Time.unscaledTime;
                float until;
                while (Time.unscaledTime - riseFrom < riseBlendSeconds)
                {
                    animator.speed = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - riseFrom) / riseBlendSeconds);
                    yield return null;
                }

                animator.speed = 1f;
                AnimatorStateInfo rising = animator.GetCurrentAnimatorStateInfo(0);
                float settleAt = 1f - 0.3f / Mathf.Max(rising.length, 0.1f);
                until = Time.unscaledTime + rising.length + 1f;
                while (Time.unscaledTime < until
                       && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == getUp
                       && animator.GetCurrentAnimatorStateInfo(0).normalizedTime < settleAt)
                {
                    yield return null;
                }

                animator.SetFloat("Speed", 0f);
                animator.SetBool("IsGrounded", true);
                BlendFromHeldPose(animator, settleBlendSeconds);
                animator.Play("Locomotion", 0, 0f);
                animator.Update(0f);
            }
            else
            {
                // No crawl clip yet: it happens out of sight, and the protagonist is first seen standing at the threshold.
                stage = "Crawl (out of sight)";
                yield return Wait(pauseSeconds);
                Place(standPoint.position);
                HidePlayer(false);
                Show(crawlCamera);
            }

            stage = "Standing";
            Hide(chamberCamera);
            yield return Wait(standSeconds);
            Finish(ui, driver);
        }

        private void Finish(FacilityUI ui, PlayerAnimationDriver driver)
        {
            stage = "Handover";
            Hide(crawlCamera);
            Hide(chamberCamera);
            Hide(transportCamera);

            // Movement and its animation come back together, only now, so nothing can move the body during the sequence.
            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.speed = 1f;
            }

            player.enabled = true;
            if (driver != null)
            {
                driver.enabled = true;
            }

            controls?.Allow(OpeningControls.Ability.Move);
            ui?.SetCutscene(false);
            stage = "Done";
        }

        private void Skip()
        {
            skipped = true;
            moveCarriage = false;
            Set(emergencyLights, emergencyTargets, 1f);
            Set(revealLights, revealTargets, 1f);
            Hide(transportCamera);
            Hide(chamberCamera);
            Hide(crawlCamera);
            if (transportHall != null)
            {
                transportHall.SetActive(false);
            }

            foreach (Rigidbody shard in shards)
            {
                if (shard != null)
                {
                    shard.gameObject.SetActive(true);
                    Settle(shard);
                }
            }

            stage = "Done";
        }

        //==================== HELPERS =====================
        // Rise, hold and fall of the protagonist's moment, 0 to 1, from the time it starts.
        private float Moment(float t)
        {
            if (t <= 0f)
            {
                return 0f;
            }

            if (t < protagonistMomentSeconds.x)
            {
                return Mathf.SmoothStep(0f, 1f, t / protagonistMomentSeconds.x);
            }

            t -= protagonistMomentSeconds.x;
            if (t < protagonistMomentSeconds.y)
            {
                return 1f;
            }

            t -= protagonistMomentSeconds.y;
            return t < protagonistMomentSeconds.z ? Mathf.SmoothStep(1f, 0f, t / protagonistMomentSeconds.z) : 0f;
        }

        private void FadeHum(float began, float volume)
        {
            SetHum(volume * Mathf.Clamp01((Time.unscaledTime - began - 0.5f) / humFadeSeconds));
        }

        // Through the sound's Audio Channel when it has one, so the Ambience setting still applies.
        private void SetHum(float volume)
        {
            if (hum == null)
            {
                return;
            }

            AudioChannel channel = hum.GetComponent<AudioChannel>();
            if (channel != null)
            {
                channel.BaseVolume = volume;
            }
            else
            {
                hum.volume = volume;
            }
        }

        private void DropShards()
        {
            var random = new System.Random(7);
            foreach (Rigidbody shard in shards)
            {
                if (shard == null)
                {
                    continue;
                }

                shard.gameObject.SetActive(true);
                shard.isKinematic = false;
                shard.linearVelocity = new Vector3((float)random.NextDouble() * 2.5f + 0.5f, (float)random.NextDouble() * 1.5f, (float)(random.NextDouble() - 0.5) * 1.2f);
                shard.angularVelocity = new Vector3((float)random.NextDouble() * 8f, (float)random.NextDouble() * 8f, (float)random.NextDouble() * 8f);
            }

            StartCoroutine(SettleShards());
        }

        private IEnumerator SettleShards()
        {
            yield return Wait(shardSettleSeconds);
            foreach (Rigidbody shard in shards)
            {
                Settle(shard);
            }
        }

        // A settled shard is scenery: it no longer moves or collides, so the player walks over it.
        private static void Settle(Rigidbody shard)
        {
            if (shard == null)
            {
                return;
            }

            shard.isKinematic = true;
            foreach (Collider c in shard.GetComponentsInChildren<Collider>())
            {
                c.enabled = false;
            }
        }

        private void HidePlayer(bool hide)
        {
            if (hide)
            {
                hiddenRenderers.Clear();
                foreach (Renderer r in player.GetComponentsInChildren<Renderer>(true))
                {
                    hiddenRenderers.Add((r, r.enabled));
                    r.enabled = false;
                }

                return;
            }

            foreach ((Renderer r, bool enabled) in hiddenRenderers)
            {
                if (r != null)
                {
                    r.enabled = enabled;
                }
            }

            hiddenRenderers.Clear();
        }

        // Puts the player's feet on a point, the way a Room Reset does.
        private void Place(Vector3 feet)
        {
            Swappable body = player.GetComponent<Swappable>();
            if (body != null)
            {
                body.MoveTo(feet + (body.Position - body.Anchor));
            }
            else
            {
                player.transform.position = feet + Vector3.up;
            }

            Physics.SyncTransforms();
        }

        private static bool HasState(Animator animator, string state)
        {
            return !string.IsNullOrEmpty(state)
                && (animator.HasState(0, Animator.StringToHash(state)) || animator.HasState(0, Animator.StringToHash("Base Layer." + state)));
        }

        private static void Show(CinemachineCamera camera)
        {
            if (camera != null)
            {
                camera.enabled = true;
                camera.Prioritize();
            }
        }

        private static void Hide(CinemachineCamera camera)
        {
            if (camera != null)
            {
                camera.enabled = false;
            }
        }

        private static void PlaySlot(AudioSource source)
        {
            if (source != null && source.clip != null)
            {
                source.Play();
            }
        }

        // Fades a playing sound out after a delay and stops it, through its Audio Channel when it has one so the volume
        // settings still apply; the volume is put back for the next time it plays.
        // The crawl out of the broken front onto the corridor floor, from the moment the tank breaks. It runs alongside the
        // emergency light coming up: first seen from the low camera, then close once the light has been up a moment.
        private IEnumerator Crawl(System.Action done)
        {
            float crawlFrom = Time.unscaledTime;
            bool close = false;
            CharacterController body = player.GetComponent<CharacterController>();
            Animator animator = player.GetComponentInChildren<Animator>();
            float stopFrom = -1f;
            while (player.transform.position.x < standPoint.position.x)
            {
                // Close to the end the body and the clip slow down together, so the hands and knees never slide or freeze
                // in the middle of a reach. Easing out over a time covers half the distance of going on at full speed.
                float pace = 1f;
                if (stopFrom < 0f && standPoint.position.x - player.transform.position.x <= crawlSpeed * crawlStopSeconds * 0.5f)
                {
                    stopFrom = Time.unscaledTime;
                }

                if (stopFrom >= 0f)
                {
                    float stopping = (Time.unscaledTime - stopFrom) / crawlStopSeconds;
                    if (stopping >= 1f)
                    {
                        break;
                    }

                    pace = 1f - Mathf.SmoothStep(0f, 1f, stopping);
                    animator.speed = pace;
                }

                if (!close && Time.unscaledTime - crawlFrom >= darkAfterCrashSeconds + crawlCameraDelay)
                {
                    close = true;
                    Show(crawlCamera);
                }

                float step = crawlSpeed * pace * Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                if (body != null && body.enabled)
                {
                    body.Move(new Vector3(step, -2f * Time.unscaledDeltaTime, 0f));
                }
                else
                {
                    player.transform.position += Vector3.right * step;
                }

                yield return null;
            }

            if (!close)
            {
                Show(crawlCamera);
            }

            done();
        }

        // Notes the pose the body has now and lets the Animator's own pose take over from it, starting and ending gently.
        // An Animator crossfade has a constant pace, so it starts and stops with a jerk when the two poses are far apart.
        // Up From All Fours moves the legs in the order a body does it (see RiseWindow) instead of all at once.
        private void BlendFromHeldPose(Animator animator, float seconds, bool upFromAllFours = false)
        {
            heldPose.Clear();
            for (HumanBodyBones bone = 0; bone < HumanBodyBones.LastBone; bone++)
            {
                Transform t = animator.GetBoneTransform(bone);
                if (t != null)
                {
                    heldPose.Add((t, t.localRotation, upFromAllFours ? RiseWindow(bone) : new Vector2(0f, 1f)));
                }
            }

            heldHips = animator.GetBoneTransform(HumanBodyBones.Hips);
            heldHipsPosition = heldHips.localPosition;
            floorJoints.Clear();
            foreach (HumanBodyBones bone in FloorBones)
            {
                Transform t = animator.GetBoneTransform(bone);
                if (t != null)
                {
                    floorJoints.Add(t);
                }
            }

            heldLowest = LowestJoint();
            heldFrom = Time.unscaledTime;
            heldSeconds = seconds;
        }

        // When each part moves between all fours and the crouch, as shares of the blend: the knees fold first, the left leg
        // steps under the body, the right follows, and the feet turn flat last. Moved all together, the legs swung through
        // straight and lifted the whole body in a small hop.
        private static Vector2 RiseWindow(HumanBodyBones bone)
        {
            switch (bone)
            {
                case HumanBodyBones.LeftLowerLeg: return new Vector2(0f, 0.64f);
                case HumanBodyBones.RightLowerLeg: return new Vector2(0f, 0.55f);
                case HumanBodyBones.LeftUpperLeg: return new Vector2(0f, 0.6f);
                case HumanBodyBones.RightUpperLeg: return new Vector2(0.17f, 0.77f);
                case HumanBodyBones.LeftFoot:
                case HumanBodyBones.RightFoot:
                case HumanBodyBones.LeftToes:
                case HumanBodyBones.RightToes: return new Vector2(0.4f, 1f);
                case HumanBodyBones.Hips: return new Vector2(0f, 1f);
                default: return new Vector2(0.09f, 1f);
            }
        }

        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        // The parts that can touch the floor between lying and standing.
        private static readonly HumanBodyBones[] FloorBones =
        {
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
            HumanBodyBones.LeftToes, HumanBodyBones.RightToes, HumanBodyBones.LeftHand, HumanBodyBones.RightHand
        };

        private float LowestJoint()
        {
            float lowest = float.PositiveInfinity;
            foreach (Transform joint in floorJoints)
            {
                lowest = Mathf.Min(lowest, joint.position.y);
            }

            return lowest;
        }

        // After the Animator has posed the body for this frame.
        private void LateUpdate()
        {
            if (heldPose.Count == 0)
            {
                return;
            }

            float t = Mathf.Clamp01((Time.unscaledTime - heldFrom) / heldSeconds);
            if (t >= 1f)
            {
                heldPose.Clear();
                return;
            }

            float amount = Ease(t);
            float floor = Mathf.Lerp(heldLowest, LowestJoint(), amount);
            foreach ((Transform bone, Quaternion rotation, Vector2 window) in heldPose)
            {
                bone.localRotation = Quaternion.Slerp(rotation, bone.localRotation, Ease(Mathf.InverseLerp(window.x, window.y, t)));
            }

            heldHips.localPosition = Vector3.Lerp(heldHipsPosition, heldHips.localPosition, amount);

            // Halfway between two poses a foot can swing below the floor both of them rest on: the body rises over it.
            float under = floor - LowestJoint();
            if (under > 0f)
            {
                heldHips.position += Vector3.up * under;
            }
        }

        private static IEnumerator FadeOut(AudioSource source, float fadeSeconds, float afterSeconds = 0f)
        {
            if (source == null || !source.isPlaying)
            {
                yield break;
            }

            yield return Wait(afterSeconds);
            AudioChannel channel = source.GetComponent<AudioChannel>();
            float from = channel != null ? channel.BaseVolume : source.volume;
            float began = Time.unscaledTime;
            while (source.isPlaying && Time.unscaledTime - began < fadeSeconds)
            {
                float volume = from * (1f - (Time.unscaledTime - began) / fadeSeconds);
                if (channel != null)
                {
                    channel.BaseVolume = volume;
                }
                else
                {
                    source.volume = volume;
                }

                yield return null;
            }

            source.Stop();
            if (channel != null)
            {
                channel.BaseVolume = from;
            }
            else
            {
                source.volume = from;
            }
        }

        private static void Capture(List<Light> lights, List<float> targets)
        {
            targets.Clear();
            foreach (Light light in lights)
            {
                targets.Add(light != null ? light.intensity : 0f);
            }
        }

        private static void Set(List<Light> lights, List<float> targets, float amount)
        {
            for (int i = 0; i < lights.Count; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].intensity = targets[i] * amount;
                }
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, v.y, 0f);

        private bool NearStart()
        {
            return player != null && crawlStart != null
                && Vector3.Distance(Flat(player.transform.position), Flat(crawlStart.position)) <= startRadius;
        }

        private static IEnumerator Wait(float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until)
            {
                yield return null;
            }
        }

        private static IEnumerator WaitUntilTime(float began, float seconds, System.Action each)
        {
            while (Time.unscaledTime - began < seconds)
            {
                each?.Invoke();
                yield return null;
            }
        }
    }
}
