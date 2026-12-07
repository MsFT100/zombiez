using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Zombiez.Core
{
    /// <summary>
    /// Centralized gameplay input. Reads from the PlayerInput component (works with
    /// keyboard+mouse, gamepad, touch, etc. via the active Input Actions map) and
    /// exposes the values the controllers consume.
    /// </summary>
#if ENABLE_INPUT_SYSTEM
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class InputManager : MonoBehaviour
    {
        [Header("Character Input Values")]
        public Vector2 move;
        public Vector2 look;
        public bool jump;
        public bool sprint;

        [Header("Movement Settings")]
        public bool analogMovement;
        [Tooltip("Set true by a mobile/touch look input source so look is treated as per-frame delta.")]
        public bool lookFromTouch;
        [Tooltip("Invert the vertical (Y) look axis.")]
        public bool invertY;

        [Header("Mouse Cursor Settings")]
        public bool cursorLocked = true;
        public bool cursorInputForLook = true;

        /// <summary>True when the active device is a pointer (mouse/pen) rather than a gamepad/stick.</summary>
        public bool IsPointerDevice { get; private set; } = true;

        /// <summary>True when the active control scheme is a gamepad/joystick.</summary>
        public bool IsGamepad => !IsPointerDevice;

        /// <summary>Name of the currently active control scheme (e.g. Keyboard&amp;Mouse, Gamepad).</summary>
        public string CurrentControlScheme { get; private set; } = string.Empty;

#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;

        private void Awake()
        {
            _playerInput = GetComponent<PlayerInput>();
            UpdateDeviceType();
        }

        private void OnEnable()
        {
            if (_playerInput == null) _playerInput = GetComponent<PlayerInput>();
            UpdateDeviceType();
        }

        public void OnMove(InputValue value)
        {
            MoveInput(value.Get<Vector2>());
        }

        public void OnLook(InputValue value)
        {
            if (cursorInputForLook)
            {
                lookFromTouch = false;
                LookInput(value.Get<Vector2>());
            }
        }

        public void OnJump(InputValue value)
        {
            JumpInput(value.isPressed);
        }

        // Send Messages does not report a Button action's release, so sprint is polled.
        private void Update()
        {
            InputAction sprintAction = _playerInput != null ? _playerInput.actions?.FindAction("Sprint") : null;
            if (sprintAction != null)
                SprintInput(sprintAction.IsPressed());
        }

        // Called by PlayerInput (Send Messages behavior) when the active control scheme changes.
        public void OnControlsChanged(PlayerInput playerInput)
        {
            _playerInput = playerInput;
            UpdateDeviceType();
        }

        private void UpdateDeviceType()
        {
            if (_playerInput == null)
                return;

            CurrentControlScheme = _playerInput.currentControlScheme ?? string.Empty;
            // Treat keyboard/mouse (and legacy "KeyboardMouse") as a pointer device; gamepads/joysticks are not.
            IsPointerDevice = CurrentControlScheme == "KeyboardMouse"
                || CurrentControlScheme == "Keyboard&Mouse"
                || string.IsNullOrEmpty(CurrentControlScheme);
        }
#endif

        public void MoveInput(Vector2 newMoveDirection)
        {
            move = newMoveDirection;
        }

        public void LookInput(Vector2 newLookDirection)
        {
            look = invertY ? new Vector2(newLookDirection.x, -newLookDirection.y) : newLookDirection;
        }

        public void JumpInput(bool newJumpState)
        {
            jump = newJumpState;
        }

        public void SprintInput(bool newSprintState)
        {
            sprint = newSprintState;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            SetCursorState(cursorLocked);
        }

        private void SetCursorState(bool newState)
        {
            Cursor.lockState = newState ? CursorLockMode.Locked : CursorLockMode.None;
        }
    }
}