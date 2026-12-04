using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Босс, у которого есть полоса здоровья в HUD (GameplayHud): BossBrain (Слизень), AngelBoss (прото-ангел) и т.п.
    /// </summary>
    public interface IBossBar
    {
        Health Health { get; }
        bool FightStarted { get; }
        bool IsDead { get; }
        int PhaseCount { get; }
        int PhaseIndex { get; }
        /// <summary>Порог здоровья (0..1), с которого начинается фаза index.</summary>
        float GetPhaseThreshold(int index);
        /// <summary>Имя над полосой; null — имя из настроек HUD.</summary>
        string BarTitle { get; }
        // ReSharper disable once InconsistentNaming
        GameObject gameObject { get; }
    }
}
