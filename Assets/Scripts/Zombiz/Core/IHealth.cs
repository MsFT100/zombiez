using System;

namespace Zombiez
{
    /// <summary>Health shared by the player and zombies.</summary>
    public interface IHealth
    {
        float MaxHealth { get; }
        float CurrentHealth { get; }
        bool IsDead { get; }

        event Action<DamageInfo> Damaged;
        event Action Died;
        event Action Revived;

        void TakeDamage(DamageInfo damage);
    }
}
