using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Прыжок на героиню: зона приземления следит за ней первую часть телеграфа,
    /// потом паук поджимает лапы и летит по дуге (как прыжок слизня Адилета).
    /// </summary>
    [CreateAssetMenu(menuName = "Isatay/Spider Leap", fileName = "SpiderLeap")]
    public class SpiderLeapAttack : SpiderAttack
    {
        [Header("Прыжок")]
        [Range(0f, 1f)] public float trackPortion = 0.45f;
        [Range(0f, 1f)] public float jumpStart = 0.6f;
        public float jumpHeight = 7f;
        public float maxJumpDistance = 16f;

        public override void OnTelegraphStart(BossBrain boss)
        {
            boss.AttackOrigin = boss.transform.position;
            UpdateLanding(boss);
        }

        public override void OnTelegraphTick(BossBrain boss, float progress)
        {
            if (progress < trackPortion)
                UpdateLanding(boss);
            if (progress < jumpStart)
                return;

            if (!boss.IsFlying)
            {
                boss.BeginFlight();
                boss.AttackOrigin = boss.transform.position;
                var spider = boss.GetComponent<SpiderBoss>();
                if (spider != null)
                    spider.OnLeapStart();
            }

            float t = Mathf.InverseLerp(jumpStart, 1f, progress);
            Vector3 position = Vector3.Lerp(boss.AttackOrigin, boss.AttackTarget, t);
            position.y = Mathf.Lerp(boss.AttackOrigin.y, boss.AttackTarget.y, t) + Mathf.Sin(t * Mathf.PI) * jumpHeight;
            boss.SetFlightPosition(position);
        }

        public override void OnActiveStart(BossBrain boss)
        {
            if (boss.IsFlying)
            {
                boss.SetFlightPosition(boss.AttackTarget);
                boss.EndFlight();
            }
            base.OnActiveStart(boss);
        }

        public override void OnEnd(BossBrain boss)
        {
            boss.EndFlight();
        }

        private void UpdateLanding(BossBrain boss)
        {
            if (boss.Target == null || boss.IsFlying)
                return;
            Vector3 toTarget = boss.Target.position - boss.transform.position;
            toTarget.y = 0f;
            toTarget = Vector3.ClampMagnitude(toTarget, maxJumpDistance);
            Vector3 landing = boss.transform.position + toTarget;
            boss.AttackTarget = landing;
            boss.SetAreaCenter(landing);
        }
    }
}
