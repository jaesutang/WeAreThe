using UnityEngine;

namespace RunnerGame
{
    /// <summary>
    /// Abstract source of the runner's forward speed, in meters/second.
    /// Swap implementations (keyboard test stub, serial encoder, etc.)
    /// without touching <see cref="SplineRunner"/>.
    /// </summary>
    public abstract class SpeedSource : MonoBehaviour
    {
        /// <summary>Current forward speed in meters/second (never negative).</summary>
        public abstract float CurrentSpeed { get; }
    }
}
