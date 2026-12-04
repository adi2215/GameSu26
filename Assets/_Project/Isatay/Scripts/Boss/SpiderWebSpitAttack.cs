using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>Плевок паутиной веером. Урон — сами сгустки (damage атаки = 0).</summary>
    [CreateAssetMenu(menuName = "Isatay/Spider Web Spit", fileName = "SpiderWebSpit")]
    public class SpiderWebSpitAttack : SpiderAttack
    {
        [Header("Сгустки")]
        public int count = 5;
        public float spreadAngle = 46f;
        public float speed = 15f;
        public float projectileDamage = 12f;
        public float size = 0.7f;
        public float lifetime = 2.6f;
        public int volleys = 1;

        public override void OnActiveStart(BossBrain boss)
        {
            base.OnActiveStart(boss);
            var spider = boss.GetComponent<SpiderBoss>();
            Vector3 forward = boss.transform.forward;
            Vector3 origin = spider != null ? spider.MouthPosition : boss.transform.position + forward * 3f + Vector3.up * 1.4f;
            origin.y = boss.transform.position.y + 1.3f;
            for (int v = 0; v < volleys; v++)
            {
                float shift = volleys > 1 ? (v - (volleys - 1) * 0.5f) * (spreadAngle / count) * 0.5f : 0f;
                for (int i = 0; i < count; i++)
                {
                    float angle = count > 1 ? Mathf.Lerp(-spreadAngle * 0.5f, spreadAngle * 0.5f, i / (float)(count - 1)) : 0f;
                    Vector3 dir = Quaternion.Euler(0f, angle + shift, 0f) * forward;
                    Projectile.Spawn(origin + dir * (v * 0.8f), dir * speed * (1f - v * 0.15f), boss.gameObject, Team.Enemy,
                        projectileDamage, size * 0.5f, lifetime, spider != null ? spider.WebMaterial : null, null,
                        new Color(0.85f, 0.9f, 0.95f), Vector3.one * size, VfxMeshes.Sphere, true);
                }
            }
        }
    }
}
