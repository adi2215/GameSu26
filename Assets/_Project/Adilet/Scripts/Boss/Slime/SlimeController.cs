using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Adilet
{
    /// <summary>
    /// Слизень: желейный куб, который колышется, приседает перед прыжком, вытягивается в полёте
    /// и расплющивается при приземлении. Умеет проглотить игрока (TryCapture), подержать внутри
    /// и выплюнуть с кучей эффектов (радиальный блюр, сплит, моушн-блюр, линза, вспышка, дым).
    /// Работает вместе с BossBrain: логика атак — в JumpSlam/Swallow/Spit, здесь — тело и эффекты.
    /// Смерть: раздувается и дрожит → резкий «вдох» → взрыв кусками желе в замедлении →
    /// тёмное ядро всплывает и влетает в героя. Конец — событие DeathSequenceFinished.
    /// </summary>
    [RequireComponent(typeof(BossBrain))]
    public class SlimeController : MonoBehaviour
    {
        [Header("Визуал")]
        [Tooltip("Опора тела у земли: её масштаб = сжатие/растяжение желе.")]
        [SerializeField] private Transform bodyPivot;
        [SerializeField] private Renderer jellyRenderer;
        [Tooltip("Тёмное ядро внутри — медленно вращается.")]
        [SerializeField] private Transform core;
        [Tooltip("Тень-пятно: остаётся на земле, пока слизень в прыжке.")]
        [SerializeField] private Transform groundShadow;
        [SerializeField] private Color slimeColor = new(0.6f, 0.95f, 1f);

        [Header("Плевки")]
        [SerializeField] private Material blobMaterial;
        [SerializeField] private Mesh blobMesh;

        [Header("Проглатывание")]
        [Tooltip("Где внутри держать игрока (локально).")]
        [SerializeField] private Vector3 holdOffset = new(0f, 1.6f, 0f);
        [SerializeField] private string struggleHint = "Тебя проглотили! Жми ПРОБЕЛ, чтобы вырваться";

        [Header("Смерть")]
        [SerializeField] private float agonyTime = 1.8f;
        [SerializeField] private float swellScale = 1.35f;
        [SerializeField] private int deathChunkCount = 34;
        [SerializeField] private Vector2 chunkSize = new(0.35f, 1.25f);
        [SerializeField] private Vector2 chunkLifetime = new(2.5f, 4.5f);
        [Tooltip("Замедление времени в момент взрыва.")]
        [SerializeField, Range(0.05f, 1f)] private float explosionTimeScale = 0.22f;
        [SerializeField] private string coreHint = "Ты поглотил ядро Стража";

        public Material BlobMaterial => blobMaterial;
        public Mesh BlobMesh => blobMesh;
        public Color SlimeColor => slimeColor;
        public bool IsHolding => _held != null;

        /// <summary>Идёт сцена смерти (раздувание, взрыв, ядро).</summary>
        public bool IsDying => _dying;
        /// <summary>Сцена смерти полностью закончилась (ядро поглощено).</summary>
        public bool DeathFinished { get; private set; }
        public event Action DeathSequenceFinished;

        private static readonly int WobbleId = Shader.PropertyToID("_WobbleAmount");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");

        private BossBrain _boss;
        private Health _health;
        private MaterialPropertyBlock _block;

        private TestPlayer _held;
        private CharacterController _body;
        // После приземления ещё немного проверяем: игрок под телом → проглотить (не «зажимать» без последствий)
        private float _captureWindow, _captureRadius, _captureHold, _captureTick, _captureSpitForce, _captureSpitUp;
        private float _holdTimer;
        private float _tickTimer;
        private float _tickDamage;
        private float _spitForce;
        private float _spitUp;

        private Vector3 _baseScale = Vector3.one;
        private Vector3 _currentScale = Vector3.one;
        private Vector3 _scaleVelocity;
        private float _wobble;
        private float _impact;
        private float _groundY;
        private float _roarTimer;

        // Смерть
        private bool _dying, _exploded, _slowMotion;
        private float _deathScale = 1f;
        private float _agony;
        private Coroutine _deathRoutine;
        private Renderer[] _bodyRenderers;
        private Color _baseRimColor = new(1.5f, 2f, 2.2f, 1f);
        private Transform _coreParent;
        private Vector3 _coreLocalPosition, _coreLocalScale;
        private Quaternion _coreLocalRotation;

        private void Awake()
        {
            _boss = GetComponent<BossBrain>();
            _health = GetComponent<Health>();
            _body = GetComponent<CharacterController>();
            _block = new MaterialPropertyBlock();
            if (bodyPivot != null)
                _baseScale = bodyPivot.localScale;
            _groundY = transform.position.y;

            if (jellyRenderer != null && jellyRenderer.sharedMaterial != null &&
                jellyRenderer.sharedMaterial.HasProperty(RimColorId))
                _baseRimColor = jellyRenderer.sharedMaterial.GetColor(RimColorId);

            if (core != null)
            {
                _coreParent = core.parent;
                _coreLocalPosition = core.localPosition;
                _coreLocalRotation = core.localRotation;
                _coreLocalScale = core.localScale;
            }

            // Всё тело, кроме ядра: прячется при взрыве
            var renderers = new List<Renderer>();
            if (bodyPivot != null)
            {
                foreach (var r in bodyPivot.GetComponentsInChildren<Renderer>(true))
                    if (core == null || !r.transform.IsChildOf(core))
                        renderers.Add(r);
            }
            _bodyRenderers = renderers.ToArray();
        }

        private void OnEnable()
        {
            _health.Damaged += OnDamaged;
            _boss.Defeated += OnDefeated;
        }

        private void OnDisable()
        {
            _health.Damaged -= OnDamaged;
            _boss.Defeated -= OnDefeated;
            if (_held != null)
                Spit();
            if (_slowMotion)
            {
                Time.timeScale = 1f;
                _slowMotion = false;
            }
        }

        // =====================================================================
        // Вызовы из атак и сюжета
        // =====================================================================

        public void OnJump()
        {
            _wobble = Mathf.Max(_wobble, 0.6f);
            ImpactVfx.Dust(transform.position, 2f, 10);
        }

        public void OnLanded(float strength)
        {
            _impact = Mathf.Max(_impact, strength);
            _wobble = Mathf.Max(_wobble, strength);
            ScreenFx.Pulse(radial: 0.1f * strength, split: 5f * strength, duration: 0.4f, worldCenter: transform.position);
        }

        public void OnSpit()
        {
            _wobble = Mathf.Max(_wobble, 0.8f);
            _impact = Mathf.Max(_impact, 0.5f);
        }

        /// <summary>Рык при появлении: колыхания и пульсы экрана.</summary>
        public void Roar()
        {
            _roarTimer = 1.6f;
            _wobble = 2f;
        }

        /// <summary>
        /// Слизень приземлился: если игрок под телом — сразу проглотить. Ещё ~0,45 с проверяем снова: если игрок был
        /// в рывке и остался под телом или его прижало телом — всё равно проглотит. Радиус — не меньше самого тела.
        /// </summary>
        public void CaptureOnLanding(float radius, float holdTime, float tickDamage, float spitForce, float spitUp)
        {
            _captureRadius = Mathf.Max(radius, BodyReach);
            _captureHold = holdTime;
            _captureTick = tickDamage;
            _captureSpitForce = spitForce;
            _captureSpitUp = spitUp;
            _captureWindow = 0.45f;
            TryCapture(_captureRadius, holdTime, tickDamage, spitForce, spitUp);
            if (_held != null)
                _captureWindow = 0f;
        }

        /// <summary>Докуда тело слизня накрывает игрока: радиус тела + радиус героини с запасом (у куба углы дальше).</summary>
        private float BodyReach
        {
            get
            {
                if (_body == null)
                    return 3.2f;
                var scale = transform.lossyScale;
                return _body.radius * Mathf.Max(scale.x, scale.z) + 1.3f;
            }
        }

        public void TryCapture(float radius, float holdTime, float tickDamage, float spitForce, float spitUp)
        {
            var player = _boss.TargetPlayer;
            if (player == null || player.IsDead || player.IsDashing || player.IsHeld || _held != null)
                return;

            Vector3 delta = player.transform.position - transform.position;
            delta.y = 0f;
            if (delta.magnitude > radius)
                return;

            _held = player;
            _holdTimer = holdTime;
            _tickTimer = 0.5f;
            _tickDamage = tickDamage;
            _spitForce = spitForce;
            _spitUp = spitUp;

            player.Hold(transform, holdOffset);
            _wobble = 1.6f;

            ScreenFx.Pulse(radial: 0.18f, split: 8f, chromatic: 1f, lens: -0.4f, duration: 0.8f,
                worldCenter: transform.position + Vector3.up * 2f);
            TopDownCamera.Shake(0.6f);
            GameHud.ShowHint(struggleHint, holdTime + 0.5f);
        }

        /// <summary>Выплюнуть игрока: он отлетает, под ним дым, экран «взрывается» эффектами.</summary>
        public void Spit()
        {
            if (_held == null)
                return;

            var player = _held;
            _held = null;
            GameHud.ClearHint();

            Vector3 direction = Quaternion.Euler(0f, Random.Range(-70f, 70f), 0f) * transform.forward;
            direction.y = 0f;
            direction.Normalize();

            Vector3 mouth = transform.position + Vector3.up * 1.5f + direction * 2.8f;
            player.Release(mouth);
            if (!player.IsDead)
                player.Launch(direction * _spitForce + Vector3.up * _spitUp, 0.45f);

            ScreenFx.Pulse(radial: 0.28f, split: 14f, chromatic: 1f, motion: 1f, lens: -0.5f, white: 0.15f,
                duration: 0.9f, worldCenter: mouth);
            HitFlashVolume.PulseAll(1f);
            TopDownCamera.Shake(0.8f);
            ImpactVfx.Ring(transform.position, 3f, 0.6f);
            ImpactVfx.Dust(mouth, 1.5f, 16);
            ImpactVfx.Hit(mouth, direction, slimeColor, 30);

            _wobble = 1.8f;
            _impact = 1f;
        }

        // =====================================================================
        // Обновление
        // =====================================================================

        private void Update()
        {
            float dt = Time.deltaTime;

            // Арену сбросили (R) после смерти — собрать слизня обратно
            if ((_dying || _exploded || DeathFinished) && !_boss.IsDead)
                RestoreBody();

            if (_captureWindow > 0f)
            {
                _captureWindow -= dt;
                if (_held == null && !_boss.IsDead && !_boss.IsFlying)
                    TryCapture(_captureRadius, _captureHold, _captureTick, _captureSpitForce, _captureSpitUp);
                if (_held != null)
                    _captureWindow = 0f;
            }

            if (_held != null)
                UpdateHold(dt);

            if (_roarTimer > 0f)
            {
                _roarTimer -= dt;
                if (Mathf.Repeat(_roarTimer, 0.4f) < dt)
                {
                    ScreenFx.Pulse(radial: 0.12f, split: 6f, chromatic: 0.6f, duration: 0.35f, worldCenter: transform.position + Vector3.up * 2f);
                    TopDownCamera.Shake(0.35f);
                }
            }

            UpdateVisual(dt);
        }

        private void UpdateHold(float dt)
        {
            if (_held.ConsumeStruggle())
            {
                _holdTimer -= 0.3f;
                _wobble = Mathf.Max(_wobble, 1f);
                ScreenFx.Pulse(radial: 0.06f, split: 4f, duration: 0.2f, worldCenter: transform.position + Vector3.up * 2f);
            }

            // Внутри — всё немного «плывёт»
            ScreenFx.Pulse(chromatic: 0.6f, lens: -0.2f, duration: 0.25f);

            _holdTimer -= dt;
            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = 0.7f;
                _held.Health.TakeDamage(new DamageInfo(_tickDamage, gameObject, Team.Enemy,
                    _held.transform.position, Vector3.up));
            }

            if (_holdTimer <= 0f || _boss.IsDead || _held.IsDead)
                Spit();
        }

        private void UpdateVisual(float dt)
        {
            if (!_boss.IsFlying)
                _groundY = transform.position.y;

            if (groundShadow != null)
            {
                Vector3 p = transform.position;
                groundShadow.position = new Vector3(p.x, _groundY + 0.03f, p.z);
                float height = Mathf.Max(0f, p.y - _groundY);
                float shrink = Mathf.Clamp01(1f - height / 20f);
                groundShadow.localScale = new Vector3(5.5f * shrink, 5.5f * shrink, 1f);
            }

            if (core != null)
                core.Rotate(new Vector3(13f, 31f, 7f) * dt, Space.Self);

            if (bodyPivot == null || _exploded)
                return;

            // Целевая форма по состоянию
            Vector3 target;
            float t = Time.time;
            if (_dying)
                target = Vector3.one * _deathScale + Random.insideUnitSphere * (0.05f * _agony);
            else if (_boss.IsDead)
                target = new Vector3(1.5f, 0.15f, 1.5f);
            else if (_boss.IsFlying)
                target = new Vector3(0.85f, 1.3f, 0.85f);
            else if (_boss.CurrentStep == AttackStep.Telegraph)
                target = Vector3.Lerp(Vector3.one, new Vector3(1.22f, 0.68f, 1.22f), _boss.StepProgress);
            else
                target = new Vector3(1f + Mathf.Sin(t * 2f) * 0.03f, 1f - Mathf.Sin(t * 2f) * 0.045f, 1f + Mathf.Sin(t * 2f) * 0.03f);

            // Удар о землю: сплющиться и отпружинить
            if (_impact > 0f)
            {
                float k = _impact;
                target = Vector3.Scale(target, new Vector3(1f + 0.35f * k, 1f - 0.45f * k, 1f + 0.35f * k));
                _impact = Mathf.MoveTowards(_impact, 0f, dt * 4f);
            }

            _currentScale = Vector3.SmoothDamp(_currentScale, target, ref _scaleVelocity, 0.07f, Mathf.Infinity, dt);

            float jiggle = Mathf.Sin(t * 22f) * _wobble * 0.08f;
            var jiggleVector = new Vector3(-jiggle * 0.6f, jiggle, -jiggle * 0.6f);
            bodyPivot.localScale = Vector3.Scale(_baseScale, _currentScale + jiggleVector);

            _wobble = Mathf.MoveTowards(_wobble, 0f, dt * 1.5f);

            if (jellyRenderer != null)
            {
                jellyRenderer.GetPropertyBlock(_block);
                _block.SetFloat(WobbleId, 0.3f + _wobble * 0.8f + (_held != null ? 0.6f : 0f));

                // Перед взрывом край желе мигает всё чаще и ярче
                Color rim = _baseRimColor;
                if (_dying)
                {
                    float blink = Mathf.PingPong(Time.time * (3f + 16f * _agony), 1f);
                    rim = Color.Lerp(_baseRimColor, new Color(5f, 4.2f, 4.4f, 1f), _agony * (0.4f + 0.6f * blink));
                }
                _block.SetColor(RimColorId, rim);
                jellyRenderer.SetPropertyBlock(_block);
            }
        }

        private void OnDamaged(DamageInfo info)
        {
            _wobble = Mathf.Max(_wobble, 0.5f);
        }

        private void OnDefeated()
        {
            if (_held != null)
                Spit();

            // Последний удар
            ScreenFx.Pulse(radial: 0.12f, split: 8f, chromatic: 0.8f, duration: 0.6f, worldCenter: BodyCenter);
            ImpactVfx.Hit(BodyCenter, Vector3.up, slimeColor, 24);
            TopDownCamera.Shake(0.5f);

            if (_deathRoutine != null)
                StopCoroutine(_deathRoutine);
            _deathRoutine = StartCoroutine(DeathRoutine());
        }

        // =====================================================================
        // Смерть: агония → вдох → взрыв → ядро
        // =====================================================================

        private Vector3 BodyCenter =>
            bodyPivot != null ? bodyPivot.position + Vector3.up * (2.5f * bodyPivot.localScale.y) : transform.position + Vector3.up * 2.5f;

        private Vector3 BodyHalfExtents =>
            bodyPivot != null ? bodyPivot.localScale * 2.5f : Vector3.one * 2.5f;

        private IEnumerator DeathRoutine()
        {
            _dying = true;
            DeathFinished = false;
            _agony = 0f;
            var player = _boss.TargetPlayer;

            // 1. Агония: раздувается, трясётся, из него брызжет желе
            float time = 0f;
            float nextSpurt = 0f;
            while (time < agonyTime)
            {
                float dt = Time.deltaTime;
                time += dt;
                float k = Mathf.Clamp01(time / agonyTime);
                _agony = k;
                _deathScale = Mathf.Lerp(1f, swellScale, k * k);
                _wobble = Mathf.Max(_wobble, 1.2f + 1.5f * k);
                TopDownCamera.Shake(dt * (0.6f + 1.8f * k));

                nextSpurt -= dt;
                if (nextSpurt <= 0f)
                {
                    nextSpurt = Mathf.Lerp(0.3f, 0.06f, k);
                    Vector3 direction = Random.onUnitSphere;
                    direction.y = Mathf.Abs(direction.y);
                    Vector3 point = BodyCenter + Vector3.Scale(direction, BodyHalfExtents);
                    ImpactVfx.Hit(point, direction, slimeColor, Mathf.RoundToInt(Mathf.Lerp(4f, 12f, k)));
                    ScreenFx.Pulse(split: 3f + 7f * k, chromatic: 0.3f + 0.6f * k, duration: 0.25f, worldCenter: point);
                }
                yield return null;
            }

            // 2. Вдох: резко сжимается перед взрывом
            ScreenFx.Pulse(radial: 0.1f, chromatic: 1f, lens: 0.45f, duration: 0.35f, worldCenter: BodyCenter);
            time = 0f;
            const float inhale = 0.22f;
            while (time < inhale)
            {
                time += Time.deltaTime;
                float k = Mathf.Clamp01(time / inhale);
                _deathScale = Mathf.Lerp(swellScale, 0.72f, k * k);
                yield return null;
            }

            // 3. Взрыв
            Explode(player);

            // 4. Ядро всплывает и влетает в героя
            yield return CoreRoutine(player);

            _dying = false;
            DeathFinished = true;
            _deathRoutine = null;
            DeathSequenceFinished?.Invoke();
        }

        private void Explode(TestPlayer player)
        {
            Vector3 center = BodyCenter;
            _exploded = true;
            _agony = 0f;

            SetBodyVisible(false);
            if (groundShadow != null)
                groundShadow.gameObject.SetActive(false);

            // Невидимое тело больше не мешает ходить
            _boss.BeginFlight();

            // Куски желе разлетаются во все стороны
            var ignore = new List<Collider>(GetComponentsInChildren<Collider>(true));
            if (player != null)
                ignore.AddRange(player.GetComponentsInChildren<Collider>(true));
            var ignoreArray = ignore.ToArray();

            for (int i = 0; i < deathChunkCount; i++)
            {
                Vector3 direction = Random.onUnitSphere;
                direction.y = Mathf.Abs(direction.y) * 0.8f + 0.2f;
                direction.Normalize();

                Vector3 position = center + Vector3.Scale(direction, new Vector3(2f, 1.8f, 2f)) * Random.Range(0.2f, 1f);
                float size = Random.Range(chunkSize.x, chunkSize.y);
                float speed = Random.Range(7f, 18f) / Mathf.Sqrt(size);
                Vector3 velocity = direction * speed + Vector3.up * Random.Range(3f, 9f);
                JellyChunk.Spawn(position, velocity, size, blobMesh, blobMaterial, slimeColor,
                    Random.Range(chunkLifetime.x, chunkLifetime.y), ignoreArray);
            }

            // Всё сразу: вспышка, сплит, радиальный блюр, моушн-блюр, линза, кольца, пыль
            ScreenFx.Pulse(radial: 0.35f, split: 20f, chromatic: 1f, motion: 1f, lens: -0.7f, white: 0.85f,
                duration: 1.6f, worldCenter: center);
            HitFlashVolume.PulseAll(1f);
            TopDownCamera.Shake(1f);
            ImpactVfx.Hit(center, Vector3.up, slimeColor, 80);
            ImpactVfx.Hit(center, Vector3.up, Color.white, 40);
            ImpactVfx.Ring(transform.position, 4f, 1f);
            ImpactVfx.Ring(transform.position, 8f, 0.6f);
            ImpactVfx.Ring(transform.position, 13f, 0.3f);
            ImpactVfx.Dust(transform.position, 7f, 50);

            // Взрывная волна отбрасывает героя
            if (player != null && !player.IsDead)
            {
                Vector3 away = player.transform.position - transform.position;
                away.y = 0f;
                if (away.magnitude < 14f)
                {
                    Vector3 push = away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward;
                    player.Launch(push * 9f + Vector3.up * 5f, 0.3f);
                }
            }

            StartCoroutine(SlowMotion(explosionTimeScale, 0.5f, 0.6f));
        }

        private IEnumerator CoreRoutine(TestPlayer player)
        {
            if (core == null)
                yield break;

            core.gameObject.SetActive(true);
            core.SetParent(null, true);
            Vector3 start = core.position;
            Vector3 hover = start + Vector3.up * 2.5f;

            // Всплывает, раскручивается и искрит
            float time = 0f;
            const float rise = 1.3f;
            while (time < rise)
            {
                float dt = Time.deltaTime;
                time += dt;
                float k = Mathf.Clamp01(time / rise);
                float eased = k * k * (3f - 2f * k);
                core.position = Vector3.Lerp(start, hover, eased) + Random.insideUnitSphere * (0.06f * k);
                core.Rotate(new Vector3(90f, 420f, 60f) * ((0.3f + k) * dt), Space.Self);
                core.localScale = _coreLocalScale * (1f + Mathf.Sin(time * 30f) * 0.12f * k);
                if (Random.value < 0.25f)
                    ImpactVfx.Hit(core.position, Random.onUnitSphere, new Color(1f, 0.3f, 0.35f), 2);
                yield return null;
            }

            // Летит к герою по дуге и растворяется в нём
            if (player != null && !player.IsDead)
            {
                Vector3 from = core.position;
                time = 0f;
                const float flight = 0.65f;
                while (time < flight)
                {
                    float dt = Time.deltaTime;
                    time += dt;
                    float k = Mathf.Clamp01(time / flight);
                    Vector3 to = player.transform.position + Vector3.up * 1.2f;
                    core.position = Vector3.Lerp(from, to, k * k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 3f);
                    core.localScale = _coreLocalScale * Mathf.Lerp(1f, 0.3f, k);
                    core.Rotate(new Vector3(120f, 600f, 90f) * dt, Space.Self);
                    yield return null;
                }

                Vector3 at = player.transform.position + Vector3.up;
                ScreenFx.Pulse(radial: 0.2f, split: 10f, chromatic: 1f, white: 0.5f, duration: 0.9f, worldCenter: at);
                HitFlashVolume.PulseAll(0.8f);
                TopDownCamera.Shake(0.5f);
                ImpactVfx.Ring(player.transform.position, 2.5f, 1f);
                ImpactVfx.Hit(at, Vector3.up, new Color(1f, 0.3f, 0.35f), 30);
                GameHud.ShowHint(coreHint, 3.5f);
            }

            core.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.8f);
        }

        private IEnumerator SlowMotion(float scale, float hold, float release)
        {
            _slowMotion = true;
            Time.timeScale = scale;

            float time = 0f;
            while (time < hold)
            {
                time += Time.unscaledDeltaTime;
                yield return null;
            }

            time = 0f;
            while (time < release)
            {
                time += Time.unscaledDeltaTime;
                Time.timeScale = Mathf.Lerp(scale, 1f, Mathf.Clamp01(time / release));
                yield return null;
            }

            Time.timeScale = 1f;
            _slowMotion = false;
        }

        private void SetBodyVisible(bool visible)
        {
            if (_bodyRenderers == null)
                return;
            foreach (var r in _bodyRenderers)
                if (r != null)
                    r.enabled = visible;
        }

        /// <summary>Вернуть слизня целым (после сброса арены).</summary>
        private void RestoreBody()
        {
            StopAllCoroutines();
            _deathRoutine = null;
            if (_slowMotion)
            {
                Time.timeScale = 1f;
                _slowMotion = false;
            }

            _dying = false;
            _exploded = false;
            DeathFinished = false;
            _agony = 0f;
            _deathScale = 1f;

            SetBodyVisible(true);
            if (groundShadow != null)
                groundShadow.gameObject.SetActive(true);

            if (core != null)
            {
                core.SetParent(_coreParent, false);
                core.localPosition = _coreLocalPosition;
                core.localRotation = _coreLocalRotation;
                core.localScale = _coreLocalScale;
                core.gameObject.SetActive(true);
            }
        }
    }
}
