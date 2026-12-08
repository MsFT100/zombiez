using UnityEngine;
using UnityEngine.AI;

namespace Zombiez.AI
{
    /// <summary>
    /// Stops a zombie's hands, feet and head at the surface of its target's body, bending
    /// the limb on top of the animation, and keeps the two bodies from overlapping.
    /// </summary>
    [DefaultExecutionOrder(100)] // After the animation and the flinch.
    [RequireComponent(typeof(AIController), typeof(NavMeshAgent))]
    public class ZombieLimbBlocker : MonoBehaviour
    {
        [Tooltip("Closest the zombie may stand to the target, between their centres.")]
        public float MinSeparation = 0.65f;
        public float HandRadius = 0.07f;
        public float FootRadius = 0.09f;
        public float HeadRadius = 0.12f;

        private AIController _ai;
        private AIHealth _health;
        private NavMeshAgent _agent;
        private Animator _animator;
        private CharacterController _target;

        private void Start()
        {
            _ai = GetComponent<AIController>();
            _health = GetComponent<AIHealth>();
            _agent = GetComponent<NavMeshAgent>();
            _animator = GetComponentInChildren<Animator>();
        }

        private void LateUpdate()
        {
            if (_health.IsDead || !_ai.enabled || _animator == null || !_animator.isHuman || _ai.Target == null)
                return;

            if (_target == null || _target.transform != _ai.Target)
                _target = _ai.Target.GetComponent<CharacterController>();

            // A floored or dead target has its controller switched off.
            if (_target == null || !_target.enabled)
                return;

            KeepApart();

            Block(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HandRadius);
            Block(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HandRadius);
            Block(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, FootRadius);
            Block(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, FootRadius);
            Block(HumanBodyBones.Spine, HumanBodyBones.Neck, HumanBodyBones.Head, HeadRadius);
        }

        private void KeepApart()
        {
            if (!_agent.isOnNavMesh)
                return;

            Vector3 away = transform.position - _target.transform.position;
            away.y = 0f;

            float distance = away.magnitude;
            if (distance >= MinSeparation || distance < 0.001f)
                return;

            _agent.nextPosition = transform.position + away / distance * (MinSeparation - distance);
            transform.position = _agent.nextPosition;
        }

        private void Block(HumanBodyBones root, HumanBodyBones middle, HumanBodyBones tip, float radius)
        {
            Transform upper = _animator.GetBoneTransform(root);
            Transform lower = _animator.GetBoneTransform(middle);
            Transform end = _animator.GetBoneTransform(tip);
            if (upper == null || lower == null || end == null)
                return;

            // The elbow or knee first, then the hand or foot.
            if (TryPushOut(lower.position, radius, out Vector3 joint))
                Aim(upper, lower.position, joint);

            if (!TryPushOut(end.position, radius, out Vector3 goal))
                return;

            for (int i = 0; i < 4; i++)
            {
                Aim(lower, end.position, goal);
                Aim(upper, end.position, goal);
            }
        }

        private static void Aim(Transform bone, Vector3 from, Vector3 to) =>
            bone.rotation = Quaternion.FromToRotation(from - bone.position, to - bone.position) * bone.rotation;

        // The target's body is treated as its CharacterController capsule.
        private bool TryPushOut(Vector3 point, float radius, out Vector3 surface)
        {
            Transform body = _target.transform;
            Vector3 centre = body.TransformPoint(_target.center);
            float half = Mathf.Max(0f, _target.height * 0.5f - _target.radius);
            float reach = _target.radius + radius;

            Vector3 onAxis = centre + Vector3.up * Mathf.Clamp(point.y - centre.y, -half, half);
            Vector3 offset = point - onAxis;

            surface = point;
            if (offset.sqrMagnitude >= reach * reach)
                return false;

            // Push back toward the zombie's side, never through to the far side.
            Vector3 outward = offset;
            Vector3 toZombie = transform.position - body.position;
            toZombie.y = 0f;
            if (Vector3.Dot(outward, toZombie) <= 0f)
                outward = toZombie;

            surface = onAxis + outward.normalized * reach;
            return true;
        }
    }
}
