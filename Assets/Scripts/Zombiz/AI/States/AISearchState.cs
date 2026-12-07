using UnityEngine;

namespace Zombiez.AI
{
    /// <summary>
    /// Target lost: walk to where it was last seen, then keep going the way it was heading.
    /// Gives up after AIController.SearchDuration.
    /// </summary>
    internal sealed class AISearchState : IAIState
    {
        private float _elapsed;
        private bool _reachedLastSeen;

        public AIStateId Id => AIStateId.Search;

        public void Enter(AIController ai)
        {
            _elapsed = 0f;
            _reachedLastSeen = false;
            ai.Stop();

            if (ai.Senses.HasLastKnownPosition)
                ai.MoveTo(ai.Senses.LastKnownPosition, ai.SearchSpeed);
        }

        public void Tick(AIController ai, float deltaTime)
        {
            if (ai.IsTrackingTarget)
            {
                ai.ChangeState(AIStateId.Chase);
                return;
            }

            _elapsed += deltaTime;

            if (_elapsed >= ai.SearchDuration)
            {
                ai.ChangeState(AIStateId.Idle);
                return;
            }

            if (!_reachedLastSeen && ai.Navigator.Arrived)
            {
                _reachedLastSeen = true;
                ContinueInLastSeenDirection(ai);
            }
        }

        public void Exit(AIController ai) { }

        private static void ContinueInLastSeenDirection(AIController ai)
        {
            AISenses senses = ai.Senses;
            if (ai.SearchLookAhead <= 0f || senses.LastKnownDirection == Vector3.zero)
            {
                ai.Stop();
                return;
            }

            ai.MoveTo(senses.LastKnownPosition + senses.LastKnownDirection * ai.SearchLookAhead, ai.SearchSpeed);
        }
    }
}
