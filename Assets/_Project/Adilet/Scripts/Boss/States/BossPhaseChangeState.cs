namespace Adilet
{
    /// <summary>
    /// Переход в следующую фазу: босс неуязвим и «трясётся» несколько секунд,
    /// затем продолжает бой с новым набором атак.
    /// </summary>
    public class BossPhaseChangeState : BossState
    {
        private float _timer;

        public BossPhaseChangeState(BossBrain boss) : base(boss) { }

        public override string Name => "PhaseChange";

        public override void Enter()
        {
            _timer = Boss.PhaseChangeDuration;
            Boss.Health.Invulnerable = true;
            Boss.AdvancePhase();
        }

        public override void Tick(float dt)
        {
            _timer -= dt;
            if (_timer <= 0f)
                Boss.ReturnToChase();
        }

        public override void Exit()
        {
            Boss.Health.Invulnerable = false;
        }
    }
}
