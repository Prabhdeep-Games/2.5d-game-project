using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// An open hand raised toward a point, for scripted moments only (the Central Core memory). It is not a control: a
    /// sequence calls Reach To and later Lower. The arm straightens, the whole arm turns so the hand lies on the line to
    /// the point, the fingers turn upward (a palm held flat against glass) and the head turns a little toward it. Everything
    /// is laid on top of whatever animation is playing and eases in and out, so lowering the hand is slow and gentle.
    ///
    /// Unlike the swap gesture (SwapArmAim) it needs no swap target, shows no aim line and never closes the hand. It can
    /// raise either arm, so two characters facing each other can mirror one another. Put it on the character model, next
    /// to the Animator; the Animator needs a Humanoid avatar.
    /// </summary>
    // After the Animator, CharacterFacing and the swap gesture (120), so it has the last word while it is raised.
    [DefaultExecutionOrder(130)]
    [RequireComponent(typeof(Animator))]
    public sealed class ReachPose : MonoBehaviour
    {
        private const float SmallestDirection = 0.0001f;

        [Tooltip("Raise the left arm instead of the right.")]
        [SerializeField] private bool leftArm;

        [Tooltip("Seconds the arm takes to rise. Real time.")]
        [SerializeField, Min(0.05f)] private float raiseSeconds = 0.8f;

        [Tooltip("Seconds the arm takes to come down again. Real time.")]
        [SerializeField, Min(0.05f)] private float lowerSeconds = 1.2f;

        [Tooltip("How straight the elbow gets. 1 locks it straight, lower keeps a little bend.")]
        [SerializeField, Range(0f, 1f)] private float elbowStraightness = 0.75f;

        [Tooltip("How far the fingers turn upward, so the palm faces the point as if laid flat against it.")]
        [SerializeField, Range(0f, 1f)] private float palmUp = 0.85f;

        [Tooltip("How much the head turns toward the point.")]
        [SerializeField, Range(0f, 1f)] private float lookStrength = 0.5f;

        [ReadOnly, SerializeField, Range(0f, 1f)] private float weight;

        private Animator animator;
        private Transform upperArm;
        private Transform lowerArm;
        private Transform hand;
        private Transform finger;
        private Transform head;
        private bool bonesReady;
        private bool reaching;
        private Vector3 target;

        /// <summary>How far the arm is raised, 0 to 1.</summary>
        public float Weight => weight;

        public bool IsReaching => reaching;

        public bool LeftArm => leftArm;

        /// <summary>The hand bone, for tests and framing. Null without a humanoid rig.</summary>
        public Transform Hand => hand;

        /// <summary>The point the hand reaches for.</summary>
        public Vector3 Target => target;

        /// <summary>Raises the hand toward this world point (or keeps it there).</summary>
        public void ReachTo(Vector3 worldPoint)
        {
            target = worldPoint;
            reaching = true;
        }

        /// <summary>Lets the hand come back down, over Lower Seconds.</summary>
        public void Lower()
        {
            reaching = false;
        }

        /// <summary>Drops the pose at once, as when a sequence is cut short.</summary>
        public void Clear()
        {
            reaching = false;
            weight = 0f;
        }

        private void Awake()
        {
            animator = GetComponent<Animator>();
            if (!animator.isHuman)
            {
                Debug.LogWarning($"[{nameof(ReachPose)}] '{name}' needs a Humanoid avatar on its Animator, so the hand stays down.", this);
                return;
            }

            upperArm = animator.GetBoneTransform(leftArm ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            lowerArm = animator.GetBoneTransform(leftArm ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            hand = animator.GetBoneTransform(leftArm ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            // The Protagonist rig has only thumb and index chains, so the index stands in for the middle finger.
            finger = animator.GetBoneTransform(leftArm ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal)
                     ?? animator.GetBoneTransform(leftArm ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            bonesReady = upperArm != null && lowerArm != null && hand != null;
        }

        private void OnDisable()
        {
            weight = 0f;
        }

        private void LateUpdate()
        {
            if (!bonesReady)
            {
                return;
            }

            float goal = reaching ? 1f : 0f;
            float seconds = goal > weight ? raiseSeconds : lowerSeconds;
            weight = Mathf.MoveTowards(weight, goal, Time.unscaledDeltaTime / seconds);
            if (weight <= 0f)
            {
                return;
            }

            Pose(Mathf.SmoothStep(0f, 1f, weight));
        }

        // Measured from the bones' real positions, so it works whatever the rig's bone axes and whatever animation plays.
        private void Pose(float w)
        {
            Vector3 aim = target - upperArm.position;
            if (aim.sqrMagnitude < SmallestDirection)
            {
                return;
            }

            aim.Normalize();

            Vector3 upperDirection = lowerArm.position - upperArm.position;
            Vector3 lowerDirection = hand.position - lowerArm.position;
            Quaternion straighten = Quaternion.FromToRotation(lowerDirection, upperDirection);
            lowerArm.rotation = Quaternion.Slerp(Quaternion.identity, straighten, elbowStraightness * w) * lowerArm.rotation;

            Vector3 armDirection = hand.position - upperArm.position;
            Quaternion toAim = Quaternion.FromToRotation(armDirection, aim);
            upperArm.rotation = Quaternion.Slerp(Quaternion.identity, toAim, w) * upperArm.rotation;

            if (finger != null)
            {
                Vector3 fingersWant = Vector3.Slerp(aim, Vector3.up, palmUp);
                Quaternion alignHand = Quaternion.FromToRotation(finger.position - hand.position, fingersWant);
                hand.rotation = Quaternion.Slerp(Quaternion.identity, alignHand, w) * hand.rotation;
            }

            if (head != null && lookStrength > 0f)
            {
                Vector3 toTarget = target - head.position;
                // The humanoid body's own forward, whatever the model's import axes.
                Vector3 facing = Vector3.ProjectOnPlane(animator.bodyRotation * Vector3.forward, Vector3.up);
                toTarget = Vector3.ProjectOnPlane(toTarget, Vector3.up);
                if (toTarget.sqrMagnitude > SmallestDirection && facing.sqrMagnitude > SmallestDirection)
                {
                    Quaternion look = Quaternion.FromToRotation(facing.normalized, toTarget.normalized);
                    head.rotation = Quaternion.Slerp(Quaternion.identity, look, lookStrength * w) * head.rotation;
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (bonesReady && weight > 0f)
            {
                Gizmos.color = Color.white;
                Gizmos.DrawLine(upperArm.position, target);
                Gizmos.DrawWireSphere(target, 0.06f);
            }
        }
    }
}
