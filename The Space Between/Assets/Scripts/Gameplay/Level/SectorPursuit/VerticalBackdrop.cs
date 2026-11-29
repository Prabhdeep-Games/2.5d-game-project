using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The distant structure behind the climbing shaft, made to feel endless with a handful of sections. Its children are
    /// the sections: decorative only (no colliders, no gameplay), stacked one Section Height apart and never moved on their
    /// own, so they can never disagree with the walls the player runs on. The camera rising with the player is what moves
    /// them down the screen.
    ///
    /// While it runs (Begin, at the first wall contact), a section that has dropped more than Margin below the bottom of
    /// the camera's view is moved to the top of the stack, where it is still out of view. Finish (at the upper platform)
    /// stops the recycling and switches off the sections below the view; the component then does nothing more.
    /// </summary>
    public sealed class VerticalBackdrop : MonoBehaviour
    {
        //==================== STACK =====================
        [Header("Stack")]
        [Tooltip("Height of one section, in world units. The sections are spaced by it.")]
        [SerializeField, Min(1f)] private float sectionHeight = 12f;

        [Tooltip("How far below the view a section must be before it is moved up, in world units.")]
        [SerializeField, Min(0f)] private float margin = 4f;

        [Tooltip("No section is ever moved above this height: the top of the structure.")]
        [SerializeField] private float ceiling = 120f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private bool running;
        [ReadOnly, SerializeField] private bool finished;
        [ReadOnly, SerializeField] private int recycled;

        private readonly List<Transform> sections = new List<Transform>();

        public bool Running => running;

        public bool Finished => finished;

        public int Recycled => recycled;

        public float SectionHeight => sectionHeight;

        public IReadOnlyList<Transform> Sections => sections;

        private void Awake()
        {
            foreach (Transform child in transform)
            {
                sections.Add(child);
            }
        }

        /// <summary>Starts recycling. Does nothing once finished.</summary>
        public void Begin()
        {
            if (!finished)
            {
                running = true;
            }
        }

        /// <summary>Stops for good and switches off the sections that are below the view.</summary>
        public void Finish()
        {
            running = false;
            finished = true;
            Camera view = Camera.main;
            if (view == null)
            {
                return;
            }

            float bottom = ViewBottom(view);
            foreach (Transform section in sections)
            {
                if (section.position.y + sectionHeight < bottom - margin)
                {
                    section.gameObject.SetActive(false);
                }
            }

            enabled = false;
        }

        private void LateUpdate()
        {
            if (!running || sections.Count < 2)
            {
                return;
            }

            Camera view = Camera.main;
            if (view == null)
            {
                return;
            }

            float bottom = ViewBottom(view);
            float top = float.NegativeInfinity;
            foreach (Transform section in sections)
            {
                top = Mathf.Max(top, section.position.y);
            }

            foreach (Transform section in sections)
            {
                float next = top + sectionHeight;
                if (section.position.y + sectionHeight < bottom - margin && next + sectionHeight <= ceiling + sectionHeight)
                {
                    Vector3 p = section.position;
                    section.position = new Vector3(p.x, next, p.z);
                    top = next;
                    recycled++;
                }
            }
        }

        // The lowest height the camera sees at the backdrop's depth.
        private float ViewBottom(Camera view)
        {
            float depth = Mathf.Abs(transform.position.z - view.transform.position.z);
            float half = depth * Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad);
            return view.transform.position.y - half;
        }
    }
}
