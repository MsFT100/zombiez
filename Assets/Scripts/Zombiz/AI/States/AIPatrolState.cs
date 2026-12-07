using UnityEngine;

namespace Zombiez.AI
{
    internal sealed class AIPatrolState : IAIState
    {
        private float _waitTimer;

        public AIStateId Id => AIStateId.Patrol;

        public void Enter(AIController ai)
        {
            _waitTimer = 0f;
            ai.Stop();
        }

        public void Tick(AIController ai, float deltaTime)
        {
            if (ai.IsTrackingTarget)
            {
                ai.ChangeState(AIStateId.Chase);
                return;
            }

            if (_waitTimer > 0f)
            {
                if (!ai.HoldPosition)
                    _waitTimer -= deltaTime;
                return;
            }

            if (ai.Navigator.Arrived)
            {
                ai.Stop();
                _waitTimer = ai.PatrolWaitTime;
                return;
            }

            if (ai.Navigator.HasDestination)
                return;

            if (ai.TryGetPatrolDestination(out Vector3 destination))
                ai.MoveTo(destination, ai.PatrolSpeed);
            else
                ai.ChangeState(AIStateId.Idle);
        }

        public void Exit(AIController ai) { }
    }
}
