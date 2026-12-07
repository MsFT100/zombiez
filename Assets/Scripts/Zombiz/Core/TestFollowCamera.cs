using UnityEngine;

namespace Zombiez
{
    /// <summary>Keeps the camera at its starting offset from the target.</summary>
    public class TestFollowCamera : MonoBehaviour
    {
        public Transform Target;

        private Vector3 _offset;

        private void Start()
        {
            if (Target != null)
                _offset = transform.position - Target.position;
        }

        private void LateUpdate()
        {
            if (Target != null)
                transform.position = Target.position + _offset;
        }
    }
}
