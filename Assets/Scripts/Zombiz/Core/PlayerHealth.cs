using UnityEngine;

namespace Zombiez
{
    /// <summary>Minimal player health so AI attacks have something to hit.</summary>
    public class PlayerHealth : MonoBehaviour
    {
        [Min(1f)] public float MaxHealth = 100f;

        public float CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth <= 0f;

        private void Awake() => CurrentHealth = MaxHealth;

        public void TakeDamage(float amount)
        {
            if (amount <= 0f || IsDead)
                return;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            Debug.Log($"{name} took {amount} damage, {CurrentHealth} health left", this);
        }
    }
}
