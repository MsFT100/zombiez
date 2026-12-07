using System;
using UnityEngine;

namespace Zombiez
{
    /// <summary>Minimal player health so AI attacks have something to hit.</summary>
    public class PlayerHealth : MonoBehaviour, IHealth
    {
        [Min(1f)] public float MaxHealth = 100f;
        [Min(1f)] public float DebugDamageAmount = 10f;

        public float CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth <= 0f;
        float IHealth.MaxHealth => MaxHealth;

        public event Action<DamageInfo> Damaged;
        public event Action Died;
        public event Action Revived;

        private void Awake() => CurrentHealth = MaxHealth;

        public void TakeDamage(float amount) => TakeDamage(new DamageInfo(amount));

        public void TakeDamage(DamageInfo damage)
        {
            if (damage.Amount <= 0f || IsDead)
                return;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - damage.Amount);
            Debug.Log($"{name} took {damage.Amount} damage, {CurrentHealth} health left", this);
            Damaged?.Invoke(damage);

            if (IsDead)
                Died?.Invoke();
        }

        [ContextMenu("Test / Apply Debug Damage")]
        private void ContextApplyDebugDamage() => TakeDamage(DebugDamageAmount);

        [ContextMenu("Test / Reset Health")]
        public void ResetHealth()
        {
            bool wasDead = IsDead;
            CurrentHealth = MaxHealth;

            if (wasDead)
                Revived?.Invoke();
        }

        [ContextMenu("Test / Kill Player")]
        public void Kill() => TakeDamage(CurrentHealth);
    }
}
