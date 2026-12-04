using System;
using System.Collections.Generic;
using UnityEngine;

namespace Adilet
{
    public enum AttackStep
    {
        None,
        Telegraph,
        Active,
        Recovery
    }

    /// <summary>Фаза боя: с какого HP начинается и какие атаки в ней доступны.</summary>
    [Serializable]
    public class BossPhase
    {
        public string name = "Phase";

        [Tooltip("Фаза начинается, когда доля HP босса опускается до этого значения. У первой фазы = 1.")]
        [Range(0f, 1f)] public float healthThreshold = 1f;

        public List<BossAttack> attacks = new();

        [Min(0.1f)] public float moveSpeedMultiplier = 1f;

        [Tooltip("Больше 1 = телеграфы и восстановление короче.")]
        [Min(0.1f)] public float attackSpeedMultiplier = 1f;
    }

    /// <summary>
    /// Мозг босса: стейт-машина (Idle → Chase ⇄ Attack, PhaseChange, Dead),
    /// выбор атак по фазе, дистанции, кулдауну и весу, зоны удара под атаку.
    /// Визуал, телеграфы и арена слушают его события и свойства.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(Health))]
    public class BossBrain : MonoBehaviour, IBossBar
    {
        [Header("Фазы (по порядку)")]
        [SerializeField] private List<BossPhase> phases = new();

        [Header("Движение")]
        [SerializeField] private float moveSpeed = 4.5f;
        [SerializeField] private float turnSpeed = 300f;
        [SerializeField] private float stoppingDistance = 2.8f;
        [SerializeField] private float gravity = -25f;

        [Header("Ритм боя")]
        [Tooltip("Пауза в Chase перед выбором следующей атаки.")]
        [SerializeField] private float minTimeBetweenAttacks = 0.4f;
        [SerializeField] private float phaseChangeDuration = 1.5f;

        [Header("Зоны удара (дочерние объекты)")]
        [Tooltip("Hitbox с CapsuleCollider — для круглых атак.")]
        [SerializeField] private Hitbox circleHitbox;
        [Tooltip("Hitbox с BoxCollider — для прямоугольных атак.")]
        [SerializeField] private Hitbox boxHitbox;

        [Header("Ссылки")]
        [Tooltip("Цель. Если пусто — ищется TestPlayer в сцене.")]
        [SerializeField] private Transform target;
        [SerializeField] private Animator animator;
        [Tooltip("Визуальная часть для заглушек анимаций.")]
        [SerializeField] private Transform visual;

        // ---- События ----
        public event Action<string> StateChanged;
        public event Action<BossAttack> TelegraphStarted;
        public event Action<BossAttack> AttackStarted;
        public event Action<BossAttack> AttackEnded;
        public event Action<int> PhaseChanged;
        public event Action Defeated;

        // ---- Состояние для UI, телеграфов и отладки ----
        public Health Health => _health;
        public Transform Target => target;
        public int PhaseIndex { get; private set; }
        /// <summary>Имя для полосы HUD берётся из настроек HUD.</summary>
        public string BarTitle => null;
        public int PhaseCount => phases.Count;

        /// <summary>С какой доли здоровья начинается фаза index (для отметок на полосе HP).</summary>
        public float GetPhaseThreshold(int index) =>
            index >= 0 && index < phases.Count ? phases[index].healthThreshold : 1f;
        public BossPhase CurrentPhase => phases.Count > 0 ? phases[Mathf.Clamp(PhaseIndex, 0, phases.Count - 1)] : null;
        public string StateName => _machine?.Current?.Name ?? "-";
        public bool FightStarted { get; private set; }
        public bool IsDead => _machine != null && _machine.Current == _dead;
        public BossAttack CurrentAttack { get; private set; }
        public AttackStep CurrentStep { get; private set; }
        public float StepProgress { get; private set; }

        /// <summary>Игрок-цель (если цель — TestPlayer).</summary>
        public TestPlayer TargetPlayer { get; private set; }

        /// <summary>Босс в полёте (прыжок/падение): гравитация и коллизии выключены.</summary>
        public bool IsFlying { get; private set; }

        /// <summary>Центр зоны атаки в мире, если атака сама его задаёт (например, место приземления).</summary>
        public Vector3? AreaCenterOverride { get; private set; }

        /// <summary>Рабочие точки для особых атак (откуда прыгнул, куда приземлится).</summary>
        public Vector3 AttackOrigin { get; set; }
        public Vector3 AttackTarget { get; set; }

        internal float TurnSpeed => turnSpeed;
        internal float MinTimeBetweenAttacks => minTimeBetweenAttacks;
        internal float PhaseChangeDuration => phaseChangeDuration;

        private CharacterController _controller;
        private Health _health;
        private IDamageable _targetDamageable;

