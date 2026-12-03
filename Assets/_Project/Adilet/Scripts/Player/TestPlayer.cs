using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Болванка игрока для тестов боссов: бег, один удар через Hitbox,
    /// получение урона (оглушение, отброс, неуязвимость), смерть и сброс.
    /// Animator необязателен: если его нет, «анимации» делаются масштабом Visual.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(Health))]
    public class TestPlayer : MonoBehaviour
    {
        private enum State { Normal, Attacking, HitStun, Dead }

        [Header("Движение")]
        [SerializeField] private float runSpeed = 6f;
        [SerializeField] private float sprintSpeed = 9f;
        [SerializeField] private float turnSpeed = 720f;   // градусов в секунду
        [SerializeField] private float gravity = -25f;

        [Header("Атака")]
        [SerializeField] private Hitbox hitbox;
        [SerializeField] private float attackDamage = 10f;
        [SerializeField] private float attackWindup = 0.1f;   // замах
        [SerializeField] private float attackActive = 0.15f;  // хитбокс включён
        [SerializeField] private float attackRecovery = 0.25f; // восстановление
        [SerializeField, Range(0f, 1f)] private float moveSpeedWhileAttacking = 0.2f;

        [Header("Получение урона")]
        [SerializeField] private float hitStunTime = 0.25f;
        [SerializeField] private float invulnerabilityTime = 0.6f;
        [SerializeField] private float knockbackForce = 6f;
        [SerializeField] private float knockbackDamping = 12f;

        [Header("Ссылки (необязательно)")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Animator animator;
        [Tooltip("Визуальная часть. Без Animator ей делаются заглушки анимаций.")]
        [SerializeField] private Transform visual;

        public Health Health => _health;
        public bool IsDead => _state == State.Dead;

        private CharacterController _controller;
        private Health _health;
        private InputAction _move, _attack, _sprint;

        private State _state = State.Normal;
        private float _verticalVelocity;
        private Vector3 _knockback;
        private float _stunTimer;
        private float _invulnerabilityTimer;
        private float _currentSpeed;
        private Coroutine _attackRoutine;

        private Vector3 _visualBaseScale = Vector3.one;
        private Quaternion _visualBaseRotation = Quaternion.identity;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int HitHash = Animator.StringToHash("Hit");
        private static readonly int DeadHash = Animator.StringToHash("Dead");
        private bool _hasSpeed, _hasAttack, _hasHit, _hasDead;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<Health>();

            if (animator == null)
                animator = GetComponentInChildren<Animator>();
            CacheAnimatorParameters();

            if (visual != null)
            {
                _visualBaseScale = visual.localScale;
                _visualBaseRotation = visual.localRotation;
            }

            if (hitbox != null)
                hitbox.SetTeam(_health.Team);

            _move = TestInput.CreateMove();
            _attack = TestInput.CreateButton("Attack", "<Mouse>/leftButton", "<Gamepad>/buttonWest");
            _sprint = TestInput.CreateButton("Sprint", "<Keyboard>/leftShift", "<Gamepad>/leftStickPress");
        }

        private void Start()
        {
            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;
        }

        private void OnEnable()
        {
            _move.Enable();
            _attack.Enable();
            _sprint.Enable();

            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            if (hitbox != null)
                hitbox.Hit += OnHitLanded;
        }

        private void OnDisable()
        {
            _move.Disable();
            _attack.Disable();
            _sprint.Disable();

            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
            if (hitbox != null)
                hitbox.Hit -= OnHitLanded;
        }

        private void OnDestroy()
        {
            _move?.Dispose();
            _attack?.Dispose();
            _sprint?.Dispose();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            TickTimers(dt);

            Vector3 planarVelocity = Vector3.zero;

            if (_state == State.Normal || _state == State.Attacking)
            {
                Vector3 wish = GetWishDirection();
                float speed = _sprint.IsPressed() ? sprintSpeed : runSpeed;
                if (_state == State.Attacking)
                    speed *= moveSpeedWhileAttacking;

                planarVelocity = wish * speed;

                if (_state == State.Normal)
                {
                    if (wish.sqrMagnitude > 0.0001f)
                        RotateTowards(wish, dt);

                    if (_attack.WasPressedThisFrame())
                        _attackRoutine = StartCoroutine(AttackRoutine());
                }
            }

            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            _verticalVelocity += gravity * dt;

            _knockback = Vector3.MoveTowards(_knockback, Vector3.zero, knockbackDamping * dt);

            Vector3 velocity = planarVelocity + _knockback + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * dt);

            _currentSpeed = planarVelocity.magnitude;
            UpdateAnimator(dt);
            UpdateVisualPlaceholder(dt);
        }

        /// <summary>Вернуть игрока в точку и полностью восстановить (для сброса арены).</summary>
        public void ResetPlayer(Vector3 position, Quaternion rotation)
        {
            CancelAttack();

            _controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = true;

            _health.ResetHealth();
            _health.Invulnerable = false;

            _state = State.Normal;
            _stunTimer = 0f;
            _invulnerabilityTimer = 0f;
            _knockback = Vector3.zero;
            _verticalVelocity = 0f;

            if (visual != null)
            {
                visual.localScale = _visualBaseScale;
                visual.localRotation = _visualBaseRotation;
            }

            if (_hasDead)
                animator.SetBool(DeadHash, false);
        }

        // ---------------- Атака ----------------

        private IEnumerator AttackRoutine()
        {
            _state = State.Attacking;

            // Разворачиваемся туда, куда жмёт игрок, чтобы удар шёл в нужную сторону
            Vector3 wish = GetWishDirection();
            if (wish.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(wish);

            if (_hasAttack)
                animator.SetTrigger(AttackHash);
            PunchVisual(new Vector3(1.15f, 0.85f, 1.3f));

            yield return new WaitForSeconds(attackWindup);
            if (hitbox != null)
                hitbox.Activate(attackDamage);

            yield return new WaitForSeconds(attackActive);
            if (hitbox != null)
                hitbox.Deactivate();

            yield return new WaitForSeconds(attackRecovery);

            _attackRoutine = null;
            if (_state == State.Attacking)
                _state = State.Normal;
        }

        private void CancelAttack()
        {
            if (_attackRoutine != null)
            {
                StopCoroutine(_attackRoutine);
                _attackRoutine = null;
            }

            if (hitbox != null)
                hitbox.Deactivate();
        }

        private void OnHitLanded(IDamageable target, DamageInfo info)
        {
            HitFlashVolume.PulseAll(0.35f);
        }

        // ---------------- Урон ----------------

        private void OnDamaged(DamageInfo info)
        {
            if (_state == State.Dead)
                return;

            CancelAttack();

            _state = State.HitStun;
            _stunTimer = hitStunTime;
            _knockback = info.Direction * knockbackForce;

            _invulnerabilityTimer = invulnerabilityTime;
            _health.Invulnerable = true;

            if (_hasHit)
                animator.SetTrigger(HitHash);
            PunchVisual(new Vector3(0.8f, 1.2f, 0.8f));

            HitFlashVolume.PulseAll(1f);
        }

        private void OnDied()
        {
            CancelAttack();
            _state = State.Dead;
            _knockback = Vector3.zero;

            if (_hasDead)
                animator.SetBool(DeadHash, true);

            // Заглушка смерти: болванка падает на спину
            if (visual != null)
                visual.localRotation = _visualBaseRotation * Quaternion.Euler(-90f, 0f, 0f);

            Debug.Log("[TestPlayer] Игрок погиб. Сброс: метод ResetPlayer или BossArena.");
        }

        private void TickTimers(float dt)
        {
            if (_stunTimer > 0f)
            {
                _stunTimer -= dt;
                if (_stunTimer <= 0f && _state == State.HitStun)
                    _state = State.Normal;
            }

            if (_invulnerabilityTimer > 0f)
            {
                _invulnerabilityTimer -= dt;
                if (_invulnerabilityTimer <= 0f)
                    _health.Invulnerable = false;
            }
        }

        // ---------------- Помощники ----------------

        private Vector3 GetWishDirection()
        {
            Vector2 input = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
            if (input.sqrMagnitude < 0.0001f)
                return Vector3.zero;

            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;

            if (cameraTransform != null)
            {
                forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            }

            return forward * input.y + right * input.x;
        }

        private void RotateTowards(Vector3 direction, float dt)
        {
            Quaternion target = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
        }

        private void CacheAnimatorParameters()
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            foreach (var p in animator.parameters)
            {
                if (p.nameHash == SpeedHash) _hasSpeed = true;
                else if (p.nameHash == AttackHash) _hasAttack = true;
                else if (p.nameHash == HitHash) _hasHit = true;
                else if (p.nameHash == DeadHash) _hasDead = true;
            }
        }

        private void UpdateAnimator(float dt)
        {
            if (_hasSpeed)
                animator.SetFloat(SpeedHash, _currentSpeed, 0.1f, dt);
        }

        private void PunchVisual(Vector3 scaleMultiplier)
        {
            if (visual != null)
                visual.localScale = Vector3.Scale(_visualBaseScale, scaleMultiplier);
        }

        private void UpdateVisualPlaceholder(float dt)
        {
            if (visual == null)
                return;

            // Масштаб плавно возвращается после «удара» или «попадания»
            visual.localScale = Vector3.Lerp(visual.localScale, _visualBaseScale, 1f - Mathf.Exp(-14f * dt));
        }
    }
}
