namespace Zombiez.AI
{
    /// <summary>A single state in the AI state machine, owned by AIController.</summary>
    internal interface IAIState
    {
        AIStateId Id { get; }
        void Enter(AIController ai);
        void Tick(AIController ai, float deltaTime);
        void Exit(AIController ai);
    }
}
