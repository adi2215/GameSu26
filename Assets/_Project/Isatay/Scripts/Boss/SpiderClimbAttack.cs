using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Паук запрыгивает на стену логова, ползёт по ней к героине (ноги ступают по стене — SpiderLegs
    /// работает в плоскости корня), плюётся паутиной сверху и обрушивается с прыжка в зону под героиней.
    /// Весь подъём — телеграф: круг приземления следит за героиней и замирает перед прыжком.
    /// Геометрию стены (центр, радиус, проход ворот) знает SpiderBoss. Нет стены — обычный прыжок.
    /// </summary>
    [CreateAssetMenu(menuName = "Isatay/Spider Wall Climb", fileName = "SpiderWallClimb")]
    public class SpiderClimbAttack : SpiderAttack
    {
        [Header("Тайминг (доли телеграфа)")]
        [Range(0f, 1f)] public float jumpEnd = 0.14f;
        [Range(0f, 1f)] public float crawlEnd = 0.74f;
        [Range(0f, 1f)] public float pounceStart = 0.8f;

        [Header("Стена")]
        public float clingHeight = 4.5f;
        public float climbHeight = 7f;
        [Tooltip("Скорость ползания по стене, м/с.")]
        public float crawlSpeed = 7f;

        [Header("Плевки со стены")]
        public float[] spitAt = { 0.38f, 0.58f };
        public int spitCount = 3;
        public float spitSpread = 22f;
        public float spitSpeed = 15f;
        public float spitDamage = 10f;

        public override void OnTelegraphStart(BossBrain boss)
        {
            var spider = boss.GetComponent<SpiderBoss>();
            if (spider == null || !spider.HasWalls)
                return;
            var c = spider.Climb;
            c.start = boss.transform.position;
            c.startRotation = boss.transform.rotation;
            c.u = spider.WallAngleOf(boss.transform.position);
            c.height = clingHeight;
            c.moveSign = 0f;
            c.lastProgress = 0f;
            c.onWall = false;
            boss.BeginFlight();
            UpdateLanding(boss, spider);
        }

        public override void OnTelegraphTick(BossBrain boss, float progress)
        {
            var spider = boss.GetComponent<SpiderBoss>();
            if (spider == null || !spider.HasWalls || !boss.IsFlying)
                return;
            var c = spider.Climb;
            float dt = Time.deltaTime;

            if (progress < jumpEnd)
            {
                // Прыжок на стену
                float t = progress / jumpEnd;
                Vector3 wall = spider.WallPoint(c.u, c.height);
                Vector3 pos = Vector3.Lerp(c.start, wall, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 3f);
                boss.SetFlightPosition(pos);
                boss.transform.rotation = Quaternion.Slerp(c.startRotation, spider.WallRotation(c.u, 0f), t * t);
                UpdateLanding(boss, spider);
            }
            else if (progress < crawlEnd)
            {
                if (!c.onWall)
                    spider.OnWallLanded();
                // Ползёт по стене к героине, то выше, то ниже
                float target = boss.Target != null ? spider.WallAngleOf(boss.Target.position) : c.u;
                float degPerSec = crawlSpeed / Mathf.Max(1f, spider.WallRadius) * Mathf.Rad2Deg;
                float before = c.u;
                c.u = Mathf.MoveTowards(c.u, target, degPerSec * dt);
                c.moveSign = Mathf.Lerp(c.moveSign, Mathf.Sign(c.u - before) * (Mathf.Abs(c.u - before) > 0.0001f ? 1f : 0f), dt * 4f);
                float k = Mathf.InverseLerp(jumpEnd, crawlEnd, progress);
                c.height = Mathf.Lerp(clingHeight, climbHeight, Mathf.Sin(k * Mathf.PI * 1.5f) * 0.5f + 0.5f);
                boss.SetFlightPosition(spider.WallPoint(c.u, c.height));
                boss.transform.rotation = Quaternion.Slerp(boss.transform.rotation, spider.WallRotation(c.u, c.moveSign), dt * 6f);
                c.wallPosition = boss.transform.position;
                c.wallRotation = boss.transform.rotation;
                UpdateLanding(boss, spider);

                foreach (float at in spitAt)
                    if (c.lastProgress < at && progress >= at && boss.Target != null)
                        spider.SpitAt(boss.Target.position, spitCount, spitSpread, spitSpeed, spitDamage);
            }
            else if (progress < pounceStart)
            {
                // Замер, подобрался — круг приземления больше не двигается
                if (!c.onWall)
                    spider.OnWallLanded();
                c.wallPosition = boss.transform.position;
                c.wallRotation = boss.transform.rotation;
            }
            else
            {
                // Прыжок со стены вниз
                if (c.onWall)
                {
                    c.onWall = false;
                    spider.OnWallLeft();
                }
                float t = Mathf.InverseLerp(pounceStart, 1f, progress);
                Vector3 pos = Vector3.Lerp(c.wallPosition, boss.AttackTarget, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 2.5f);
                boss.SetFlightPosition(pos);
                Vector3 toLanding = boss.AttackTarget - c.wallPosition;
                toLanding.y = 0f;
                Quaternion upright = toLanding.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toLanding) : Quaternion.identity;
                boss.transform.rotation = Quaternion.Slerp(c.wallRotation, upright, Mathf.Clamp01(t * 1.6f));
            }
            c.lastProgress = progress;
        }

        public override void OnActiveStart(BossBrain boss)
        {
            var spider = boss.GetComponent<SpiderBoss>();
            if (boss.IsFlying)
            {
                boss.SetFlightPosition(boss.AttackTarget);
                Vector3 f = boss.transform.forward;
                f.y = 0f;
                boss.transform.rotation = f.sqrMagnitude > 0.01f ? Quaternion.LookRotation(f) : Quaternion.identity;
                boss.EndFlight();
            }
            if (spider != null)
                spider.Climb.onWall = false;
            base.OnActiveStart(boss);
        }

        public override void OnEnd(BossBrain boss)
        {
            var spider = boss.GetComponent<SpiderBoss>();
            if (boss.IsFlying)
            {
                // Прервали посреди подъёма (смена фазы, сброс) — срывается со стены и падает внутрь арены
                Vector3 pos = boss.transform.position;
                if (spider != null && spider.HasWalls)
                    pos = spider.WallPoint(spider.WallAngleOf(pos), Mathf.Max(0f, pos.y - spider.FloorY), 3.5f);
                Vector3 f = boss.transform.forward;
                f.y = 0f;
                if (f.sqrMagnitude < 0.01f && spider != null)
                    f = spider.ArenaCenter - pos;
                f.y = 0f;
                boss.SetFlightPosition(pos);
                boss.transform.rotation = f.sqrMagnitude > 0.01f ? Quaternion.LookRotation(f) : Quaternion.identity;
                boss.EndFlight();
            }
            if (spider != null)
            {
                spider.Climb.onWall = false;
                spider.OnWallLeft();
            }
        }

        private static void UpdateLanding(BossBrain boss, SpiderBoss spider)
        {
            if (boss.Target == null)
                return;
            Vector3 landing = boss.Target.position;
            Vector3 c = spider.ArenaCenter;
            Vector3 d = landing - c;
            d.y = 0f;
            d = Vector3.ClampMagnitude(d, Mathf.Max(0f, spider.WallRadius - 5f));
            landing = new Vector3(c.x + d.x, spider.FloorY, c.z + d.z);
            boss.AttackTarget = landing;
            boss.SetAreaCenter(landing);
        }
    }
}
