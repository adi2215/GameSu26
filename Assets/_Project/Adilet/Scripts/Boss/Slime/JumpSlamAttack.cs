using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Прыжок на игрока: зона приземления следит за игроком первую часть телеграфа,
    /// потом фиксируется; босс взлетает по дуге и бьёт в момент приземления.
    /// Форма атаки должна быть Circle, forwardOffset = 0.
    /// </summary>
    [CreateAssetMenu(menuName = "Adilet/Boss Attacks/Jump Slam", fileName = "JumpSlam")]
    public class JumpSlamAttack : BossAttack
    {
        [Header("Прыжок")]
        [Tooltip("Доля телеграфа, пока зона приземления следует за игроком.")]
        [Range(0f, 1f)] public float trackPortion = 0.5f;
        [Tooltip("Доля телеграфа, с которой начинается полёт.")]
        [Range(0f, 1f)] public float jumpStart = 0.55f;
        public float jumpHeight = 9f;
        public float maxJumpDistance = 18f;

        [Header("Приземлился на игрока — проглатывает (слизень)")]
        [Tooltip("Игрок под телом в момент приземления (или прижат телом сразу после) — слизень сразу его проглатывает.")]
        public bool swallowOnLanding = true;
        [Tooltip("Радиус проглатывания; не меньше самого тела слизня.")]
        public float landingCaptureRadius = 3.2f;
        public float landingHoldTime = 2f;
        public float landingTickDamage = 5f;
        public float landingSpitForce = 16f;
        public float landingSpitUp = 9f;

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
                var slime = boss.GetComponent<SlimeController>();
                if (slime != null)
                    slime.OnJump();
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

            var slime = boss.GetComponent<SlimeController>();
            if (slime != null)
            {
                slime.OnLanded(1.2f);
                CaptureOnLanding(slime);
            }
        }

        /// <summary>Проглотить игрока, если слизень приземлился на него (в SwallowAttack — со своими настройками).</summary>
        protected virtual void CaptureOnLanding(SlimeController slime)
        {
            if (swallowOnLanding)
                slime.CaptureOnLanding(landingCaptureRadius, landingHoldTime, landingTickDamage, landingSpitForce, landingSpitUp);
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
