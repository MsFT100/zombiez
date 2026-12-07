using UnityEngine;

namespace Zombiez
{
    /// <summary>One instance of damage, with enough about the hit for the body to react to it.</summary>
    public struct DamageInfo
    {
        public float Amount;
        public bool HasHit;
        public Vector3 Point;
        public Vector3 Direction;
        public float Impulse;

        public DamageInfo(float amount)
        {
            this = default;
            Amount = amount;
        }

        public DamageInfo(float amount, Vector3 point, Vector3 direction, float impulse)
        {
            Amount = amount;
            HasHit = true;
            Point = point;
            Direction = direction.normalized;
            Impulse = impulse;
        }
    }
}
