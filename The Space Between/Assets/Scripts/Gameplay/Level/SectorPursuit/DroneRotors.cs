using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Spins the drone's rotors about their own up axis, neighbours in opposite directions, as real rotors do. Game time,
    /// so they stop with the pause and slow with slow motion. Each rotor's pivot must be on its hub (it is in the
    /// Facility Drone model). Switch it off for a drone that is not flying, such as the wreck in the Containment Wing.
    /// </summary>
    public sealed class DroneRotors : MonoBehaviour
    {
        [Tooltip("The rotors, each turning about its own up axis. Every second one turns the other way.")]
        [SerializeField] private Transform[] rotors = new Transform[0];

        [Tooltip("Degrees per second.")]
        [SerializeField] private float degreesPerSecond = 1080f;

        public float DegreesPerSecond => degreesPerSecond;

        private void Update()
        {
            float step = degreesPerSecond * Time.deltaTime;
            for (int i = 0; i < rotors.Length; i++)
            {
                if (rotors[i] != null)
                {
                    rotors[i].Rotate(0f, i % 2 == 0 ? step : -step, 0f, Space.Self);
                }
            }
        }
    }
}
