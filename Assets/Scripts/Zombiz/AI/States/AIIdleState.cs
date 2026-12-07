using UnityEngine;

namespace Zombiez.AI
{
    internal sealed class AIIdleState : IAIState
    {
        private float _waitTimer;

        public AIStateId Id => AIStateId.Idle;

        public void Enter(AIController ai)
        {
            _waitTimer = Random.Range(ai.IdleMinTime, ai.IdleMaxTime);
            ai.Stop();
        }

        public void Tick(AIController ai, float deltaTime)
        {
            if (ai.IsTrackingTarget)
            {
                ai.ChangeState(AIStateId.Chase);
                return;
            }

            if (ai.HoldPosition)
                return;

            _waitTimer -= deltaTime;
            if (_waitTimer <= 0f)
                ai.ChangeState(AIStateId.Patrol);
        }

        public void Exit(AIController ai) { }
    }
}
