using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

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

        [Header("Joint limits")]
        [Tooltip("How firmly a joint pushes back at the end of its range.")]
        [Min(0f)] public float LimitSpring = 600f;
        [Min(0f)] public float LimitDamper = 30f;

        [Header("Knockdown")]
        [Tooltip("Hits only floor the character at or below this share of health.")]
        [Range(0f, 1f)] public float KnockdownBelowHealth = 0.3f;
        [Min(0f)] public float KnockdownImpulse = 30f;
        [Range(0f, 1f)] public float KnockdownTone = 0.6f;
        [Min(0.1f)] public float KnockdownTime = 1.5f;
        [Tooltip("Longer stand up clips are sped up to fit.")]
        [Min(0.5f)] public float MaxGetUpTime = 2.5f;
        [Tooltip("Seconds to blend from the fallen body into the stand up clip.")]
        [Min(0.05f)] public float GetUpBlend = 0.4f;
        [Min(0f)] public float KnockdownCooldown = 3f;

        [Header("Body")]
        [Min(1f)] public float TotalMass = 75f;

        /// <summary>True from the moment of a fall until back on the animation.</summary>
        public bool IsActive => _state != State.Animated;

        /// <summary>Raised when a knocked down character is back on its feet.</summary>
        public event Action Recovered;

        private const int MaxSimulatedCorpses = 8;
        private static readonly List<RagdollMuscles> Corpses = new List<RagdollMuscles>();

        private enum State { Animated, Down, GettingUp, Dead }

        private State _state;
        private Transform _root;
        private float _still;
        private float _nextKnockdown;
        private Vector3 _hipsStart;
        private float _blendTime;
        private float _clipTime;
        private float _clipSpeed;
        private float _clipLength;
        private bool _rootMotion;
        private PlayableGraph _graph;
        private AnimationClipPlayable _clip;
        private readonly List<(Transform bone, Quaternion rotation)> _pose = new List<(Transform, Quaternion)>();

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
            if (_state == State.GettingUp)
                BlendUp();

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

        /// <summary>Whether a hit that did not kill should still floor the character.</summary>
        public bool ShouldKnockDown(DamageInfo hit, float healthFraction) =>
            _state == State.Animated && _bodies.Count > 0 && Time.time >= _nextKnockdown &&
            hit.HasHit && hit.Impulse >= KnockdownImpulse && healthFraction <= KnockdownBelowHealth;

        /// <summary>Falls, then gets back up. <paramref name="root"/> follows the body.</summary>
        public void KnockDown(Transform root, Vector3 velocity, DamageInfo hit)
        {
            if (_state != State.Animated || _bodies.Count == 0)
                return;

            _root = root;
            _state = State.Down;
            Simulate(velocity, hit);
            SetTone(KnockdownTone);
        }

        /// <summary>Hands the body over to physics for good.</summary>
        public void Die(Vector3 velocity, DamageInfo hit)
        {
            if (_state == State.Dead || _bodies.Count == 0)
                return;

            CancelGetUp();

            // Someone already on the ground just goes limp.
            if (_state != State.Down)
                Simulate(velocity, hit);

            _state = State.Dead;
            _elapsed = 0f;
            _still = 0f;
            SetTone(StartTone);

            Corpses.Add(this);
            while (Corpses.Count > MaxSimulatedCorpses)
                Corpses[0].Freeze();
        }

        /// <summary>Returns the body to the animator at once.</summary>
        public void Restore()
        {
            if (_state == State.Animated)
                return;

            CancelGetUp();
            Corpses.Remove(this);
            _state = State.Animated;
            SetSimulated(false);
            _animator.enabled = true;
            _animator.Rebind();
        }

        private void Simulate(Vector3 velocity, DamageInfo hit)
        {
            ClearFlinch();
            _elapsed = 0f;
            _still = 0f;
            _animator.enabled = false;
            SetSimulated(true);

            foreach (Rigidbody body in _bodies)
                body.linearVelocity = velocity;

            if (hit.HasHit)
                Closest(hit.Point).AddForceAtPosition(hit.Direction * hit.Impulse, hit.Point, ForceMode.Impulse);
        }

        private void FixedUpdate()
        {
            if (_state != State.Down && _state != State.Dead)
                return;

            // Frozen corpses have nothing left to do.
            if (_bodies[0].isKinematic)
                return;

            _elapsed += Time.fixedDeltaTime;
            _still = IsStill() ? _still + Time.fixedDeltaTime : 0f;

            if (_state == State.Down)
            {
                bool settled = _still > 0.3f && _elapsed >= KnockdownTime;
                if (settled || _elapsed >= KnockdownTime * 3f)
                    GetUp();
                return;
            }

            if (_elapsed < FadeTime)
                SetTone(Mathf.Lerp(StartTone, RestingTone, _elapsed / FadeTime));
            else if (_still > 1f)
                Freeze();
        }

        private bool IsStill()
        {
            foreach (Rigidbody body in _bodies)
                if (body.linearVelocity.sqrMagnitude > 0.04f)
                    return false;
            return true;
        }

        private void Freeze()
        {
            Corpses.Remove(this);
            SetSimulated(false);
        }

        // Picks the stand up clip that starts closest to how the body lies, turns the root to
        // match, then blends from the fallen pose into that clip.
        private void GetUp()
        {
            SetSimulated(false);

            Transform hips = _bodies[0].transform;
            Vector3 position = hips.position;
            Quaternion rotation = hips.rotation;
            (Vector3 heading, bool faceUp) = Lie();

            _pose.Clear();
            foreach (Transform bone in hips.GetComponentsInChildren<Transform>())
                _pose.Add((bone, bone.localRotation));

            _rootMotion = _animator.applyRootMotion;
            _animator.applyRootMotion = false;
            _animator.enabled = true;

            Vector3 ground = position + Vector3.down * 0.15f;
            if (Physics.Raycast(position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 3f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                ground = hit.point;

            AnimationClip clip = ChooseClip(faceUp);
            if (clip != null)
            {
                Play(clip);
                Vector3 clipHeading = Lie().heading;
                _root.rotation = Quaternion.AngleAxis(
                    Vector3.SignedAngle(clipHeading, heading, Vector3.up), Vector3.up) * _root.rotation;

                Vector3 offset = position - hips.position;
                offset.y = 0f;
                _root.position += offset;
            }
            else
            {
                _root.position = position;
            }

            _root.position = new Vector3(_root.position.x, ground.y, _root.position.z);

            // Put the body back where it fell, now measured from the moved root.
            hips.SetPositionAndRotation(position, rotation);
            _pose[0] = (hips, hips.localRotation);
            _hipsStart = hips.localPosition;

            _state = State.GettingUp;
            _elapsed = 0f;
            _clipTime = 0f;
            _blendTime = clip != null ? GetUpBlend : 0.9f;
        }

        // Which way the head points along the ground, and whether the chest faces the sky.
        private (Vector3 heading, bool faceUp) Lie()
        {
            Vector3 hips = _animator.GetBoneTransform(HumanBodyBones.Hips).position;
            Vector3 spine = _animator.GetBoneTransform(HumanBodyBones.Head).position - hips;
            Vector3 across = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg).position -
                             _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;

            return (Vector3.ProjectOnPlane(spine, Vector3.up), Vector3.Cross(across, spine).y > 0f);
        }

        private AnimationClip ChooseClip(bool faceUp)
        {
            GetUpClips library = Resources.Load<GetUpClips>("GetUpClips");
            if (library == null || library.Clips == null)
                return null;

            var matching = new List<AnimationClip>();
            AnimationClip any = null;

            foreach (AnimationClip clip in library.Clips)
            {
                if (clip == null)
                    continue;

                any = clip;
                Play(clip);
                if (Lie().faceUp == faceUp)
                    matching.Add(clip);
            }

            StopClip();
            return matching.Count > 0 ? matching[UnityEngine.Random.Range(0, matching.Count)] : any;
        }

        // Shows the first frame of a clip at once, overriding the animator controller.
        private void Play(AnimationClip clip)
        {
            StopClip();

            _graph = PlayableGraph.Create("GetUp");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _clip = AnimationClipPlayable.Create(_graph, clip);
            AnimationPlayableOutput.Create(_graph, "GetUp", _animator).SetSourcePlayable(_clip);

            _clipLength = clip.length;
            _clipSpeed = Mathf.Max(1f, clip.length / MaxGetUpTime);
            _graph.Evaluate(0f);
        }

        private void StopClip()
        {
            if (_graph.IsValid())
                _graph.Destroy();
        }

        private void BlendUp()
        {
            _elapsed += Time.deltaTime;
            bool playing = _graph.IsValid();

            if (playing)
            {
                _clipTime = Mathf.Min(_clipTime + Time.deltaTime * _clipSpeed, _clipLength);
                _clip.SetTime(_clipTime);
                _graph.Evaluate(0f);
            }

            float t = Mathf.SmoothStep(0f, 1f, _elapsed / _blendTime);
            if (t < 1f)
            {
                foreach (var (bone, from) in _pose)
                    bone.localRotation = Quaternion.Slerp(from, bone.localRotation, t);

                Transform hips = _bodies[0].transform;
                hips.localPosition = Vector3.Lerp(_hipsStart, hips.localPosition, t);
            }

            if (playing && _clipTime >= _clipLength)
            {
                // Ease from the last frame of the clip back to the animator controller.
                for (int i = 0; i < _pose.Count; i++)
                    _pose[i] = (_pose[i].bone, _pose[i].bone.localRotation);
                _hipsStart = _bodies[0].transform.localPosition;

                StopClip();
                _elapsed = 0f;
                _blendTime = 0.25f;
                return;
            }

            if (playing || t < 1f)
                return;

            _animator.applyRootMotion = _rootMotion;
            _state = State.Animated;
            _nextKnockdown = Time.time + KnockdownCooldown;
            Recovered?.Invoke();
        }

        // Death or a reset can cut a get up short.
        private void CancelGetUp()
        {
            if (_state != State.GettingUp)
                return;

            StopClip();
            _animator.applyRootMotion = _rootMotion;
        }

        private void OnDestroy()
        {
            StopClip();
            Corpses.Remove(this);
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

                ConfigurableJoint joint = CreateJoint(part.bone, part.end, body, parent);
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

        private ConfigurableJoint CreateJoint(HumanBodyBones bone, HumanBodyBones end, Rigidbody body, Rigidbody parent)
        {
            Vector3 anchor = Vector3.zero;
            if (body.TryGetComponent(out CharacterJoint old))
            {
                anchor = old.anchor;
                DestroyImmediate(old);
            }

            Transform tip = _animator.GetBoneTransform(end);
            bool torso = bone == HumanBodyBones.Spine || bone == HumanBodyBones.Head;
            Vector3 along = torso || tip == null
                ? transform.up
                : (tip.position - body.transform.position).normalized;

            // X bends the joint (positive flexion), Y twists the bone, Z is sideways.
            bool knee = bone == HumanBodyBones.LeftLowerLeg || bone == HumanBodyBones.RightLowerLeg;
            Vector3 flexAxis = Vector3.Cross(along, knee ? -transform.forward : transform.forward).normalized;
            JointRange range = RangeFor(bone);

            if (!body.TryGetComponent(out ConfigurableJoint joint))
                joint = body.gameObject.AddComponent<ConfigurableJoint>();

            joint.connectedBody = parent;
            joint.anchor = anchor;
            joint.axis = body.transform.InverseTransformDirection(flexAxis);
            joint.secondaryAxis = body.transform.InverseTransformDirection(along);
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;

            // PhysX measures these angles the opposite way to Quaternion.AngleAxis.
            joint.lowAngularXLimit = new SoftJointLimit { limit = -range.Flexion };
            joint.highAngularXLimit = new SoftJointLimit { limit = range.Extension };
            joint.angularYLimit = new SoftJointLimit { limit = range.Twist };
            joint.angularZLimit = new SoftJointLimit { limit = range.Sideways };

            var give = new SoftJointLimitSpring { spring = LimitSpring, damper = LimitDamper };
            joint.angularXLimitSpring = give;
            joint.angularYZLimitSpring = give;

            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            return joint;
        }

        private struct JointRange
        {
            public float Extension, Flexion, Twist, Sideways;

            public JointRange(float extension, float flexion, float twist, float sideways)
            {
                Extension = extension;
                Flexion = flexion;
                Twist = twist;
                Sideways = sideways;
            }
        }

        // Degrees from the bind pose.
        private static JointRange RangeFor(HumanBodyBones bone)
        {
            switch (bone)
            {
                case HumanBodyBones.Spine: return new JointRange(20f, 45f, 20f, 20f);
                case HumanBodyBones.Head: return new JointRange(40f, 50f, 45f, 35f);
                case HumanBodyBones.LeftUpperArm:
                case HumanBodyBones.RightUpperArm: return new JointRange(60f, 120f, 70f, 100f);
                case HumanBodyBones.LeftLowerArm:
                case HumanBodyBones.RightLowerArm: return new JointRange(5f, 145f, 70f, 5f);
                case HumanBodyBones.LeftUpperLeg:
                case HumanBodyBones.RightUpperLeg: return new JointRange(20f, 120f, 30f, 45f);
                default: return new JointRange(5f, 140f, 10f, 5f); // Knees.
            }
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
