using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Zombiez.Player
{
    /// <summary>
    /// Crouching, vaulting and turning on the spot for ThirdPersonController.
    /// C (gamepad east button) toggles crouch; jump vaults when facing an obstacle.
    /// </summary>
    [DefaultExecutionOrder(-10)] // Reads jump before the controller does.
    [RequireComponent(typeof(ThirdPersonController), typeof(CharacterController), typeof(Animator))]
    public class PlayerTraversal : MonoBehaviour
    {
        [Header("Features")]
        public bool EnableCrouch = true;
        public bool EnableVaulting = true;
        public bool EnableTurns = true;

        [Header("Crouch")]
        public float CrouchSpeed = 0.85f;
        public float CrouchHeight = 1.2f;

        [Header("Vaulting")]
        public float ProbeDistance = 1f;
        public float RunningProbeDistance = 1.6f;
        [Tooltip("Obstacles deeper than this are climbed onto rather than vaulted.")]
        public float MaxVaultDepth = 0.7f;

        [Header("Blending")]
        public float CrossFade = 0.12f;

        private enum Kind { None, CrouchChange, Turn, Traverse }

        private const string Standing = "Base Layer.Idle Walk Run Blend";
        private const string Crouched = "Base Layer.Crouch.Crouch Locomotion";

        private ThirdPersonController _player;
        private CharacterController _controller;
        private Animator _animator;
        private Zombiez.Core.InputManager _input;
        private Transform _camera;
        private readonly Dictionary<string, float> _lengths = new Dictionary<string, float>();

        private Kind _kind;
        private float _elapsed;
        private float _duration;
        private bool _crouching;
        private float _standHeight;
        private Vector3 _standCenter;
        private float _turnScale;
        private float _heightScale;
        private float _approachError;

        private void Start()
        {
            _player = GetComponent<ThirdPersonController>();
            _controller = GetComponent<CharacterController>();
            _animator = GetComponent<Animator>();
            _input = GetComponent<Zombiez.Core.InputManager>();
            _camera = Camera.main != null ? Camera.main.transform : transform;
            _standHeight = _controller.height;
            _standCenter = _controller.center;

            // Needed for deltaPosition. OnAnimatorMove decides when it is applied.
            _animator.applyRootMotion = true;

            foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
                _lengths[clip.name] = clip.length;

            if (!_animator.HasState(0, Animator.StringToHash(Crouched)))
            {
                Debug.LogWarning("Run Zombiez > Setup Player Traversal to add the animator states.", this);
                enabled = false;
            }
        }

        private void OnDisable()
        {
            if (_player == null)
                return;

            _player.Locked = false;
            _player.SpeedLimit = 0f;
            _controller.enabled = true;
        }

        private void Update()
        {
            bool hasInput = _input.move != Vector2.zero;

            if (_kind != Kind.None)
                UpdateAction(hasInput);
            else
                TryBeginAction(hasInput);
        }

        private void TryBeginAction(bool hasInput)
        {
            if (_crouching && !_player.Grounded)
                SetCrouch(false, false);

            if (!_player.Grounded)
                return;

            if (EnableCrouch && CrouchPressed())
            {
                SetCrouch(!_crouching, !hasInput);
                return;
            }

            if (EnableVaulting && !_crouching && _input.jump && TryTraverse())
            {
                _input.jump = false;
                return;
            }

            Vector3 velocity = _controller.velocity;
            velocity.y = 0f;

            // Strafing turns to catch up with the camera while standing; otherwise it turns toward the input.
            if (!EnableTurns || velocity.magnitude >= 0.2f || hasInput == _player.Strafe)
                return;

            float yaw = _camera.eulerAngles.y;
            if (!_player.Strafe)
                yaw += Mathf.Atan2(_input.move.x, _input.move.y) * Mathf.Rad2Deg;

            float angle = Mathf.DeltaAngle(transform.eulerAngles.y, yaw);
            if (Mathf.Abs(angle) > (_player.Strafe ? 70f : 60f))
                BeginTurn(angle);
        }

        private void UpdateAction(bool hasInput)
        {
            _elapsed += Time.deltaTime;

            // Crouch changes, and turns while strafing, give way to movement straight away.
            bool interruptible = _kind == Kind.CrouchChange || (_kind == Kind.Turn && _player.Strafe);
            bool cancelled = interruptible && (hasInput || _input.jump);

            if (cancelled || _elapsed >= _duration)
                EndAction();
        }

        private void Play(string state, Kind kind)
        {
            if (!_lengths.TryGetValue(state, out float length))
                return;

            _kind = kind;
            _elapsed = 0f;
            _duration = length - CrossFade;
            _player.Locked = true;
            _animator.CrossFadeInFixedTime(Path(state), CrossFade, 0, 0f);
        }

        private void EndAction()
        {
            _kind = Kind.None;
            _player.Locked = false;
            _controller.enabled = true;

            _player.SetAnimationSpeed(0f);
            _animator.SetFloat("Speed", 0f);
            _animator.SetFloat("MoveX", 0f);
            _animator.SetFloat("MoveY", 0f);
            _animator.CrossFadeInFixedTime(_crouching ? Crouched : Standing, CrossFade, 0);
        }

        // States are grouped into sub-state machines, so they are addressed by full path.
        private static string Path(string state)
        {
            string group = state.StartsWith("Crouch") || state == "Stand_To_Crouch" ? "Crouch"
                : state.StartsWith("Turn") ? "Turns"
                : "Traversal";
            return $"Base Layer.{group}.{state}";
        }

        private void BeginTurn(float angle)
        {
            string side = angle < 0f ? "Left" : "Right";
            int authored = !_crouching && Mathf.Abs(angle) > 135f ? 180 : 90;
            string clip = (_crouching ? "Crouch_Turn_" : "Turn_") + side + "_" + authored;

            _turnScale = Mathf.Abs(angle) / authored;
            Play(clip, Kind.Turn);
        }

        private void SetCrouch(bool crouch, bool animate)
        {
            if (!crouch && !CanStand())
                return;

            _crouching = crouch;
            _player.SpeedLimit = crouch ? CrouchSpeed : 0f;

            float height = crouch ? CrouchHeight : _standHeight;
            _controller.height = height;
            _controller.center = _standCenter - Vector3.up * ((_standHeight - height) * 0.5f);

            if (animate)
                Play(crouch ? "Stand_To_Crouch" : "Crouch_To_Stand", Kind.CrouchChange);
            else
                _animator.CrossFadeInFixedTime(crouch ? Crouched : Standing, 0.2f, 0);
        }

        private bool CanStand() => IsClear(transform.position, _standHeight);

        private bool IsClear(Vector3 feet, float height)
        {
            float radius = _controller.radius * 0.9f;
            return !Physics.CheckCapsule(
                feet + Vector3.up * (radius + 0.15f), feet + Vector3.up * (height - radius),
                radius, _player.GroundLayers, QueryTriggerInteraction.Ignore);
        }

        private bool TryTraverse()
        {
            Vector3 feet = transform.position;
            bool running = _controller.velocity.magnitude > 3.5f;
            float reach = running ? RunningProbeDistance : ProbeDistance;
            LayerMask mask = _player.GroundLayers;

            if (!Physics.Raycast(feet + Vector3.up * 0.3f, transform.forward, out RaycastHit wall,
                    reach, mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(wall.normal.y) > 0.3f)
                return false;

            Vector3 into = -new Vector3(wall.normal.x, 0f, wall.normal.z).normalized;
            if (Vector3.Angle(transform.forward, into) > 40f)
                return false;

            Vector3 above = wall.point + into * 0.05f;
            above.y = feet.y + 2.3f;
            if (!Physics.Raycast(above, Vector3.down, out RaycastHit top, 2.3f, mask, QueryTriggerInteraction.Ignore))
                return false;

            float height = top.point.y - feet.y;
            if (height < 0.25f || height > 1.8f)
                return false;

            Vector3 behind = above + into * MaxVaultDepth;
            bool deep = Physics.Raycast(behind, Vector3.down, out RaycastHit far, 2.3f, mask,
                QueryTriggerInteraction.Ignore) && far.point.y > top.point.y - 0.2f;

            // Each clip was authored for one obstacle height, distance and landing point.
            string clip;
            float authoredHeight, authoredDistance, travel;
            bool onTop;

            if (height <= 0.65f)
            {
                clip = "Step_Up_Low"; authoredHeight = 0.45f; authoredDistance = 0.6f; travel = 0.92f; onTop = true;
            }
            else if (height <= 1.2f && !deep)
            {
                clip = running ? "Running_Vault" : "Vault_Over";
                authoredHeight = 1f;
                authoredDistance = running ? 0.95f : 0.6f;
                travel = running ? 2.8f : 1.65f;
                onTop = false;
            }
            else
            {
                clip = "Climb_Up"; authoredHeight = 1.5f; authoredDistance = 0.6f; travel = 1.05f; onTop = true;
            }

            float error = wall.distance - authoredDistance;
            Vector3 landing = feet + into * (travel + error);
            landing.y = onTop ? top.point.y : feet.y;

            if (!IsClear(landing, _standHeight) || !_lengths.ContainsKey(clip))
                return false;

            transform.rotation = Quaternion.LookRotation(into);
            _approachError = error;
            _heightScale = height / authoredHeight;
            _controller.enabled = false;
            Play(clip, Kind.Traverse);
            return true;
        }

        // Defining this means only the actions below use root motion; locomotion stays script driven.
        private void OnAnimatorMove()
        {
            Vector3 delta = _animator.deltaPosition;

            switch (_kind)
            {
                case Kind.Turn:
                    float yaw = Mathf.DeltaAngle(0f, _animator.deltaRotation.eulerAngles.y);
                    transform.Rotate(0f, yaw * _turnScale, 0f);
                    break;

                case Kind.Traverse:
                    delta.y *= _heightScale;

                    // Make up the distance to the obstacle during the approach.
                    float approach = _duration * 0.35f;
                    if (_elapsed < approach)
                        delta += transform.forward * (_approachError * Time.deltaTime / approach);

                    transform.position += delta;
                    break;
            }
        }

        private static bool CrouchPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame) ||
                   (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
#else
            return false;
#endif
        }
    }
}
