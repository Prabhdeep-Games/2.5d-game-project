using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Gives the ground its own footsteps, such as steel treads that ring instead of the usual concrete. PlayerSounds looks
    /// at what the player stands on at every step and landing; when that collider (or one of its parents) has this
    /// component, its clips play instead of the player's own. An empty set falls back to the player's own clips.
    ///
    /// Put it on the object with the collider, or on a parent of it (a Spiral Stair covers its walking ramp).
    /// </summary>
    public sealed class FootstepSurface : MonoBehaviour
    {
        [Tooltip("Steps while walking. Empty uses the player's own walking steps.")]
        [SerializeField] private AudioClip[] walkSteps = new AudioClip[0];

        [Tooltip("Steps while running, also used for landings. Empty uses the walking steps above.")]
        [SerializeField] private AudioClip[] runSteps = new AudioClip[0];

        [Tooltip("Multiplies the player's step and landing volumes on this surface.")]
        [SerializeField, Range(0f, 2f)] private float volume = 1f;

        public AudioClip[] WalkSteps => walkSteps;

        public AudioClip[] RunSteps => runSteps;

        public float Volume => volume;
    }
}
