using UnityEngine;
using UnityEngine.InputSystem;

namespace Isatay
{
    /// <summary>
    /// Передаёт состояние PlayerController в Animator Велы (AC_Vela):
    /// Speed / LocoScale — бег, Grounded / Jump — прыжок, Shoot — выстрел (слой UpperBody, additive).
    /// Висит на объекте с Animator (корень Vela.prefab), PlayerController ищется в родителях.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class VelaAnimator : MonoBehaviour
    {
        [SerializeField] private PlayerController player;

        [Header("Скорости клипов (м/с), см. AnimateVela.py → CLIP_SPEED")]
        [SerializeField] private float runClipSpeed = 2.66f;
        [Tooltip("Если персонаж быстрее бега из клипа — клип ускоряется, но не больше чем во столько раз.")]
        [SerializeField] private float maxPlaybackScale = 1.8f;
        [Tooltip("Сглаживание скорости (сек), чтобы смешивание не дёргалось.")]
        [SerializeField] private float speedSmoothing = 0.08f;

        [Header("Выстрел")]
        [Tooltip("Стрелять по действию Player/Attack (ЛКМ / RT).")]
        [SerializeField] private bool shootOnAttackInput = true;
        [SerializeField] private float shootCooldown = 0.45f;

        /// <summary>Момент выстрела — сюда вешать снаряд, вспышку, звук. Точка вылета — <see cref="Muzzle"/>.</summary>
        public event System.Action Shot;

        public Transform Muzzle { get; private set; }
        public Transform VfxOrigin { get; private set; }

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int LocoScaleId = Animator.StringToHash("LocoScale");
        private static readonly int GroundedId = Animator.StringToHash("Grounded");
        private static readonly int JumpId = Animator.StringToHash("Jump");
        private static readonly int ShootId = Animator.StringToHash("Shoot");

        private const float AirDelay = 0.1f; // isGrounded мигает на ступеньках — «в воздухе» только после паузы

        private Animator _animator;
        private InputAction _attack;
        private float _speed;
        private float _airTime;
        private float _nextShotTime;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
            if (player == null)
                player = GetComponentInParent<PlayerController>();
            if (shootOnAttackInput && InputSystem.actions != null)
                _attack = InputSystem.actions.FindAction("Player/Attack", false);
            Muzzle = FindDeep(transform, "Muzzle");
            VfxOrigin = FindDeep(transform, "VFX_Origin");
        }

        private void OnEnable()
        {
            _attack?.Enable();
            if (player != null)
                player.Jumped += OnJumped;
        }

        private void OnDisable()
        {
            if (player != null)
                player.Jumped -= OnJumped;
        }

        private void Update()
        {
            if (player == null)
                return;

            float dt = Time.deltaTime;
            Vector3 v = player.Velocity;
            v.y = 0f;
            float k = speedSmoothing > 0f ? 1f - Mathf.Exp(-dt / speedSmoothing) : 1f;
            _speed = Mathf.Lerp(_speed, v.magnitude, k);
            _animator.SetFloat(SpeedId, _speed);
            float scale = _speed > runClipSpeed ? Mathf.Min(_speed / runClipSpeed, maxPlaybackScale) : 1f;
            _animator.SetFloat(LocoScaleId, scale);

            _airTime = player.IsGrounded ? 0f : _airTime + dt;
            _animator.SetBool(GroundedId, _airTime < AirDelay);

            if (_attack != null && _attack.WasPressedThisFrame())
                Shoot();
        }

        /// <summary>Выстрел с перезарядкой. Можно звать из своего кода оружия.</summary>
        public bool Shoot()
        {
            if (Time.time < _nextShotTime)
                return false;
            _nextShotTime = Time.time + shootCooldown;
            _animator.SetTrigger(ShootId);
            Shot?.Invoke();
            return true;
        }

        private void OnJumped()
        {
            _airTime = AirDelay; // сразу «в воздухе», не ждём следующего кадра
            _animator.SetBool(GroundedId, false);
            _animator.SetTrigger(JumpId);
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                    return t;
            return null;
        }
    }
}
