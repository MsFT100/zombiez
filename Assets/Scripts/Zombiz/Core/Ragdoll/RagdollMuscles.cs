using System.Collections.Generic;
using UnityEngine;

namespace Zombiez
{
    /// <summary>
    /// A ragdoll whose joints are muscles pulling toward a neutral posture. Works on any
    /// humanoid: missing bodies, colliders and joints are created when the game starts, and
    /// existing CharacterJoints are converted, keeping their limits.
    /// The character must face +Z and be in its bind pose on Awake.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class RagdollMuscles : MonoBehaviour
    {
        [Header("Muscles")]
        public NeutralPosture Posture = new NeutralPosture();
        [Min(0f)] public float Stiffness = 250f;
        [Min(0f)] public float Damping = 20f;
        [Tooltip("Torque cap, so gravity and impacts can overpower the muscle.")]
        [Min(0f)] public float MaxForce = 150f;

        [Header("Muscle tone")]
        [Range(0f, 1f)] public float StartTone = 1f;
        [Range(0f, 1f)] public float RestingTone = 0.15f;
        [Min(0.01f)] public float FadeTime = 1.5f;

        [Header("Hit reaction")]
        [Tooltip("Degrees the body bends from a hit at full and at no health.")]
        public Vector2 FlinchAngle = new Vector2(12f, 30f);
        [Tooltip("How quickly it recovers at full and at no health. Higher is faster.")]
        public Vector2 FlinchRecovery = new Vector2(16f, 8f);

        [Header("Body")]
        [Min(1f)] public float TotalMass = 75f;

        public bool IsActive { get; private set; }

        private struct Muscle
        {
            public ConfigurableJoint Joint;
            public Quaternion Target;
            public float Strength;
        }

        // Parents come before children. Mass is a share of the total.
        private static readonly (HumanBodyBones bone, HumanBodyBones end, float mass, float radius, float strength)[] Layout =
        {
            (HumanBodyBones.Hips, HumanBodyBones.Spine, 0.20f, 0.13f, 1f),
            (HumanBodyBones.Spine, HumanBodyBones.Head, 0.26f, 0.14f, 1f),
            (HumanBodyBones.Head, HumanBodyBones.Head, 0.08f, 0.11f, 0.4f),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.03f, 0.05f, 0.5f),
            (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.02f, 0.04f, 0.3f),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.03f, 0.05f, 0.5f),
            (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.02f, 0.04f, 0.3f),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.12f, 0.08f, 1f),
            (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.06f, 0.06f, 0.7f),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.12f, 0.08f, 1f),
            (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.06f, 0.06f, 0.7f),
        };

        private Animator _animator;
        private readonly List<Rigidbody> _bodies = new List<Rigidbody>();
        private readonly List<Muscle> _muscles = new List<Muscle>();
        private float _elapsed;

        private readonly List<(Transform bone, float weight)> _flinching = new List<(Transform, float)>();
        private Vector3 _flinchAxis;
        private float _flinch;
        private float _flinchSpeed;
        private float _recovery;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            if (!_animator.isHuman)
            {
                Debug.LogWarning("RagdollMuscles needs a Humanoid avatar.", this);
                enabled = false;
                return;
            }

            Build();
            SetSimulated(false);
        }

        /// <summary>Bends the animated body away from a hit. Weaker health reacts more.</summary>
        public void Flinch(DamageInfo hit, float healthFraction)
        {
            if (IsActive || _bodies.Count == 0)
                return;

            // Damage with no hit position, such as a debug button, reads as a blow from the front.
            Vector3 direction = hit.HasHit ? hit.Direction : -transform.forward;
            _flinchAxis = Vector3.Cross(Vector3.up, direction).normalized;

            _flinching.Clear();
            AddFlinch(_animator.GetBoneTransform(HumanBodyBones.Spine), 1f);
            AddFlinch(_animator.GetBoneTransform(HumanBodyBones.Head), 0.6f);

            if (hit.HasHit)
            {
                Transform struck = Closest(hit.Point).transform;
                if (struck != _animator.GetBoneTransform(HumanBodyBones.Hips))
                    AddFlinch(struck, 0.8f);
            }

            float weakness = 1f - Mathf.Clamp01(healthFraction);
            _recovery = Mathf.Lerp(FlinchRecovery.x, FlinchRecovery.y, weakness);

            // The speed at which a critically damped spring peaks at the wanted angle.
            _flinchSpeed = Mathf.Lerp(FlinchAngle.x, FlinchAngle.y, weakness) * _recovery * 2.718f;
        }

        private void AddFlinch(Transform bone, float weight)
        {
            if (bone != null)
                _flinching.Add((bone, weight));
        }

        // After the animator has posed the bones, so the flinch sits on top of the animation.
        private void LateUpdate()
        {
            if (IsActive || _flinching.Count == 0)
                return;

            float deltaTime = Mathf.Min(Time.deltaTime, 1f / 30f);
            _flinchSpeed += (-_recovery * _recovery * _flinch - 2f * _recovery * _flinchSpeed) * deltaTime;
            _flinch += _flinchSpeed * deltaTime;

            foreach (var (bone, weight) in _flinching)
                bone.rotation = Quaternion.AngleAxis(_flinch * weight, _flinchAxis) * bone.rotation;

            if (Mathf.Abs(_flinch) < 0.1f && Mathf.Abs(_flinchSpeed) < 1f)
                ClearFlinch();
        }

        private void ClearFlinch()
        {
            _flinching.Clear();
            _flinch = 0f;
            _flinchSpeed = 0f;
        }

        /// <summary>Hands the body over to physics.</summary>
        public void Activate(Vector3 velocity, DamageInfo hit)
        {
            if (IsActive || _bodies.Count == 0)
                return;

            IsActive = true;
            ClearFlinch();
            _elapsed = 0f;
            _animator.enabled = false;
            SetSimulated(true);
            SetTone(StartTone);

            foreach (Rigidbody body in _bodies)
                body.linearVelocity = velocity;

            if (hit.HasHit)
                Closest(hit.Point).AddForceAtPosition(hit.Direction * hit.Impulse, hit.Point, ForceMode.Impulse);
        }

        /// <summary>Returns the body to the animator.</summary>
        public void Deactivate()
        {
            if (!IsActive)
                return;

            IsActive = false;
            SetSimulated(false);
            _animator.enabled = true;
            _animator.Rebind();
        }

        private void FixedUpdate()
        {
            if (!IsActive || _elapsed >= FadeTime)
                return;

            _elapsed += Time.fixedDeltaTime;
            SetTone(Mathf.Lerp(StartTone, RestingTone, _elapsed / FadeTime));
        }

        private void SetTone(float tone)
        {
            foreach (Muscle muscle in _muscles)
            {
                float scale = muscle.Strength * tone;
                muscle.Joint.slerpDrive = new JointDrive
                {
                    positionSpring = Stiffness * scale,
                    positionDamper = Damping * muscle.Strength,
                    maximumForce = MaxForce * scale,
                };
                muscle.Joint.targetRotation = muscle.Target;
            }
        }

        private void SetSimulated(bool simulated)
        {
            foreach (Rigidbody body in _bodies)
            {
                body.isKinematic = !simulated;
                if (body.TryGetComponent(out Collider shape))
                    shape.enabled = simulated;
            }
        }

        private Rigidbody Closest(Vector3 point)
        {
            Rigidbody best = _bodies[0];
            foreach (Rigidbody body in _bodies)
                if ((body.worldCenterOfMass - point).sqrMagnitude < (best.worldCenterOfMass - point).sqrMagnitude)
                    best = body;
            return best;
        }

        private void Build()
        {
            var found = new Dictionary<HumanBodyBones, Rigidbody>();

            foreach (var part in Layout)
            {
                Transform bone = _animator.GetBoneTransform(part.bone);

                // Unity's ragdoll wizard may have put the torso body on the chest instead.
                if (part.bone == HumanBodyBones.Spine && bone != null && !bone.TryGetComponent(out Rigidbody _))
                {
                    Transform chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
                    if (chest != null && chest.TryGetComponent(out Rigidbody _))
                        bone = chest;
                }

                if (bone == null)
                    continue;

                if (!bone.TryGetComponent(out Rigidbody body))
                {
                    body = bone.gameObject.AddComponent<Rigidbody>();
                    body.mass = TotalMass * part.mass;
                }

                if (!bone.TryGetComponent(out Collider _))
                    AddCollider(bone, part.bone, part.end, part.radius);

                found[part.bone] = body;
                _bodies.Add(body);
            }

            Dictionary<HumanBodyBones, Quaternion> neutral = MeasureNeutral(found);

            foreach (var part in Layout)
            {
                if (part.bone == HumanBodyBones.Hips || !found.TryGetValue(part.bone, out Rigidbody body))
                    continue;

                Rigidbody parent = ParentBody(body.transform);
                if (parent == null)
                    continue;

                ConfigurableJoint joint = CreateJoint(body, parent);
                Quaternion start = Quaternion.Inverse(parent.rotation) * body.rotation;

                _muscles.Add(new Muscle
                {
                    Joint = joint,
                    Target = ToJointSpace(joint, start, neutral[part.bone]),
                    Strength = part.strength,
                });
            }
        }

        // Poses the skeleton into the neutral posture, records each joint, then puts it back.
        private Dictionary<HumanBodyBones, Quaternion> MeasureNeutral(Dictionary<HumanBodyBones, Rigidbody> found)
        {
            var original = new List<(Transform, Quaternion)>();
            foreach (Rigidbody body in _bodies)
                original.Add((body.transform, body.transform.localRotation));

            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 forward = transform.forward;

            // Positive flexion swings a hanging limb forward, or tips the torso forward.
            Vector3 Hanging(float flexion, float abduction, float side) =>
                Quaternion.AngleAxis(-flexion, right) * Quaternion.AngleAxis(side * abduction, forward) * -up;

            void Aim(HumanBodyBones bone, HumanBodyBones end, Vector3 direction)
            {
                Transform from = _animator.GetBoneTransform(bone);
                Transform to = _animator.GetBoneTransform(end);
                if (from != null && to != null)
                    from.rotation = Quaternion.FromToRotation(to.position - from.position, direction) * from.rotation;
            }

            Aim(HumanBodyBones.Spine, HumanBodyBones.Head, Quaternion.AngleAxis(Posture.SpineFlexion, right) * up);

            Transform head = _animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
                head.rotation = Quaternion.AngleAxis(Posture.HeadFlexion, right) * head.rotation;

            foreach (float side in new[] { -1f, 1f })
            {
                bool left = side < 0f;
                HumanBodyBones upperArm = left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm;
                HumanBodyBones lowerArm = left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
                HumanBodyBones hand = left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
                HumanBodyBones upperLeg = left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg;
                HumanBodyBones lowerLeg = left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
                HumanBodyBones foot = left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;

                Vector3 arm = Hanging(Posture.ShoulderFlexion, Posture.ShoulderAbduction, side);
                Aim(upperArm, lowerArm, arm);
                Aim(lowerArm, hand, Quaternion.AngleAxis(-Posture.ElbowFlexion, right) * arm);

                Vector3 thigh = Hanging(Posture.HipFlexion, Posture.HipAbduction, side);
                Aim(upperLeg, lowerLeg, thigh);
                Aim(lowerLeg, foot, Quaternion.AngleAxis(Posture.KneeFlexion, right) * thigh);
            }

            var result = new Dictionary<HumanBodyBones, Quaternion>();
            foreach (var pair in found)
            {
                Rigidbody parent = ParentBody(pair.Value.transform);
                if (parent != null)
                    result[pair.Key] = Quaternion.Inverse(parent.transform.rotation) * pair.Value.transform.rotation;
            }

            foreach (var (bone, rotation) in original)
                bone.localRotation = rotation;

            return result;
        }

        private Rigidbody ParentBody(Transform bone)
        {
            for (Transform t = bone.parent; t != null && t != transform; t = t.parent)
                if (t.TryGetComponent(out Rigidbody body) && _bodies.Contains(body))
                    return body;
            return null;
        }

        private ConfigurableJoint CreateJoint(Rigidbody body, Rigidbody parent)
        {
            if (body.TryGetComponent(out ConfigurableJoint existing))
            {
                existing.rotationDriveMode = RotationDriveMode.Slerp;
                return existing;
            }

            // Until limits are tuned per joint, new joints get a loose symmetric range.
            Vector3 axis = body.transform.InverseTransformDirection(transform.right);
            Vector3 swingAxis = body.transform.InverseTransformDirection(transform.forward);
            Vector3 anchor = Vector3.zero;
            float low = -120f, high = 120f, swing1 = 80f, swing2 = 80f;

            if (body.TryGetComponent(out CharacterJoint old))
            {
                axis = old.axis;
                swingAxis = old.swingAxis;
                anchor = old.anchor;
                low = old.lowTwistLimit.limit;
                high = old.highTwistLimit.limit;
                swing1 = old.swing1Limit.limit;
                swing2 = old.swing2Limit.limit;
                DestroyImmediate(old);
            }

            var joint = body.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = parent;
            joint.axis = axis;
            joint.secondaryAxis = swingAxis;
            joint.anchor = anchor;
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = new SoftJointLimit { limit = low };
            joint.highAngularXLimit = new SoftJointLimit { limit = high };
            joint.angularYLimit = new SoftJointLimit { limit = swing1 };
            joint.angularZLimit = new SoftJointLimit { limit = swing2 };
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            return joint;
        }

        // targetRotation is measured from the starting pose, in the joint's own axes.
        private static Quaternion ToJointSpace(ConfigurableJoint joint, Quaternion start, Quaternion target)
        {
            Vector3 x = joint.axis.normalized;
            Vector3 z = Vector3.Cross(x, joint.secondaryAxis).normalized;
            Vector3 y = Vector3.Cross(z, x).normalized;
            Quaternion frame = Quaternion.LookRotation(z, y);

            return Quaternion.Inverse(frame) * Quaternion.Inverse(target) * start * frame;
        }

        private void AddCollider(Transform bone, HumanBodyBones id, HumanBodyBones endId, float radius)
        {
            float scale = Mathf.Max(Mathf.Abs(bone.lossyScale.x), 0.0001f);
            Transform end = _animator.GetBoneTransform(endId);

            if (id == HumanBodyBones.Head || end == null)
            {
                var sphere = bone.gameObject.AddComponent<SphereCollider>();
                sphere.radius = radius / scale;
                sphere.center = bone.InverseTransformVector(transform.up * radius);
                return;
            }

            Vector3 offset = bone.InverseTransformPoint(end.position);
            Vector3 size = new Vector3(Mathf.Abs(offset.x), Mathf.Abs(offset.y), Mathf.Abs(offset.z));

            var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = size.x > size.y && size.x > size.z ? 0 : size.y > size.z ? 1 : 2;
            capsule.center = offset * 0.5f;
            capsule.radius = radius / scale;
            capsule.height = Mathf.Max(offset.magnitude, capsule.radius * 2f);
        }
    }
}
