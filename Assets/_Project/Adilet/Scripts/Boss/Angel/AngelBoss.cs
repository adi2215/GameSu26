using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Прото-босс «Серафим» (сцена Adilet_ProtoBoss) — для проверки механик, без BossBrain.
    /// Тёмный парящий октаэдр в центре круглой платформы, золотое кольцо-пояс, нимб, вокруг кружат золотые ромбы.
    /// Главная атака — «Крестовый дождь»: из макушки вылетают жёлтые крестовые мечи, зависают над целями
    /// (на полу горит метка-крест), срываются вниз и взрываются крестами света как в «Евангелионе». Уклоняться — бегом
    /// или рывком (неуязвимость). Узоры:
    ///   1 — Охота: мечи один за другим по героине (с упреждением): 4, в ярости 6;
    ///   2 — Линия: стена из 6 крестов через 5 м поперёк пути (во 2-й фазе — ещё короткая, крест-накрест);
    ///   3 — Великий крест: один огромный меч, рукава через всю арену — уходи по диагонали;
    ///   4 — Мячи: золотые мячи скачут за героиней (AngelBall), куда приземлится — горит круг.
    /// Фаза 2 (меньше 50% ОЗ): мечей больше, метки короче, сразу Великий крест.
    /// Клавиши для проверки (debugKeys, в прото-сцене): 1–4 — узор сразу, R — бой заново, K — победить.
    /// Погибла героиня — встаёт у входа (playerSpawn), ОЗ босса не восстанавливается.
    /// На этаже 3 (финал, Floor03Finale): без клавиш, на входе в бой закрывается барьер (entryBarrier), после победы — событие Defeated.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class AngelBoss : MonoBehaviour, IBossBar
    {
        private enum Pattern { Hunt, Line, GrandCross, Balls }

        [Header("Имя")]
        [SerializeField] private string title = "СЕРАФИМ";
        [SerializeField] private string subtitle = "Прототип  ·  Крестовый дождь";

        [Header("Арена")]
        [SerializeField] private TestPlayer player;
        [SerializeField] private Transform playerSpawn;
        [SerializeField] private float arenaRadius = 20f;
        [Tooltip("Бой начнётся, когда героиня подойдёт ближе (м).")]
        [SerializeField] private float startDistance = 30f;
        [SerializeField] private float startDelay = 1.5f;
        [Tooltip("Барьер на входе: включается, когда бой начался, и выключается после победы.")]
        [SerializeField] private GameObject entryBarrier;

        [Header("Тексты")]
        [SerializeField] private string startHint = "Уклоняйся от крестов: бег или рывок (Space).   1–4 — атаки,  R — заново,  K — победить";
        [SerializeField] private string victoryTitle = "СЕРАФИМ ПОВЕРЖЕН";
        [SerializeField] private string victorySubtitle = "R — сразиться снова";
        [Tooltip("Клавиши проверки 1–4, R, K (для прото-сцены).")]
        [SerializeField] private bool debugKeys = true;

        [Header("Тело")]
        [SerializeField] private float hoverHeight = 4.2f;
        [SerializeField] private Vector3 bodySize = new(2.1f, 2.9f, 2.1f);

        [Header("Материалы (ставит сборщик)")]
        [SerializeField] private Material bodyMaterial;
        [SerializeField] private Material goldMaterial;
        [SerializeField] private Material glowMaterial;
        [SerializeField] private Material telegraphOuter;
        [SerializeField] private Material telegraphFill;

        [Header("Крестовый дождь")]
        [SerializeField] private float crossDamage = 22f;
        [SerializeField] private float grandDamage = 35f;
        [SerializeField] private float telegraphTime = 1.25f;
        [Tooltip("Запас к зоне креста — примерно радиус героини.")]
        [SerializeField] private float hitPadding = 0.35f;
        [Tooltip("Сколько мечей в «Линии» (в ярости — ещё вторая линия крест-накрест, на 2 меча короче).")]
        [SerializeField] private int lineCount = 6;
        [SerializeField] private float lineSpacing = 5f;
        [Tooltip("Длина рукава Великого креста.")]
        [SerializeField] private float grandArmLength = 16f;

        [Header("Мячи")]
        [SerializeField] private float ballDamage = 16f;
        [SerializeField] private float ballRadius = 0.85f;
        [Tooltip("Сколько раз мяч отскакивает (в ярости +1).")]
        [SerializeField] private int ballBounces = 3;

        [Header("Ритм")]
        [SerializeField] private Vector2 restTime = new(1.1f, 1.8f);

        // --- IBossBar
        public Health Health => _health;
        public bool FightStarted { get; private set; }
        public bool IsDead { get; private set; }
        public int PhaseCount => 2;
        public int PhaseIndex { get; private set; }
        public float GetPhaseThreshold(int index) => index <= 0 ? 1f : 0.5f;
        public string BarTitle => title;

        /// <summary>Серафим побеждён (после взрыва-креста).</summary>
        public event System.Action Defeated;

        // --- Для мечей
        public TestPlayer Player => player;
        public Material GoldMaterial => goldMaterial;
        public Material GlowMaterial => glowMaterial;
        public Material TelegraphOuterMaterial => telegraphOuter;
        public Material TelegraphFillMaterial => telegraphFill;
        /// <summary>Откуда вылетают мечи — над нимбом.</summary>
        public Vector3 LaunchPoint => (_visual != null ? _visual.position : transform.position + Vector3.up * hoverHeight) + Vector3.up * 3.4f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowColorId = Shader.PropertyToID("_Color");

        private Health _health;
        private Transform _visual, _body, _belt, _halo, _orbiters;
        private Renderer _bodyRenderer, _beltRenderer, _haloRenderer;
        private MaterialPropertyBlock _block;
        private Color _bodyBase = Color.white;
        private Mesh _octahedron;

        private Coroutine _fight;
        private readonly List<CrossSword> _swords = new();
        private Pattern? _forced;
        private Pattern _last = Pattern.Balls;
        private readonly List<AngelBall> _balls = new();
        private float _charge, _chargeTarget, _hitFlash;
        private bool _respawning;
        private Vector3 _lastPlayerPos, _playerVelocity;

        // =====================================================================
        // Жизненный цикл
        // =====================================================================

        private void Awake()
        {
            _health = GetComponent<Health>();
            _block = new MaterialPropertyBlock();
            BuildVisual();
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

        private void OnDestroy()
        {
            if (_octahedron != null)
                Destroy(_octahedron);
        }

        private void Start()
        {
            if (player == null)
                player = FindAnyObjectByType<TestPlayer>();
            if (player != null)
                _lastPlayerPos = player.transform.position;
            _fight = StartCoroutine(FightLoop());
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            TrackPlayer(dt);
            DebugKeys();
            AnimateVisual(dt);

            // Героиня погибла — встаёт у входа, мечи исчезают, бой продолжается
            if (player != null && player.IsDead && !_respawning && FightStarted)
                StartCoroutine(RespawnPlayer());

            // Фаза 2
            if (!IsDead && PhaseIndex == 0 && _health.Normalized <= 0.5f)
            {
                PhaseIndex = 1;
                _forced = Pattern.GrandCross;
                GameHud.ShowHint("Серафим в ярости — мечей станет больше", 3f);
                ScreenFx.Pulse(radial: 0.12f, split: 10f, chromatic: 1f, white: 0.25f, duration: 0.6f,
                    worldCenter: transform.position + Vector3.up * hoverHeight);
                TopDownCamera.Shake(0.6f);
            }

            _swords.RemoveAll(s => s == null);
        }

        private void TrackPlayer(float dt)
        {
            if (player == null || dt <= 0f)
                return;
            Vector3 position = player.transform.position;
            Vector3 velocity = (position - _lastPlayerPos) / dt;
            velocity.y = 0f;
            // Рывок и телепорт не считаем — иначе упреждение улетает
            if (velocity.sqrMagnitude > 20f * 20f)
                velocity = Vector3.zero;
            _playerVelocity = Vector3.Lerp(_playerVelocity, velocity, 1f - Mathf.Exp(-6f * dt));
            _lastPlayerPos = position;
        }

        private void DebugKeys()
        {
            var keyboard = Keyboard.current;
            if (!debugKeys || keyboard == null || MainMenu.IsOpen)
                return;
            if (keyboard.digit1Key.wasPressedThisFrame) _forced = Pattern.Hunt;
            if (keyboard.digit2Key.wasPressedThisFrame) _forced = Pattern.Line;
            if (keyboard.digit3Key.wasPressedThisFrame) _forced = Pattern.GrandCross;
            if (keyboard.digit4Key.wasPressedThisFrame) _forced = Pattern.Balls;
            if (keyboard.rKey.wasPressedThisFrame) ResetFight();
            if (keyboard.kKey.wasPressedThisFrame && !IsDead)
                _health.TakeDamage(new DamageInfo(_health.Current + 1f, null, Team.Player, transform.position + Vector3.up * hoverHeight, Vector3.down));
        }

        // =====================================================================
        // Бой
        // =====================================================================

        private IEnumerator FightLoop()
        {
            // Ждём героиню
            while (player == null || Flat(player.transform.position - transform.position).magnitude > startDistance || !player.InputEnabled)
            {
                if (player == null)
                    player = FindAnyObjectByType<TestPlayer>();
                yield return null;
            }

            yield return new WaitForSeconds(startDelay);
            FightStarted = true;
            if (entryBarrier != null)
                entryBarrier.SetActive(true);
            GameHud.ShowBossCard(title, subtitle, 2.6f);
            if (!string.IsNullOrEmpty(startHint))
                GameHud.ShowHint(startHint, 9f);
            ScreenFx.Pulse(radial: 0.1f, split: 8f, chromatic: 0.8f, duration: 0.6f, worldCenter: transform.position + Vector3.up * hoverHeight);
            yield return new WaitForSeconds(1.6f);

            while (!IsDead)
            {
                if (player == null || player.IsDead || _respawning)
                {
                    yield return null;
                    continue;
                }

                var pattern = ChoosePattern();
                _last = pattern;
                switch (pattern)
                {
                    case Pattern.Hunt: yield return Hunt(); break;
                    case Pattern.Line: yield return Line(); break;
                    case Pattern.GrandCross: yield return GrandCross(); break;
                    default: yield return Balls(); break;
                }

                // Передышка (окно для атаки); выбранный клавишей узор прерывает её
                float rest = Random.Range(restTime.x, restTime.y) * (PhaseIndex > 0 ? 0.7f : 1f);
                for (float t = 0f; t < rest && _forced == null; t += Time.deltaTime)
                    yield return null;
            }
        }

        private Pattern ChoosePattern()
        {
            if (_forced.HasValue)
            {
                var forced = _forced.Value;
                _forced = null;
                return forced;
            }

            bool rage = PhaseIndex > 0;
            (Pattern Kind, float Weight)[] table =
            {
                (Pattern.Hunt, 3f),
                (Pattern.Line, rage ? 2.6f : 2f),
                (Pattern.GrandCross, rage ? 1.6f : 1.1f),
                (Pattern.Balls, rage ? 1f : 1.5f),
            };
            float total = 0f;
            foreach (var (p, weight) in table)
                if (p != _last) total += weight;
            float roll = Random.value * total;
            foreach (var (p, weight) in table)
            {
                if (p == _last)
                    continue;
                roll -= weight;
                if (roll <= 0f)
                    return p;
            }
            return Pattern.Hunt;
        }

        /// <summary>Замах: ангел приподнимается, нимб и пояс разгораются.</summary>
        private IEnumerator Charge(float time, float strength = 1f)
        {
            _chargeTarget = strength;
            GlowFx.Star(LaunchPoint, 2.2f * strength, new Color(3f, 2.2f, 0.6f), Mathf.Max(0.2f, time * 0.8f));
            yield return new WaitForSeconds(time);
            _chargeTarget = 0f;
        }

        /// <summary>1 — Охота: мечи один за другим по героине, с упреждением; в ярости — больше и чаще.</summary>
        private IEnumerator Hunt()
        {
            bool rage = PhaseIndex > 0;
            yield return Charge(0.5f);
            int count = rage ? 6 : 4;
            float interval = rage ? 0.3f : 0.4f;
            for (int i = 0; i < count && !IsDead; i++)
            {
                Vector3 target = PredictPlayer(0.45f) + Flat(Random.insideUnitSphere) * 0.6f;
                LaunchCross(target, CameraYaw() + (i % 2 == 0 ? 0f : 45f), 1.7f, 4.2f, 0.75f, crossDamage, 1f, Speed(telegraphTime), 0f);
                yield return new WaitForSeconds(interval);
            }
            yield return new WaitForSeconds(Speed(telegraphTime));
        }

        /// <summary>2 — Линия: стена крестов поперёк пути к ангелу; в ярости — вторая, покороче, крест-накрест.</summary>
        private IEnumerator Line()
        {
            bool rage = PhaseIndex > 0;
            yield return Charge(0.6f);
            Vector3 toPlayer = Flat(player.transform.position - transform.position);
            if (toPlayer.sqrMagnitude < 0.01f)
                toPlayer = Vector3.forward;
            LaunchLine(player.transform.position, Vector3.Cross(Vector3.up, toPlayer.normalized), lineCount);
            if (rage)
            {
                yield return new WaitForSeconds(1.4f);
                LaunchLine(PredictPlayer(0.3f), toPlayer.normalized, Mathf.Max(2, lineCount - 2));
            }
            yield return new WaitForSeconds(Speed(telegraphTime) + 0.9f);
        }

        private void LaunchLine(Vector3 through, Vector3 along, int count)
        {
            float spacing = lineSpacing;
            float yaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
            Vector3 start = through - along * spacing * (count - 1) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                Vector3 point = start + along * spacing * i;
                if (Flat(point - transform.position).magnitude > arenaRadius)
                    continue;
                // Рукава вдоль линии перекрываются — сплошная полоса; пережидать некуда, только уйти поперёк
                LaunchCross(point, yaw, 1.4f, 3.1f, 0.7f, crossDamage, 0.85f, Speed(telegraphTime * 0.9f), i * 0.07f);
            }
        }

        /// <summary>3 — Великий крест: огромный меч по героине, рукава через всю арену; в ярости — ещё четыре малых по диагоналям.</summary>
        private IEnumerator GrandCross()
        {
            bool rage = PhaseIndex > 0;
            yield return Charge(1f, 1.6f);
            Vector3 target = player.transform.position;
            float yaw = CameraYaw();
            LaunchCross(target, yaw, 3.2f, grandArmLength, 1.5f, grandDamage, 2.2f, Speed(1.7f), 0f, true);
            if (rage)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector3 diagonal = Quaternion.Euler(0f, yaw + 45f + i * 90f, 0f) * Vector3.forward * 6.5f;
                    LaunchCross(target + diagonal, yaw + 45f, 1.6f, 3.2f, 0.7f, crossDamage, 1f, Speed(1.5f), 0.9f);
                }
            }
            yield return new WaitForSeconds(Speed(1.7f) + 1.2f);
        }

        /// <summary>4 — Мячи: золотые мячи один за другим из ядра в героиню, дальше скачут за ней (в ярости — больше и прыгучее).</summary>
        private IEnumerator Balls()
        {
            bool rage = PhaseIndex > 0;
            yield return Charge(0.5f, 0.8f);
            int count = rage ? 4 : 3;
            var settings = new AngelBall.Settings
            {
                Radius = ballRadius,
                Damage = ballDamage,
                Bounces = ballBounces + (rage ? 1 : 0),
                ThrowTime = rage ? 0.75f : 0.85f,
                HopTime = rage ? 0.58f : 0.66f,
                HopHeight = 2.9f,
                TurnLimit = rage ? 45f : 32f,
                MinHop = 3.5f,
                MaxHop = rage ? 7.5f : 6.5f,
            };
            for (int i = 0; i < count && !IsDead; i++)
            {
                Vector3 core = _visual != null ? _visual.position : transform.position + Vector3.up * hoverHeight;
                Vector3 aim = Flat(player.transform.position - core);
                aim = aim.sqrMagnitude > 0.01f ? aim.normalized : Vector3.forward;
                Vector3 target = PredictPlayer(settings.ThrowTime * 0.8f);
                if (i > 0)
                    target += Flat(Random.insideUnitSphere) * 1.5f;
                _balls.Add(AngelBall.Throw(this, core + aim * 1.8f, target, arenaRadius, settings));
                yield return new WaitForSeconds(rage ? 0.55f : 0.7f);
            }
            // Ждём, пока мячи доскачут
            for (float t = 0f; t < 6f && !IsDead; t += Time.deltaTime)
            {
                _balls.RemoveAll(b => b == null);
                if (_balls.Count == 0)
                    break;
                yield return null;
            }
            yield return new WaitForSeconds(0.3f);
        }

        private void LaunchCross(Vector3 target, float yaw, float radius, float armLength, float armWidth, float damage, float size,
            float telegraph, float delay, bool grand = false)
        {
            // Держим цель на платформе
            Vector3 fromCenter = Flat(target - transform.position);
            if (fromCenter.magnitude > arenaRadius)
                target = transform.position + fromCenter.normalized * arenaRadius;
            target.y = transform.position.y;

            var sword = CrossSword.Launch(this, new CrossStrike
            {
                Target = target,
                Yaw = yaw,
                Telegraph = telegraph,
                Radius = radius,
                ArmLength = armLength,
                ArmWidth = armWidth,
                Damage = damage,
                Size = size,
                Delay = delay,
                Grand = grand,
            });
            _swords.Add(sword);
        }

        /// <summary>Меч ударил: урон героине, если она в кресте (рывок с неуязвимостью спасает).</summary>
        public void ApplyCrossDamage(in CrossStrike strike)
        {
            if (player == null || player.IsDead || IsDead)
                return;
            Vector3 position = player.transform.position;
            if (!CrossSword.Contains(strike, position, hitPadding))
                return;
            Vector3 direction = Flat(position - strike.Target);
            direction = direction.sqrMagnitude > 0.01f ? direction.normalized : Vector3.forward;
            player.Health.TakeDamage(new DamageInfo(strike.Damage, gameObject, Team.Enemy, position + Vector3.up, direction));
        }

        private float Speed(float time) => PhaseIndex > 0 ? time * 0.82f : time;

        /// <summary>Где будет героиня через ahead секунд (на высоте пола арены).</summary>
        public Vector3 PredictPlayer(float ahead)
        {
            Vector3 position = player.transform.position + _playerVelocity * ahead;
            position.y = transform.position.y;
            return position;
        }

        /// <summary>Поворот камеры — кресты ложатся «плюсом» или «иксом» относительно экрана, так их легче читать.</summary>
        private static float CameraYaw()
        {
            var camera = Camera.main;
            return camera != null ? camera.transform.eulerAngles.y : 0f;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        // =====================================================================
        // Урон, смерть, сброс
        // =====================================================================

        private void OnDamaged(DamageInfo info)
        {
            _hitFlash = 1f;
        }

        private void OnDied()
        {
            IsDead = true;
            if (_fight != null)
                StopCoroutine(_fight);
            ClearSwords();
            _chargeTarget = 0f;

            Vector3 core = _visual != null ? _visual.position : transform.position + Vector3.up * hoverHeight;
            CrossBlast.Spawn(transform.position, 2.6f, new Color(4f, 3.4f, 1.8f, 1f), new Color(2.6f, 1.1f, 0.3f, 1f), glowMaterial, 2.2f);
            GlowFx.Orb(core, 7f, new Color(3.5f, 2.8f, 1.2f), 0.6f);
            GlowFx.Star(core, 8f, new Color(4f, 3.6f, 2f), 0.5f, true);
            ScreenFx.Pulse(radial: 0.2f, split: 14f, chromatic: 1f, white: 0.6f, duration: 1f, worldCenter: core);
            ScreenFx.ImpactFrames(4, 0.06f, true, 0.9f, core);
            TopDownCamera.Shake(1.4f);
            if (_visual != null)
                _visual.gameObject.SetActive(false);
            if (entryBarrier != null)
                entryBarrier.SetActive(false);
            GameHud.ShowTitle(victoryTitle, victorySubtitle, 4f);
            Defeated?.Invoke();
        }

        /// <summary>R: полное здоровье боссу и героине, героиня — у входа, мечи исчезают, бой сначала.</summary>
        public void ResetFight()
        {
            StopAllCoroutines();
            ClearSwords();
            IsDead = false;
            FightStarted = false;
            PhaseIndex = 0;
            _forced = null;
            _chargeTarget = 0f;
            _health.ResetHealth();
            if (_visual != null)
                _visual.gameObject.SetActive(true);
            if (entryBarrier != null)
                entryBarrier.SetActive(false);
            if (player != null && playerSpawn != null)
                player.ResetPlayer(playerSpawn.position, playerSpawn.rotation);
            _respawning = false;
            _fight = StartCoroutine(FightLoop());
        }

        private IEnumerator RespawnPlayer()
        {
            _respawning = true;
            yield return new WaitForSecondsRealtime(1.6f);
            ClearSwords();
            if (player != null && playerSpawn != null)
                player.ResetPlayer(playerSpawn.position, playerSpawn.rotation);
            GameHud.ShowHint("Ещё раз. Здоровье Серафима не восстановилось", 3f);
            yield return new WaitForSeconds(1f);
            _respawning = false;
        }

        private void ClearSwords()
        {
            foreach (var sword in _swords)
                if (sword != null)
                    Destroy(sword.gameObject);
            _swords.Clear();
            foreach (var ball in _balls)
                if (ball != null)
                    ball.Pop();
            _balls.Clear();
        }

        // =====================================================================
        // Вид
        // =====================================================================

        private void BuildVisual()
        {
            _visual = new GameObject("Visual").transform;
            _visual.SetParent(transform, false);
            _visual.localPosition = Vector3.up * hoverHeight;

            // Октаэдр, грани плоские
            _octahedron = BuildOctahedron();
            _body = new GameObject("Body").transform;
            _body.SetParent(_visual, false);
            _body.localScale = bodySize;
            _body.gameObject.AddComponent<MeshFilter>().sharedMesh = _octahedron;
            _bodyRenderer = _body.gameObject.AddComponent<MeshRenderer>();
            _bodyRenderer.sharedMaterial = bodyMaterial;
            _bodyRenderer.shadowCastingMode = ShadowCastingMode.Off;
            if (bodyMaterial != null && bodyMaterial.HasProperty(BaseColorId))
                _bodyBase = bodyMaterial.GetColor(BaseColorId);

            // Золотой пояс и нимб (плоские кольца, аддитивное свечение)
            _belt = RingPart("Belt", VfxMeshes.Ring, Vector3.zero, bodySize.x * 1.45f, out _beltRenderer);
            _halo = RingPart("Halo", VfxMeshes.RingThick, Vector3.up * (bodySize.y + 0.9f), 1.3f, out _haloRenderer);

            // Кружащие золотые ромбы
            _orbiters = new GameObject("Orbiters").transform;
            _orbiters.SetParent(_visual, false);
            for (int i = 0; i < 4; i++)
            {
                var gem = GameObject.CreatePrimitive(PrimitiveType.Cube);
                gem.name = "Gem_" + i;
                Destroy(gem.GetComponent<Collider>());
                gem.transform.SetParent(_orbiters, false);
                float angle = i * Mathf.PI * 0.5f;
                gem.transform.localPosition = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (bodySize.x * 1.75f);
                gem.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                gem.transform.localScale = Vector3.one * 0.45f;
                var renderer = gem.GetComponent<Renderer>();
                if (goldMaterial != null)
                    renderer.sharedMaterial = goldMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private Transform RingPart(string partName, Mesh mesh, Vector3 localPosition, float radius, out Renderer renderer)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(_visual, false);
            go.transform.localPosition = localPosition;
            // Кольцо лежит в плоскости XY — кладём горизонтально
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(radius, radius, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = glowMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        private void AnimateVisual(float dt)
        {
            if (_visual == null)
                return;
            float t = Time.time;
            _charge = Mathf.MoveTowards(_charge, _chargeTarget, dt * 3f);
            _hitFlash = Mathf.MoveTowards(_hitFlash, 0f, dt * 6f);

            // Парит, во время замаха приподнимается; вращается
            _visual.localPosition = Vector3.up * (hoverHeight + Mathf.Sin(t * 1.3f) * 0.25f + _charge * 1.2f);
            _body.localRotation = Quaternion.Euler(0f, t * (25f + _charge * 160f), 0f);
            _belt.localRotation = Quaternion.Euler(90f, 0f, -t * 40f);
            _halo.localRotation = Quaternion.Euler(90f, 0f, t * (60f + _charge * 300f));
            float haloRadius = 1.3f * (1f + _charge * 0.5f);
            _halo.localScale = new Vector3(haloRadius, haloRadius, 1f);
            _orbiters.localRotation = Quaternion.Euler(0f, t * (70f + _charge * 250f), 0f);
            _orbiters.localPosition = Vector3.up * Mathf.Sin(t * 2f) * 0.3f;

            float rage = PhaseIndex > 0 ? 1.3f : 1f;
            float glow = (1f + _charge * 1.6f) * rage;
            _block.Clear();
            _block.SetColor(GlowColorId, new Color(2.2f * glow, 1.5f * glow, 0.35f * glow, 1f));
            _beltRenderer.SetPropertyBlock(_block);
            _block.Clear();
            _block.SetColor(GlowColorId, new Color(2.8f * glow, 2.1f * glow, 0.7f * glow, 1f));
            _haloRenderer.SetPropertyBlock(_block);

            // Попадание — тело вспыхивает светлым
            _block.Clear();
            _block.SetColor(BaseColorId, Color.Lerp(_bodyBase, new Color(1f, 0.95f, 0.8f, 1f), _hitFlash));
            _bodyRenderer.SetPropertyBlock(_block);
        }

        private static Mesh BuildOctahedron()
        {
            Vector3[] corners =
            {
                Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back,
            };
            int[,] faces =
            {
                { 0, 4, 2 }, { 0, 2, 5 }, { 0, 5, 3 }, { 0, 3, 4 },
                { 1, 2, 4 }, { 1, 5, 2 }, { 1, 3, 5 }, { 1, 4, 3 },
            };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int f = 0; f < 8; f++)
            {
                Vector3 a = corners[faces[f, 0]], b = corners[faces[f, 1]], c = corners[faces[f, 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(normal, a + b + c) < 0f)
                {
                    (b, c) = (c, b);
                    normal = -normal;
                }
                int start = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                normals.Add(normal); normals.Add(normal); normals.Add(normal);
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            }
            var mesh = new Mesh { name = "AngelOctahedron", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, new List<Vector2>(new Vector2[vertices.Count]));
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
