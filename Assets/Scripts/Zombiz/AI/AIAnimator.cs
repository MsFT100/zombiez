using UnityEngine;
using UnityEngine.AI;

namespace Zombiez.AI
{
    /// <summary>
    /// Plays the zombie's animations and moves it with their root motion.
    /// The NavMeshAgent only plans the path and keeps the zombie on the NavMesh.
    /// </summary>
    [RequireComponent(typeof(AIController), typeof(NavMeshAgent))]
    public class AIAnimator : MonoBehaviour, IFootIKGate
    {
        [System.Serializable]
        public struct Clip
        {
            public string State;
            public float Length;
        }

        [Tooltip("Left empty, the first Animator in the children is used.")]
        public Animator Animator;

        [Header("Clips (filled in by Zombiez > Setup Zombie Animator)")]
        public Clip[] Fidgets;
        public Clip[] Attacks;
        public Clip[] Hits;
        public Clip[] Alerts;
        public Clip[] StandUps;
        public Clip Turn;

        [Header("Tuning")]
        [Tooltip("On: the animations move the character. Off: the NavMeshAgent does.")]
        public bool UseRootMotion = true;
        public bool RiseOnSpawn = true;
        public float SpeedDampTime = 0.15f;
        [Tooltip("Seconds of standing still between idle fidgets.")]
        public Vector2 FidgetCooldown = new Vector2(0.5f, 3f);
        [Tooltip("Where in an attack clip the damage lands, from 0 to 1.")]
        [Range(0f, 1f)] public float AttackHitPoint = 0.45f;
        public float TurnInPlaceAngle = 110f;
        [Tooltip("AI speeds above this run; the rest walk.")]
        public float RunAbove = 2f;
        public float CrossFade = 0.2f;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int WalkStyleId = Animator.StringToHash("WalkStyle");
        private static readonly int MirrorTurnId = Animator.StringToHash("MirrorTurn");

        private enum Action { None, Fidget, Attack, Hit, Alert, StandUp, Turn, Dead }

        private AIController _ai;
        private AIHealth _health;
        private NavMeshAgent _agent;
        private Action _action;
        private float _actionTimer;
        private float _fidgetTimer;
        private AIStateId _previousState;
        private float _previousHealth;

        public bool AllowsFootIK => _action != Action.StandUp && _action != Action.Dead;

        private void Awake()
        {
            _ai = GetComponent<AIController>();
            _health = GetComponent<AIHealth>();
            _agent = GetComponent<NavMeshAgent>();

            if (Animator == null)
                Animator = GetComponentInChildren<Animator>();
        }

        private void OnEnable() => _ai.AttackStarted += OnAttackStarted;

        private void OnDisable() => _ai.AttackStarted -= OnAttackStarted;

        private void Start()
        {
            _agent.updatePosition = !UseRootMotion;
            _agent.updateRotation = false;
            Animator.applyRootMotion = true;

            // Each zombie keeps one of the two walks.
            Animator.SetFloat(WalkStyleId, Random.Range(0, 2));

            _previousState = _ai.CurrentStateId;
            _previousHealth = _health.CurrentHealth;
            _fidgetTimer = Random.Range(FidgetCooldown.x, FidgetCooldown.y);

            if (RiseOnSpawn)
                Play(Action.StandUp, Pick(StandUps));
        }

        // LateUpdate so the AI has already changed state this frame.
        private void LateUpdate()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
                return;

            // Checked every frame so it can be toggled during Play.
            _agent.updatePosition = !UseRootMotion;

            if (_health.IsDead)
            {
                UpdateDeath();
                return;
            }

            AIStateId state = _ai.CurrentStateId;
            bool spotted = state == AIStateId.Chase &&
                (_previousState == AIStateId.Idle || _previousState == AIStateId.Patrol);
            _previousState = state;

            if (_health.CurrentHealth < _previousHealth)
            {
                // A hit interrupts the swing.
                if (state == AIStateId.Attack)
                    _ai.ChangeState(AIStateId.Chase);
                Play(Action.Hit, Pick(Hits));
            }
            else if (spotted && _action != Action.StandUp)
            {
                Play(Action.Alert, Pick(Alerts));
            }
            _previousHealth = _health.CurrentHealth;

