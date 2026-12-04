using System.Reflection;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Дополняет управление аниматором Велы (AC_Vela), которое ведёт Adilet.TestPlayer
    /// (Speed / Grounded / Jump / Shoot / Attack / Dash / Hit / Dead): даёт аниматору то, чего TestPlayer не передаёт.
    ///   • Swing — в какую сторону идёт удар (как дуга-след TestPlayer): &lt;0 справа налево (Attack_A), &gt;0 слева направо (Attack_B);
    ///   • Super — фаза ульты VelaSuperLaser: 0 нет, 1 заряд (Super_Charge), 2 луч (Super_Fire);
    ///   • вес слоя «Aim» — после выстрела Вела держит пушку на плече двумя руками, потом опускает к бедру.
    /// Код Адилета не меняем: закрытые поля читаем через отражение, только чтение.
    /// Висит на объекте с Animator (корень Vela.prefab); TestPlayer и VelaSuperLaser ищет в родителях.
    /// </summary>
    [DefaultExecutionOrder(100)]   // после TestPlayer: он в своём Update выставляет триггеры и меняет сторону удара
    [RequireComponent(typeof(Animator))]
    public class VelaActionAnimator : MonoBehaviour
    {
        [Tooltip("Сколько секунд после выстрела пушка остаётся на плече.")]
        [SerializeField] private float aimHold = 0.9f;
        [SerializeField] private float aimInTime = 0.08f;
        [SerializeField] private float aimOutTime = 0.3f;

        private static readonly int SwingId = Animator.StringToHash("Swing");
        private static readonly int SuperId = Animator.StringToHash("Super");
        private static readonly int AttackId = Animator.StringToHash("Attack");
        private static readonly int DashId = Animator.StringToHash("Dash");
        private static readonly int HitId = Animator.StringToHash("Hit");
        private static readonly int ShootId = Animator.StringToHash("Shoot");
        private static readonly int LocomotionTag = Animator.StringToHash("Loco");

        private static FieldInfo _swingField, _phaseField;

        private Animator _animator;
        private TestPlayer _player;
        private VelaSuperLaser _laser;
        private int _aimLayer = -1;
        private bool _hasSwing, _hasSuper;
        private float _aimTimer, _aimWeight;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _player = GetComponentInParent<TestPlayer>();
            _laser = GetComponentInParent<VelaSuperLaser>();
            if (_swingField == null)
            {
                const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
                _swingField = typeof(TestPlayer).GetField("_swingSign", f);
                _phaseField = typeof(VelaSuperLaser).GetField("_phase", f);
            }
        }

        private void Start()
        {
            if (_animator.runtimeAnimatorController == null)
                return;
            _aimLayer = _animator.GetLayerIndex("Aim");
            foreach (var p in _animator.parameters)
            {
                if (p.nameHash == SwingId) _hasSwing = true;
                else if (p.nameHash == SuperId) _hasSuper = true;
            }
        }

        private void OnEnable()
        {
            if (_player == null)
                _player = GetComponentInParent<TestPlayer>();
            if (_player != null)
                _player.Shot += OnShot;
        }

        private void OnDisable()
        {
            if (_player != null)
                _player.Shot -= OnShot;
        }

        private void OnShot() => _aimTimer = aimHold;

        private void Update()
        {
            if (_animator.runtimeAnimatorController == null)
                return;
            float dt = Time.deltaTime;

            if (_hasSwing && _player != null && _swingField != null)
                _animator.SetFloat(SwingId, (float)_swingField.GetValue(_player));

            int super = 0;
            if (_laser != null && _phaseField != null)
            {
                // enum Phase { Ready, Charging, Firing, Cooldown }
                int phase = (int)_phaseField.GetValue(_laser);
                super = phase is 1 or 2 ? phase : 0;
            }
            if (_hasSuper)
                _animator.SetInteger(SuperId, super);

            bool dead = _player != null && _player.IsDead;
            if (dead)
            {
                // Триггеры, выставленные во время смерти, не должны сыграть после воскрешения
                _animator.ResetTrigger(AttackId);
                _animator.ResetTrigger(DashId);
                _animator.ResetTrigger(HitId);
                _animator.ResetTrigger(ShootId);
            }

            // Прицел: только поверх бега/прыжка (у ударов, рывка, урона и ульты своя поза рук)
            _aimTimer -= dt;
            if (_aimLayer >= 0)
            {
                bool free = !dead && super == 0 && _animator.GetCurrentAnimatorStateInfo(0).tagHash == LocomotionTag
                            && !_animator.IsInTransition(0);
                float target = free && _aimTimer > 0f ? 1f : 0f;
                float time = target > _aimWeight ? aimInTime : aimOutTime;
                // в удар/рывок — сразу, без плавного выхода
                if (!free)
                    time = 0.05f;
                _aimWeight = Mathf.MoveTowards(_aimWeight, target, dt / Mathf.Max(0.01f, time));
                _animator.SetLayerWeight(_aimLayer, Mathf.SmoothStep(0f, 1f, _aimWeight));
            }
        }
    }
}
