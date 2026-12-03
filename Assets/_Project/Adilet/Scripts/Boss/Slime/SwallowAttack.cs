using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Прыжок-проглатывание: если игрок под слизнем в момент приземления — его проглатывают,
    /// держат внутри (урон каждые 0.7 с), потом выплёвывают так, что он отлетает.
    /// Рывком в момент приземления можно увернуться, а внутри — вырываться быстрее.
    /// Урон самой атаки ставь 0: всё делает SlimeController.
    /// </summary>
    [CreateAssetMenu(menuName = "Adilet/Boss Attacks/Swallow", fileName = "Swallow")]
    public class SwallowAttack : JumpSlamAttack
    {
        [Header("Проглатывание")]
        public float captureRadius = 2.8f;
        public float holdTime = 2.4f;
        public float tickDamage = 5f;
        public float spitForce = 16f;
        public float spitUp = 9f;

        public override void OnActiveStart(BossBrain boss)
        {
            base.OnActiveStart(boss);

            var slime = boss.GetComponent<SlimeController>();
            if (slime != null)
                slime.TryCapture(captureRadius, holdTime, tickDamage, spitForce, spitUp);
        }
    }
}
