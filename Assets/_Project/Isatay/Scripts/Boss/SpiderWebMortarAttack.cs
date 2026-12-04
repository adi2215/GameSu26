using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Паутинный навес: паук сжимает брюшко и пускает дугой несколько сгустков — в героиню и вокруг неё.
    /// Точки падения мигают кольцами, пока сгустки не вылетели (до launchAt телеграфа они следуют за героиней),
    /// главная точка — круг телеграфа атаки. Сгусток бьёт по площади и оставляет липкую сеть на полу.
    /// </summary>
    [CreateAssetMenu(menuName = "Isatay/Spider Web Mortar", fileName = "SpiderWebMortar")]
    public class SpiderWebMortarAttack : SpiderAttack
    {
        [Header("Сгустки")]
        public int globs = 3;
        [Tooltip("Насколько дальние сгустки разбросаны вокруг героини.")]
        public float scatter = 4.5f;
        [Range(0.1f, 0.9f)] public float launchAt = 0.45f;
        public float arcHeight = 6f;
        public float globDamage = 14f;

        [Header("Сеть на полу")]
        public float patchRadius = 2.4f;
        public float patchLife = 9f;
        [Range(0f, 1f)] public float patchSlow = 0.4f;

        public override void OnTelegraphStart(BossBrain boss)
        {
            var spider = boss.GetComponent<SpiderBoss>();
            if (spider == null)
                return;
            var m = spider.Mortar;
            m.launched = false;
            m.ringTimer = 0f;
            int n = Mathf.Max(1, globs);
            if (m.offsets == null || m.offsets.Length != n)
                m.offsets = new Vector3[n];
            m.offsets[0] = Vector3.zero;
            float a0 = Random.Range(0f, 360f);
            for (int i = 1; i < n; i++)
            {
                float a = (a0 + 360f * (i - 1) / Mathf.Max(1, n - 1) + Random.Range(-20f, 20f)) * Mathf.Deg2Rad;
                m.offsets[i] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * scatter * Random.Range(0.75f, 1.1f);
            }
            Track(boss, spider);
        }

        public override void OnTelegraphTick(BossBrain boss, float progress)
        {
            var spider = boss.GetComponent<SpiderBoss>();
            if (spider == null)
                return;
            var m = spider.Mortar;
            if (!m.launched)
                Track(boss, spider);

            // Мигающие кольца в точках падения
            m.ringTimer -= Time.deltaTime;
            if (m.ringTimer <= 0f)
            {
                m.ringTimer = 0.22f;
                for (int i = 1; i < m.offsets.Length; i++)
                    GlowFx.Ring(Point(spider, m, i) + Vector3.up * 0.06f, Vector3.up, radius, radius * 0.25f,
                        new Color(1f, 0.25f, 0.2f) * 1.4f, 0.22f);
            }

            if (!m.launched && progress >= launchAt)
            {
                m.launched = true;
                float speed = boss.CurrentPhase != null ? Mathf.Max(0.1f, boss.CurrentPhase.attackSpeedMultiplier) : 1f;
                float flight = (1f - progress) * telegraphTime / speed;
                Vector3 mouth = spider.MouthPosition;
                for (int i = 0; i < m.offsets.Length; i++)
                    SpiderWebGlob.Launch(mouth, Point(spider, m, i), flight + i * 0.05f, arcHeight, radius, globDamage,
                        patchRadius, patchLife, patchSlow, spider.WebMaterial, boss.TargetPlayer, boss.gameObject);
                spider.OnWebLaunch();
            }
        }

        private void Track(BossBrain boss, SpiderBoss spider)
        {
            var m = spider.Mortar;
            Vector3 anchor = boss.Target != null ? boss.Target.position : boss.transform.position + boss.transform.forward * 8f;
            anchor.y = spider.FloorY;
            m.anchor = anchor;
            boss.AttackTarget = Point(spider, m, 0);
            boss.SetAreaCenter(boss.AttackTarget);
        }

        private static Vector3 Point(SpiderBoss spider, SpiderBoss.MortarData m, int i)
        {
            Vector3 p = m.anchor + m.offsets[i];
            if (spider.HasWalls)
            {
                Vector3 d = p - spider.ArenaCenter;
                d.y = 0f;
                float max = spider.WallRadius - 2f;
                if (d.magnitude > max)
                    p = spider.ArenaCenter + d.normalized * max;
            }
            p.y = spider.FloorY;
            return p;
        }
    }
}
