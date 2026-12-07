using UnityEngine;

namespace Zombiez.AI
{
    /// <summary>Sits beside the Animator and hands its root motion to AIAnimator.</summary>
    [RequireComponent(typeof(Animator))]
    public class AIRootMotion : MonoBehaviour
    {
        public AIAnimator Owner;

        private Animator _animator;

        private void Awake() => _animator = GetComponent<Animator>();

        private void OnAnimatorMove()
        {
            if (Owner != null)
                Owner.ApplyRootMotion(_animator.deltaPosition, _animator.deltaRotation);
        }
    }
}
