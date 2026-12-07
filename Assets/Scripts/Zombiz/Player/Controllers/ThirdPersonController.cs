using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Zombiez.Player
{
    /// <summary>
    /// Third person movement based on the classic Standard Assets ThirdPersonCharacter:
    /// the animator gets Forward and Turn amounts and its root motion moves the character.
    /// While aiming it strafes instead, moved by script.
    /// </summary>
    [RequireComponent(typeof(CharacterController), typeof(Animator))]
#if ENABLE_INPUT_SYSTEM
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class ThirdPersonController : MonoBehaviour, Zombiez.IFootIKGate
    {
        [Header("Root motion movement")]
        [Tooltip("Extra turn rate in degrees per second while moving.")]
        public float MovingTurnSpeed = 360f;
        [Tooltip("Extra turn rate in degrees per second while standing.")]
        public float StationaryTurnSpeed = 180f;
        [Tooltip("Scales the distance covered by the animations.")]
        public float MoveSpeedMultiplier = 1f;
        [Tooltip("Scales animation playback, and with it movement speed.")]
        public float AnimSpeedMultiplier = 1f;
        [Tooltip("Adjusts which leg leads in the jump animation.")]
        public float RunCycleLegOffset = 0.2f;

        [Header("Slopes and stairs")]
        public bool SlowOnSlopes = true;
        [Tooltip("Speed multiplier going up a steep slope or stairs.")]
        [Range(0.2f, 1f)] public float UphillSpeed = 0.65f;
        [Tooltip("Speed multiplier going down.")]
        [Range(0.2f, 1f)] public float DownhillSpeed = 0.85f;
        [Tooltip("The most a sprint reaches going up: 0.5 is a walk, 1 is a full run.")]
        [Range(0.5f, 1f)] public float UphillMaxRun = 0.65f;
        [Tooltip("Angle in degrees at which the full slowdown applies.")]
        public float SteepAngle = 30f;

        [Header("Aiming (strafe)")]
        [Tooltip("Strafe all the time. Off: only while aiming (right mouse button or left trigger).")]
        public bool AlwaysStrafe = false;
        public float MoveSpeed = 2.0f;
        public float SprintSpeed = 5.335f;
        public float CrouchSpeed = 0.85f;
        [Range(0.0f, 0.3f)] public float RotationSmoothTime = 0.12f;

        [Header("Jump")]
        public float JumpHeight = 1.2f;
        public float Gravity = -15.0f;
        public float JumpTimeout = 0.3f;

        [Header("Grounded")]
        public bool Grounded = true;
        public float GroundedOffset = -0.14f;
        public float GroundedRadius = 0.28f;
        public LayerMask GroundLayers;

        [Header("Audio")]
        public AudioClip LandingAudioClip;
        public AudioClip[] FootstepAudioClips;
        [Range(0, 1)] public float FootstepAudioVolume = 0.5f;

        [Header("Cinemachine")]
        public GameObject CinemachineCameraTarget;
        public float TopClamp = 70.0f;
        public float BottomClamp = -30.0f;
        public float CameraAngleOverride = 0.0f;
        public bool LockCameraPosition = false;

        [Header("Camera auto follow")]
        [Tooltip("Swing the camera behind the direction of travel when you are not moving it yourself.")]
        public bool AutoFollowCamera = true;
        [Tooltip("Seconds after the last look input before the camera starts following.")]
        public float FollowDelay = 1f;
        [Tooltip("How quickly the camera swings round. Higher is faster.")]
        public float FollowSharpness = 1.5f;
        [Tooltip("Downward tilt the camera settles to while following.")]
        public float FollowPitch = 10f;

        /// <summary>Set by PlayerTraversal while an animation is moving the character.</summary>
        public bool Locked { get; set; }

        /// <summary>Set by PlayerTraversal, which also resizes the capsule.</summary>
        public bool Crouching { get; set; }

        public bool Strafe => AlwaysStrafe || IsAiming;

        public bool AllowsFootIK => !Locked && Grounded && _verticalVelocity <= 0f;

        public bool IsAiming
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return (Mouse.current != null && Mouse.current.rightButton.isPressed) ||
                       (Gamepad.current != null && Gamepad.current.leftTrigger.isPressed);
#else
                return false;
#endif
            }
        }

        private static readonly int ForwardId = Animator.StringToHash("Forward");
        private static readonly int TurnId = Animator.StringToHash("Turn");
        private static readonly int CrouchId = Animator.StringToHash("Crouch");
        private static readonly int OnGroundId = Animator.StringToHash("OnGround");
        private static readonly int JumpId = Animator.StringToHash("Jump");
        private static readonly int JumpLegId = Animator.StringToHash("JumpLeg");
        private static readonly int StrafeId = Animator.StringToHash("Strafe");
        private static readonly int MoveXId = Animator.StringToHash("MoveX");
        private static readonly int MoveYId = Animator.StringToHash("MoveY");

        private Animator _animator;
        private CharacterController _controller;
        private Zombiez.Core.InputManager _input;
        private Transform _camera;

        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _rotationVelocity;
        private float _jumpTimer;
        private float _cameraYaw;
        private float _cameraPitch;
        private float _timeSinceLook;
        private float _slopeSpeed = 1f;
        private float _maxRun = 1f;

        private void Start()
        {
            _animator = GetComponent<Animator>();
            _controller = GetComponent<CharacterController>();
            _input = GetComponent<Zombiez.Core.InputManager>();
            _camera = Camera.main != null ? Camera.main.transform : transform;
            _cameraYaw = CinemachineCameraTarget.transform.rotation.eulerAngles.y;

            // OnAnimatorMove decides how the root motion is used.
            _animator.applyRootMotion = true;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
                return;

            if (Locked)
            {
                _input.jump = false;
                _verticalVelocity = -2f;
                _horizontalVelocity = Vector3.zero;
                _animator.speed = 1f;
                return;
            }

            CheckGround(deltaTime);

            // Camera relative input.
            Vector3 forward = Vector3.Scale(_camera.forward, new Vector3(1f, 0f, 1f)).normalized;
            Vector3 move = _input.move.y * forward + _input.move.x * _camera.right;
            move = Vector3.ClampMagnitude(move, 1f);

            UpdateSlope(move, deltaTime);

            if (Strafe)
                UpdateStrafe(move, deltaTime);
            else
                UpdateForwardAndTurn(move, deltaTime);

            ApplyJumpAndGravity();
            UpdateAnimator(move);

            // Root motion moves a grounded character in OnAnimatorMove; the rest is moved here.
            if (Strafe || !Grounded)
                _controller.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * deltaTime);

            _verticalVelocity += Gravity * deltaTime;
        }

        private void LateUpdate() => CameraRotation();

        private void CheckGround(float deltaTime)
        {
            _jumpTimer -= deltaTime;

            Vector3 sphere = transform.position + Vector3.down * GroundedOffset;
            Grounded = _verticalVelocity <= 0f &&
                Physics.CheckSphere(sphere, GroundedRadius, GroundLayers, QueryTriggerInteraction.Ignore);

            if (Grounded)
                _verticalVelocity = -2f;
        }

        // Stair treads are flat, so surface normals say nothing about them. Comparing the
        // ground height ahead and behind works for stairs and hills alike.
        private void UpdateSlope(Vector3 move, float deltaTime)
        {
            float speed = 1f;
            float maxRun = 1f;
            const float reach = 0.45f;

            if (SlowOnSlopes && Grounded && move.sqrMagnitude > 0.01f)
            {
                Vector3 step = move.normalized * reach;
                if (GroundHeight(transform.position + step, out float ahead) &&
                    GroundHeight(transform.position - step, out float behind))
                {
                    float angle = Mathf.Atan2(ahead - behind, reach * 2f) * Mathf.Rad2Deg;
                    float steepness = Mathf.InverseLerp(5f, SteepAngle, Mathf.Abs(angle));

                    // Anything far steeper is a wall or a drop, not something to walk up.
                    if (Mathf.Abs(angle) < 50f)
                    {
                        speed = Mathf.Lerp(1f, angle > 0f ? UphillSpeed : DownhillSpeed, steepness);
                        if (angle > 0f)
                            maxRun = Mathf.Lerp(1f, UphillMaxRun, steepness);
                    }
                }
            }

            _slopeSpeed = Mathf.MoveTowards(_slopeSpeed, speed, 1.5f * deltaTime);
            _maxRun = Mathf.MoveTowards(_maxRun, maxRun, 1.5f * deltaTime);
        }

        private bool GroundHeight(Vector3 position, out float height)
        {
            bool found = Physics.Raycast(position + Vector3.up * 0.8f, Vector3.down, out RaycastHit hit, 1.6f,
                GroundLayers, QueryTriggerInteraction.Ignore);
            height = hit.point.y;
            return found;
        }

        private void UpdateForwardAndTurn(Vector3 move, float deltaTime)
        {
            // Walk by default; sprint to run.
            if (!_input.sprint)
                move *= 0.5f;
            move = Vector3.ClampMagnitude(move, _maxRun);

            Vector3 local = transform.InverseTransformDirection(move);
            float turn = Mathf.Atan2(local.x, local.z);
            float amount = Mathf.Max(local.z, 0f);

            float turnSpeed = Mathf.Lerp(StationaryTurnSpeed, MovingTurnSpeed, amount);
            transform.Rotate(0f, turn * turnSpeed * deltaTime, 0f);

            _animator.SetFloat(ForwardId, amount, 0.1f, deltaTime);
            _animator.SetFloat(TurnId, turn, 0.1f, deltaTime);
        }

        private void UpdateStrafe(Vector3 move, float deltaTime)
        {
            float yaw = Mathf.SmoothDampAngle(
                transform.eulerAngles.y, _camera.eulerAngles.y, ref _rotationVelocity, RotationSmoothTime);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            float speed = Crouching ? CrouchSpeed : _input.sprint ? SprintSpeed : MoveSpeed;
            speed *= _slopeSpeed;
            if (Grounded)
                _horizontalVelocity = move * speed;

            Vector3 local = transform.InverseTransformDirection(move * speed);
            _animator.SetFloat(MoveXId, local.x, 0.1f, deltaTime);
            _animator.SetFloat(MoveYId, local.z, 0.1f, deltaTime);
        }

        private void ApplyJumpAndGravity()
        {
            if (_input.jump && Grounded && !Crouching && _jumpTimer <= 0f)
            {
                _verticalVelocity = Mathf.Sqrt(JumpHeight * -2f * Gravity);
                _jumpTimer = JumpTimeout;
                Grounded = false;
            }

            _input.jump = false;
        }

        private void UpdateAnimator(Vector3 move)
        {
            _animator.SetBool(CrouchId, Crouching);
            _animator.SetBool(OnGroundId, Grounded);
            _animator.SetBool(StrafeId, Strafe);

            if (!Grounded)
            {
                _animator.SetFloat(JumpId, _verticalVelocity);
            }
            else
            {
                // Leaves the trailing leg behind in the jump animation.
                float cycle = Mathf.Repeat(
                    _animator.GetCurrentAnimatorStateInfo(0).normalizedTime + RunCycleLegOffset, 1f);
                _animator.SetFloat(JumpLegId, (cycle < 0.5f ? 1f : -1f) * _animator.GetFloat(ForwardId));
            }

            // Slowing playback slows the steps and the root motion together.
            _animator.speed = Grounded && !Strafe && move.sqrMagnitude > 0f ? AnimSpeedMultiplier * _slopeSpeed : 1f;
        }

        private void OnAnimatorMove()
        {
            // PlayerTraversal handles root motion while Locked; strafing is moved by script.
            if (Locked || Strafe || !Grounded || Time.deltaTime <= 0f)
                return;

            Vector3 delta = _animator.deltaPosition * MoveSpeedMultiplier;
            delta.y = 0f;

            // Remembered so a jump keeps its momentum.
            _horizontalVelocity = delta / Time.deltaTime;
            _controller.Move(delta + Vector3.up * (_verticalVelocity * Time.deltaTime));
        }

        private void CameraRotation()
        {
            if (_input.look.sqrMagnitude >= 0.01f && !LockCameraPosition)
            {
                // Mouse input is already per frame.
                float multiplier = _input.IsPointerDevice ? 1.0f : Time.deltaTime;
                _cameraYaw += _input.look.x * multiplier;
                _cameraPitch += _input.look.y * multiplier;
                _timeSinceLook = 0f;
            }
            else
            {
                _timeSinceLook += Time.deltaTime;
                FollowMovement();
            }

            _cameraYaw = Mathf.Repeat(_cameraYaw, 360f);
            _cameraPitch = Mathf.Clamp(_cameraPitch, BottomClamp, TopClamp);

            CinemachineCameraTarget.transform.rotation =
                Quaternion.Euler(_cameraPitch + CameraAngleOverride, _cameraYaw, 0.0f);
        }

        private void FollowMovement()
        {
            if (!AutoFollowCamera || LockCameraPosition || IsAiming || Locked || _timeSinceLook < FollowDelay)
                return;

            Vector3 velocity = _controller.velocity;
            velocity.y = 0f;
            if (velocity.sqrMagnitude < 0.25f)
                return;

            float heading = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;

            // Running towards the camera leaves it where it is, rather than whipping it round.
            if (Mathf.Abs(Mathf.DeltaAngle(_cameraYaw, heading)) > 150f)
                return;

            float blend = 1f - Mathf.Exp(-FollowSharpness * Time.deltaTime);
            _cameraYaw = Mathf.LerpAngle(_cameraYaw, heading, blend);
            _cameraPitch = Mathf.Lerp(_cameraPitch, FollowPitch, blend);
        }

        // Called by animation events on the locomotion clips.
        private void OnFootstep(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f && FootstepAudioClips.Length > 0)
            {
                AudioClip clip = FootstepAudioClips[Random.Range(0, FootstepAudioClips.Length)];
                AudioSource.PlayClipAtPoint(clip, transform.TransformPoint(_controller.center), FootstepAudioVolume);
            }
        }

        private void OnLand(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
                AudioSource.PlayClipAtPoint(LandingAudioClip, transform.TransformPoint(_controller.center), FootstepAudioVolume);
        }
    }
}
