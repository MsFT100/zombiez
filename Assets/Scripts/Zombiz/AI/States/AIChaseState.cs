namespace Zombiez.AI
{
    internal sealed class AIChaseState : IAIState
    {
        public AIStateId Id => AIStateId.Chase;

        public void Enter(AIController ai) { }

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

            if (ai.Senses.DistanceToTarget <= ai.AttackRange)
            {
                ai.ChangeState(AIStateId.Attack);
                return;
            }

            ai.MoveTo(ai.Target.position, ai.ChaseSpeed);
        }

        public void Exit(AIController ai) { }
    }
}
