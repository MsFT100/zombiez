namespace Zombiez.AI
{
    /// <summary>What kind of character an AIController drives.</summary>
    public enum AIType { Zombie, Human }

    /// <summary>How persistently an AI keeps track of a target it has spotted.</summary>
    public enum AIAggression
    {
        /// <summary>Only knows where the target is while it can see it.</summary>
        Passive,

        /// <summary>Once it has spotted the target it never loses it.</summary>
        Aggressive,
    }

    public enum AIPatrolMode
    {
        /// <summary>Walk to the assigned patrol points.</summary>
        Waypoints,

        /// <summary>Pick random points on the NavMesh around the spawn.</summary>
        Random,
    }

    public enum AIStateId { Idle, Patrol, Chase, Attack, Search, Dead }
}
