using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Прыжок-проглатывание: если игрок под слизнем в момент приземления — его проглатывают,
    /// держат внутри (урон каждые 0.7 с), потом выплёвывают так, что он отлетает.
    /// Рывком в момент приземления можно увернуться (если рывок вынес из-под тела), а внутри — вырываться быстрее.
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

        protected override void CaptureOnLanding(SlimeController slime)
        {
            slime.CaptureOnLanding(captureRadius, holdTime, tickDamage, spitForce, spitUp);
        }
    }
}
