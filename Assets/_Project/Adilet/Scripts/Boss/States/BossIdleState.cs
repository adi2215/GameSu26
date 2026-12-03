namespace Adilet
{
    /// <summary>Ждёт начала боя (BossBrain.StartFight или первый удар по боссу).</summary>
    public class BossIdleState : BossState
    {
        public BossIdleState(BossBrain boss) : base(boss) { }

        public override string Name => "Idle";
    }
}
