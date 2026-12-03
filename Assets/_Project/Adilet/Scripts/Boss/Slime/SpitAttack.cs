using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Плевок веером желейных сгустков. Телеграф — прямоугольник вперёд (просто «опасно спереди»),
    /// урон наносят сами снаряды, поэтому damage атаки ставь 0.
    /// </summary>
    [CreateAssetMenu(menuName = "Adilet/Boss Attacks/Spit", fileName = "Spit")]
    public class SpitAttack : BossAttack
    {
        [Header("Плевки")]
        public int count = 5;
        public float spreadAngle = 50f;
        public float projectileSpeed = 13f;
        public float projectileDamage = 12f;
        public float projectileSize = 0.8f;
        public float projectileLifetime = 3f;
        public float spawnHeight = 1.2f;

        public override void OnActiveStart(BossBrain boss)
        {
            var slime = boss.GetComponent<SlimeController>();
            Material material = slime != null ? slime.BlobMaterial : null;
            Mesh mesh = slime != null ? slime.BlobMesh : null;
            Color color = slime != null ? slime.SlimeColor : Color.cyan;

            Vector3 forward = boss.transform.forward;
            Vector3 origin = boss.transform.position + Vector3.up * spawnHeight + forward * 2.5f;

            for (int i = 0; i < count; i++)
            {
                float angle = count > 1 ? Mathf.Lerp(-spreadAngle * 0.5f, spreadAngle * 0.5f, i / (float)(count - 1)) : 0f;
                Vector3 direction = Quaternion.Euler(0f, angle, 0f) * forward;
                Projectile.Spawn(origin, direction * projectileSpeed, boss.gameObject, Team.Enemy, projectileDamage,
                    projectileSize * 0.5f, projectileLifetime, material, null, color,
                    Vector3.one * projectileSize, mesh, true);
            }

            if (slime != null)
                slime.OnSpit();
        }
    }
}
