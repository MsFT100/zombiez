using System;
using UnityEngine;

namespace Zombiez.AI
{
    public class AIHealth : MonoBehaviour
    {
        [Min(1f)] public float MaxHealth = 100f;

        public float CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth <= 0f;

        public event Action Died;

        private void Awake() => RestoreFull();

        public void RestoreFull() => CurrentHealth = MaxHealth;

        public void TakeDamage(float amount)
        {
            if (amount <= 0f || IsDead)
                return;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);

            if (IsDead)
                Died?.Invoke();
        }

        [ContextMenu("Kill")]
        private void Kill() => TakeDamage(CurrentHealth);
    }
}
