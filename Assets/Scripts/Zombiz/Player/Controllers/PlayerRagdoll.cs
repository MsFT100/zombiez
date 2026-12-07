using UnityEngine;

namespace Zombiez.Player
{
    /// <summary>Switches the player to its ragdoll on death and back on reset.</summary>
    [RequireComponent(typeof(PlayerHealth), typeof(Animator), typeof(CharacterController))]
    public class PlayerRagdoll : MonoBehaviour
    {
        private PlayerHealth _health;
        private Animator _animator;
        private CharacterController _controller;
        private ThirdPersonController _movement;
        private PlayerTraversal _traversal;
        private Rigidbody[] _bodies;

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            _animator = GetComponent<Animator>();
            _controller = GetComponent<CharacterController>();
            _movement = GetComponent<ThirdPersonController>();
            _traversal = GetComponent<PlayerTraversal>();
            _bodies = GetComponentsInChildren<Rigidbody>(true);

            if (_bodies.Length == 0)
                Debug.LogWarning("No ragdoll rigidbodies found under the player.", this);

            SetRagdoll(false);
            _health.Died += OnDied;
            _health.Revived += OnRevived;
        }

        private void OnDestroy()
        {
            _health.Died -= OnDied;
            _health.Revived -= OnRevived;
        }

        private void OnDied()
        {
            Vector3 velocity = _controller.velocity;

            // Traversal goes first: disabling it turns the CharacterController back on.
            if (_traversal != null)
                _traversal.enabled = false;
            if (_movement != null)
                _movement.enabled = false;
            _controller.enabled = false;
            _animator.enabled = false;

            SetRagdoll(true);

            // Carry the player's momentum into the fall.
            foreach (Rigidbody body in _bodies)
                body.linearVelocity = velocity;
        }

        private void OnRevived()
        {
            SetRagdoll(false);

            _animator.enabled = true;
            _animator.Rebind();
            _controller.enabled = true;
            if (_movement != null)
                _movement.enabled = true;
            if (_traversal != null)
                _traversal.enabled = true;
        }

        // While alive the bones follow the animation and their colliders stay out of the way.
        private void SetRagdoll(bool active)
        {
            foreach (Rigidbody body in _bodies)
            {
                body.isKinematic = !active;
                if (body.TryGetComponent(out Collider bone))
                    bone.enabled = active;
            }
        }
    }
}
