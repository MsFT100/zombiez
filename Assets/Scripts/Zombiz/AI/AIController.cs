using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Zombiez.AI
{
    /// <summary>Drives an AI character through a small finite state machine.</summary>
    [RequireComponent(typeof(AINavigator), typeof(AISenses), typeof(AIHealth))]
    public class AIController : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Left empty, the object tagged Player is used.")]
        public Transform Target;

        [Header("Type")]
        public AIType Type = AIType.Zombie;
        [Tooltip("Passive: loses the target when vision is lost and searches. Aggressive: once spotted, it always knows where the target is.")]
        public AIAggression Aggression = AIAggression.Passive;

        [Header("State")]
        public AIStateId InitialState = AIStateId.Idle;

        [Header("Idle")]
        public float IdleMinTime = 1f;
        public float IdleMaxTime = 3f;

        [Header("Patrol")]
        public AIPatrolMode PatrolMode = AIPatrolMode.Random;
        public Transform[] PatrolPoints;
        public float PatrolRadius = 8f;
        public float PatrolWaitTime = 1f;
        public float PatrolSpeed = 1.2f;

        [Header("Chase")]
        public float ChaseSpeed = 2.6f;

        [Header("Search")]
        public float SearchSpeed = 1.6f;
        public float SearchDuration = 5f;
        [Tooltip("After reaching the last seen position, keep going this far in the direction the target was heading.")]
        public float SearchLookAhead = 3f;

        [Header("Melee Attack")]
        public float AttackRange = 1.1f;
        public float AttackDamage = 20f;
        public float AttackWindup = 0.35f;
        public float AttackRecovery = 0.8f;
        [Range(0f, 360f)] public float AttackAngle = 100f;

        public bool IsZombie => Type == AIType.Zombie;
        public bool IsHuman => Type == AIType.Human;

        /// <summary>While true an idle or patrol wait does not run out. Set by AIAnimator.</summary>
        public bool HoldPosition { get; set; }

        /// <summary>While true the state machine is paused (rising, alerted, staggered).</summary>
        public bool Locked { get; set; }

        /// <summary>Timing of the attack in progress.</summary>
        public float ActiveAttackWindup { get; set; }
        public float ActiveAttackRecovery { get; set; }

        public event System.Action AttackStarted;

        internal void BeginAttack()
        {
            ActiveAttackWindup = AttackWindup;
            ActiveAttackRecovery = AttackRecovery;
            AttackStarted?.Invoke();
        }

        public AINavigator Navigator { get; private set; }
        public AISenses Senses { get; private set; }
        public AIHealth Health { get; private set; }

        /// <summary>True while the AI knows where the target is.</summary>
        public bool IsTrackingTarget =>
            Target != null &&
            (Senses.CanSeeTarget || (Aggression == AIAggression.Aggressive && Senses.HasLastKnownPosition));

        public AIStateId CurrentStateId => _currentState?.Id ?? InitialState;

        private Dictionary<AIStateId, IAIState> _states;
        private IAIState _currentState;
        private Vector3 _spawnPosition;
        private int _patrolIndex;

        private void Awake()
        {
            Navigator = GetComponent<AINavigator>();
            Senses = GetComponent<AISenses>();
            Health = GetComponent<AIHealth>();

            if (!TryGetComponent(out ZombieRagdoll _))
                gameObject.AddComponent<ZombieRagdoll>();

            _states = new Dictionary<AIStateId, IAIState>
            {
                { AIStateId.Idle, new AIIdleState() },
                { AIStateId.Patrol, new AIPatrolState() },
                { AIStateId.Chase, new AIChaseState() },
                { AIStateId.Attack, new AIAttackState() },
                { AIStateId.Search, new AISearchState() },
                { AIStateId.Dead, new AIDeadState() },
            };
        }

        private void OnEnable() => Health.Died += OnHealthDied;

        private void OnDisable() => Health.Died -= OnHealthDied;

        private void Start()
        {
            _spawnPosition = transform.position;

            if (Target == null)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player != null)
                    Target = player.transform;
            }

            if (Senses.Target == null)
                Senses.Target = Target;

            ChangeState(Health.IsDead ? AIStateId.Dead : InitialState);
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (_currentState == null || deltaTime <= 0f)
                return;

            Senses.Tick(deltaTime);

            if (Health.IsDead)
            {
                ChangeState(AIStateId.Dead);
                return;
            }

            if (Locked)
            {
                Navigator.Stop();
                return;
            }

            _currentState.Tick(this, deltaTime);
            Navigator.Tick(deltaTime);
        }

        public void ChangeState(AIStateId id)
        {
            if (_currentState != null && _currentState.Id == id)
                return;

            _currentState?.Exit(this);
            _currentState = _states[id];
            _currentState.Enter(this);
        }

        public void MoveTo(Vector3 destination, float speed) => Navigator.SetDestination(destination, speed);

        public void Stop() => Navigator.Stop();

        public bool TryGetPatrolDestination(out Vector3 destination)
        {
            if (PatrolMode == AIPatrolMode.Waypoints && PatrolPoints != null)
            {
                for (int i = 0; i < PatrolPoints.Length; i++)
                {
                    Transform point = PatrolPoints[_patrolIndex % PatrolPoints.Length];
                    _patrolIndex++;

                    if (point != null)
                    {
                        destination = point.position;
                        return true;
                    }
                }
            }

            Vector2 offset = Random.insideUnitCircle * PatrolRadius;
            Vector3 candidate = _spawnPosition + new Vector3(offset.x, 0f, offset.y);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                destination = hit.position;
                return true;
            }

            destination = _spawnPosition;
            return false;
        }

        private void OnHealthDied() => ChangeState(AIStateId.Dead);
    }
}
