using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

namespace RunnerGame
{
    /// <summary>
    /// Drives a character along a fixed spline track. Forward speed comes from a
    /// <see cref="SpeedSource"/> (treadmill encoder or keyboard test stub); the
    /// track supplies the direction, so no steering input is needed.
    /// Race position is simply <see cref="Distance"/> travelled along the spline.
    /// Assumes the SplineContainer transform has unit scale.
    /// </summary>
    public class SplineRunner : MonoBehaviour
    {
        [Header("Track & input")]
        [Tooltip("The spline that defines the race course.")]
        [SerializeField] private SplineContainer track;
        [Tooltip("Where forward speed comes from (KeyboardSpeedSource for testing).")]
        [SerializeField] private SpeedSource speedSource;

        [Header("Tuning")]
        [Tooltip("Scales real-world m/s into in-game m/s.")]
        [SerializeField] private float speedMultiplier = 1f;
        [Tooltip("Loop back to the start instead of stopping at the finish line.")]
        [SerializeField] private bool loop = false;

        [Header("Animation (optional)")]
        [SerializeField] private Animator animator;
        [Tooltip("Float parameter on the Animator driven by current speed.")]
        [SerializeField] private string speedParam = "Speed";

        /// <summary>Meters travelled along the track. Use this to rank racers.</summary>
        public float Distance { get; private set; }
        /// <summary>Current in-game forward speed in m/s.</summary>
        public float CurrentSpeed { get; private set; }
        /// <summary>True once the finish line is reached (never set when looping).</summary>
        public bool Finished { get; private set; }
        /// <summary>Total track length in meters.</summary>
        public float TrackLength => length;

        private float length;

        private void Start()
        {
            RecalculateLength();
        }

        /// <summary>Call after editing the track at runtime.</summary>
        public void RecalculateLength()
        {
            length = track != null ? track.CalculateLength() : 0f;
        }

        private void Update()
        {
            if (track == null || speedSource == null) return;
            if (length <= 0f)
            {
                RecalculateLength();
                if (length <= 0f) return;
            }
            if (Finished && !loop) return;

            CurrentSpeed = Mathf.Max(0f, speedSource.CurrentSpeed) * speedMultiplier;
            Distance += CurrentSpeed * Time.deltaTime;

            if (loop)
            {
                Distance = Mathf.Repeat(Distance, length);
            }
            else if (Distance >= length)
            {
                Distance = length;
                Finished = true;
            }

            // Distance (arc length) -> normalized t so speed stays uniform along curves.
            float t = track.Spline.ConvertIndexUnit(Distance, PathIndexUnit.Distance, PathIndexUnit.Normalized);

            if (track.Evaluate(t, out float3 pos, out float3 tangent, out float3 up))
            {
                transform.position = (Vector3)pos;
                Vector3 fwd = (Vector3)tangent;
                if (fwd.sqrMagnitude > 1e-6f)
                    transform.rotation = Quaternion.LookRotation(fwd.normalized, ((Vector3)up).normalized);
            }

            if (animator != null)
                animator.SetFloat(speedParam, CurrentSpeed);
        }
    }
}
