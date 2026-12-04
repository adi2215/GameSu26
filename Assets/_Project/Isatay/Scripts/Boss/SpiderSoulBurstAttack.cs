using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>Брюшко-инкубатор выбрасывает кольцо светящихся сгустков (души бьются о стенки).</summary>
    [CreateAssetMenu(menuName = "Isatay/Spider Soul Burst", fileName = "SpiderSoulBurst")]
    public class SpiderSoulBurstAttack : SpiderAttack
    {
        [Header("Кольцо")]
        public int count = 16;
        public int rings = 2;
        public float ringDelayAngle = 11.25f;
        public float speed = 9f;
        public float projectileDamage = 10f;
        public float size = 0.6f;
        public float lifetime = 3.2f;

        public override void OnActiveStart(BossBrain boss)
        {
            base.OnActiveStart(boss);
            var spider = boss.GetComponent<SpiderBoss>();
            Vector3 center = spider != null ? spider.AbdomenCenter : boss.transform.position;
            center.y = boss.transform.position.y + 1.2f;
            for (int r = 0; r < rings; r++)
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = i * 360f / count + r * ringDelayAngle;
                    Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    Projectile.Spawn(center + dir * 3.2f, dir * speed * (1f - r * 0.3f), boss.gameObject, Team.Enemy,
                        projectileDamage, size * 0.5f, lifetime, spider != null ? spider.SoulBoltMaterial : null, null,
                        new Color(0.5f, 0.95f, 1f), Vector3.one * size, VfxMeshes.Sphere, false);
                }
            }
        }
    }
}
