using System;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Здоровье. Один и тот же компонент для игрока и для босса.
    /// Сам ничего не решает: только считает HP и рассылает события.
    /// </summary>
    [DisallowMultipleComponent]
    public class Health : MonoBehaviour, IDamageable
    {
        [SerializeField, Min(1f)] private float maxHealth = 100f;
        [SerializeField] private Team team = Team.Neutral;

        [Tooltip("Если включено, урон не проходит (фаза босса, рывок, отладка).")]
        [SerializeField] private bool invulnerable;

        public event Action<DamageInfo> Damaged;          // после применения урона
        public event Action<float, float> HealthChanged;  // (текущее, максимум)
        public event Action Died;

        public Team Team => team;
        public float Max => maxHealth;
        public float Current { get; private set; }
        public float Normalized => Current / maxHealth;
        public bool IsAlive => Current > 0f;

        public bool Invulnerable
        {
            get => invulnerable;
            set => invulnerable = value;
        }

        private void Awake()
        {
            Current = maxHealth;
        }

        public void TakeDamage(in DamageInfo info)
        {
            if (!IsAlive || invulnerable || info.Amount <= 0f)
                return;

            Current = Mathf.Max(0f, Current - info.Amount);

            Damaged?.Invoke(info);
            HealthChanged?.Invoke(Current, maxHealth);

            if (Current <= 0f)
                Died?.Invoke();
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f)
                return;

            Current = Mathf.Min(maxHealth, Current + amount);
            HealthChanged?.Invoke(Current, maxHealth);
        }

        /// <summary>Увеличить максимум здоровья (прокачка). healToFull — сразу вылечить полностью.</summary>
        public void AddMax(float amount, bool healToFull)
        {
            maxHealth = Mathf.Max(1f, maxHealth + amount);
            Current = healToFull ? maxHealth : Mathf.Min(maxHealth, Current + Mathf.Max(0f, amount));
            HealthChanged?.Invoke(Current, maxHealth);
        }

        /// <summary>Полное восстановление (для сброса арены).</summary>
        public void ResetHealth()
        {
            Current = maxHealth;
            HealthChanged?.Invoke(Current, maxHealth);
        }

        // --- Отладка: правый клик по компоненту в Inspector во время Play ---

        [ContextMenu("Debug/Take 10 Damage")]
        private void DebugDamage10() =>
            TakeDamage(new DamageInfo(10f, null, Team.Neutral, transform.position, Vector3.zero));

        [ContextMenu("Debug/Kill")]
        private void DebugKill() =>
            TakeDamage(new DamageInfo(Current, null, Team.Neutral, transform.position, Vector3.zero));

        [ContextMenu("Debug/Reset Health")]
        private void DebugReset() => ResetHealth();
    }
}
