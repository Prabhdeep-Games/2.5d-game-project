using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Slow, steady movement for one part of a machine: a ring that turns, a housing that sways on its rod, or a piston
    /// that rises and falls. Drive scales the speed, so a machine can run at full speed, labour, slow down and stop
    /// (Set Drive eases to a new value). Tremble adds a brief shiver on top, as when the machine strains.
    ///
    /// Decoration only: put it on parts the player never stands on. It moves the object around the pose it has in the
    /// scene and runs on game time, so it holds still while the game is paused.
    /// </summary>
    public sealed class MachineMotion : MonoBehaviour
    {
        public enum Kind
        {
            Spin,
            Sway,
            Bob
        }

        [Tooltip("Spin: turns steadily about Axis. Sway: rocks about Axis by Amplitude degrees. Bob: moves along Axis by Amplitude metres.")]
        [SerializeField] private Kind kind = Kind.Spin;

        [Tooltip("Local axis of the movement.")]
        [SerializeField] private Vector3 axis = Vector3.forward;

        [Tooltip("Spin: degrees per second at full drive. Sway and Bob: cycles per second at full drive.")]
        [SerializeField] private float speed = 6f;

        [Tooltip("Sway: degrees each way. Bob: metres each way.")]
        [SerializeField, Min(0f)] private float amplitude = 2f;

        [Tooltip("Where in its cycle this part starts, 0 to 1, so parts do not move in step.")]
        [SerializeField, Range(0f, 1f)] private float phase;

        [Tooltip("Speed as a fraction of full: 1 running normally, 0 stopped.")]
        [SerializeField, Range(0f, 1.5f)] private float drive = 1f;

        [ReadOnly, SerializeField] private float tremble;

        private Vector3 homePosition;
        private Quaternion homeRotation;
        private float cycle;
        private float angle;
        private float driveFrom;
        private float driveTo;
        private float driveStart;
        private float driveSeconds;
        private float trembleEnd;
        private float trembleStrength;
        private int seed;

        public float Drive => drive;

        public Kind Motion => kind;

        /// <summary>The local axis it moves about, as set in the Inspector.</summary>
        public Vector3 Axis => axis;

        /// <summary>Degrees per second (Spin) or cycles per second (Sway, Bob) at full drive.</summary>
        public float Speed => speed;

        /// <summary>Degrees turned (Spin) or the current cycle position (Sway, Bob), for tests.</summary>
        public float Progress => kind == Kind.Spin ? angle : cycle;

        public bool IsTrembling => tremble > 0f;

        private void Awake()
        {
            homePosition = transform.localPosition;
            homeRotation = transform.localRotation;
            cycle = phase;
            driveFrom = driveTo = drive;
            seed = GetInstanceID();
        }

        /// <summary>Eases the speed to this fraction of full over the given game seconds (0 changes it at once).</summary>
        public void SetDrive(float value, float seconds)
        {
            driveFrom = drive;
            driveTo = Mathf.Max(0f, value);
            driveStart = Time.time;
            driveSeconds = Mathf.Max(0f, seconds);
            if (driveSeconds <= 0f)
            {
                drive = driveTo;
            }
        }

        /// <summary>A short shiver: up to Strength metres (and as many degrees times ten) for the given seconds.</summary>
        public void Tremble(float strength, float seconds)
        {
            trembleStrength = Mathf.Max(0f, strength);
            trembleEnd = Time.time + Mathf.Max(0f, seconds);
        }

        /// <summary>Back to the pose it had in the scene, with no shiver (used when a sequence restores the present).</summary>
        public void StopTrembling()
        {
            trembleEnd = 0f;
            tremble = 0f;
        }

        private void Update()
        {
            if (driveSeconds > 0f)
            {
                float t = Mathf.Clamp01((Time.time - driveStart) / driveSeconds);
                drive = Mathf.Lerp(driveFrom, driveTo, Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f)
                {
                    driveSeconds = 0f;
                }
            }

            float step = Time.deltaTime * drive;
            Vector3 direction = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.forward;
            Vector3 offset = Vector3.zero;
            Quaternion turn = Quaternion.identity;
            switch (kind)
            {
                case Kind.Spin:
                    angle = Mathf.Repeat(angle + speed * step, 360f);
                    turn = Quaternion.AngleAxis(angle, direction);
                    break;
                case Kind.Sway:
                    cycle = Mathf.Repeat(cycle + speed * step, 1f);
                    turn = Quaternion.AngleAxis(amplitude * Mathf.Sin(cycle * 2f * Mathf.PI), direction);
                    break;
                case Kind.Bob:
                    cycle = Mathf.Repeat(cycle + speed * step, 1f);
                    offset = direction * (amplitude * Mathf.Sin(cycle * 2f * Mathf.PI));
                    break;
            }

            tremble = Time.time < trembleEnd ? trembleStrength : 0f;
            if (tremble > 0f)
            {
                float t = Time.time * 37f;
                offset += new Vector3(Mathf.PerlinNoise(t, seed) - 0.5f, Mathf.PerlinNoise(seed, t) - 0.5f, 0f) * (2f * tremble);
                turn = Quaternion.AngleAxis((Mathf.PerlinNoise(t, seed + 7) - 0.5f) * 20f * tremble, Vector3.forward) * turn;
            }

            transform.localPosition = homePosition + homeRotation * offset;
            transform.localRotation = homeRotation * turn;
        }
    }
}
