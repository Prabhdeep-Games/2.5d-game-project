using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The still figure inside a placeholder containment chamber: a copy of the Protagonist model held in its standing idle,
    /// slowed down, as a dark silhouette. It tells the Animator the figure is standing, so it never plays the fall.
    /// Part of the placeholder chamber only; the final containment tanks replace it.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class ChamberSubject : MonoBehaviour
    {
        [Tooltip("Playback speed of the idle, so the figure barely breathes.")]
        [SerializeField, Range(0f, 1f)] private float idleSpeed = 0.35f;

        [Tooltip("Starts the idle at a random point, so several figures side by side never breathe together.")]
        [SerializeField] private bool randomStart;

        private void Start()
        {
            Animator animator = GetComponent<Animator>();
            animator.SetBool("IsGrounded", true);
            animator.SetFloat("Speed", 0f);
            animator.speed = idleSpeed;
            if (randomStart)
            {
                // Settle into the idle first, then jump to a random point of it.
                animator.Update(0f);
                AnimatorStateInfo idle = animator.GetCurrentAnimatorStateInfo(0);
                animator.Play(idle.fullPathHash, 0, Random.value);
            }
        }
    }
}
