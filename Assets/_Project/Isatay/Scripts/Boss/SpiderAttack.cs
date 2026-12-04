using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>Какую позу принимает паук во время атаки (рисует SpiderBoss).</summary>
    public enum SpiderPose
    {
        Stab,     // передние лапы взмывают и вонзаются вперёд
        Slam,     // встаёт на дыбы и обрушивает две пары лап
        Spit,     // приседает, брюшко сжимается — плевок паутиной
        Leap,     // прыжок на героиню
        Burst,    // брюшко-инкубатор вспыхивает и выбрасывает кольцо сгустков
        Climb     // запрыгивает на стену, ползёт по ней и обрушивается сверху
    }

    /// <summary>
    /// Атака паука: обычная BossAttack Адилета (телеграф → удар → восстановление) + поза.
    /// Ближние удары (Stab, Slam) — этот класс как есть, урон наносит хитбокс босса.
    /// </summary>
    [CreateAssetMenu(menuName = "Isatay/Spider Attack", fileName = "SpiderAttack")]
    public class SpiderAttack : BossAttack
    {
        [Header("Паук")]
        public SpiderPose pose = SpiderPose.Stab;

        public override void OnActiveStart(BossBrain boss)
        {
            var spider = boss.GetComponent<SpiderBoss>();
            if (spider != null)
                spider.OnStrike(this);
        }
    }
}
