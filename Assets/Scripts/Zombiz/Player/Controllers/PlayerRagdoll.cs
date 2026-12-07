using UnityEngine;

namespace Zombiez.Player
{
    /// <summary>Flinches the player on hits, ragdolls on death and recovers on reset.</summary>
    [RequireComponent(typeof(PlayerHealth), typeof(CharacterController), typeof(RagdollMuscles))]
    public class PlayerRagdoll : MonoBehaviour
    {
        private PlayerHealth _health;
        private RagdollMuscles _muscles;
        private CharacterController _controller;
        private ThirdPersonController _movement;
        private PlayerTraversal _traversal;
        private DamageInfo _lastHit;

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

            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            _health.Revived += OnRevived;
        }

        private void OnDestroy()
        {
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
            _health.Revived -= OnRevived;
        }

        private void OnDamaged(DamageInfo damage)
        {
            _lastHit = damage;
            if (!_health.IsDead)
                _muscles.Flinch(damage, _health.CurrentHealth / _health.MaxHealth);
        }

        private void OnDied()
        {
            Vector3 velocity = _controller.velocity;
            SetControl(false);
            _muscles.Activate(velocity, _lastHit);
        }

        private void OnRevived()
        {
            _muscles.Deactivate();
            SetControl(true);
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
