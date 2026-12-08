using UnityEngine;
using UnityEngine.AI;

namespace Zombiez.AI
{
    /// <summary>Flinches, knocks down and kills a zombie's body, pausing its AI while it is down.</summary>
    [RequireComponent(typeof(AIHealth), typeof(NavMeshAgent))]
    public class ZombieRagdoll : MonoBehaviour
    {
        private AIHealth _health;
        private NavMeshAgent _agent;
        private AIController _ai;
        private AIAnimator _animation;
        private RagdollMuscles _muscles;
        private DamageInfo _lastHit;

        // Start rather than Awake, so the zombie's model and its Animator are in place.
        private void Start()
        {
            _health = GetComponent<AIHealth>();
            _agent = GetComponent<NavMeshAgent>();
            _animation = GetComponent<AIAnimator>();
            _ai = GetComponent<AIController>();

            Animator animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                Debug.LogWarning("ZombieRagdoll needs a Humanoid model.", this);
                return;
            }

            if (!animator.TryGetComponent(out _muscles))
                _muscles = animator.gameObject.AddComponent<RagdollMuscles>();

            _muscles.Recovered += OnRecovered;
            if (!TryGetComponent(out ZombieLimbBlocker _))
                gameObject.AddComponent<ZombieLimbBlocker>();

            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            _health.Revived += OnRevived;
        }

        private void OnDestroy()
        {
            if (_muscles == null)
                return;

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

            SetControl(false);
            _muscles.KnockDown(transform, Vector3.zero, damage);
        }

        private void OnDied()
        {
            SetControl(false);
            _muscles.Die(Vector3.zero, _lastHit);
        }

        private void OnRevived()
        {
            _muscles.Restore();
            SetControl(true);
        }

        private void OnRecovered() => SetControl(true);

        private void SetControl(bool active)
        {
            if (_ai != null)
                _ai.enabled = active;
            if (_animation != null)
                _animation.enabled = active;
            _agent.enabled = active;
        }
    }
}
