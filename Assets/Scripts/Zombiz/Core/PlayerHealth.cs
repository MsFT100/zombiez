using UnityEngine;

namespace Zombiez
{
    /// <summary>Minimal player health so AI attacks have something to hit.</summary>
    public class PlayerHealth : MonoBehaviour
    {
        [Min(1f)] public float MaxHealth = 100f;
        [Min(1f)] public float DebugDamageAmount = 10f;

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

        [ContextMenu("Test / Apply Debug Damage")]
        private void ContextApplyDebugDamage() => TakeDamage(DebugDamageAmount);

        [ContextMenu("Test / Kill Player")]
        private void ContextKillPlayer() => Kill();

        [ContextMenu("Test / Reset Health")]
        public void Kill()
        {
            if (IsDead)
                return;

            CurrentHealth = 0f;
            Debug.Log($"{name} was killed", this);
        }
    }
}
