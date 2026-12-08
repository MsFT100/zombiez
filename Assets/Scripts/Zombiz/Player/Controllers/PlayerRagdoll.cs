using UnityEngine;

namespace Zombiez.Player
{
    /// <summary>Flinches, knocks down and kills the player's body, and keeps the camera on it.</summary>
    [RequireComponent(typeof(PlayerHealth), typeof(CharacterController), typeof(RagdollMuscles))]
    public class PlayerRagdoll : MonoBehaviour
    {
        private PlayerHealth _health;
        private RagdollMuscles _muscles;
        private CharacterController _controller;
        private ThirdPersonController _movement;
        private PlayerTraversal _traversal;
        private DamageInfo _lastHit;
        private Transform _cameraTarget;
        private Vector3 _cameraOffset;
        private Transform _hips;

        // Attach to any player that was not given the component by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AttachToPlayers()
        {
            foreach (PlayerHealth health in FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None))
                if (!health.TryGetComponent(out PlayerRagdoll _))
                    health.gameObject.AddComponent<PlayerRagdoll>();
        }

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            _controller = GetComponent<CharacterController>();
            _movement = GetComponent<ThirdPersonController>();
            _traversal = GetComponent<PlayerTraversal>();

            // Players set up before RagdollMuscles existed do not have it yet.
            if (!TryGetComponent(out _muscles))
                _muscles = gameObject.AddComponent<RagdollMuscles>();

            if (_movement != null && _movement.CinemachineCameraTarget != null)
            {
                _cameraTarget = _movement.CinemachineCameraTarget.transform;
                _cameraOffset = _cameraTarget.localPosition;
            }
            _hips = GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips);

            _muscles.Recovered += OnRecovered;
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            _health.Revived += OnRevived;
        }

        private void OnDestroy()
        {
            _muscles.Recovered -= OnRecovered;
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
            _health.Revived -= OnRevived;
        }

        private void OnDamaged(DamageInfo damage)
        {
            _lastHit = damage;
            if (_health.IsDead)
                return;

            float fraction = _health.CurrentHealth / _health.MaxHealth;
            if (!_muscles.ShouldKnockDown(damage, fraction))
            {
                _muscles.Flinch(damage, fraction);
                return;
            }

            Vector3 velocity = _controller.velocity;
            SetControl(false);
            _muscles.KnockDown(transform, velocity, damage);
        }

        private void OnDied()
        {
            Vector3 velocity = _controller.velocity;
            SetControl(false);
            _muscles.Die(velocity, _lastHit);
        }

        private void OnRevived()
        {
            _muscles.Restore();
            OnRecovered();
        }

        private void OnRecovered()
        {
            if (_cameraTarget != null)
                _cameraTarget.localPosition = _cameraOffset;
            SetControl(true);
        }

        private void LateUpdate()
        {
            if (!_muscles.IsActive || _cameraTarget == null || _hips == null)
                return;

            Vector3 goal = _hips.position + Vector3.up * 0.5f;
            _cameraTarget.position = Vector3.Lerp(_cameraTarget.position, goal, 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        private void SetControl(bool active)
        {
            // Traversal goes first: disabling it turns the CharacterController back on.
            if (_traversal != null)
                _traversal.enabled = active;
            if (_movement != null)
                _movement.enabled = active;
            _controller.enabled = active;
        }
    }
}
