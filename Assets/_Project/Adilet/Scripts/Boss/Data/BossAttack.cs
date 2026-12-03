using UnityEngine;

namespace Adilet
{
    public enum AttackShape
    {
        Circle,
        Rectangle
    }

    /// <summary>
    /// Одна атака босса, описанная данными. Новая атака = новый ассет
    /// (Create → Adilet → Boss Attack). Для особой логики — наследник
    /// с переопределёнными On...-методами.
    /// Важно: ассет общий для всех боссов, поэтому состояние атаки
    /// (таймеры, цели) в полях ассета не храним.
    /// </summary>
    [CreateAssetMenu(menuName = "Adilet/Boss Attack", fileName = "BossAttack")]
    public class BossAttack : ScriptableObject
    {
        [Header("Когда босс выбирает эту атаку")]
        [Min(0f)] public float minRange = 0f;
        [Min(0f)] public float maxRange = 4f;
        [Min(0f)] public float cooldown = 2f;
        [Tooltip("Чем больше вес, тем чаще атака выпадает среди доступных.")]
        [Min(0.01f)] public float weight = 1f;

        [Header("Тайминги (секунды)")]
        [Tooltip("Телеграф: зона видна и заполняется, игрок успевает уйти.")]
        [Min(0f)] public float telegraphTime = 0.8f;
        [Tooltip("Активная фаза: хитбокс включён.")]
        [Min(0f)] public float activeTime = 0.15f;
        [Tooltip("Восстановление: окно, чтобы наказать босса.")]
        [Min(0f)] public float recoveryTime = 0.8f;

        [Header("Урон и зона")]
        [Min(0f)] public float damage = 20f;
        public AttackShape shape = AttackShape.Circle;
        [Tooltip("Круг: радиус зоны.")]
        [Min(0.1f)] public float radius = 3f;
        [Tooltip("Прямоугольник: ширина зоны.")]
        [Min(0.1f)] public float width = 4f;
        [Tooltip("Прямоугольник: длина зоны.")]
        [Min(0.1f)] public float length = 4f;
        [Tooltip("Насколько зона сдвинута вперёд от центра босса.")]
        public float forwardOffset = 1.5f;

        [Header("Движение")]
        [Tooltip("Босс доворачивается к игроку во время телеграфа.")]
        public bool trackTargetDuringTelegraph = true;
        public float telegraphTurnSpeed = 180f;
        [Tooltip("Рывок вперёд в активной фазе (метры). 0 = без рывка.")]
        [Min(0f)] public float lungeDistance = 0f;

        [Header("Анимация (необязательно)")]
        [Tooltip("Имя триггера в Animator босса.")]
        public string animatorTrigger = "";

        /// <summary>Длина опасной зоны с учётом рывка (для телеграфа прямоугольника).</summary>
        public float TelegraphLength => length + lungeDistance;

        // ---- Точки расширения для особых атак ----

        public virtual void OnTelegraphStart(BossBrain boss) { }
        public virtual void OnTelegraphTick(BossBrain boss, float progress) { }
        public virtual void OnActiveStart(BossBrain boss) { }
        public virtual void OnActiveTick(BossBrain boss, float progress) { }
        public virtual void OnRecoveryTick(BossBrain boss, float progress) { }
        public virtual void OnEnd(BossBrain boss) { }
    }
}
