using UnityEngine;
using UnityEngine.AI;

namespace Zombiez.AI
{
    /// <summary>Flinches a zombie on hits and ragdolls it on death.</summary>
    [RequireComponent(typeof(AIHealth), typeof(NavMeshAgent))]
    public class ZombieRagdoll : MonoBehaviour
    {
        private AIHealth _health;
        private NavMeshAgent _agent;
        private AIAnimator _animation;
        private RagdollMuscles _muscles;
        private DamageInfo _lastHit;

        // Start rather than Awake, so the zombie's model and its Animator are in place.
        private void Start()
        {
            _health = GetComponent<AIHealth>();
            _agent = GetComponent<NavMeshAgent>();
            _animation = GetComponent<AIAnimator>();

            Animator animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                Debug.LogWarning("ZombieRagdoll needs a Humanoid model.", this);
                return;
            }

            if (!animator.TryGetComponent(out _muscles))
                _muscles = animator.gameObject.AddComponent<RagdollMuscles>();

            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            _health.Revived += OnRevived;
        }

        private void OnDestroy()
        {
            if (_muscles == null)
                return;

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
            SetControl(false);
            _muscles.Activate(Vector3.zero, _lastHit);
        }

        private void OnRevived()
        {
            _muscles.Deactivate();
            SetControl(true);
        }

        private void SetControl(bool active)
        {
            if (_animation != null)
                _animation.enabled = active;
            _agent.enabled = active;
        }
    }
}
