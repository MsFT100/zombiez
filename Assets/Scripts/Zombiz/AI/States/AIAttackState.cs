using UnityEngine;

namespace Zombiez.AI
{
    internal sealed class AIAttackState : IAIState
    {
        private const float HitImpulse = 40f;

        private float _elapsed;
        private bool _hitApplied;

        public AIStateId Id => AIStateId.Attack;

        public void Enter(AIController ai)
        {
            _elapsed = 0f;
            _hitApplied = false;
            ai.Stop();
            ai.BeginAttack();
        }

        public void Tick(AIController ai, float deltaTime)
        {
            if (ai.Target == null)
            {
                ai.ChangeState(AIStateId.Patrol);
                return;
            }

            if (!ai.IsTrackingTarget)
            {
                ai.ChangeState(AIStateId.Search);
                return;
            }

            if (ai.Senses.DistanceToTarget > ai.AttackRange * 1.3f)
            {
                ai.ChangeState(AIStateId.Chase);
                return;
            }

            ai.Navigator.Face(ai.Target.position, deltaTime);

            _elapsed += deltaTime;

            if (!_hitApplied && _elapsed >= ai.ActiveAttackWindup)
            {
                _hitApplied = true;
                TryHit(ai);
            }

            if (_elapsed >= ai.ActiveAttackWindup + ai.ActiveAttackRecovery)
                ai.ChangeState(AIStateId.Chase);
        }

        public void Exit(AIController ai) { }

        private static void TryHit(AIController ai)
        {
            if (!ai.Senses.CanSeeTarget || ai.Senses.DistanceToTarget > ai.AttackRange)
                return;

            Vector3 toTarget = ai.Target.position - ai.transform.position;
            toTarget.y = 0f;

            Vector3 forward = ai.transform.forward;
            forward.y = 0f;

            bool limitedCone = ai.AttackAngle > 0f && ai.AttackAngle < 360f;
            if (limitedCone && Vector3.Angle(forward, toTarget) > ai.AttackAngle * 0.5f)
                return;

            if (ai.Target.TryGetComponent(out PlayerHealth health))
                health.TakeDamage(new DamageInfo(
                    ai.AttackDamage, ai.Target.position + Vector3.up * 1.3f, toTarget, HitImpulse));
        }
    }
}
