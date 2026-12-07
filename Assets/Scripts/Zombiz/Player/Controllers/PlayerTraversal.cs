using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Zombiez.Player
{
    /// <summary>
    /// Crouching and vaulting for ThirdPersonController.
    /// C (gamepad east button) toggles crouch; jump vaults when facing an obstacle.
    /// </summary>
    [DefaultExecutionOrder(-10)] // Reads jump before the controller does.
    [RequireComponent(typeof(ThirdPersonController), typeof(CharacterController), typeof(Animator))]
    public class PlayerTraversal : MonoBehaviour
    {
        [Header("Features")]
        public bool EnableCrouch = true;
        public bool EnableVaulting = true;

        [Header("Crouch")]
        public float CrouchHeight = 1.2f;

        [Header("Vaulting")]
        public float ProbeDistance = 1f;
        public float RunningProbeDistance = 1.6f;
        [Tooltip("Obstacles deeper than this are climbed onto rather than vaulted.")]
        public float MaxVaultDepth = 0.7f;

        [Header("Hand placement")]
        public bool EnableHandIK = true;
        [Tooltip("Height of the wrist above the surface, so the palm rests on top of it.")]
        public float PalmThickness = 0.04f;
        [Tooltip("Seconds taken to reach for the surface and to let go.")]
        public float HandBlendTime = 0.12f;

        [Header("Blending")]
        public float CrossFade = 0.12f;

        private const string Grounded = "Base Layer.Grounded";
        private const string Traversal = "Base Layer.Traversal.";

        private ThirdPersonController _player;
        private CharacterController _controller;
        private Animator _animator;
        private Zombiez.Core.InputManager _input;
        private readonly Dictionary<string, float> _lengths = new Dictionary<string, float>();

        private bool _traversing;
        private float _elapsed;
        private float _duration;
        private bool _crouching;
        private float _standHeight;
        private Vector3 _standCenter;
        private float _heightScale;
        private float _approachError;

        // One planted hand: where it goes and when, in seconds into the clip.
        private struct Hand
        {
            public bool Active;
            public Vector3 Position;
            public float From;
            public float To;
        }

        private Hand _leftHand;
        private Hand _rightHand;
        private Quaternion _handRotation;

        private void Start()
        {
            _player = GetComponent<ThirdPersonController>();
            _controller = GetComponent<CharacterController>();
            _animator = GetComponent<Animator>();
            _input = GetComponent<Zombiez.Core.InputManager>();
            _standHeight = _controller.height;
            _standCenter = _controller.center;

            foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
                _lengths[clip.name] = clip.length;

            if (!_animator.HasState(0, Animator.StringToHash(Traversal + "Vault_Over")))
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
            _player.Crouching = false;
            _controller.enabled = true;
        }

        private void Update()
        {
            if (_traversing)
            {
                _elapsed += Time.deltaTime;
                if (_elapsed >= _duration)
                    EndTraversal();
                return;
            }

            if (_crouching && !_player.Grounded)
                SetCrouch(false);

            if (!_player.Grounded)
                return;

            if (EnableCrouch && CrouchPressed())
                SetCrouch(!_crouching);
            else if (EnableVaulting && !_crouching && _input.jump && TryTraverse())
                _input.jump = false;
        }

        private void Play(string clip)
        {
            _traversing = true;
            _elapsed = 0f;
            _duration = _lengths[clip] - CrossFade;
            _player.Locked = true;
            _animator.CrossFadeInFixedTime(Traversal + clip, CrossFade, 0, 0f);
        }

        private void EndTraversal()
        {
            _traversing = false;
            _player.Locked = false;
            _controller.enabled = true;

            // Land in the gait being held, so a running vault does not stop dead.
            bool moving = _input.move.sqrMagnitude > 0.01f;
            _animator.SetFloat("Forward", moving ? (_input.sprint ? 1f : 0.5f) : 0f);
            _animator.CrossFadeInFixedTime(Grounded, CrossFade, 0);
        }

        private void SetCrouch(bool crouch)
        {
            if (!crouch && !CanStand())
                return;

            _crouching = crouch;
            _player.Crouching = crouch;

            float height = crouch ? CrouchHeight : _standHeight;
            _controller.height = height;
            _controller.center = _standCenter - Vector3.up * ((_standHeight - height) * 0.5f);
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
            PlaceHands(clip, wall.point, into, top.point.y);
            Play(clip);
            return true;
        }

        // The offsets and times match the hand plants authored in each clip.
        private void PlaceHands(string clip, Vector3 face, Vector3 into, float topY)
        {
            _leftHand = default;
            _rightHand = default;
            _handRotation = Quaternion.LookRotation(into, Vector3.up);

            switch (clip)
            {
                case "Vault_Over":
                    _leftHand = PlantHand(face, into, topY, -0.17f, 0.16f, 0.40f, 0.82f);
                    break;
                case "Running_Vault":
                    _leftHand = PlantHand(face, into, topY, -0.17f, 0.16f, 0.30f, 0.52f);
                    break;
                case "Climb_Up":
                    _leftHand = PlantHand(face, into, topY, -0.24f, 0.08f, 0.52f, 1.35f);
                    _rightHand = PlantHand(face, into, topY, 0.24f, 0.08f, 0.52f, 1.65f);
                    break;
            }
        }

        private Hand PlantHand(
            Vector3 face, Vector3 into, float topY, float side, float depth, float from, float to)
        {
            Vector3 point = face + into * depth + Vector3.Cross(Vector3.up, into) * side;
            point.y = topY;

            // Follow the real surface under the hand, which may not be level.
            if (Physics.Raycast(point + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 0.6f,
                    _player.GroundLayers, QueryTriggerInteraction.Ignore))
                point = hit.point;

            point.y += PalmThickness;
            return new Hand { Active = true, Position = point, From = from, To = to };
        }

        // Needs IK Pass on the animator layer, which the setup menu turns on.
        private void OnAnimatorIK(int layerIndex)
        {
            if (!_traversing || !EnableHandIK)
                return;

            ApplyHand(AvatarIKGoal.LeftHand, _leftHand);
            ApplyHand(AvatarIKGoal.RightHand, _rightHand);
        }

        private void ApplyHand(AvatarIKGoal goal, Hand hand)
        {
            if (!hand.Active)
                return;

            float blend = Mathf.Max(HandBlendTime, 0.01f);
            float weight = Mathf.Clamp01((_elapsed - hand.From) / blend + 1f) *
                           Mathf.Clamp01((hand.To - _elapsed) / blend + 1f);

            _animator.SetIKPositionWeight(goal, weight);
            _animator.SetIKPosition(goal, hand.Position);
            _animator.SetIKRotationWeight(goal, weight);
            _animator.SetIKRotation(goal, _handRotation);
        }

        private void OnAnimatorMove()
        {
            if (!_traversing)
                return;

            Vector3 delta = _animator.deltaPosition;
            delta.y *= _heightScale;

            // Make up the distance to the obstacle during the approach.
            float approach = _duration * 0.35f;
            if (_elapsed < approach)
                delta += transform.forward * (_approachError * Time.deltaTime / approach);

            transform.position += delta;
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
