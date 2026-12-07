using System;
using UnityEngine;

namespace Zombiez.AI
{
    public class AIHealth : MonoBehaviour, IHealth
    {
        [Min(1f)] public float MaxHealth = 100f;

        public float CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth <= 0f;
        float IHealth.MaxHealth => MaxHealth;

        public event Action<DamageInfo> Damaged;
        public event Action Died;
        public event Action Revived;

        private void Awake() => CurrentHealth = MaxHealth;

        public void RestoreFull()
        {
            bool wasDead = IsDead;
            CurrentHealth = MaxHealth;

            if (wasDead)
                Revived?.Invoke();
        }

        public void TakeDamage(float amount) => TakeDamage(new DamageInfo(amount));

        public void TakeDamage(DamageInfo damage)
        {
            if (damage.Amount <= 0f || IsDead)
                return;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - damage.Amount);
            Damaged?.Invoke(damage);

            if (IsDead)
                Died?.Invoke();
        }

        [ContextMenu("Kill")]
        private void Kill() => TakeDamage(CurrentHealth);
    }
}
