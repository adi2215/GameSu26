using System;

namespace Adilet
{
    /// <summary>
    /// Базовое состояние босса. Обычный C#-класс (не MonoBehaviour):
    /// всё нужное берёт у BossBrain, который служит общим контекстом.
    /// </summary>
    public abstract class BossState
    {
        protected readonly BossBrain Boss;

        protected BossState(BossBrain boss)
        {
            Boss = boss;
        }

        public abstract string Name { get; }

        public virtual void Enter() { }
        public virtual void Tick(float dt) { }
        public virtual void Exit() { }
    }

    /// <summary>Минимальная стейт-машина: одно текущее состояние.</summary>
    public class BossStateMachine
    {
        public BossState Current { get; private set; }

        public event Action<BossState> Changed;

        public void ChangeState(BossState next)
        {
            Current?.Exit();
            Current = next;
            Current?.Enter();
            Changed?.Invoke(Current);
        }

        public void Tick(float dt) => Current?.Tick(dt);
    }
}
