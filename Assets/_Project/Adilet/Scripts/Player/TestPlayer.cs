using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Болванка игрока: быстрый бег, рывок с неуязвимостью, удар к курсору (ЛКМ),
    /// выстрел к курсору (ПКМ), хит-стоп и тряска камеры.
    /// Сюжетные состояния: управление можно выключить (InputEnabled), игрока можно
    /// «держать» (Hold — его проглотил слизень) и подбросить (Launch — выплюнули),
    /// «прицепить» к движущейся платформе (AttachTo — лифт).
    /// Прокачка: ApplyUpgrade(PlayerUpgrade) — карточки дают бонусы к скорости, урону, здоровью и т.д.
    /// Вела: если в визуале есть её Animator (AC_Vela) — бег/прыжок/выстрел анимируются, пули летят из дула (muzzle).
    /// Супер-атака (VelaSuperLaser) управляет игроком через AttacksLocked / DashLocked / FacingLocked / MoveSpeedMultiplier.
    /// Рывок сообщает о себе событиями DashStarted / DashEnded — по ним DashFx рисует аниме-эффекты (добавляется сам).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(Health))]
    public class TestPlayer : MonoBehaviour
    {
        private enum State { Normal, Attacking, Dashing, HitStun, Held, Launched, Dead }
        private enum AttackPhase { None, Windup, Active, Recovery }

        [Header("Движение")]
        [SerializeField] private float runSpeed = 8.5f;
        [SerializeField] private float acceleration = 70f;
        [SerializeField] private float deceleration = 90f;
        [SerializeField] private float turnSpeed = 1440f;
        [SerializeField] private float gravity = -30f;

        [Header("Рывок (Space / Shift)")]
        [SerializeField] private float dashDistance = 5f;
        [SerializeField] private float dashDuration = 0.16f;
        [SerializeField] private float dashCooldown = 0.4f;
        [SerializeField] private bool dashInvulnerable = true;
        [SerializeField] private TrailRenderer dashTrail;

        [Header("Удар (ЛКМ)")]
        [SerializeField] private Hitbox hitbox;
        [SerializeField] private float attackDamage = 10f;
        [SerializeField] private float attackWindup = 0.06f;
        [SerializeField] private float attackActive = 0.12f;
        [SerializeField] private float attackRecovery = 0.16f;
        [Tooltip("Выпад вперёд во время удара (метры).")]
        [SerializeField] private float attackStep = 1.2f;
        [SerializeField, Range(0f, 1f)] private float moveSpeedWhileAttacking = 0.15f;
        [Tooltip("Нажатие удара запоминается на это время (сек), чтобы удары шли подряд.")]
        [SerializeField] private float inputBuffer = 0.2f;
        [SerializeField] private Transform slashPivot;
        [SerializeField] private TrailRenderer slashTrail;
        [SerializeField] private float slashArc = 150f;

        [Header("Выстрел (ПКМ)")]
        [SerializeField] private float shotDamage = 6f;
        [SerializeField] private float shotSpeed = 32f;
        [SerializeField] private float shotCooldown = 0.22f;
        [SerializeField] private float shotRadius = 0.2f;
        [SerializeField] private float shotLifetime = 1.2f;
        [SerializeField] private Material projectileMaterial;
        [SerializeField] private Material projectileTrailMaterial;
        [SerializeField] private Color shotColor = new(0.7f, 0.9f, 1f);
        [Tooltip("Разлёт веера, если снарядов больше одного (карточка «Тройной залп»).")]
        [SerializeField] private float multiShotSpread = 12f;

        [Header("Пушка Велы")]
        [Tooltip("Дуло пушки: отсюда вылетают пули и лазер. Пусто — точка перед игроком.")]
        [SerializeField] private Transform muzzle;
        [SerializeField] private float muzzleFlashSize = 1.2f;
        [SerializeField] private Color muzzleFlashColor = new(0.7f, 0.95f, 1f);

        [Header("Анимации Велы (AC_Vela)")]
        [Tooltip("Скорость бега в клипе Run (м/с, для модели масштаба 1) — подгоняет скорость анимации под реальный бег.")]
        [SerializeField] private float animationRunSpeed = 2.66f;
        [SerializeField] private float maxLocomotionScale = 2.4f;

        [Header("Прокачка")]
        [Tooltip("При старте применить карточки, взятые раньше в этом забеге (RunUpgrades) — для перехода между этажами.")]
        [SerializeField] private bool applyRunUpgradesOnStart = true;

        [Header("Ощущение удара")]
        [SerializeField] private float hitStopOnHit = 0.045f;
        [SerializeField] private float hitStopOnDamage = 0.08f;
        [SerializeField] private float shakeOnHit = 0.2f;
        [SerializeField] private float shakeOnDamage = 0.55f;
        [SerializeField] private Color hitSparkColor = new(1f, 0.25f, 0.3f);

        [Header("Получение урона")]
        [SerializeField] private float hitStunTime = 0.2f;
        [SerializeField] private float invulnerabilityTime = 0.6f;
        [SerializeField] private float knockbackForce = 9f;
        [SerializeField] private float knockbackDamping = 25f;

        [Header("Ссылки (необязательно)")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Animator animator;
        [Tooltip("Визуальная часть. Без Animator ей делаются заглушки анимаций.")]
        [SerializeField] private Transform visual;

        public Health Health => _health;
        public bool IsDead => _state == State.Dead;
        public bool IsDashing => _state == State.Dashing;
        public bool IsHeld => _state == State.Held;
        public bool IsRiding => _rideAnchor != null;

        /// <summary>Свободен для нового действия (не бьёт, не в рывке, не оглушён, не едет на платформе).</summary>
        public bool IsFree => _state == State.Normal && _rideAnchor == null;
        public bool IsStunnedOrHelpless => _state is State.HitStun or State.Held or State.Launched or State.Dead;

        /// <summary>Нельзя бить и стрелять (например, пока заряжается супер-атака).</summary>
        public bool AttacksLocked { get; set; }
        /// <summary>Нельзя делать рывок.</summary>
        public bool DashLocked { get; set; }
        /// <summary>Не разворачиваться по направлению бега (разворачивает кто-то другой — FaceDirection).</summary>
        public bool FacingLocked { get; set; }
        /// <summary>Множитель скорости бега (замедление при заряде и т.п.).</summary>
        public float MoveSpeedMultiplier { get; set; } = 1f;

        public Transform Muzzle => muzzle;
        public Animator Animator => animator;
        /// <summary>Визуальная часть (модель Велы или капсула).</summary>
        public Transform Visual => visual;
        public float DashDuration => dashDuration;
        public float DashDistance => dashDistance;

        /// <summary>Рывок начался (направление рывка по земле).</summary>
        public event System.Action<Vector3> DashStarted;
        /// <summary>Рывок кончился: направление и «дошёл до конца» (false — прервали ударом, лифтом и т.п.).</summary>
        public event System.Action<Vector3, bool> DashEnded;
        /// <summary>Выстрел (для прицела-курсора: короткая «отдача»).</summary>
        public event System.Action Shot;

        /// <summary>Точка вылета снарядов: дуло пушки или точка перед игроком.</summary>
        public Vector3 MuzzlePosition =>
            muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.1f + transform.forward * 0.7f;

        /// <summary>Можно ли управлять игроком (выключается в диалогах и катсценах).</summary>
        public bool InputEnabled { get; set; } = true;

        /// <summary>
        /// Сценарное движение (катсцены, выбег к Башне): направление по земле, длина = доля скорости бега (до 1).
        /// Работает и при выключенном управлении. null — обычное управление.
        /// </summary>
        public Vector3? ScriptedMove { get; set; }

        private CharacterController _controller;
        private Health _health;
        private Camera _camera;
        private InputAction _move, _attack, _dash, _shoot;

        private State _state = State.Normal;
        private AttackPhase _attackPhase = AttackPhase.None;
        private Coroutine _attackRoutine;

        private Vector3 _planarVelocity;
        private Vector3 _knockback;
        private float _verticalVelocity;

        private Vector3 _dashDirection;
        private float _dashTimer;
        private float _dashCooldownTimer;

        private float _attackBufferTimer;
        private bool _attackFromMouse;
        private Vector3 _attackLungeVelocity;
        private float _swingSign = 1f;
        private float _slashTimer;
        private float _shotTimer;

        private Transform _holder;
        private Vector3 _holdOffset;
        private bool _struggle;
        private float _airTime;
        private float _landStun;
        private float _trailDustTimer;

        private Transform _rideAnchor;
        private Vector3 _rideLocalPosition;

        private int _extraShots;
        private float _lifestealPerHit;
        private float _ungroundedTime;
        private float _animScale = 1f;

        private float _stunTimer;
        private float _invulnerabilityTimer;
        private float _hitStopEnd = -1f;

        private Vector3 _visualBaseScale = Vector3.one;
        private Quaternion _visualBaseRotation = Quaternion.identity;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int DashHash = Animator.StringToHash("Dash");
        private static readonly int HitHash = Animator.StringToHash("Hit");
        private static readonly int DeadHash = Animator.StringToHash("Dead");
        private static readonly int LocoScaleHash = Animator.StringToHash("LocoScale");
        private static readonly int GroundedHash = Animator.StringToHash("Grounded");
        private static readonly int ShootHash = Animator.StringToHash("Shoot");
        private static readonly int JumpHash = Animator.StringToHash("Jump");
        private bool _hasSpeed, _hasAttack, _hasDash, _hasHit, _hasDead;
        private bool _hasLocoScale, _hasGrounded, _hasShoot, _hasJump;

        // =====================================================================
        // Жизненный цикл
        // =====================================================================

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<Health>();

            if (animator == null)
                animator = GetComponentInChildren<Animator>();

            if (visual != null)
            {
                _visualBaseScale = visual.localScale;
                _visualBaseRotation = visual.localRotation;
            }

            if (hitbox != null)
                hitbox.SetTeam(_health.Team);

            SetTrail(slashTrail, false);
            SetTrail(dashTrail, false);

            _move = TestInput.CreateMove();
            _attack = TestInput.CreateButton("Attack", "<Mouse>/leftButton", "<Gamepad>/buttonWest");
            _dash = TestInput.CreateButton("Dash", "<Keyboard>/space", "<Keyboard>/leftShift",
                "<Gamepad>/buttonSouth", "<Gamepad>/rightShoulder");
            _shoot = TestInput.CreateButton("Shoot", "<Mouse>/rightButton", "<Gamepad>/rightTrigger");

            // Аниме-эффекты рывка (силуэты, линии скорости, пыль). Сборщик ставит их сам, это — на случай старой сцены.
            if (GetComponent<DashFx>() == null)
                gameObject.AddComponent<DashFx>();
        }

        private void Start()
        {
            _camera = Camera.main;
            if (cameraTransform == null && _camera != null)
                cameraTransform = _camera.transform;

            // Параметры аниматора — в Start: к этому моменту Animator модели уже инициализирован
            CacheAnimatorParameters();

            // Модель крупнее исходной — анимации бега подгоняются под её размер
            if (animator != null)
                _animScale = Mathf.Max(0.01f, animator.transform.lossyScale.y);

            if (applyRunUpgradesOnStart)
                RunUpgrades.ApplyAll(this);
        }

        private void OnEnable()
        {
            _move.Enable();
            _attack.Enable();
            _dash.Enable();
            _shoot.Enable();

            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            if (hitbox != null)
                hitbox.Hit += OnHitLanded;
        }

        private void OnDisable()
        {
            _move.Disable();
            _attack.Disable();
            _dash.Disable();
            _shoot.Disable();

            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
            if (hitbox != null)
                hitbox.Hit -= OnHitLanded;

            EndHitStop();
        }

        private void OnDestroy()
        {
            _move?.Dispose();
            _attack?.Dispose();
            _dash?.Dispose();
            _shoot?.Dispose();
        }

        private void Update()
        {
            UpdateHitStop();

            float dt = Time.deltaTime;
            TickTimers(dt);

            bool control = InputEnabled;
            bool dashPressed = control && !DashLocked && _dash.WasPressedThisFrame();

            if (control && !AttacksLocked && _attack.WasPressedThisFrame())
            {
                _attackBufferTimer = inputBuffer;
                _attackFromMouse = _attack.activeControl != null && _attack.activeControl.device is Mouse;
            }
            if (!control || AttacksLocked)
                _attackBufferTimer = 0f;

            // Едем на платформе (лифт): стоим на месте относительно неё
            if (_rideAnchor != null)
            {
                SyncRide();
                _planarVelocity = Vector3.zero;
                _ungroundedTime = 0f;
                UpdateAnimator(dt);
                UpdateVisualPlaceholder(dt);
                return;
            }

            // Проглочен: следуем за «держателем», рывок = попытка вырваться
            if (_state == State.Held)
            {
                if (_dash.WasPressedThisFrame())
                    _struggle = true;
                UpdateHeld(dt);
                UpdateVisualPlaceholder(dt);
                return;
            }

            Vector3 wish = control ? GetWishDirection() : Vector3.zero;
            if (ScriptedMove.HasValue)
            {
                Vector3 scripted = ScriptedMove.Value;
                scripted.y = 0f;
                wish = Vector3.ClampMagnitude(scripted, 1f);
            }
            Vector3 targetVelocity = Vector3.zero;

            switch (_state)
            {
                case State.Normal:
                    if (dashPressed && _dashCooldownTimer <= 0f)
                    {
                        StartDash(wish);
                        break;
                    }

                    if (_attackBufferTimer > 0f)
                    {
                        _attackRoutine = StartCoroutine(AttackRoutine());
                        break;
                    }

                    if (control && !AttacksLocked && _shoot.IsPressed() && _shotTimer <= 0f)
                        Shoot();

                    targetVelocity = wish * (runSpeed * MoveSpeedMultiplier);
                    if (!FacingLocked && wish.sqrMagnitude > 0.0001f)
                        RotateTowards(wish, dt);
                    break;

                case State.Attacking:
                    // Рывком можно отменить восстановление после удара
                    if (dashPressed && _dashCooldownTimer <= 0f && _attackPhase == AttackPhase.Recovery)
                    {
                        CancelAttack();
                        StartDash(wish);
                        break;
                    }

                    targetVelocity = wish * (runSpeed * moveSpeedWhileAttacking);
                    break;
            }

            // Горизонтальная скорость
            if (_state == State.Dashing)
            {
                _planarVelocity = _dashDirection * (dashDistance / Mathf.Max(0.01f, dashDuration));
                _dashTimer -= dt;
                if (_dashTimer <= 0f)
                    EndDash(true);
            }
            else if (_state == State.Attacking && _attackPhase != AttackPhase.Recovery)
            {
                _planarVelocity = _attackLungeVelocity;
            }
            else if (_state == State.Launched)
            {
                // В полёте почти не тормозим, за собой оставляем дымный след
                _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, 3f * dt);
                _trailDustTimer -= dt;
                if (_trailDustTimer <= 0f)
                {
                    _trailDustTimer = 0.05f;
                    ImpactVfx.Dust(transform.position + Vector3.up * 0.8f, 0.3f, 1);
                }
            }
            else
            {
                float rate = targetVelocity.sqrMagnitude > _planarVelocity.sqrMagnitude ? acceleration : deceleration;
                _planarVelocity = Vector3.MoveTowards(_planarVelocity, targetVelocity, rate * dt);
            }

            // Гравитация и отброс
            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            _verticalVelocity += gravity * dt;
            _knockback = Vector3.MoveTowards(_knockback, Vector3.zero, knockbackDamping * dt);

            _controller.Move((_planarVelocity + _knockback + Vector3.up * _verticalVelocity) * dt);
            _ungroundedTime = _controller.isGrounded ? 0f : _ungroundedTime + dt;

            if (_state == State.Launched)
            {
                _airTime += dt;
                if (_airTime > 0.15f && _controller.isGrounded)
                    Land();
            }

            UpdateSlash(dt);
            UpdateAnimator(dt);
            UpdateVisualPlaceholder(dt);
        }

        // =====================================================================
        // Публичное API для сюжета, арены и боссов
        // =====================================================================

        /// <summary>Вернуть игрока в точку и полностью восстановить (для сброса арены).</summary>
        public void ResetPlayer(Vector3 position, Quaternion rotation)
        {
            CancelAttack();
            EndHitStop();
            _holder = null;

            Teleport(position, rotation);

            _health.ResetHealth();
            _health.Invulnerable = false;

            _state = State.Normal;
            _stunTimer = 0f;
            _invulnerabilityTimer = 0f;
            _dashCooldownTimer = 0f;
            _attackBufferTimer = 0f;
            SetTrail(dashTrail, false);

            if (visual != null)
            {
                visual.localScale = _visualBaseScale;
                visual.localRotation = _visualBaseRotation;
            }

            if (_hasDead)
                animator.SetBool(DeadHash, false);
        }

        /// <summary>Переместить игрока без восстановления здоровья (катсцены, чекпоинты).</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            _rideAnchor = null;
            _controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = true;

            _planarVelocity = Vector3.zero;
            _knockback = Vector3.zero;
            _verticalVelocity = 0f;
            if (_state == State.Launched || _state == State.Dashing || _state == State.HitStun)
                _state = State.Normal;
        }

        /// <summary>Игрока «держат» (проглотил слизень): он следует за holder и не управляется.</summary>
        public void Hold(Transform holder, Vector3 localOffset)
        {
            if (_state == State.Dead)
                return;

            CancelAttack();
            SetTrail(dashTrail, false);
            _state = State.Held;
            _holder = holder;
            _holdOffset = localOffset;
            _struggle = false;
            _planarVelocity = Vector3.zero;
            _knockback = Vector3.zero;
            _controller.enabled = false;
        }

        /// <summary>Отпустить игрока в указанной точке.</summary>
        public void Release(Vector3 position)
        {
            if (_state != State.Held)
                return;

            _holder = null;
            transform.position = position;
            _controller.enabled = true;
            _state = _health.IsAlive ? State.Normal : State.Dead;
            if (visual != null)
                visual.localRotation = _visualBaseRotation;
        }

        /// <summary>Подбросить игрока (без управления до приземления).</summary>
        public void Launch(Vector3 velocity, float landStun)
        {
            if (_state == State.Dead || _state == State.Held)
                return;

            CancelAttack();
            _state = State.Launched;
            _planarVelocity = new Vector3(velocity.x, 0f, velocity.z);
            _verticalVelocity = velocity.y;
            _airTime = 0f;
            _landStun = landStun;
            _trailDustTimer = 0f;
            if (_hasJump)
                animator.SetTrigger(JumpHash);

            if (_planarVelocity.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(-_planarVelocity.normalized);
        }

        /// <summary>
        /// Прицепить к движущейся платформе (лифт): игрок стоит на ней и едет вместе с ней,
        /// пока не вызвать Detach(). Управление на это время лучше выключить (InputEnabled = false).
        /// </summary>
        public void AttachTo(Transform anchor)
        {
            if (anchor == null || _state == State.Dead || _state == State.Held)
                return;

            CancelAttack();
            if (_state == State.Dashing)
                EndDash();
            _state = State.Normal;
            _rideAnchor = anchor;
            _rideLocalPosition = anchor.InverseTransformPoint(transform.position);
            _planarVelocity = Vector3.zero;
            _knockback = Vector3.zero;
            _verticalVelocity = 0f;
            _controller.enabled = false;
        }

        /// <summary>Отцепить от платформы.</summary>
        public void Detach()
        {
            if (_rideAnchor == null)
                return;

            SyncRide();
            _rideAnchor = null;
            _controller.enabled = true;
            _verticalVelocity = -2f;
        }

        /// <summary>Поставить игрока на его место на платформе. Платформа вызывает это сразу после своего движения.</summary>
        public void SyncRide()
        {
            if (_rideAnchor != null)
                transform.position = _rideAnchor.TransformPoint(_rideLocalPosition);
        }

        /// <summary>Применить карточку прокачки. Значения складываются, если взять похожие карточки.</summary>
        public void ApplyUpgrade(PlayerUpgrade upgrade)
        {
            if (upgrade == null)
                return;

            float a = upgrade.amount;
            switch (upgrade.stat)
            {
                case UpgradeStat.MaxHealth:
                    _health.AddMax(a, true);
                    break;
                case UpgradeStat.MoveSpeed:
                    runSpeed *= 1f + a;
                    break;
                case UpgradeStat.MeleeDamage:
                    attackDamage *= 1f + a;
                    break;
                case UpgradeStat.AttackSpeed:
                    float k = 1f / (1f + a);
                    attackWindup *= k;
                    attackActive *= k;
                    attackRecovery *= k;
                    break;
                case UpgradeStat.ShotDamage:
                    shotDamage *= 1f + a;
                    break;
                case UpgradeStat.FireRate:
                    shotCooldown *= Mathf.Max(0.2f, 1f - a);
                    break;
                case UpgradeStat.MultiShot:
                    _extraShots += Mathf.RoundToInt(a);
                    break;
                case UpgradeStat.DashDistance:
                    dashDistance *= 1f + a;
                    break;
                case UpgradeStat.DashCooldown:
                    dashCooldown *= Mathf.Max(0.2f, 1f - a);
                    break;
                case UpgradeStat.Lifesteal:
                    _lifestealPerHit += a;
                    break;
            }

            PunchVisual(new Vector3(1.3f, 0.7f, 1.3f));
            Debug.Log($"[TestPlayer] Прокачка: {upgrade.title}");
        }

        /// <summary>Игрок жал рывок, пока его держали (для «вырваться»). Сбрасывает флаг.</summary>
        public bool ConsumeStruggle()
        {
            bool value = _struggle;
            _struggle = false;
            return value;
        }

        // =====================================================================
        // Особые состояния
        // =====================================================================

        private void UpdateHeld(float dt)
        {
            if (_holder == null)
            {
                Release(transform.position);
                return;
            }

            Vector3 target = _holder.TransformPoint(_holdOffset);
            transform.position = Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-12f * dt));

            // Беспомощно кувыркается внутри
            if (visual != null)
                visual.localRotation *= Quaternion.Euler(90f * dt, 140f * dt, 40f * dt);
        }

        private void Land()
        {
            _state = State.HitStun;
            _stunTimer = _landStun;
            _planarVelocity *= 0.25f;

            ImpactVfx.Ring(transform.position, 1.6f, 0.3f);
            ImpactVfx.Dust(transform.position, 1.2f, 14);
            TopDownCamera.Shake(0.35f);
            PunchVisual(new Vector3(1.35f, 0.65f, 1.35f));
        }

        // =====================================================================
        // Рывок
        // =====================================================================

        private void StartDash(Vector3 wish)
        {
            _state = State.Dashing;
            _dashDirection = wish.sqrMagnitude > 0.0001f ? wish.normalized : transform.forward;
            _dashTimer = dashDuration;
            _dashCooldownTimer = dashCooldown;
            transform.rotation = Quaternion.LookRotation(_dashDirection);

            if (dashInvulnerable)
                _health.Invulnerable = true;

            SetTrail(dashTrail, true);
            if (_hasDash)
                animator.SetTrigger(DashHash);
            PunchVisual(new Vector3(0.75f, 0.85f, 1.45f));
            ImpactVfx.Dust(transform.position, 0.6f, 6);
            DashStarted?.Invoke(_dashDirection);
        }

        private void EndDash(bool completed = false)
        {
            _state = State.Normal;
            _planarVelocity = _dashDirection * runSpeed;
            SetTrail(dashTrail, false);

            if (dashInvulnerable && _invulnerabilityTimer <= 0f)
                _health.Invulnerable = false;
            DashEnded?.Invoke(_dashDirection, completed);
        }

        // =====================================================================
        // Удар
        // =====================================================================

        private IEnumerator AttackRoutine()
        {
            _state = State.Attacking;
            _attackBufferTimer = 0f;
            _attackPhase = AttackPhase.Windup;

            Vector3 direction = GetAttackDirection(_attackFromMouse);
            transform.rotation = Quaternion.LookRotation(direction);
            _attackLungeVelocity = direction * (attackStep / Mathf.Max(0.01f, attackWindup + attackActive));
            _swingSign = -_swingSign;

            if (_hasAttack)
                animator.SetTrigger(AttackHash);
            else if (_hasShoot)
                animator.SetTrigger(ShootHash); // у Велы нет удара — рывок пушкой из клипа выстрела
            PunchVisual(new Vector3(1.15f, 0.85f, 1.3f));
            PrepareSlash();

            yield return new WaitForSeconds(attackWindup);

            _attackPhase = AttackPhase.Active;
            _slashTimer = 0f;
            SetTrail(slashTrail, true);
            if (hitbox != null)
                hitbox.Activate(attackDamage);

            yield return new WaitForSeconds(attackActive);

            if (hitbox != null)
                hitbox.Deactivate();
            SetTrail(slashTrail, false);
            _attackLungeVelocity = Vector3.zero;
            _attackPhase = AttackPhase.Recovery;

            yield return new WaitForSeconds(attackRecovery);

            _attackRoutine = null;
            _attackPhase = AttackPhase.None;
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

            SetTrail(slashTrail, false);
            _attackLungeVelocity = Vector3.zero;
            _attackPhase = AttackPhase.None;
            if (_state == State.Attacking)
                _state = State.Normal;
        }

        private void PrepareSlash()
        {
            if (slashPivot == null)
                return;

            slashPivot.localRotation = Quaternion.Euler(0f, -slashArc * 0.5f * _swingSign, 0f);
            if (slashTrail != null)
                slashTrail.Clear();
        }

        private void UpdateSlash(float dt)
        {
            if (slashPivot == null || _attackPhase != AttackPhase.Active)
                return;

            _slashTimer += dt;
            float t = Mathf.Clamp01(_slashTimer / Mathf.Max(0.01f, attackActive));
            float eased = 1f - (1f - t) * (1f - t);
            float angle = Mathf.Lerp(-slashArc * 0.5f, slashArc * 0.5f, eased) * _swingSign;
            slashPivot.localRotation = Quaternion.Euler(0f, angle, 0f);
        }

        private void OnHitLanded(IDamageable target, DamageInfo info)
        {
            ImpactVfx.Hit(info.HitPoint, info.Direction, hitSparkColor, 14);
            TopDownCamera.Shake(shakeOnHit);
            HitFlashVolume.PulseAll(0.35f);
            DoHitStop(hitStopOnHit);

            if (_lifestealPerHit > 0f)
                _health.Heal(_lifestealPerHit);
        }

        // =====================================================================
        // Выстрел
        // =====================================================================

        private void Shoot()
        {
            _shotTimer = shotCooldown;

            bool fromMouse = _shoot.activeControl != null && _shoot.activeControl.device is Mouse;

            // Дуло в локальных координатах до разворота — после разворота пуля вылетит из нового положения пушки
            Vector3 muzzleLocal = muzzle != null
                ? transform.InverseTransformPoint(muzzle.position)
                : new Vector3(0f, 1.1f, 0.7f);
            // С мышью: пуля летит прямо в то, что под прицелом (враг, кристалл, колонна, точка пола);
            // курсор в пустоте — горизонтально через точку под курсором на высоте дула
            Vector3 target = Vector3.zero;
            bool surface = false;
            if (!fromMouse || !TryAimFromMuzzle(muzzleLocal, out var direction, out target, out surface))
            {
                direction = GetAttackDirection(fromMouse);
                surface = false;
            }
            transform.rotation = Quaternion.LookRotation(direction);
            Vector3 origin = transform.TransformPoint(muzzleLocal);

            Vector3 aim = direction;
            if (surface)
            {
                Vector3 toTarget = target - origin;
                Vector3 flat = new(toTarget.x, 0f, toTarget.z);
                // Курсор почти у пушки — наклон был бы слишком крутым, стреляем ровно
                if (flat.sqrMagnitude > 1f)
                    aim = toTarget.normalized;
            }

            int count = 1 + Mathf.Max(0, _extraShots);
            for (int i = 0; i < count; i++)
            {
                // Один снаряд — прямо; несколько — веером
                float angle = count > 1 ? (i - (count - 1) * 0.5f) * multiShotSpread : 0f;
                Vector3 shotDirection = Quaternion.Euler(0f, angle, 0f) * aim;
                Projectile.Spawn(origin, shotDirection * shotSpeed, gameObject, _health.Team, shotDamage, shotRadius,
                    shotLifetime, projectileMaterial, projectileTrailMaterial, shotColor, new Vector3(0.22f, 0.22f, 0.6f));
            }

            ImpactVfx.Hit(origin, direction, shotColor, 4);
            MuzzleFlash(origin, direction);
            PlayShootAnimation();
            Shot?.Invoke();
            PunchVisual(new Vector3(0.92f, 1.05f, 0.85f));
            _planarVelocity -= direction * 1.5f; // лёгкая отдача
        }

        /// <summary>Вспышка у дула: маленькая четырёхконечная звезда и пятно света.</summary>
        private void MuzzleFlash(Vector3 origin, Vector3 direction)
        {
            if (muzzleFlashSize <= 0f)
                return;
            Color hot = muzzleFlashColor * 3f;
            GlowFx.Star(origin, muzzleFlashSize, hot, 0.12f, false, 45f, Random.Range(0f, 90f));
            GlowFx.Glow(origin, muzzleFlashSize * 0.8f, muzzleFlashColor * 2f, 0.1f);
        }

        // =====================================================================
        // Для супер-атаки и других «внешних» действий
        // =====================================================================

        /// <summary>Анимация выстрела (верх тела), если она есть у модели.</summary>
        public void PlayShootAnimation()
        {
            if (_hasShoot)
                animator.SetTrigger(ShootHash);
        }

        /// <summary>
        /// Куда целится игрок: к курсору мыши (с поправкой на дуло — луч из пушки проходит через точку под курсором),
        /// иначе по стику/WASD, иначе вперёд.
        /// </summary>
        public Vector3 GetAimDirection()
        {
            Vector3 muzzleLocal = transform.InverseTransformPoint(MuzzlePosition);
            return TryAimFromMuzzle(muzzleLocal, out var aimed, out _, out _) ? aimed : GetAttackDirection(true);
        }

        /// <summary>Курсор наведён на живого врага или мишень (прицел краснеет).</summary>
        public bool CursorOnEnemy => RaycastCursor(out _, out bool enemy) && enemy;

        /// <summary>Повернуться к направлению не быстрее maxDegreesPerSecond.</summary>
        public void FaceDirection(Vector3 direction, float maxDegreesPerSecond)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return;
            Quaternion target = Quaternion.LookRotation(direction.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, maxDegreesPerSecond * Time.deltaTime);
        }

        /// <summary>Толкнуть (отдача): скорость гаснет сама.</summary>
        public void Push(Vector3 velocity)
        {
            velocity.y = 0f;
            if (velocity.sqrMagnitude > _knockback.sqrMagnitude)
                _knockback = velocity;
        }

        // =====================================================================
        // Урон
        // =====================================================================

        private void OnDamaged(DamageInfo info)
        {
            if (_state == State.Dead)
                return;

            // Внутри слизня или в полёте: только вспышка, без смены состояния
            if (_state == State.Held || _state == State.Launched)
            {
                _invulnerabilityTimer = invulnerabilityTime;
                _health.Invulnerable = true;
                PunchVisual(new Vector3(0.85f, 1.15f, 0.85f));
                HitFlashVolume.PulseAll(0.5f);
                return;
            }

            CancelAttack();
            if (_state == State.Dashing)
                EndDash();

            _state = State.HitStun;
            _stunTimer = hitStunTime;
            _planarVelocity = Vector3.zero;
            _knockback = info.Direction * knockbackForce;

            _invulnerabilityTimer = invulnerabilityTime;
            _health.Invulnerable = true;

            if (_hasHit)
                animator.SetTrigger(HitHash);
            PunchVisual(new Vector3(0.8f, 1.2f, 0.8f));

            ImpactVfx.Hit(transform.position + Vector3.up, info.Direction, Color.white, 18);
            TopDownCamera.Shake(shakeOnDamage);
            HitFlashVolume.PulseAll(1f);
            DoHitStop(hitStopOnDamage);
        }

        private void OnDied()
        {
            CancelAttack();
            if (_state == State.Held)
                Release(transform.position);

            _state = State.Dead;
            _planarVelocity = Vector3.zero;
            _knockback = Vector3.zero;
            SetTrail(dashTrail, false);

            if (_hasDead)
                animator.SetBool(DeadHash, true);

            Debug.Log("[TestPlayer] Игрок погиб.");
        }

        private void TickTimers(float dt)
        {
            if (_attackBufferTimer > 0f)
                _attackBufferTimer -= dt;
            if (_dashCooldownTimer > 0f)
                _dashCooldownTimer -= dt;
            if (_shotTimer > 0f)
                _shotTimer -= dt;

            if (_stunTimer > 0f)
            {
                _stunTimer -= dt;
                if (_stunTimer <= 0f && _state == State.HitStun)
                    _state = State.Normal;
            }

            if (_invulnerabilityTimer > 0f)
            {
                _invulnerabilityTimer -= dt;
                if (_invulnerabilityTimer <= 0f && _state != State.Dashing)
                    _health.Invulnerable = false;
            }
        }

        // =====================================================================
        // Хит-стоп
        // =====================================================================

        private void DoHitStop(float duration)
        {
            if (duration <= 0f)
                return;

            _hitStopEnd = Mathf.Max(_hitStopEnd, Time.unscaledTime + duration);
            Time.timeScale = 0.02f;
        }

        private void UpdateHitStop()
        {
            if (_hitStopEnd > 0f && Time.unscaledTime >= _hitStopEnd)
                EndHitStop();
        }

        private void EndHitStop()
        {
            if (_hitStopEnd <= 0f)
                return;

            _hitStopEnd = -1f;
            Time.timeScale = 1f;
        }

        // =====================================================================
        // Направления
        // =====================================================================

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

        private Vector3 GetAttackDirection(bool fromMouse)
        {
            if (fromMouse && TryGetMouseAim(out var aim))
                return aim;

            Vector3 wish = GetWishDirection();
            if (wish.sqrMagnitude > 0.0001f)
                return wish.normalized;

            return transform.forward;
        }

        /// <summary>Высота, на которой летят пули (дуло).</summary>
        private float AimHeight => MuzzlePosition.y;

        private static readonly RaycastHit[] AimHits = new RaycastHit[32];
        private int _cursorFrame = -1;
        private bool _cursorHit, _cursorOnEnemy;
        private Vector3 _cursorHitPoint;

        private bool TryGetMouseRay(out Ray ray)
        {
            ray = default;
            var mouse = Mouse.current;
            if (mouse == null)
                return false;
            if (_camera == null || !_camera.isActiveAndEnabled)
                _camera = Camera.main;
            if (_camera == null)
                return false;
            ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
            return true;
        }

        /// <summary>
        /// Точка под курсором на заданной высоте (плоскость). Раньше луч мыши упирался в пол под ногами, а пули летят
        /// на высоте дула (~2 м у крупной Велы) — сверху под углом это давало сдвиг.
        /// </summary>
        public bool TryGetCursorPoint(float height, out Vector3 point)
        {
            point = Vector3.zero;
            if (!TryGetMouseRay(out var ray))
                return false;
            var plane = new Plane(Vector3.up, new Vector3(0f, height, 0f));
            if (!plane.Raycast(ray, out float enter))
                return false;
            point = ray.GetPoint(enter);
            return true;
        }

        /// <summary>
        /// Что именно под курсором (один раз за кадр): враг, мишень, колонна, пол — точка на поверхности.
        /// Пропускаем саму героиню, невидимые стены, то, что у камеры растворяется (ближе ~12 м), бездну внизу и небо.
        /// </summary>
        private bool RaycastCursor(out Vector3 point, out bool enemy)
        {
            if (_cursorFrame != Time.frameCount)
            {
                _cursorFrame = Time.frameCount;
                _cursorHit = _cursorOnEnemy = false;
                if (TryGetMouseRay(out var ray))
                {
                    float near = Mathf.Min(12f, Vector3.Distance(ray.origin, transform.position) - 2f);
                    int count = Physics.RaycastNonAlloc(ray, AimHits, 400f, ~0, QueryTriggerInteraction.Ignore);
                    float best = float.MaxValue;
                    for (int i = 0; i < count; i++)
                    {
                        var hit = AimHits[i];
                        var hitCollider = hit.collider;
                        if (hitCollider == null || hit.distance >= best || hit.distance < near)
                            continue;
                        if (hitCollider.transform.root == transform.root)
                            continue;
                        float height = hit.point.y - transform.position.y;
                        if (height < -1.5f || height > 8f)
                            continue;

                        var damageable = hitCollider.GetComponentInParent<IDamageable>();
                        bool isEnemy = damageable != null && damageable.IsAlive && damageable.Team != _health.Team;
                        if (!isEnemy && hitCollider.GetComponentInParent<Renderer>() == null)
                            continue; // невидимая стена

                        best = hit.distance;
                        _cursorHit = true;
                        _cursorHitPoint = hit.point;
                        _cursorOnEnemy = isEnemy;
                    }
                }
            }

            point = _cursorHitPoint;
            enemy = _cursorOnEnemy;
            return _cursorHit;
        }

        /// <summary>
        /// Точка прицела: то, что под курсором (surface = true — стрелять прямо в неё), иначе — точка под курсором
        /// на высоте planeHeight (пуля пройдёт через курсор горизонтально).
        /// </summary>
        private bool TryGetAimTarget(float planeHeight, out Vector3 target, out bool surface)
        {
            surface = RaycastCursor(out target, out _);
            return surface || TryGetCursorPoint(planeHeight, out target);
        }

        private bool TryGetMouseAim(out Vector3 direction)
        {
            direction = Vector3.zero;
            if (!TryGetAimTarget(AimHeight, out var point, out _))
                return false;

            Vector3 delta = point - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < 0.01f)
                return false;

            direction = delta.normalized;
            return true;
        }

        /// <summary>
        /// Поворот для выстрела: пуля из дула (оно сбоку и выше центра) должна прийти в точку под прицелом.
        /// Дуло поворачивается вместе с героиней, поэтому направление уточняется за несколько шагов.
        /// </summary>
        private bool TryAimFromMuzzle(Vector3 muzzleLocal, out Vector3 direction, out Vector3 target, out bool surface)
        {
            direction = Vector3.zero;
            Vector3 scaledMuzzle = Vector3.Scale(transform.lossyScale, muzzleLocal);
            if (!TryGetAimTarget(transform.position.y + scaledMuzzle.y, out target, out surface))
                return false;

            Vector3 dir = target - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
                return false;
            dir.Normalize();

            for (int i = 0; i < 4; i++)
            {
                Vector3 origin = transform.position + Quaternion.LookRotation(dir) * scaledMuzzle;
                Vector3 toTarget = target - origin;
                toTarget.y = 0f;
                // Курсор почти на самой пушке — точнее не станет, оставляем последнее направление
                if (toTarget.sqrMagnitude < 0.36f)
                    break;
                dir = toTarget.normalized;
            }

            direction = dir;
            return true;
        }

        private void RotateTowards(Vector3 direction, float dt)
        {
            Quaternion target = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
        }

        // =====================================================================
        // Визуал-заглушка и Animator
        // =====================================================================

        private static void SetTrail(TrailRenderer trail, bool emitting)
        {
            if (trail != null)
                trail.emitting = emitting;
        }

        private void CacheAnimatorParameters()
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            foreach (var p in animator.parameters)
            {
                if (p.nameHash == SpeedHash) _hasSpeed = true;
                else if (p.nameHash == AttackHash) _hasAttack = true;
                else if (p.nameHash == DashHash) _hasDash = true;
                else if (p.nameHash == HitHash) _hasHit = true;
                else if (p.nameHash == DeadHash) _hasDead = true;
                else if (p.nameHash == LocoScaleHash) _hasLocoScale = true;
                else if (p.nameHash == GroundedHash) _hasGrounded = true;
                else if (p.nameHash == ShootHash) _hasShoot = true;
                else if (p.nameHash == JumpHash) _hasJump = true;
            }
        }

        private void UpdateAnimator(float dt)
        {
            // Скорость в «размерах модели»: крупная Вела делает шаг длиннее
            float speed = _planarVelocity.magnitude / _animScale;
            if (_hasSpeed)
                animator.SetFloat(SpeedHash, speed, 0.05f, dt);
            if (_hasLocoScale)
            {
                float scale = speed > animationRunSpeed ? Mathf.Min(speed / animationRunSpeed, maxLocomotionScale) : 1f;
                animator.SetFloat(LocoScaleHash, scale);
            }
            if (_hasGrounded)
                animator.SetBool(GroundedHash, _state != State.Launched && _ungroundedTime < 0.15f);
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

            visual.localScale = Vector3.Lerp(visual.localScale, _visualBaseScale, 1f - Mathf.Exp(-14f * dt));

            if (_state == State.Held)
                return; // вращение задаёт UpdateHeld

            Quaternion targetRotation;
            if (_state == State.Dead)
            {
                targetRotation = _visualBaseRotation * Quaternion.Euler(-90f, 0f, 0f);
            }
            else if (_state == State.Launched)
            {
                targetRotation = _visualBaseRotation * Quaternion.Euler(-35f, 0f, 0f);
            }
            else
            {
                float lean = Mathf.Clamp01(_planarVelocity.magnitude / Mathf.Max(0.01f, runSpeed)) * 12f;
                targetRotation = _visualBaseRotation * Quaternion.Euler(lean, 0f, 0f);
            }

            visual.localRotation = Quaternion.Slerp(visual.localRotation, targetRotation, 1f - Mathf.Exp(-12f * dt));
        }
    }
}
