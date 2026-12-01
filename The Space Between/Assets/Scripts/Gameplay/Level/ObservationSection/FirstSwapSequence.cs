using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The first swap of the game, shown once as a short cutscene in the Observation Section:
    /// 1. When the protagonist walks past Start At, control is taken and a held camera frames them and the crate on the
    ///    raised platform they cannot climb.
    /// 2. They turn to the crate and the arm comes up towards it (the swap's own aim pose).
    /// 3. The hand closes and the swap happens, through the swap itself: the same gesture, checks, effect and sound as the
    ///    swap button, so nothing about the swap is faked here.
    /// 4. A moment later control returns, with the swap now allowed (Opening Controls), and the swap hint can show.
    /// If the swap were ever refused, the cutscene still ends and the swap is still handed over, so the player can do it.
    /// It plays once per scene load; a restart of the room afterwards leaves the player to swap by themselves. A player who
    /// is found standing beyond it (a restart or Continue from a later room) is given the swap without the cutscene.
    /// </summary>
    public sealed class FirstSwapSequence : MonoBehaviour, TutorialGuide.IHintCondition
    {
        [Header("Cast")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The scene's controls, which hand the swap over at the end.")]
        [SerializeField] private OpeningControls controls;

        [Tooltip("The crate on the raised platform that the protagonist swaps with.")]
        [SerializeField] private Swappable crate;

        [Tooltip("The cutscene starts once the player stands on the floor between this point and Zone Length further along X.")]
        [SerializeField] private Transform startAt;

        [Tooltip("How far past Start At the starting zone reaches, in units: up to the foot of the raised platform. A player found standing beyond it (continuing from a later room) is simply given the swap, without the cutscene.")]
        [SerializeField, Min(0.5f)] private float zoneLength = 5f;

        [Tooltip("The held camera of the cutscene. Left switched off in the scene.")]
        [SerializeField] private CinemachineCamera holdCamera;

        [Header("Timing (seconds)")]
        [Tooltip("From control being taken to the arm coming up.")]
        [SerializeField, Min(0f)] private float beforeReach = 0.8f;

        [Tooltip("How long the arm stays raised towards the crate before the hand closes.")]
        [SerializeField, Min(0f)] private float reachHold = 1.2f;

        [Tooltip("How long the camera holds on the protagonist on the platform after the swap.")]
        [SerializeField, Min(0f)] private float afterSwap = 1.2f;

        [Header("Hint")]
        [Tooltip("The name of the swap hint in the Tutorial Guide. It may show once the cutscene is over.")]
        [SerializeField] private string hintName = "Swap";

        [Header("Debug")]
        [ReadOnly, SerializeField] private string stage = "Waiting";

        private SwapAbility swap;
        private Swappable self;
        private bool started;

        public string Stage => stage;

        /// <summary>True once control has been handed back with the swap.</summary>
        public bool Finished { get; private set; }

        /// <summary>True when the swap of the cutscene really happened (not refused).</summary>
        public bool Swapped { get; private set; }

        public bool IsHintWanted(string name) => Finished && name == hintName;

        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            swap = player != null ? player.GetComponent<SwapAbility>() : null;
            self = player != null ? player.GetComponent<Swappable>() : null;
            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }
        }

        private void Update()
        {
            if (started || player == null || startAt == null || swap == null || crate == null)
            {
                return;
            }

            // Decided only while standing, so a jump through the zone still lands in it.
            if (!player.IsGrounded || !player.enabled)
            {
                return;
            }

            float along = player.transform.position.x - startAt.position.x;
            float feet = self != null ? self.Anchor.y : player.transform.position.y;
            bool onTheFloor = feet < startAt.position.y + 1f;
            if (along >= 0f && along <= zoneLength && onTheFloor)
            {
                started = true;
                StartCoroutine(Play());
            }
            else if (along > zoneLength || (along >= 0f && !onTheFloor))
            {
                // Already past the introduction (a restart or Continue from a later room): the swap is theirs.
                started = true;
                if (controls != null)
                {
                    controls.Allow(OpeningControls.Ability.Swap);
                }

                stage = "Skipped (already past)";
                Finished = true;
            }
        }

        private IEnumerator Play()
        {
            stage = "Held";
            FacilityUI ui = FacilityUI.Current;
            ui?.SetCutscene(true);
            player.ResetMotion();
            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.SetFloat("Speed", 0f);
            }

            if (holdCamera != null)
            {
                holdCamera.enabled = true;
                holdCamera.Prioritize();
            }

            // The cutscene uses the swap itself, so it is switched back on (the cutscene lock switched it off). Its button
            // stays off until the end, because the swap is not allowed yet.
            swap.enabled = true;
            CharacterFacing facing = player.GetComponentInChildren<CharacterFacing>();
            if (facing != null)
            {
                facing.SnapTo(crate.Center.x - player.transform.position.x);
            }

            yield return new WaitForSeconds(beforeReach);
            stage = "Reaching";
            swap.HoldAim(crate.Center - swap.Origin);
            yield return new WaitForSeconds(reachHold);

            stage = "Swapping";
            swap.HoldAim(crate.Center - swap.Origin);
            bool begun = swap.BeginSwap();
            if (!begun)
            {
                Debug.LogWarning($"[{nameof(FirstSwapSequence)}] The first swap was refused ({swap.LastResult}). Control returns and the player can swap.", this);
            }

            float until = Time.unscaledTime + 4f;
            while ((swap.IsGesturing || swap.IsSwapping) && Time.unscaledTime < until)
            {
                yield return null;
            }

            Swapped = begun && swap.LastResult == SwapRejection.None;
            stage = "Landed";
            yield return new WaitForSeconds(afterSwap);

            swap.ReleaseAim();
            if (controls != null)
            {
                controls.Allow(OpeningControls.Ability.Swap);
            }

            if (holdCamera != null)
            {
                holdCamera.enabled = false;
            }

            ui?.SetCutscene(false);
            stage = "Done";
            Finished = true;
        }
    }
}
