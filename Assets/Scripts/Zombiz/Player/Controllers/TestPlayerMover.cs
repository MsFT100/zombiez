using UnityEngine;
using UnityEngine.InputSystem;

namespace Zombiez
{
    /// <summary>WASD / arrow movement for test levels. Hold Shift to run.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class TestPlayerMover : MonoBehaviour
    {
        public float WalkSpeed = 3f;
        public float RunSpeed = 5f;
        public float Gravity = 9.8f;

        private CharacterController _controller;
        private float _verticalVelocity;

        private void Awake() => _controller = GetComponent<CharacterController>();

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            var move = new Vector3(
                Axis(keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed,
                     keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed),
                0f,
                Axis(keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed,
                     keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed));
            move = Vector3.ClampMagnitude(move, 1f);

            if (move != Vector3.zero)
                transform.rotation = Quaternion.LookRotation(move);

            _verticalVelocity = _controller.isGrounded ? -2f : _verticalVelocity - Gravity * Time.deltaTime;

            float speed = keyboard.leftShiftKey.isPressed ? RunSpeed : WalkSpeed;
            _controller.Move((move * speed + Vector3.up * _verticalVelocity) * Time.deltaTime);
        }

        private static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);
    }
}
