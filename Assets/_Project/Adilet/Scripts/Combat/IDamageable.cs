namespace Adilet
{
    /// <summary>
    /// Всё, что может получать урон: игрок, босс, разрушаемые объекты.
    /// Атакующие знают только этот интерфейс, а не конкретные классы.
    /// </summary>
    public interface IDamageable
    {
        Team Team { get; }
        bool IsAlive { get; }
        void TakeDamage(in DamageInfo info);
    }
}
