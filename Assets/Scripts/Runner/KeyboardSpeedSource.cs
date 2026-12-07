using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RunnerGame
{
    /// <summary>
    /// Test stub standing in for the treadmill encoder.
    /// Hold W / Up Arrow to accelerate toward <see cref="maxSpeed"/>,
    /// release to coast back down to zero.
    /// Replace with a SerialSpeedSource once the encoder is wired up.
    /// </summary>
    public class KeyboardSpeedSource : SpeedSource
    {
        [Tooltip("Top speed while holding the key, in m/s (~6 = fast run).")]
        [SerializeField] private float maxSpeed = 6f;
        [Tooltip("Acceleration ramp when the key is held, in m/s^2.")]
        [SerializeField] private float accel = 8f;
        [Tooltip("Deceleration ramp when the key is released, in m/s^2.")]
        [SerializeField] private float decel = 6f;

        private float speed;

        public override float CurrentSpeed => speed;

        private void Update()
        {
            bool pressed = false;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) pressed = kb.wKey.isPressed || kb.upArrowKey.isPressed;
#else
            pressed = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
#endif
            float target = pressed ? maxSpeed : 0f;
            float rate = pressed ? accel : decel;
            speed = Mathf.MoveTowards(speed, target, rate * Time.deltaTime);
        }
    }
}
