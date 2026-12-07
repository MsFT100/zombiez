namespace Zombiez.AI
{
    /// <summary>Dead AI stay in place as corpses.</summary>
    internal sealed class AIDeadState : IAIState
    {
        public AIStateId Id => AIStateId.Dead;

        public void Enter(AIController ai) => ai.Stop();

        public void Tick(AIController ai, float deltaTime) { }

        public void Exit(AIController ai) { }
    }
}