        private BossStateMachine _machine;
        private BossIdleState _idle;
        private BossChaseState _chase;
        private BossAttackState _attack;
        private BossPhaseChangeState _phaseChange;
        private BossDeadState _dead;

        private readonly Dictionary<BossAttack, float> _readyTime = new();
        private readonly List<BossAttack> _candidates = new();
        private readonly HashSet<int> _animatorParameters = new();

        private Vector3 _pendingMove;

        // Внешние силы: отброс и замедление (например, супер-лазер Велы)
        private Vector3 _push;
        private float _slowFactor = 1f, _slowTimer;
        private float _verticalVelocity;

        private Vector3 _visualBaseScale = Vector3.one;
        private Vector3 _visualBasePosition;
        private Quaternion _visualBaseRotation = Quaternion.identity;

        // =====================================================================
        // Жизненный цикл
        // =====================================================================

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<Health>();

            if (animator == null)
                animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.runtimeAnimatorController != null)
                foreach (var p in animator.parameters)
                    _animatorParameters.Add(p.nameHash);

            if (visual != null)
            {
                _visualBaseScale = visual.localScale;
                _visualBasePosition = visual.localPosition;
                _visualBaseRotation = visual.localRotation;
            }

            if (circleHitbox != null) circleHitbox.SetTeam(_health.Team);
            if (boxHitbox != null) boxHitbox.SetTeam(_health.Team);

            if (phases.Count == 0)
                Debug.LogWarning($"[{name}] У босса нет фаз — он не будет атаковать.", this);

            _idle = new BossIdleState(this);
            _chase = new BossChaseState(this);
            _attack = new BossAttackState(this);
            _phaseChange = new BossPhaseChangeState(this);
            _dead = new BossDeadState(this);

