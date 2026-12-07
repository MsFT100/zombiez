using UnityEngine;

namespace Zombiez
{
    /// <summary>Lets a character script switch foot IK off, for example while airborne.</summary>
    public interface IFootIKGate
    {
        bool AllowsFootIK { get; }
    }

    /// <summary>
    /// Plants a Humanoid's feet on uneven ground. Sits beside the Animator,
    /// whose layer needs IK Pass enabled.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class FootIK : MonoBehaviour
    {
        public bool EnableFootIK = true;
        public LayerMask GroundMask = 1; // Default layer
        [Tooltip("How far above and below the character's base to look for ground.")]
        public float ProbeDistance = 0.5f;
        public float Smoothing = 12f;

        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private Animator _animator;
        private IFootIKGate _gate;
        private Transform _root;
        private float _weight;
        private float _leftOffset;
        private float _rightOffset;
        private float _pelvisOffset;

        private void Awake()
        {
            _animator = GetComponent<Animator>();

            // The character script may be on this object or on a parent.
            _gate = GetComponentInParent<IFootIKGate>();
            _root = _gate is Component owner ? owner.transform : transform;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            float blend = 1f - Mathf.Exp(-Smoothing * Time.deltaTime);

            // Off when the feet are not meant to be on the ground.
            bool allowed = EnableFootIK && (_gate == null || _gate.AllowsFootIK);
            _weight = Mathf.Lerp(_weight, allowed ? 1f : 0f, blend);

            Vector3 leftNormal = Probe(AvatarIKGoal.LeftFoot, _root, ref _leftOffset, blend);
            Vector3 rightNormal = Probe(AvatarIKGoal.RightFoot, _root, ref _rightOffset, blend);

            // Lower the hips far enough for the lower foot to reach.
            float pelvisTarget = Mathf.Min(0f, _leftOffset, _rightOffset);
            _pelvisOffset = Mathf.Lerp(_pelvisOffset, pelvisTarget, blend);
            _animator.bodyPosition += Vector3.up * (_pelvisOffset * _weight);

            Place(AvatarIKGoal.LeftFoot, _leftOffset, leftNormal);
            Place(AvatarIKGoal.RightFoot, _rightOffset, rightNormal);
        }

        private Vector3 Probe(AvatarIKGoal goal, Transform root, ref float offset, float blend)
        {
            Vector3 foot = _animator.GetIKPosition(goal);
            Vector3 origin = new Vector3(foot.x, root.position.y + ProbeDistance, foot.z);

            int count = Physics.RaycastNonAlloc(
                origin, Vector3.down, _hits, ProbeDistance * 2f, GroundMask, QueryTriggerInteraction.Ignore);

            float nearest = float.MaxValue;
            float target = 0f;
            Vector3 normal = Vector3.up;

            for (int i = 0; i < count; i++)
            {
                if (_hits[i].distance >= nearest || _hits[i].collider.transform.IsChildOf(root))
                    continue;

                nearest = _hits[i].distance;
                target = _hits[i].point.y - root.position.y;
                normal = _hits[i].normal;
            }

            offset = Mathf.Lerp(offset, target, blend);
            return normal;
        }

        private void Place(AvatarIKGoal goal, float offset, Vector3 normal)
        {
            _animator.SetIKPositionWeight(goal, _weight);
            _animator.SetIKRotationWeight(goal, _weight);

            // Shift the animated position, so lifted feet and kicks keep their height.
            _animator.SetIKPosition(goal, _animator.GetIKPosition(goal) + Vector3.up * offset);
            _animator.SetIKRotation(goal,
                Quaternion.FromToRotation(Vector3.up, normal) * _animator.GetIKRotation(goal));
        }
    }
}
