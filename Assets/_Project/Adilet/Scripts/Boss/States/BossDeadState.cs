namespace Adilet
{
    /// <summary>Босс побеждён: всё выключено, отправлено событие Defeated.</summary>
    public class BossDeadState : BossState
    {
        public BossDeadState(BossBrain boss) : base(boss) { }

        public override string Name => "Dead";

        public override void Enter()
        {
            Boss.HandleDeath();
        }
    }
}