            _machine = new BossStateMachine();
            _machine.Changed += state => StateChanged?.Invoke(state?.Name);
            _machine.ChangeState(_idle);
        }

        private void OnEnable()
        {
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
        }

        private void OnDisable()
        {
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
        }

        private void Start()
        {
            if (target == null)
            {
                var player = FindAnyObjectByType<TestPlayer>();
                if (player != null)
                    target = player.transform;
            }

            SetTarget(target);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            _machine.Tick(dt);

            if (!IsFlying)
            {
                if (_controller.isGrounded && _verticalVelocity < 0f)
                    _verticalVelocity = -2f;
                _verticalVelocity += gravity * dt;

                // Замедление гасит собственное движение, отброс добавляется сверху
                if (_slowTimer > 0f)
                    _pendingMove *= _slowFactor;
                _controller.Move(_pendingMove + _push * dt + Vector3.up * (_verticalVelocity * dt));
            }
            _pendingMove = Vector3.zero;
            _push = Vector3.MoveTowards(_push, Vector3.zero, 20f * dt);
            if (_slowTimer > 0f)
            {
                _slowTimer -= dt;
                if (_slowTimer <= 0f)
                    _slowFactor = 1f;
            }

            UpdateVisual(dt);
        }

        // =====================================================================
        // Публичное API (арена, отладка)
        // =====================================================================

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            _targetDamageable = target != null ? target.GetComponentInParent<IDamageable>() : null;
            TargetPlayer = target != null ? target.GetComponentInParent<TestPlayer>() : null;
        }

        public void StartFight()
        {
            if (IsDead)
                return;

            FightStarted = true;
            if (_machine.Current == _idle)
                _machine.ChangeState(_chase);
        }

        public void ForceNextPhase()
        {
            if (IsDead || PhaseIndex + 1 >= phases.Count)
                return;

            FightStarted = true;
            _machine.ChangeState(_phaseChange);
        }

        public void Kill()
        {
            if (IsDead)
                return;

            _health.Invulnerable = false;
            _health.TakeDamage(new DamageInfo(_health.Current, null, Team.Neutral, transform.position, Vector3.zero));
        }

        /// <summary>Вернуть босса на место. keepHealth — не восстанавливать здоровье и фазу (героиня погибла).</summary>
        public void ResetBoss(Vector3 position, Quaternion rotation, bool keepHealth = false)
        {
            _machine.ChangeState(_idle);
            EndFlight();
            AreaCenterOverride = null;

            _controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = true;

            if (!keepHealth)
            {
                _health.ResetHealth();
                PhaseIndex = 0;
            }
            _health.Invulnerable = false;

            FightStarted = false;
            _readyTime.Clear();
            _verticalVelocity = 0f;
            _pendingMove = Vector3.zero;
            _push = Vector3.zero;
            _slowTimer = 0f;
            _slowFactor = 1f;
            SetAttackStep(null, AttackStep.None, 0f);

            if (visual != null)
            {
                visual.localScale = _visualBaseScale;
                visual.localPosition = _visualBasePosition;
                visual.localRotation = _visualBaseRotation;
            }
        }

        // =====================================================================
        // API для состояний
        // =====================================================================

        // ---- Полёт (прыжки, падение с неба) ----

        public void BeginFlight()
        {
            if (IsFlying)
                return;
            IsFlying = true;
            _controller.enabled = false;
            _verticalVelocity = 0f;
        }

        public void SetFlightPosition(Vector3 position)
        {
            transform.position = position;
        }

        public void EndFlight()
        {
            if (!IsFlying)
                return;
            IsFlying = false;
            _controller.enabled = true;
            _verticalVelocity = -2f;
        }

        internal void SetAreaCenter(Vector3? worldCenter) => AreaCenterOverride = worldCenter;

        internal bool TargetAlive =>
            target != null && (_targetDamageable == null || _targetDamageable.IsAlive);

        internal float DistanceToTarget()
        {
            if (target == null)
                return float.MaxValue;

            Vector3 delta = target.position - transform.position;
            delta.y = 0f;
            return delta.magnitude;
        }

        internal void FaceTarget(float degreesPerSecond, float dt)
        {
            if (target == null)
                return;

            Vector3 delta = target.position - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < 0.0001f)
                return;

            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.LookRotation(delta), degreesPerSecond * dt);
        }

        internal void MoveTowardsTarget(float dt)
        {
            if (DistanceToTarget() <= stoppingDistance)
                return;

            float multiplier = CurrentPhase != null ? CurrentPhase.moveSpeedMultiplier : 1f;
            Move(transform.forward * (moveSpeed * multiplier), dt);
        }

        internal void Move(Vector3 velocity, float dt)
        {
            _pendingMove += velocity * dt;
        }

        /// <summary>Оттолкнуть (скорость гаснет сама). В полёте не действует.</summary>
        public void Push(Vector3 velocity)
        {
            velocity.y = 0f;
            if (velocity.sqrMagnitude > _push.sqrMagnitude)
                _push = velocity;
        }

        /// <summary>Замедлить собственное движение: factor 0..1 на duration секунд.</summary>
        public void ApplySlow(float factor, float duration)
        {
            _slowFactor = Mathf.Min(_slowTimer > 0f ? _slowFactor : 1f, Mathf.Clamp01(factor));
            _slowTimer = Mathf.Max(_slowTimer, duration);
        }

        internal bool TryPickAttack(out BossAttack attack)
        {
            attack = null;
            var phase = CurrentPhase;
            if (phase == null || target == null)
                return false;

            float distance = DistanceToTarget();
            float now = Time.time;
            float totalWeight = 0f;
            _candidates.Clear();

            foreach (var candidate in phase.attacks)
            {
                if (candidate == null)
                    continue;
                if (distance < candidate.minRange || distance > candidate.maxRange)
                    continue;
                if (_readyTime.TryGetValue(candidate, out float readyAt) && now < readyAt)
                    continue;

                _candidates.Add(candidate);
                totalWeight += candidate.weight;
            }

            if (_candidates.Count == 0)
                return false;

            float roll = UnityEngine.Random.value * totalWeight;
            foreach (var candidate in _candidates)
            {
                roll -= candidate.weight;
                if (roll <= 0f)
                {
                    attack = candidate;
                    return true;
                }
            }

            attack = _candidates[_candidates.Count - 1];
            return true;
        }

        internal void BeginAttack(BossAttack attack)
        {
            _attack.Setup(attack);
            _machine.ChangeState(_attack);
        }

        internal void ReturnToChase() => _machine.ChangeState(_chase);

        internal void MarkAttackUsed(BossAttack attack) =>
            _readyTime[attack] = Time.time + attack.cooldown;

        internal void SetAttackStep(BossAttack attack, AttackStep step, float progress)
        {
            CurrentAttack = attack;
            CurrentStep = step;
            StepProgress = progress;
        }

        /// <summary>Подгоняет коллайдер зоны удара под форму и размер атаки.</summary>
        internal void ConfigureHitbox(BossAttack attack)
        {
            if (attack.shape == AttackShape.Circle)
            {
                if (circleHitbox == null)
                    return;

                // Вертикальная капсула высотой 2R+2: в зоне 0..2 м над полом это ровный цилиндр радиуса R
                circleHitbox.transform.localPosition = new Vector3(0f, 0f, attack.forwardOffset);
                var capsule = circleHitbox.GetComponent<CapsuleCollider>();
                if (capsule != null)
                {
                    capsule.direction = 1;
                    capsule.radius = attack.radius;
                    capsule.height = attack.radius * 2f + 2f;
                    capsule.center = new Vector3(0f, 1f, 0f);
                }
            }
            else
            {
                if (boxHitbox == null)
                    return;

                boxHitbox.transform.localPosition = new Vector3(0f, 1f, attack.forwardOffset + attack.length * 0.5f);
                var box = boxHitbox.GetComponent<BoxCollider>();
                if (box != null)
                {
                    box.center = Vector3.zero;
                    box.size = new Vector3(attack.width, 2.5f, attack.length);
                }
            }
        }

        internal void ActivateHitbox(BossAttack attack)
        {
            // Атака сама задала центр (место приземления) — ставим круглую зону туда
            if (attack.shape == AttackShape.Circle && circleHitbox != null && AreaCenterOverride.HasValue)
            {
                Vector3 center = AreaCenterOverride.Value;
                circleHitbox.transform.position = new Vector3(center.x, transform.position.y, center.z);
            }

            var hitbox = attack.shape == AttackShape.Circle ? circleHitbox : boxHitbox;
            if (hitbox != null)
                hitbox.Activate(attack.damage);
            else
                Debug.LogWarning($"[{name}] Нет Hitbox для формы {attack.shape}.", this);
        }

        internal void DeactivateHitboxes()
        {
            if (circleHitbox != null) circleHitbox.Deactivate();
            if (boxHitbox != null) boxHitbox.Deactivate();
        }

        internal void PlayAnimation(string trigger)
        {
            if (animator == null || string.IsNullOrEmpty(trigger))
                return;

            int hash = Animator.StringToHash(trigger);
            if (_animatorParameters.Contains(hash))
                animator.SetTrigger(hash);
        }

        internal void AdvancePhase()
        {
            PhaseIndex = Mathf.Min(PhaseIndex + 1, Mathf.Max(0, phases.Count - 1));
            PhaseChanged?.Invoke(PhaseIndex);
            Debug.Log($"[{name}] Фаза {PhaseIndex + 1}: {CurrentPhase?.name}");
        }

        internal void HandleDeath()
        {
            DeactivateHitboxes();
            SetAttackStep(null, AttackStep.None, 0f);
            Debug.Log($"[{name}] Босс побеждён!");
            Defeated?.Invoke();
        }

        internal void RaiseTelegraphStarted(BossAttack attack) => TelegraphStarted?.Invoke(attack);
        internal void RaiseAttackStarted(BossAttack attack) => AttackStarted?.Invoke(attack);
        internal void RaiseAttackEnded(BossAttack attack) => AttackEnded?.Invoke(attack);

        // =====================================================================
        // Реакции на Health
        // =====================================================================

        private void OnDamaged(DamageInfo info)
        {
            if (IsDead || _machine.Current == _phaseChange)
                return;

            // Удар по спящему боссу будит его
            if (!FightStarted)
                StartFight();

            int next = PhaseIndex + 1;
            if (_health.IsAlive && next < phases.Count && _health.Normalized <= phases[next].healthThreshold)
            {
                _machine.ChangeState(_phaseChange);
                return;
            }

            PunchVisual(new Vector3(1.06f, 0.94f, 1.06f));
        }

        private void OnDied()
        {
            _machine.ChangeState(_dead);
        }

        // =====================================================================
        // Заглушки анимаций (пока нет Animator)
        // =====================================================================

        private void PunchVisual(Vector3 multiplier)
        {
            if (visual != null)
                visual.localScale = Vector3.Scale(_visualBaseScale, multiplier);
        }

        private void UpdateVisual(float dt)
        {
            if (visual == null)
                return;

            Vector3 targetScale = _visualBaseScale;
            Vector3 targetPosition = _visualBasePosition;
            Quaternion targetRotation = _visualBaseRotation;

            if (IsDead)
            {
                targetRotation = _visualBaseRotation * Quaternion.Euler(-80f, 0f, 0f);
            }
            else if (CurrentStep == AttackStep.Telegraph)
            {
                // Замах: босс приседает, пока заполняется зона
                targetScale = Vector3.Scale(_visualBaseScale,
                    Vector3.Lerp(Vector3.one, new Vector3(1.12f, 0.85f, 1.12f), StepProgress));
            }
            else if (CurrentStep == AttackStep.Active)
            {
                targetScale = Vector3.Scale(_visualBaseScale, new Vector3(0.9f, 1.15f, 0.9f));
            }

            float k = 1f - Mathf.Exp(-16f * dt);
            visual.localScale = Vector3.Lerp(visual.localScale, targetScale, k);

            if (_machine.Current == _phaseChange)
                visual.localPosition = targetPosition + UnityEngine.Random.insideUnitSphere * 0.12f;
            else
                visual.localPosition = Vector3.Lerp(visual.localPosition, targetPosition, k);

            visual.localRotation = Quaternion.Slerp(visual.localRotation, targetRotation, 1f - Mathf.Exp(-4f * dt));
        }
    }
}
