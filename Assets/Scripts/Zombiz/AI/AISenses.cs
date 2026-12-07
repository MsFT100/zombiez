using UnityEngine;

namespace Zombiez.AI
{
    /// <summary>Detects the target using distance, field of view and line of sight.</summary>
    public class AISenses : MonoBehaviour
    {
        [Header("References")]
        public Transform Target;

        [Header("Detection")]
        [Tooltip("Off: the AI cannot see the target and forgets where it was.")]
        public bool EnableSenses = true;
        public float DetectionRadius = 12f;
        [Range(0f, 360f)] public float DetectionAngle = 140f;
        public float EyeHeight = 1.6f;
        public float TargetEyeHeight = 1.6f;

        [Header("Filters")]
        public LayerMask ObstacleMask = 1; // Default layer

        [Header("Debug")]
        public bool ShowVisionCone = true;
        [Min(4)] public int ConeSegments = 24;

        public bool CanSeeTarget { get; private set; }
        public bool HasLastKnownPosition { get; private set; }
        public Vector3 LastKnownPosition { get; private set; }

        /// <summary>Horizontal direction the target was last seen heading (or towards it if it was standing still).</summary>
        public Vector3 LastKnownDirection { get; private set; }
        public float TimeSinceLastSeen { get; private set; }
        public float DistanceToTarget { get; private set; } = float.MaxValue;

        private Vector3 _previousSeenPosition;
        private RaycastHit[] _sightHits = new RaycastHit[16];

        /// <summary>Updates detection. Call once per frame.</summary>
        public void Tick(float deltaTime)
        {
            if (!EnableSenses)
            {
                CanSeeTarget = false;
                HasLastKnownPosition = false;
                DistanceToTarget = float.MaxValue;
                return;
            }

            DistanceToTarget = Target != null
                ? Vector3.Distance(Target.position, transform.position)
                : float.MaxValue;

            if (Target == null || DistanceToTarget > DetectionRadius || !IsWithinFieldOfView() || !HasLineOfSight())
            {
                CanSeeTarget = false;
                TimeSinceLastSeen += deltaTime;
                return;
            }

            UpdateLastKnownDirection(deltaTime);

            CanSeeTarget = true;
            HasLastKnownPosition = true;
            LastKnownPosition = Target.position;
            TimeSinceLastSeen = 0f;
        }

        private void UpdateLastKnownDirection(float deltaTime)
        {
            Vector3 position = Target.position;
            Vector3 direction = Vector3.zero;

            // The previous position is only valid if the target was also seen last tick.
            if (CanSeeTarget && deltaTime > 0f)
            {
                Vector3 delta = position - _previousSeenPosition;
                delta.y = 0f;

                // Only trust the movement direction if the target is actually moving.
                if (delta.magnitude / deltaTime > 0.2f)
                    direction = delta.normalized;
            }

            if (direction == Vector3.zero)
            {
                Vector3 toTarget = position - transform.position;
                toTarget.y = 0f;
                direction = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : LastKnownDirection;
            }

            LastKnownDirection = direction;
            _previousSeenPosition = position;
        }

        private bool IsWithinFieldOfView()
        {
            if (DetectionAngle <= 0f || DetectionAngle >= 360f)
                return true;

            Vector3 toTarget = Target.position - transform.position;
            toTarget.y = 0f;

            Vector3 forward = transform.forward;
            forward.y = 0f;

            return Vector3.Angle(forward, toTarget) <= DetectionAngle * 0.5f;
        }

        private bool HasLineOfSight()
        {
            Vector3 start = transform.position + Vector3.up * EyeHeight;
            Vector3 toEnd = Target.position + Vector3.up * TargetEyeHeight - start;

            int count;
            while (true)
            {
                count = Physics.RaycastNonAlloc(
                    start, toEnd.normalized, _sightHits, toEnd.magnitude, ObstacleMask, QueryTriggerInteraction.Ignore);

                if (count < _sightHits.Length)
                    break;

                // A full buffer may have dropped a blocker, so grow it and cast again.
                _sightHits = new RaycastHit[_sightHits.Length * 2];
            }

            for (int i = 0; i < count; i++)
            {
                Transform other = _sightHits[i].collider.transform;
                if (!other.IsChildOf(transform) && !other.IsChildOf(Target))
                    return false;
            }

            return true;
        }

        private void OnDrawGizmos()
        {
            if (!ShowVisionCone)
                return;

            Vector3 origin = transform.position + Vector3.up * EyeHeight;
            Gizmos.color = CanSeeTarget ? Color.red : Color.yellow;

            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();

            bool fullCircle = DetectionAngle <= 0f || DetectionAngle >= 360f;
            float halfAngle = fullCircle ? 180f : DetectionAngle * 0.5f;
            int segments = Mathf.Max(ConeSegments, 4);

            Vector3 previous = origin;
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)segments);
                Vector3 point = origin + Quaternion.AngleAxis(angle, Vector3.up) * forward * DetectionRadius;

                if (i > 0)
                    Gizmos.DrawLine(previous, point);

                if (!fullCircle && (i == 0 || i == segments || i % 6 == 0))
                    Gizmos.DrawLine(origin, point);

                previous = point;
            }

            if (Target != null)
            {
                Gizmos.color = CanSeeTarget ? Color.green : Color.gray;
                Gizmos.DrawLine(origin, Target.position + Vector3.up * TargetEyeHeight);
            }
        }
    }
}