            Vector3 desired = _agent.desiredVelocity;
            desired.y = 0f;
            bool moving = desired.sqrMagnitude > 0.01f;
            float angle = moving ? Vector3.SignedAngle(transform.forward, desired, Vector3.up) : 0f;

            UpdateAction(state, moving, angle, deltaTime);

            // Pick a whole gait (walk or run) rather than a part-blend, which slides the feet.
            // Stand still while facing well away from the path.
            float speed = moving && Mathf.Abs(angle) <= TurnInPlaceAngle
                ? (_agent.speed > RunAbove ? 2.6f : 1.2f)
                : 0f;
            Animator.SetFloat(SpeedId, speed, SpeedDampTime, deltaTime);

            if (moving && _action == Action.None)
            {
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, Quaternion.LookRotation(desired), _agent.angularSpeed * deltaTime);
            }
        }

        private void UpdateAction(AIStateId state, bool moving, float angle, float deltaTime)
        {
            if (_action != Action.None)
            {
                _actionTimer -= deltaTime;

                bool interrupted =
                    (_action == Action.Fidget && (moving || (state != AIStateId.Idle && state != AIStateId.Patrol))) ||
                    (_action == Action.Attack && state != AIStateId.Attack);

                if (_actionTimer <= 0f || interrupted)
                    EndAction();
                return;
            }

            if (moving && Mathf.Abs(angle) > TurnInPlaceAngle && Animator.GetFloat(SpeedId) < 0.2f)
            {
                Animator.SetBool(MirrorTurnId, angle < 0f);
                Play(Action.Turn, Turn);
                return;
            }

            bool standing = !moving && (state == AIStateId.Idle || state == AIStateId.Patrol);
            if (!standing)
                return;

            _fidgetTimer -= deltaTime;
            if (_fidgetTimer <= 0f)
                Play(Action.Fidget, Pick(Fidgets));
        }

        private void OnAttackStarted()
        {
            if (Attacks == null || Attacks.Length == 0)
                return;

            Clip clip = Pick(Attacks);
            _ai.ActiveAttackWindup = clip.Length * AttackHitPoint;
            _ai.ActiveAttackRecovery = clip.Length - _ai.ActiveAttackWindup;
            Play(Action.Attack, clip);
        }

        private void Play(Action action, Clip clip)
        {
            if (string.IsNullOrEmpty(clip.State))
                return;

            _action = action;
            _actionTimer = clip.Length - CrossFade;
            _ai.Locked = action == Action.Hit || action == Action.Alert || action == Action.StandUp;
            _ai.HoldPosition = action == Action.Fidget;

            // Rising starts on its first frame; everything else blends in.
            if (action == Action.StandUp)
                Animator.Play(clip.State, 0, 0f);
            else
                Animator.CrossFadeInFixedTime(clip.State, CrossFade, 0, 0f);
        }

        private void EndAction()
        {
            _action = Action.None;
            _ai.Locked = false;
            _ai.HoldPosition = false;
            _fidgetTimer = Random.Range(FidgetCooldown.x, FidgetCooldown.y);
            Animator.CrossFadeInFixedTime("Locomotion", CrossFade, 0);
        }

        // There is no death clip, so a stand up played backwards drops the body.
        private void UpdateDeath()
        {
            if (_action != Action.Dead)
            {
                _action = Action.Dead;
                if (StandUps != null && StandUps.Length > 0)
                {
                    Animator.CrossFadeInFixedTime("Death", CrossFade, 0, StandUps[0].Length);
                    _actionTimer = StandUps[0].Length;
                }
                return;
            }

            _actionTimer -= Time.deltaTime;
            if (_actionTimer <= 0f)
                Animator.speed = 0f;
        }

        public void ApplyRootMotion(Vector3 deltaPosition, Quaternion deltaRotation)
        {
            if (_action == Action.Turn)
                transform.rotation = deltaRotation * transform.rotation;

            if (!UseRootMotion || !_agent.isOnNavMesh)
                return;

            deltaPosition.y = 0f;

            // The agent clamps the move to the NavMesh and supplies the ground height.
            // Start from where the zombie is, not from the agent's own simulated movement.
            Vector3 position = transform.position + deltaPosition;
            _agent.nextPosition = position;
            transform.position = _agent.nextPosition;
        }

        private static Clip Pick(Clip[] clips) =>
            clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : default;
    }
}
