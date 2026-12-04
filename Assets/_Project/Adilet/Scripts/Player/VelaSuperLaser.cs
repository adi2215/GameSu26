using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Супер-атака Велы — аниме-лазер из пушки.
    ///   Режим «одним нажатием» (oneClick, по умолчанию): нажал Q — короткий автоматический сбор энергии
    ///     и сразу выстрел полной силы. Иначе — зажать и отпустить, как описано ниже.
    ///   Зажать Q (геймпад: LT) — заряд: энергия стягивается в дуло (искры летят внутрь, растёт шар,
    ///     крутятся кольца, бьют молнии, под ногами руна, экран «втягивается», камера подъезжает).
    ///     Вела замедляется и поворачивается к курсору. Рывок отменяет заряд.
    ///   Отпустить — время почти замирает, у дула вспыхивает четырёхконечная звезда с бликами,
    ///     затем импакт-кадры (чёрно-белые, через раз негатив, линии скорости) и лазер.
    ///     Луч можно медленно вести мышью, он пробивает врагов и останавливается о стены.
    ///   Потом перезарядка (полоска внизу справа).
    /// Сила, длительность и толщина луча зависят от заряда (минимум minCharge).
    /// </summary>
    [RequireComponent(typeof(TestPlayer))]
    public class VelaSuperLaser : MonoBehaviour
    {
        private enum Phase { Ready, Charging, Firing, Cooldown }

        [Header("Заряд")]
        [Tooltip("Одно нажатие Q: быстрый автоматический заряд и выстрел полной силы.")]
        [SerializeField] private bool oneClick = true;
        [Tooltip("Сколько длится автоматический заряд в режиме одного нажатия.")]
        [SerializeField] private float quickChargeTime = 0.35f;
        [SerializeField] private float fullChargeTime = 1.4f;
        [SerializeField, Range(0f, 1f)] private float minCharge = 0.3f;
        [SerializeField, Range(0f, 1f)] private float chargeMoveSpeed = 0.35f;
        [SerializeField] private float chargeTurnSpeed = 540f;

        [Header("Лазер (значения при минимальном и полном заряде)")]
        [SerializeField] private Vector2 beamDuration = new(0.7f, 1.6f);
        [SerializeField] private Vector2 beamWidth = new(0.7f, 1.6f);
        [SerializeField] private Vector2 damagePerTick = new(2.5f, 4.5f);
        [SerializeField] private float tickInterval = 0.08f;
        [SerializeField] private float maxLength = 45f;
        [Tooltip("Как быстро луч поворачивается за курсором (градусов в секунду).")]
        [SerializeField] private float beamTurnSpeed = 110f;
        [SerializeField] private float recoil = 3f;
        [SerializeField] private float cooldown = 4f;

        [Header("Удар по врагам")]
        [Tooltip("С какой скоростью луч отталкивает босса.")]
        [SerializeField] private float enemyPush = 9f;
        [Tooltip("Пока луч попадает, босс двигается медленнее (множитель).")]
        [SerializeField, Range(0f, 1f)] private float enemySlow = 0.3f;

        [Header("Камера")]
        [Tooltip("Камера отъезжает назад, пока бьёт лазер.")]
        [SerializeField] private float firingCameraDistance = 27f;
        [SerializeField] private float firingCameraPitch = 34f;

        [Header("Цвета")]
        [SerializeField] private Color energyColor = new(0.45f, 0.85f, 1f);
        [SerializeField] private Color accentColor = new(1f, 0.4f, 0.85f);

        [Header("Материалы (шейдер Adilet/Glow)")]
        [SerializeField] private Material glowMaterial;
        [SerializeField] private Material overlayMaterial;

        [Header("Интерфейс")]
        [SerializeField] private bool showMeter = true;

        public bool IsBusy => _phase is Phase.Charging or Phase.Firing;

        /// <summary>Супер-атака ещё не изучена: Q не работает, полоски нет (SuperTutorial снимает).</summary>
        public bool Locked { get; set; }

        /// <summary>Разрешить Q, даже когда идёт киношный план камеры (урок).</summary>
        public bool IgnoreCameraShots { get; set; }

        /// <summary>Если задано — заряд и луч наводятся на эту цель, а не за курсором (урок).</summary>
        public Transform AimTarget { get; set; }

        /// <summary>Начать заряд без нажатия Q (автовыстрел на уроке). false — сейчас нельзя.</summary>
        public bool ForceStart()
        {
            if (_phase != Phase.Ready || !_player.InputEnabled || _player.IsStunnedOrHelpless || _player.IsDashing)
                return false;
            BeginCharge();
            return true;
        }

        private Vector3 AimDirection()
        {
            if (AimTarget != null)
            {
                Vector3 to = AimTarget.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    return to.normalized;
            }
            return _player.GetAimDirection();
        }
        public float ChargeAmount => _charge;
        public float CooldownLeft => _phase == Phase.Cooldown ? _cooldownTimer : 0f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EdgeId = Shader.PropertyToID("_EdgePower");
        private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");

        private TestPlayer _player;
        private InputAction _super;
        private Phase _phase = Phase.Ready;
        private float _charge;
        private bool _fullReached;
        private float _cooldownTimer;
        private bool _slowMotion;
        private int _shotId;

        // Заряд
        private Transform _chargeRoot;
        private MeshRenderer _orb, _orbCore, _halo, _halo2, _rune;
        private ParticleSystem _particles;
        private LineRenderer[] _arcs;
        private float _arcTimer, _dustTimer, _sparkTimer;

        // Луч
        private Transform _beamRoot;
        private MeshRenderer _beamOuter, _beamCore, _beamMuzzle, _beamEnd;
        private bool _beamActive;
        private Vector3 _beamDir = Vector3.forward;
        private float _beamLength, _beamWidthNow;
        private readonly RaycastHit[] _rayHits = new RaycastHit[32];
        private readonly HashSet<IDamageable> _hitThisTick = new();

        // Пушка: подсветка
        private Renderer[] _cannonRenderers;
        private float[] _cannonBaseEmission;
        private MaterialPropertyBlock _block;
        private float _readyFlash;

        private readonly List<Material> _materials = new();
        private GUIStyle _labelStyle, _statusStyle, _keyStyle;

        // =====================================================================
        // Жизненный цикл
        // =====================================================================

        private void Awake()
        {
            _player = GetComponent<TestPlayer>();
            _block = new MaterialPropertyBlock();
            _super = TestInput.CreateButton("Super", "<Keyboard>/q", "<Gamepad>/leftTrigger");
            GlowFx.Init(glowMaterial, overlayMaterial);
        }

        private void Start()
        {
            BuildChargeVisuals();
            BuildBeamVisuals();
            FindCannon();
            SetChargeVisible(false);
            SetBeamVisible(false);
        }

        private void OnEnable() => _super.Enable();

        private void OnDisable()
        {
            _super.Disable();
            if (_slowMotion)
            {
                Time.timeScale = 1f;
                _slowMotion = false;
            }
        }

        private void OnDestroy()
        {
            _super?.Dispose();
            foreach (var m in _materials)
                if (m != null)
                    Destroy(m);
            // Эти объекты живут в корне сцены
            if (_rune != null)
                Destroy(_rune.gameObject);
            if (_beamRoot != null)
                Destroy(_beamRoot.gameObject);
        }

        // =====================================================================
        // Логика
        // =====================================================================

        private void Update()
        {
            float dt = Time.deltaTime;

            switch (_phase)
            {
                case Phase.Ready:
                    if (_super.WasPressedThisFrame() && CanStart())
                        BeginCharge();
                    break;

                case Phase.Charging:
                    UpdateCharge(dt);
                    break;

                case Phase.Cooldown:
                    _cooldownTimer -= dt;
                    if (_cooldownTimer <= 0f)
                    {
                        _phase = Phase.Ready;
                        ReadyPing();
                    }
                    break;
            }
        }

        private bool CanStart() =>
            !Locked && _player.InputEnabled && _player.IsFree && !GameHud.DialogueActive && !UpgradeCardsUI.IsOpen &&
            (IgnoreCameraShots || !TopDownCamera.ShotActive);

        private void BeginCharge()
        {
            _phase = Phase.Charging;
            _charge = 0f;
            _fullReached = false;

            _player.AttacksLocked = true;
            _player.FacingLocked = true;
            _player.MoveSpeedMultiplier = chargeMoveSpeed;

            SetChargeVisible(true);
            _particles.Play();
            _shotId = TopDownCamera.PlayShot(pitch: 40f, distance: 15f, sharpness: oneClick ? 3f : 1.2f);
            ImpactVfx.Dust(transform.position, 1.2f, 8);
        }

        private void UpdateCharge(float dt)
        {
            // Рывок, удар по Веле, катсцена — заряд сбрасывается
            if (!_player.InputEnabled || _player.IsStunnedOrHelpless || _player.IsDashing)
            {
                CancelCharge();
                return;
            }

            float chargeTime = oneClick ? quickChargeTime : fullChargeTime;
            _charge = Mathf.MoveTowards(_charge, 1f, dt / Mathf.Max(0.05f, chargeTime));
            _player.FaceDirection(AimDirection(), oneClick ? chargeTurnSpeed * 2f : chargeTurnSpeed);

            if (!_fullReached && _charge >= 1f)
            {
                _fullReached = true;
                FullChargePing();
            }

            // Одно нажатие: как только заряд полный — выстрел
            if (oneClick)
            {
                if (_charge >= 1f)
                    StartCoroutine(FireRoutine(1f));
                return;
            }

            if (!_super.IsPressed())
            {
                if (_charge >= minCharge)
                    StartCoroutine(FireRoutine(_charge));
                else
                    CancelCharge();
            }
        }

        private void CancelCharge()
        {
            Vector3 m = _player.MuzzlePosition;
            GlowFx.Glow(m, 1.2f, energyColor * 1.5f, 0.2f);
            ImpactVfx.Dust(m, 0.4f, 4);
            SetChargeVisible(false);
            ReleasePlayer();
            TopDownCamera.ClearShot(2f, _shotId);
            _phase = Phase.Ready;
            _charge = 0f;
        }

        private void ReleasePlayer()
        {
            _player.AttacksLocked = false;
            _player.DashLocked = false;
            _player.FacingLocked = false;
            _player.MoveSpeedMultiplier = 1f;
        }

        private void FullChargePing()
        {
            Vector3 m = _player.MuzzlePosition;
            GlowFx.Star(m, 2.4f, Color.white * 4f, 0.3f, false, 90f);
            GlowFx.Ring(m, Vector3.zero, 0.3f, 3f, energyColor * 3f, 0.35f);
            ScreenFx.Pulse(split: 6f, chromatic: 1f, duration: 0.3f, worldCenter: m);
            HitFlashVolume.PulseAll(0.3f);
            TopDownCamera.Shake(0.3f);
        }

        private void ReadyPing()
        {
            _readyFlash = 1f;
            Vector3 m = _player.MuzzlePosition;
            GlowFx.Star(m, 1.1f, energyColor * 3f, 0.2f, false, 45f);
        }

        // =====================================================================
        // Выстрел
        // =====================================================================

        private IEnumerator FireRoutine(float power)
        {
            _phase = Phase.Firing;
            _player.AttacksLocked = true;
            _player.DashLocked = true;
            _player.FacingLocked = true;
            _player.MoveSpeedMultiplier = 0f;
            _player.Health.Invulnerable = true;
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _player.PlayShootAnimation();

            Vector3 m = _player.MuzzlePosition;
            Vector3 dir = Flat(transform.forward);

            // 1. Замирание и четырёхконечная звезда у дула
            _slowMotion = true;
            Time.timeScale = 0.05f;
            SetChargeVisible(false);

            float starSize = Mathf.Lerp(5f, 11f, power);
            GlowFx.Star(m, starSize, Color.white * 6f, 0.5f, true, 45f);
            GlowFx.Star(m, starSize * 0.55f, energyColor * 6f, 0.45f, true, -30f, 45f);
            GlowFx.Flare(m, starSize * 2.6f, 0.35f, energyColor * 4f, 0.45f, 0f);
            GlowFx.Flare(m, starSize * 1.6f, 0.25f, accentColor * 3f, 0.4f, 90f);
            GlowFx.Ring(m, Vector3.zero, 0.2f, starSize * 0.6f, Color.white * 3f, 0.3f, default, true, true);
            GlowFx.Glow(m, starSize * 0.5f, energyColor * 2f, 0.4f, true);
            ScreenFx.Pulse(chromatic: 1f, lens: 0.5f, duration: 0.25f, worldCenter: m);

            float wait = 0f;
            float freeze = 0.16f + 0.06f * power;
            while (wait < freeze)
            {
                wait += Time.unscaledDeltaTime;
                yield return null;
            }
            Time.timeScale = 1f;
            _slowMotion = false;

            // 2. Импакт-кадры и залп; камера отъезжает назад
            m = _player.MuzzlePosition;
            _shotId = TopDownCamera.PlayShot(firingCameraPitch, firingCameraDistance, sharpness: 2.5f);
            ScreenFx.ImpactFrames(power > 0.85f ? 4 : 2, 0.05f, true, 0.85f, m);
            ScreenFx.Pulse(radial: 0.32f, split: 18f, chromatic: 1f, motion: 1f, lens: -0.6f, white: 0.35f * power,
                duration: 1.1f, worldCenter: m);
            HitFlashVolume.PulseAll(1f);
            TopDownCamera.Shake(1f);
            GlowFx.Orb(m, 3.5f * power + 1f, Color.white * 5f, 0.25f);
            GlowFx.Ring(m, dir, 0.5f, 5f, energyColor * 4f, 0.4f, dir * 6f, true);
            ImpactVfx.Dust(transform.position, 2.5f, 20);
            _player.Push(-dir * (recoil * 3f));

            float duration = Mathf.Lerp(beamDuration.x, beamDuration.y, power);
            float width = Mathf.Lerp(beamWidth.x, beamWidth.y, power);
            float damage = Mathf.Lerp(damagePerTick.x, damagePerTick.y, power);

            _beamActive = true;
            SetBeamVisible(true);
            float time = 0f, tick = 0f, ringTimer = 0f, endTimer = 0f;
            _beamDir = dir;
            _beamLength = MeasureBeam(m, dir);

            while (time < duration && !_player.IsDead)
            {
                float dt = Time.deltaTime;
                time += dt;

                // Луч медленно ведётся за курсором
                Vector3 aim = AimTarget != null ? AimDirection() : _player.InputEnabled ? _player.GetAimDirection() : transform.forward;
                _player.FaceDirection(aim, beamTurnSpeed);
                dir = Flat(transform.forward);
                m = _player.MuzzlePosition;

                float grow = Mathf.Clamp01(time / 0.06f);
                float fade = time > duration - 0.2f ? Mathf.Max(0.15f, (duration - time) / 0.2f) : 1f;
                _beamWidthNow = width * grow * fade * (1f + 0.08f * Mathf.Sin(time * 70f) + Random.Range(-0.04f, 0.04f));
                _beamDir = dir;
                _beamLength = MeasureBeam(m, dir);
                Vector3 end = m + dir * _beamLength;

                tick -= dt;
                if (tick <= 0f)
                {
                    tick = tickInterval;
                    DamageTick(m, dir, _beamLength, width * 0.85f, damage);
                }

                // Кольца бегут вдоль луча
                ringTimer -= dt;
                if (ringTimer <= 0f)
                {
                    ringTimer = 0.06f;
                    GlowFx.Ring(m + dir * Random.Range(0.6f, 2.5f), dir, width * 0.4f, width * 1.7f,
                        (Random.value < 0.3f ? accentColor : energyColor) * 3f, 0.3f, dir * 28f);
                }

                // Попадание в конце луча
                endTimer -= dt;
                if (endTimer <= 0f)
                {
                    endTimer = 0.05f;
                    ImpactVfx.Hit(end, -dir, energyColor, 6);
                    GlowFx.Ring(end, Vector3.zero, width * 0.5f, width * 2.6f, energyColor * 2.5f, 0.2f);
                    if (Random.value < 0.4f)
                        ImpactVfx.Dust(new Vector3(end.x, transform.position.y, end.z), 1.2f, 3);
                }

                ScreenFx.Pulse(radial: 0.12f, split: 5f, chromatic: 0.5f, duration: 0.15f, worldCenter: m);
                TopDownCamera.Shake(dt * 2.2f);
                _player.Push(-dir * recoil);
                yield return null;
            }

            // 3. Луч гаснет, из дула пар
            _beamActive = false;
            SetBeamVisible(false);
            m = _player.MuzzlePosition;
            GlowFx.Star(m, 1.6f, energyColor * 3f, 0.25f, false, 45f);
            ImpactVfx.Dust(m, 0.5f, 6);

            ReleasePlayer();
            _player.Health.Invulnerable = false;
            TopDownCamera.ClearShot(1.5f, _shotId);

            _phase = Phase.Cooldown;
            _cooldownTimer = cooldown;
            _charge = 0f;
        }

        private float MeasureBeam(Vector3 origin, Vector3 direction)
        {
            float best = maxLength;
            int count = Physics.RaycastNonAlloc(origin, direction, _rayHits, maxLength, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = _rayHits[i];
                var col = hit.collider;
                if (col.transform.IsChildOf(transform))
                    continue;
                if (col.GetComponentInParent<IDamageable>() != null)
                    continue; // пробивает врагов и мишени
                if (hit.rigidbody != null && !hit.rigidbody.isKinematic)
                    continue; // куски желе и прочее — насквозь
                if (col.GetComponent<Renderer>() == null)
                    continue; // невидимые стенки арены
                if (hit.distance < best)
                    best = hit.distance;
            }
            return Mathf.Max(0.5f, best);
        }

        private void DamageTick(Vector3 origin, Vector3 direction, float length, float radius, float damage)
        {
            _hitThisTick.Clear();
            var hits = Physics.SphereCastAll(origin, radius, direction, length, ~0, QueryTriggerInteraction.Collide);
            foreach (var hit in hits)
            {
                var col = hit.collider;
                if (col.transform.IsChildOf(transform))
                    continue;

                if (hit.rigidbody != null && !hit.rigidbody.isKinematic)
                    hit.rigidbody.AddForce(direction * 12f + Vector3.up * 3f, ForceMode.VelocityChange);

                var damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null || !damageable.IsAlive || damageable.Team == Team.Player)
                    continue;
                if (!_hitThisTick.Add(damageable))
                    continue;

                // Луч отталкивает босса и прижимает его — не убежит
                var boss = col.GetComponentInParent<BossBrain>();
                if (boss != null)
                {
                    boss.Push(direction * enemyPush);
                    boss.ApplySlow(enemySlow, tickInterval * 2.5f);
                }

                Vector3 point = hit.distance <= 0f ? col.bounds.ClosestPoint(origin) : hit.point;
                damageable.TakeDamage(new DamageInfo(damage, gameObject, Team.Player, point, direction));
                ImpactVfx.Hit(point, -direction, energyColor, 6);
                HitFlashVolume.PulseAll(0.25f);
            }
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }

        // =====================================================================
        // Отрисовка эффектов (после анимации — дуло уже на месте)
        // =====================================================================

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (_phase == Phase.Charging)
                UpdateChargeVisuals(dt);
            if (_beamActive)
                UpdateBeamVisuals();
            UpdateCannonGlow(Time.unscaledDeltaTime);
        }

        private void UpdateChargeVisuals(float dt)
        {
            var camera = Camera.main;
            Quaternion facing = camera != null ? Quaternion.LookRotation(camera.transform.forward, camera.transform.up) : Quaternion.identity;
            Vector3 m = _player.MuzzlePosition;
            Vector3 forward = Flat(transform.forward);
            float c = _charge;
            float t = Time.time;
            float pulse = 1f + Mathf.Sin(t * (18f + 30f * c)) * (0.08f + 0.1f * c);

            _chargeRoot.position = m + forward * 0.2f;

            float orbSize = Mathf.Lerp(0.15f, 1f, c) * pulse;
            _orb.transform.localScale = Vector3.one * orbSize;
            SetColor(_orb, energyColor * Mathf.Lerp(1.5f, 5f, c));
            _orbCore.transform.localScale = Vector3.one * orbSize * 0.45f;
            SetColor(_orbCore, Color.white * Mathf.Lerp(2f, 8f, c));

            _halo.transform.rotation = facing * Quaternion.Euler(0f, 0f, t * 220f);
            _halo.transform.localScale = Vector3.one * Mathf.Lerp(0.3f, 2f, c) * (1f + 0.05f * Mathf.Sin(t * 25f));
            SetColor(_halo, energyColor * (1f + 2f * c));
            _halo2.transform.rotation = facing * Quaternion.Euler(0f, 0f, -t * 300f);
            _halo2.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 1.4f, c);
            SetColor(_halo2, accentColor * (0.8f + 2f * c));

            _rune.transform.SetPositionAndRotation(transform.position + Vector3.up * 0.06f,
                Quaternion.LookRotation(Vector3.up) * Quaternion.Euler(0f, 0f, t * 90f));
            _rune.transform.localScale = Vector3.one * Mathf.Lerp(0.8f, 2.8f, c);
            SetColor(_rune, energyColor * (0.6f + 2f * c));

            var emission = _particles.emission;
            emission.rateOverTime = Mathf.Lerp(40f, 260f, c);
            var shape = _particles.shape;
            shape.radius = Mathf.Lerp(2f, 3.2f, c);

            // Молнии вокруг дула
            _arcTimer -= dt;
            if (_arcTimer <= 0f)
            {
                _arcTimer = 0.045f;
                foreach (var arc in _arcs)
                {
                    bool visible = Random.value < 0.3f + 0.6f * c;
                    arc.enabled = visible;
                    if (!visible)
                        continue;
                    arc.widthMultiplier = Mathf.Lerp(0.03f, 0.08f, c);
                    Vector3 start = m + Random.onUnitSphere * 0.2f;
                    Vector3 end = m + Random.onUnitSphere * Mathf.Lerp(0.6f, 1.8f, c);
                    for (int i = 0; i < arc.positionCount; i++)
                    {
                        float k = i / (float)(arc.positionCount - 1);
                        Vector3 p = Vector3.Lerp(start, end, k);
                        if (i > 0 && i < arc.positionCount - 1)
                            p += Random.insideUnitSphere * 0.18f;
                        arc.SetPosition(i, p);
                    }
                }
            }

            // Экран «втягивается» к дулу, камера дрожит
            ScreenFx.Pulse(radial: 0.03f * c, chromatic: 0.15f + 0.5f * c, lens: 0.12f * c, duration: 0.25f, worldCenter: m);
            TopDownCamera.Shake(dt * (0.15f + 0.7f * c));

            _dustTimer -= dt;
            if (_dustTimer <= 0f)
            {
                _dustTimer = 0.12f;
                ImpactVfx.Dust(transform.position, 1.2f + c, 1 + Mathf.RoundToInt(3f * c));
            }

            _sparkTimer -= dt;
            if (_sparkTimer <= 0f)
            {
                _sparkTimer = Mathf.Lerp(0.2f, 0.05f, c);
                ImpactVfx.Hit(m + Random.onUnitSphere * 0.4f, Random.onUnitSphere, energyColor, 2);
            }
        }

        private void UpdateBeamVisuals()
        {
            Vector3 origin = _player.MuzzlePosition + _beamDir * 0.1f;
            float w = Mathf.Max(0.001f, _beamWidthNow);
            float length = _beamLength;
            float t = Time.time;

            _beamRoot.SetPositionAndRotation(origin, Quaternion.LookRotation(_beamDir));
            _beamOuter.transform.localScale = new Vector3(w, w, length);
            _beamCore.transform.localScale = new Vector3(w * 0.38f, w * 0.38f, length);

            float pulse = 1f + 0.12f * Mathf.Sin(t * 50f);
            _beamMuzzle.transform.localScale = Vector3.one * (w * 2.4f * pulse);
            _beamEnd.transform.localPosition = Vector3.forward * length;
            _beamEnd.transform.localScale = Vector3.one * (w * 2.6f * (2f - pulse));
        }

        private void UpdateCannonGlow(float dt)
        {
            if (_cannonRenderers == null || _cannonRenderers.Length == 0)
                return;

            _readyFlash = Mathf.MoveTowards(_readyFlash, 0f, dt * 2f);
            float boost = _phase switch
            {
                Phase.Charging => 1f + 3.5f * _charge,
                Phase.Firing => 5f,
                Phase.Cooldown => 0.3f,
                _ => 1f + 2f * _readyFlash,
            };

            for (int i = 0; i < _cannonRenderers.Length; i++)
            {
                var r = _cannonRenderers[i];
                if (r == null || _cannonBaseEmission[i] < 0f)
                    continue;
                r.GetPropertyBlock(_block);
                _block.SetFloat(EmissionStrengthId, _cannonBaseEmission[i] * boost);
                r.SetPropertyBlock(_block);
            }
        }

        // =====================================================================
        // Создание объектов эффектов
        // =====================================================================

        private Material MakeMaterial(Color color, float edgePower, bool overlay = false)
        {
            var source = overlay ? overlayMaterial : glowMaterial;
            Material material;
            if (source != null)
            {
                material = new Material(source);
            }
            else
            {
                var shader = Shader.Find("Adilet/Glow");
                material = shader != null ? new Material(shader) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                if (overlay)
                    material.SetFloat("_ZTest", (float)CompareFunction.Always);
            }
            material.SetColor(ColorId, color);
            material.SetFloat(EdgeId, edgePower);
            _materials.Add(material);
            return material;
        }

        private MeshRenderer MakeMesh(string objectName, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void SetColor(Renderer renderer, Color color)
        {
            renderer.GetPropertyBlock(_block);
            _block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(_block);
        }

        private void BuildChargeVisuals()
        {
            _chargeRoot = new GameObject("SuperCharge").transform;
            _chargeRoot.SetParent(transform, false);

            _orb = MakeMesh("Orb", _chargeRoot, VfxMeshes.Sphere, MakeMaterial(energyColor * 3f, 1.4f));
            _orbCore = MakeMesh("OrbCore", _chargeRoot, VfxMeshes.Sphere, MakeMaterial(Color.white * 4f, 0.8f));
            _halo = MakeMesh("Halo", transform, VfxMeshes.Ring, MakeMaterial(energyColor * 2f, 0f));
            _halo2 = MakeMesh("Halo2", transform, VfxMeshes.Ring, MakeMaterial(accentColor * 2f, 0f));
            _rune = MakeMesh("GroundRune", transform, VfxMeshes.RingThick, MakeMaterial(energyColor * 2f, 0f));
            _halo.transform.SetParent(_chargeRoot, false);
            _halo2.transform.SetParent(_chargeRoot, false);
            _rune.transform.SetParent(null, true); // руна лежит на полу, не крутится с героем

            // Искры летят внутрь сферы и гаснут в дуле
            var particleGo = new GameObject("ChargeParticles");
            particleGo.transform.SetParent(_chargeRoot, false);
            _particles = particleGo.AddComponent<ParticleSystem>();
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _particles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startLifetime = 0.35f;
            main.startSpeed = -8f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(1f, 0.75f, 0.95f));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 400;

            var emission = _particles.emission;
            emission.rateOverTime = 0f;

            var shape = _particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 2.4f;
            shape.radiusThickness = 0f;

            var color = _particles.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);

            var particleRenderer = particleGo.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            particleRenderer.lengthScale = 3f;
            particleRenderer.velocityScale = 0.05f;
            particleRenderer.sharedMaterial = MakeMaterial(energyColor * 4f, 0f);
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;

            // Молнии
            var arcMaterial = MakeMaterial(Color.Lerp(energyColor, Color.white, 0.5f) * 5f, 0f);
            _arcs = new LineRenderer[3];
            for (int i = 0; i < _arcs.Length; i++)
            {
                var arcGo = new GameObject("Arc_" + i);
                arcGo.transform.SetParent(_chargeRoot, false);
                var line = arcGo.AddComponent<LineRenderer>();
                line.sharedMaterial = arcMaterial;
                line.positionCount = 6;
                line.useWorldSpace = true;
                line.widthMultiplier = 0.05f;
                line.numCapVertices = 0;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                _arcs[i] = line;
            }
        }

        private void BuildBeamVisuals()
        {
            _beamRoot = new GameObject("SuperBeam").transform;
            _beamRoot.SetParent(null, false); // в мировых координатах, позицию ставим сами
            _beamOuter = MakeMesh("BeamOuter", _beamRoot, VfxMeshes.Beam, MakeMaterial(energyColor * 3f, 1.5f));
            _beamCore = MakeMesh("BeamCore", _beamRoot, VfxMeshes.Beam, MakeMaterial(Color.white * 6f, 0.6f));
            _beamMuzzle = MakeMesh("BeamMuzzle", _beamRoot, VfxMeshes.Sphere, MakeMaterial(Color.white * 4f, 1.2f));
            _beamEnd = MakeMesh("BeamEnd", _beamRoot, VfxMeshes.Sphere, MakeMaterial(energyColor * 4f, 1.2f));
        }

        private void SetChargeVisible(bool visible)
        {
            if (_chargeRoot == null)
                return;
            _chargeRoot.gameObject.SetActive(visible);
            _rune.gameObject.SetActive(visible);
            if (!visible && _particles != null)
                _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void SetBeamVisible(bool visible)
        {
            if (_beamRoot != null)
                _beamRoot.gameObject.SetActive(visible);
        }

        private void FindCannon()
        {
            var muzzle = _player.Muzzle;
            if (muzzle == null)
                return;

            Transform root = muzzle.parent;
            for (var t = muzzle; t != null && t != transform; t = t.parent)
            {
                if (t.name.Contains("Cannon"))
                {
                    root = t;
                    break;
                }
            }
            if (root == null)
                return;

            _cannonRenderers = root.GetComponentsInChildren<Renderer>(true);
            _cannonBaseEmission = new float[_cannonRenderers.Length];
            for (int i = 0; i < _cannonRenderers.Length; i++)
            {
                var material = _cannonRenderers[i].sharedMaterial;
                _cannonBaseEmission[i] = material != null && material.HasProperty(EmissionStrengthId)
                    ? Mathf.Max(0.5f, material.GetFloat(EmissionStrengthId))
                    : -1f;
            }
        }

        // =====================================================================
        // Полоска супер-атаки (внизу справа)
        // =====================================================================

        private void OnGUI()
        {
            if (!showMeter || Locked || UpgradeCardsUI.IsOpen || (!_player.InputEnabled && !IsBusy))
                return;

            bool fx = UiStylize.Begin(); // интерфейс «под эффекты»
            try
            {
                DrawMeter();
            }
            finally
            {
                if (fx)
                    UiStylize.End();
            }
        }

        private void DrawMeter()
        {
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            float now = Time.unscaledTime;
            _labelStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _statusStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _keyStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _labelStyle.fontSize = Mathf.RoundToInt(20 * scale);
            _statusStyle.fontSize = Mathf.RoundToInt(16 * scale);
            _keyStyle.fontSize = Mathf.RoundToInt(36 * scale);

            // Крупная плашка справа внизу: клавиша Q, название, состояние, полоска
            float width = 340f * scale, height = 94f * scale;
            var rect = new Rect(Screen.width - width - 28f * scale, Screen.height - height - 28f * scale, width, height);
            Color accent = new(0.85f, 0.9f, 1f);
            DrawRect(new Rect(rect.x + 6f * scale, rect.y + 6f * scale, rect.width, rect.height), new Color(0f, 0f, 0f, 0.4f));
            DrawRect(rect, new Color(0.05f, 0.06f, 0.1f, 0.86f));
            DrawFrame(rect, Mathf.Max(1f, 2f * scale), new Color(accent.r, accent.g, accent.b, 0.55f));

            float fill;
            string status;
            Color barColor = energyColor;
            Color keyFill, keyText;
            bool ready = false;
            switch (_phase)
            {
                case Phase.Charging:
                    fill = _charge;
                    status = !oneClick && _charge >= 1f ? "ОТПУСТИ!" : "ЗАРЯД…";
                    barColor = Color.Lerp(energyColor, Color.white, _charge >= 1f ? Mathf.PingPong(now * 6f, 1f) : 0f);
                    keyFill = Color.Lerp(energyColor, Color.white, 0.5f);
                    keyText = new Color(0.05f, 0.06f, 0.1f);
                    break;
                case Phase.Firing:
                    fill = 1f;
                    status = "ЛАЗЕР!";
                    barColor = Color.white;
                    keyFill = Color.white;
                    keyText = new Color(0.05f, 0.06f, 0.1f);
                    break;
                case Phase.Cooldown:
                    fill = 1f - Mathf.Clamp01(_cooldownTimer / Mathf.Max(0.01f, cooldown));
                    status = $"ПЕРЕЗАРЯДКА  {Mathf.CeilToInt(_cooldownTimer)} с";
                    barColor = new Color(0.45f, 0.5f, 0.6f);
                    keyFill = new Color(0.13f, 0.15f, 0.22f);
                    keyText = new Color(0.55f, 0.6f, 0.7f);
                    break;
                default:
                    ready = true;
                    fill = 1f;
                    status = oneClick ? "ГОТОВО — ЖМИ Q" : "ГОТОВО — ЗАЖМИ Q";
                    barColor = Color.Lerp(energyColor, Color.white, 0.4f * Mathf.PingPong(now * 1.5f, 1f) + _readyFlash);
                    keyFill = new Color(0.92f, 0.95f, 1f);
                    keyText = new Color(0.05f, 0.06f, 0.1f);
                    break;
            }

            // Клавиша Q: готова — «дышит» и от неё расходятся рамки
            float key = 64f * scale * (ready ? 1f + 0.04f * Mathf.Sin(now * 5f) : 1f);
            var cap = new Rect(rect.x + 16f * scale + (64f * scale - key) * 0.5f, rect.center.y - key * 0.5f, key, key);
            if (ready)
            {
                for (int i = 0; i < 2; i++)
                {
                    float k = Mathf.Repeat(now * 0.8f + i * 0.5f, 1f);
                    float grow = key * (1f + k * 0.6f);
                    var ring = new Rect(cap.center.x - grow * 0.5f, cap.center.y - grow * 0.5f, grow, grow);
                    DrawFrame(ring, Mathf.Max(1f, 2f * scale), new Color(energyColor.r, energyColor.g, energyColor.b, (1f - k) * 0.6f));
                }
            }
            DrawRect(new Rect(cap.x, cap.y + 5f * scale, cap.width, cap.height), new Color(0f, 0f, 0f, 0.55f));
            DrawRect(cap, keyFill);
            DrawFrame(cap, Mathf.Max(2f, 3f * scale), ready ? energyColor : new Color(accent.r, accent.g, accent.b, 0.6f));
            _keyStyle.normal.textColor = keyText;
            GUI.Label(cap, "Q", _keyStyle);

            // Название, состояние, полоска
            float textX = rect.x + 16f * scale + 64f * scale + 16f * scale;
            float textWidth = rect.xMax - textX - 16f * scale;
            _labelStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(textX, rect.y + 10f * scale, textWidth, 26f * scale), "С У П Е Р - А Т А К А", _labelStyle);
            _statusStyle.normal.textColor = ready
                ? new Color(energyColor.r, energyColor.g, energyColor.b, 0.75f + 0.25f * Mathf.Sin(now * 5f))
                : new Color(0.85f, 0.88f, 0.95f, 0.9f);
            GUI.Label(new Rect(textX, rect.y + 36f * scale, textWidth, 22f * scale), status, _statusStyle);

            var bar = new Rect(textX, rect.yMax - 24f * scale, textWidth, 10f * scale);
            DrawRect(bar, new Color(0f, 0f, 0f, 0.7f));
            DrawRect(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(fill), bar.height), barColor);
            DrawRect(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(fill), Mathf.Max(1f, 2f * scale)), new Color(1f, 1f, 1f, 0.5f));
        }

        private static void DrawFrame(Rect rect, float width, Color color)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, width), color);
            DrawRect(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
            DrawRect(new Rect(rect.x, rect.y, width, rect.height), color);
            DrawRect(new Rect(rect.xMax - width, rect.y, width, rect.height), color);
        }

        private static void DrawRect(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
