namespace Adilet
{
    /// <summary>
    /// Идёт к игроку и выбирает атаку, как только какая-то подходит
    /// по дистанции и не на кулдауне.
    /// </summary>
    public class BossChaseState : BossState
    {
        private float _thinkTimer;

        public BossChaseState(BossBrain boss) : base(boss) { }

        public override string Name => "Chase";

        public override void Enter()
        {
            _thinkTimer = Boss.MinTimeBetweenAttacks;
        }

        public override void Tick(float dt)
        {
            if (!Boss.TargetAlive)
                return;

            _thinkTimer -= dt;
            if (_thinkTimer <= 0f && Boss.TryPickAttack(out var attack))
            {
                Boss.BeginAttack(attack);
                return;
            }

            Boss.FaceTarget(Boss.TurnSpeed, dt);
            Boss.MoveTowardsTarget(dt);
        }
    }
}
