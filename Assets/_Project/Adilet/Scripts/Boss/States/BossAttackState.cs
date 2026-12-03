using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Выполняет одну атаку: Telegraph → Active → Recovery, затем назад в Chase.
    /// Длительности делятся на attackSpeedMultiplier текущей фазы.
    /// </summary>
    public class BossAttackState : BossState
    {
        private BossAttack _attack;
        private AttackStep _step;
        private float _timer;
        private float _duration;
        private float _speed = 1f;
        private Vector3 _lungeDirection;
        private bool _endRaised;

        public BossAttackState(BossBrain boss) : base(boss) { }

        public override string Name => _attack != null ? "Attack: " + _attack.name : "Attack";

        public void Setup(BossAttack attack)
        {
            _attack = attack;
        }

        public override void Enter()
        {
            _speed = Mathf.Max(0.1f, Boss.CurrentPhase != null ? Boss.CurrentPhase.attackSpeedMultiplier : 1f);
            _endRaised = false;

            Boss.MarkAttackUsed(_attack);
            Boss.ConfigureHitbox(_attack);
            Boss.PlayAnimation(_attack.animatorTrigger);

            SetStep(AttackStep.Telegraph, _attack.telegraphTime);
            Boss.RaiseTelegraphStarted(_attack);
            _attack.OnTelegraphStart(Boss);
        }

        public override void Tick(float dt)
        {
            _timer += dt;
            float progress = _duration > 0f ? Mathf.Clamp01(_timer / _duration) : 1f;
            Boss.SetAttackStep(_attack, _step, progress);

            switch (_step)
            {
                case AttackStep.Telegraph:
                    if (_attack.trackTargetDuringTelegraph)
                        Boss.FaceTarget(_attack.telegraphTurnSpeed, dt);

                    _attack.OnTelegraphTick(Boss, progress);

                    if (progress >= 1f)
                    {
                        _lungeDirection = Boss.transform.forward;
                        SetStep(AttackStep.Active, _attack.activeTime);
                        Boss.ActivateHitbox(_attack);
                        Boss.RaiseAttackStarted(_attack);
                        _attack.OnActiveStart(Boss);
                    }
                    break;

                case AttackStep.Active:
                    if (_attack.lungeDistance > 0f && _duration > 0f)
                        Boss.Move(_lungeDirection * (_attack.lungeDistance / _duration), dt);

                    _attack.OnActiveTick(Boss, progress);

                    if (progress >= 1f)
                    {
                        Boss.DeactivateHitboxes();
                        RaiseEnd();
                        SetStep(AttackStep.Recovery, _attack.recoveryTime);
                    }
                    break;

                case AttackStep.Recovery:
                    _attack.OnRecoveryTick(Boss, progress);
                    if (progress >= 1f)
                        Boss.ReturnToChase();
                    break;
            }
        }

        public override void Exit()
        {
            // Сюда попадаем и при обычном завершении, и при прерывании (фаза, смерть, сброс)
            Boss.DeactivateHitboxes();
            RaiseEnd();
            _attack.OnEnd(Boss);
            Boss.SetAttackStep(null, AttackStep.None, 0f);
            Boss.SetAreaCenter(null);
        }

        private void SetStep(AttackStep step, float baseDuration)
        {
            _step = step;
            _timer = 0f;
            _duration = baseDuration / _speed;
            Boss.SetAttackStep(_attack, step, 0f);
        }

        private void RaiseEnd()
        {
            if (_endRaised)
                return;
            _endRaised = true;
            Boss.RaiseAttackEnded(_attack);
        }
    }
}
