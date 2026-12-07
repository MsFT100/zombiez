using UnityEngine;
using UnityEngine.AI;

namespace Zombiez.AI
{
    /// <summary>
    /// Thin wrapper over NavMeshAgent. Limits how often a moving destination causes a repath.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class AINavigator : MonoBehaviour
    {
        [Header("Pathfinding")]
        public float RepathInterval = 0.5f;
        public float DestinationChangedDistance = 1f;
        public float ArrivalRadius = 0.3f;

        [Header("Movement")]
        public float TurnSpeed = 10f;

        public bool HasDestination { get; private set; }
        public bool Arrived { get; private set; }

        private NavMeshAgent _agent;
        private Vector3 _destination;
        private Vector3 _pathedDestination;
        private float _repathTimer;

        private bool IsReady => _agent.isActiveAndEnabled && _agent.isOnNavMesh;

        private void Awake() => _agent = GetComponent<NavMeshAgent>();

        public void SetDestination(Vector3 destination, float speed)
        {
            if (!IsReady)
                return;

            bool startingNewMove = !HasDestination || Arrived;

            _destination = destination;
            _agent.speed = speed;
            HasDestination = true;
            Arrived = false;

            if (startingNewMove)
                Repath();
        }

        public void Stop()
        {
            HasDestination = false;
            Arrived = false;

            if (IsReady)
            {
                _agent.ResetPath();
                _agent.velocity = Vector3.zero;
            }
        }

        /// <summary>Rotates toward a world-space point.</summary>
        public void Face(Vector3 point, float deltaTime)
        {
            Vector3 direction = point - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude <= 0.0001f)
                return;

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                Quaternion.LookRotation(direction),
                Mathf.Clamp01(TurnSpeed * deltaTime));
        }

        /// <summary>Updates repathing and arrival. Call once per frame.</summary>
        public void Tick(float deltaTime)
        {
            if (!HasDestination || Arrived || !IsReady)
                return;

            _repathTimer -= deltaTime;

            float moved = (_destination - _pathedDestination).sqrMagnitude;
            if (moved > DestinationChangedDistance * DestinationChangedDistance ||
                (_repathTimer <= 0f && moved > 0.0001f))
            {
                Repath();
            }

            if (!_agent.pathPending && _agent.remainingDistance <= ArrivalRadius)
                Arrived = true;
        }

        private void Repath()
        {
            _pathedDestination = _destination;
            _repathTimer = RepathInterval;
            _agent.stoppingDistance = ArrivalRadius;

            // An unreachable destination counts as arrived so states don't wait forever.
            if (!_agent.SetDestination(_destination))
                Arrived = true;
        }
    }
}
