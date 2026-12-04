using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Ловчая нить: красная полоса телеграфа следит за героиней и замирает, затем из пасти летит нить.
    /// Попадание — кокон (обездвижена rootTime секунд) и рывок к пауку. Рывком нить можно проскочить.
    /// Телеграф — прямоугольник атаки (damage атаки = 0: бьёт сама нить).
    /// </summary>
    [CreateAssetMenu(menuName = "Isatay/Spider Web Snare", fileName = "SpiderWebSnare")]
    public class SpiderWebSnareAttack : SpiderAttack
    {
        [Header("Нить")]
        public float strandSpeed = 34f;
        public float strandRange = 24f;
        public float hitRadius = 0.85f;
        public float strandDamage = 6f;
        public float rootTime = 1.4f;
        public float pull = 9f;

        public override void OnActiveStart(BossBrain boss)
        {
            base.OnActiveStart(boss);
            var spider = boss.GetComponent<SpiderBoss>();
            if (spider == null)
                return;
            SpiderWebStrand.Shoot(spider, boss.transform.forward, strandSpeed, strandRange, hitRadius, strandDamage,
                rootTime, pull, spider.ThreadMaterial, spider.WebMaterial, boss.TargetPlayer);
        }
    }
}
