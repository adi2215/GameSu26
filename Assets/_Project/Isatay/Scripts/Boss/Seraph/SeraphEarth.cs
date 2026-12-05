using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Adilet;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Isatay
{
    /// <summary>
    /// Земляная магия Серафима (босс этажа 3, Adilet.AngelBoss): своё дополнение Исатая, код Адилета не трогаем —
    /// объект сам появляется в сцене Isatay_Floor03, находит Серафима и читает его состояние (закрытые поля — только чтение).
    /// Куски земли — из самой арены: верх плиткой пола, низ скалой, как основание парящего острова.
    ///
    /// Защита:
    ///   • Каменные щиты — две плиты кружат вокруг Серафима: ловят выстрелы, сбивают героиню, если она полезла под них.
    ///     Разбиваются (выстрелы, удары, луч ульты пробивает насквозь); через время снова вырастают из пола.
    ///     Разбиты оба — Серафим в ответ бьёт Земляной волной.
    /// Атаки (между узорами крестового дождя, когда Серафим не замахивается и мечей нет):
    ///   1 — Каменная клетка: вокруг героини кольцо колонн с одним-двумя проходами, сверху — глыба, вырванная с края арены.
    ///       Выбегай в проход (или разбей колонну), пока глыба не рухнула.
    ///   2 — Таран щитов: плита срывается с орбиты и летит по прямой (путь горит на полу), сносит колонны на пути, потом возвращается.
    ///   3 — Земляная волна: кольцо каменных зубьев расходится от Серафима по всей арене. Перескочить нельзя —
    ///       рывком сквозь неё (неуязвимость) или в светлый проход. Если героиня жмётся к Серафиму — чаще эта атака.
    /// Ярость (Серафим ниже 50%): щиты быстрее и отрастают раньше, атаки чаще и плотнее.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class SeraphEarth : MonoBehaviour
    {
        public const string FloorSceneName = "Isatay_Floor03";

        private enum Attack { Cage, Ram, Quake }
        private enum ShieldState { Absent, Rising, Orbit, Busy, Returning }

        private class Shield
        {
            public EarthBlock Block;
            public ShieldState State;
            public float Timer;
            public float Slot;     // 0 или 180 — место на орбите
            public bool Hit;       // уже ударила героиню в этом заходе
        }

        [Header("Каменные щиты")]
        [SerializeField] private float shieldHealth = 60f;
        [SerializeField] private float shieldOrbitRadius = 3.9f;
        [Tooltip("Глыба-островок: радиус верха (плитка) и высота скалы под ней (м).")]
        [SerializeField] private Vector2 shieldSize = new(1.45f, 1.25f);
        [Tooltip("Высота верха глыбы над полом (низ — остриё — почти у пола: выстрелы ловит).")]
        [SerializeField] private float shieldHeight = 2.3f;
        [Tooltip("Ближняя глыба встаёт между Серафимом и героиней: скорость доворота орбиты (°/с). " +
                 "Вблизи героиня обегает быстрее — можно зайти сбоку.")]
        [SerializeField] private float shieldSpeed = 45f;
        [SerializeField] private float rageShieldSpeed = 70f;
        [SerializeField] private float shieldRegrow = 14f;
        [SerializeField] private float rageShieldRegrow = 10f;
        [SerializeField] private float shieldContactDamage = 12f;

        [Header("Атаки")]
        [SerializeField] private float pillarDamage = 16f;
        [SerializeField] private float slamDamage = 30f;
        [SerializeField] private float ramDamage = 22f;
        [SerializeField] private float quakeDamage = 18f;
        [SerializeField] private float pillarHealth = 20f;
        [SerializeField] private float boulderHealth = 30f;
        [SerializeField] private int maxObstacles = 30;
        [SerializeField] private float firstAttackDelay = 7f;
        [SerializeField] private Vector2 attackGap = new(5.5f, 8f);
        [SerializeField] private Vector2 rageAttackGap = new(3.8f, 5.5f);

        [Header("Тексты")]
        [SerializeField] private string shieldHint = "Каменные глыбы заслоняют Серафима — разбей их или обойди его вблизи";
        [SerializeField] private string brokenHint = "Щиты разбиты — бей Серафима, пока камни не вернулись!";

        private static readonly Color Amber = new(2.6f, 1.2f, 0.3f);
        private static readonly Color EarthGlow = new(2.2f, 1.4f, 0.55f);

        private AngelBoss _boss;
        private TestPlayer _player;
        private CharacterController _playerController;
        private Vector3 _center;
        private float _floorY, _arena = 20f, _searchTimer;
        private Material _top, _side, _glow, _outer, _fill;

        private static FieldInfo _swordsField, _chargeField, _radiusField, _swordPhaseField;

        private readonly Shield[] _shields = new Shield[2];
        private float _orbitAngle, _orbitSpeed;
        private readonly List<EarthBlock> _obstacles = new();
        private readonly List<GameObject> _transient = new();

        private bool _started, _attacking, _hintShown, _brokenHintShown, _done;
        private Attack _last = Attack.Quake;
        private Attack? _forced;
        private float _gap, _playerDeadCooldown;
        private Coroutine _attack;
        private Vector3 _lastPlayerPos, _playerVelocity;

        // =====================================================================
        // Появление в сцене этажа 3
        // =====================================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                TrySpawn(SceneManager.GetSceneAt(i));
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TrySpawn(scene);

        private static void TrySpawn(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.name != FloorSceneName)
                return;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponent<SeraphEarth>() != null)
                    return;
            var go = new GameObject("SeraphEarth (Isatay)");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<SeraphEarth>();
        }

        // =====================================================================
        // Поиск Серафима
        // =====================================================================

        private bool FindBoss()
        {
            if (_boss != null)
                return true;
            _searchTimer -= Time.deltaTime;
            if (_searchTimer > 0f)
                return false;
            _searchTimer = 0.5f;

            _boss = FindAnyObjectByType<AngelBoss>();
            if (_boss == null)
                return false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            _swordsField ??= typeof(AngelBoss).GetField("_swords", flags);
            _chargeField ??= typeof(AngelBoss).GetField("_chargeTarget", flags);
            _radiusField ??= typeof(AngelBoss).GetField("arenaRadius", flags);
            _swordPhaseField ??= typeof(CrossSword).GetField("_phase", flags);
            if (_radiusField != null && _radiusField.GetValue(_boss) is float radius)
                _arena = radius;

            _center = _boss.transform.position;
            _floorY = _center.y;
            EarthDebris.FloorY = _floorY;
            _glow = _boss.GlowMaterial;
            _outer = _boss.TelegraphOuterMaterial;
            _fill = _boss.TelegraphFillMaterial;
            FindArenaMaterials();
            _boss.Defeated += OnBossDefeated;
            return true;
        }

        /// <summary>Материалы самой арены: плитка пола и скала основания (иначе — золото Серафима).</summary>
        private void FindArenaMaterials()
        {
            var arena = _boss.transform.parent != null ? _boss.transform.parent : _boss.transform;
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial;
                if (m == null)
                    continue;
                if (_top == null && m.name.Contains("F1_Floor") && !m.name.Contains("Dark"))
                    _top = m;
                if (_side == null && m.name.Contains("Chunk"))
                    _side = m;
            }
            _top ??= _boss.GoldMaterial;
            _side ??= _top;
        }

        private void OnDestroy()
        {
            if (_boss != null)
                _boss.Defeated -= OnBossDefeated;
        }

        // =====================================================================
        // Кадр
        // =====================================================================

        private void Update()
        {
            if (_done || !FindBoss())
                return;

            // Серафима спрятали (проверка F8) или бой сброшен
            if (!_boss.isActiveAndEnabled || (_started && !_boss.FightStarted && !_boss.IsDead))
            {
                if (_started)
                    ResetAll();
                return;
            }
            if (!_boss.FightStarted || _boss.IsDead)
                return;

            if (_player == null)
            {
                _player = _boss.Player != null ? _boss.Player : FindAnyObjectByType<TestPlayer>();
                if (_player == null)
                    return;
                _playerController = _player.GetComponent<CharacterController>();
                _lastPlayerPos = _player.transform.position;
            }

            float dt = Time.deltaTime;
            TrackPlayer(dt);

            if (!_started)
            {
                _started = true;
                _gap = firstAttackDelay;
                StartCoroutine(RaiseShields());
            }

            // Героиня погибла — всё земляное рассыпается, после возрождения пауза
            if (_player.IsDead)
            {
                if (_attacking || _transient.Count > 0)
                    AbortAttack(true);
                _playerDeadCooldown = 3f;
            }
            else if (_playerDeadCooldown > 0f)
            {
                _playerDeadCooldown -= dt;
            }

            UpdateShields(dt);
            _obstacles.RemoveAll(o => o == null);
            _transient.RemoveAll(o => o == null);

            if (!_attacking && _playerDeadCooldown <= 0f && !_player.IsDead)
            {
                _gap -= dt;
                // Ждём окна: Серафим не замахивается и мечи уже ударили (иначе — не дольше 5 с сверх паузы)
                if (_gap <= 0f && (BossQuiet() || _gap < -5f))
                    _attack = StartCoroutine(RunAttack(ChooseAttack()));
            }
        }

        private void TrackPlayer(float dt)
        {
            if (dt <= 0f)
                return;
            Vector3 position = _player.transform.position;
            Vector3 velocity = Flat(position - _lastPlayerPos) / dt;
            if (velocity.sqrMagnitude > 20f * 20f)
                velocity = Vector3.zero;
            _playerVelocity = Vector3.Lerp(_playerVelocity, velocity, 1f - Mathf.Exp(-6f * dt));
            _lastPlayerPos = position;
        }

        private bool Rage => _boss != null && _boss.PhaseIndex > 0;

        /// <summary>
        /// Серафим «свободен»: не замахивается, мячи не скачут, и нет мечей, которые ещё не ударили
        /// (воткнутые в пол — уже не опасны: enum Phase { Waiting, Rising, Hovering, Falling, Stuck, Sinking }).
        /// </summary>
        private bool BossQuiet()
        {
            if (_chargeField != null && _chargeField.GetValue(_boss) is float charge && charge > 0.01f)
                return false;
            if (AngelBall.ActiveCount > 0)
                return false;
            if (_swordsField != null && _swordsField.GetValue(_boss) is IEnumerable swords)
                foreach (var sword in swords)
                {
                    if (sword is not CrossSword cross || cross == null)
                        continue;
                    if (_swordPhaseField == null || (int)_swordPhaseField.GetValue(cross) < 4)
                        return false;
                }
            return true;
        }

        // =====================================================================
        // Выбор и запуск атак
        // =====================================================================

        private Attack ChooseAttack()
        {
            if (_forced.HasValue)
            {
                var forced = _forced.Value;
                _forced = null;
                return forced;
            }

            bool rage = Rage;
            float distance = Flat(_player.transform.position - _center).magnitude;
            bool close = distance < 9f;
            bool shields = AliveShields() > 0;
            (Attack Kind, float Weight)[] table =
            {
                (Attack.Cage, close ? 0f : rage ? 2.2f : 2f),
                (Attack.Ram, !shields ? 0f : rage ? 2f : 1.6f),
                (Attack.Quake, close ? 3f : rage ? 1.2f : 0.8f),
            };
            float total = 0f;
            foreach (var (kind, weight) in table)
                if (kind != _last)
                    total += weight;
            float roll = Random.value * total;
            foreach (var (kind, weight) in table)
            {
                if (kind == _last || weight <= 0f)
                    continue;
                roll -= weight;
                if (roll <= 0f)
                    return kind;
            }
            return Attack.Quake;
        }

        private IEnumerator RunAttack(Attack attack)
        {
            _attacking = true;
            _last = attack;
            switch (attack)
            {
                case Attack.Cage: yield return Cage(); break;
                case Attack.Ram: yield return Ram(); break;
                default: yield return Quake(); break;
            }
            _attacking = false;
            _attack = null;
            var gap = Rage ? rageAttackGap : attackGap;
            _gap = Random.Range(gap.x, gap.y);
        }

        /// <summary>Прервать атаку: метки и летящие глыбы — прочь, колонны уходят под пол, щиты — на орбиту.</summary>
        private void AbortAttack(bool sinkObstacles)
        {
            if (_attack != null)
                StopCoroutine(_attack);
            _attack = null;
            _attacking = false;
            _gap = Mathf.Max(_gap, 2f);
            foreach (var go in _transient)
            {
                if (go == null)
                    continue;
                if (go.TryGetComponent(out EarthBlock block))
                    block.Shatter(Vector3.zero, 0.6f);
                else
                    Destroy(go);
            }
            _transient.Clear();
            if (sinkObstacles)
                foreach (var o in _obstacles)
                    if (o != null)
                        o.SinkAfter(Random.Range(0.1f, 0.5f), 0.4f);
            foreach (var s in _shields)
                if (s != null && s.State == ShieldState.Busy)
                    s.State = ShieldState.Returning;
        }

        private void ResetAll()
        {
            StopAllCoroutines();
            AbortAttack(true);
            for (int i = 0; i < _shields.Length; i++)
            {
                if (_shields[i]?.Block != null)
                    _shields[i].Block.Shatter(Vector3.zero, 0.6f);
                _shields[i] = null;
            }
            _started = false;
            _hintShown = _brokenHintShown = false;
            _forced = null;
        }

        private void OnBossDefeated()
        {
            _done = true;
            StopAllCoroutines();
            AbortAttack(false);
            // Земля Серафима рассыпается вместе с ним
            for (int i = 0; i < _shields.Length; i++)
            {
                var block = _shields[i]?.Block;
                if (block != null)
                    block.Shatter(Flat(block.transform.position - _center).normalized, 1.4f);
                _shields[i] = null;
            }
            foreach (var o in _obstacles)
                if (o != null)
                    o.SinkAfter(Random.Range(0.6f, 2f), 0.8f);
        }

        // =====================================================================
        // Каменные щиты
        // =====================================================================

        private IEnumerator RaiseShields()
        {
            yield return new WaitForSeconds(1.2f);
            Cast(1.2f);
            for (int i = 0; i < _shields.Length; i++)
            {
                _shields[i] = new Shield { Slot = i * 180f };
                SpawnShield(_shields[i]);
                yield return new WaitForSeconds(0.25f);
            }
            if (!_hintShown && !string.IsNullOrEmpty(shieldHint))
            {
                // После подсказки Серафима про кресты
                yield return new WaitForSeconds(8.5f);
                _hintShown = true;
                if (!_player.IsDead && !_boss.IsDead)
                    GameHud.ShowHint(shieldHint, 5f);
            }
        }

        private void SpawnShield(Shield shield)
        {
            float r = shieldSize.x, h = shieldSize.y;
            var block = EarthBlock.Create("SeraphShield", _boss.transform, EarthMeshes.Chunk(Random.Range(0, 6)),
                new Vector3(r, h, r), _top, _side, _glow, shieldHealth, 4);
            block.AddCollider(false, 0.85f);
            // Героиню глыба не держит (сбивает уроном), а выстрелы ловит
            if (_playerController != null && block.Collider != null)
                Physics.IgnoreCollision(_playerController, block.Collider);
            block.BrokenByHit += _ => OnShieldBroken(shield);

            shield.Block = block;
            shield.State = ShieldState.Rising;
            shield.Timer = 0f;
            block.transform.position = OrbitPosition(shield) + Vector3.down * (shieldHeight + h);
            ImpactVfx.Dust(OrbitPosition(shield), 1.6f, 8);
            ImpactVfx.Ring(OrbitPosition(shield), 1.8f, 0.4f);
            TopDownCamera.Shake(0.25f);
        }

        private Vector3 OrbitPosition(Shield shield)
        {
            float a = (_orbitAngle + shield.Slot) * Mathf.Deg2Rad;
            float bob = Mathf.Sin(Time.time * 1.7f + shield.Slot) * 0.12f;
            return _center + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * shieldOrbitRadius + Vector3.up * (shieldHeight + bob);
        }

        /// <summary>Глыба медленно вращается сама и чуть покачивается.</summary>
        private Quaternion OrbitRotation(Shield shield)
        {
            float t = Time.time;
            return Quaternion.Euler(Mathf.Sin(t * 1.3f + shield.Slot) * 5f, t * 40f + shield.Slot, Mathf.Cos(t * 1.1f + shield.Slot) * 5f);
        }

        private int AliveShields()
        {
            int count = 0;
            foreach (var s in _shields)
                if (s != null && s.Block != null && s.State != ShieldState.Absent)
                    count++;
            return count;
        }

        private void UpdateShields(float dt)
        {
            // Орбита доворачивает ближнюю глыбу на линию «Серафим — героиня»
            float target = 25f;
            if (!_player.IsDead)
            {
                Vector3 offset = Flat(_player.transform.position - _center);
                float bearing = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
                float best = float.MaxValue;
                foreach (var s in _shields)
                    if (s != null && s.Block != null && s.State is ShieldState.Orbit or ShieldState.Rising or ShieldState.Returning)
                    {
                        float error = Mathf.DeltaAngle(_orbitAngle + s.Slot, bearing);
                        if (Mathf.Abs(error) < Mathf.Abs(best))
                            best = error;
                    }
                float track = Rage ? rageShieldSpeed : shieldSpeed;
                if (best < float.MaxValue)
                    target = Mathf.Clamp(best * 3f, -track, track);
            }
            _orbitSpeed = Mathf.MoveTowards(_orbitSpeed, target, 140f * dt);
            _orbitAngle += _orbitSpeed * dt;
            foreach (var s in _shields)
            {
                if (s == null)
                    continue;
                if (s.State != ShieldState.Absent && s.Block == null)
                {
                    // Разбита не ударом (сбросом) — отрастёт
                    s.State = ShieldState.Absent;
                    s.Timer = Rage ? rageShieldRegrow : shieldRegrow;
                }

                switch (s.State)
                {
                    case ShieldState.Absent:
                        s.Timer -= dt;
                        if (s.Timer <= 0f && !_player.IsDead)
                            SpawnShield(s);
                        continue;

                    case ShieldState.Rising:
                    {
                        s.Timer += dt;
                        float u = Mathf.Clamp01(s.Timer / 0.7f);
                        float e = 1f - Mathf.Pow(1f - u, 3f);
                        s.Block.transform.SetPositionAndRotation(
                            OrbitPosition(s) + Vector3.down * (1f - e) * (shieldHeight + shieldSize.y), OrbitRotation(s));
                        if (Random.value < 0.4f)
                            ImpactVfx.Dust(Flat(OrbitPosition(s)) + Vector3.up * _floorY, 1.2f, 1);
                        if (u >= 1f)
                            s.State = ShieldState.Orbit;
                        break;
                    }

                    case ShieldState.Orbit:
                        s.Block.transform.SetPositionAndRotation(
                            Vector3.Lerp(s.Block.transform.position, OrbitPosition(s), 1f - Mathf.Exp(-14f * dt)),
                            Quaternion.Slerp(s.Block.transform.rotation, OrbitRotation(s), 1f - Mathf.Exp(-10f * dt)));
                        break;

                    case ShieldState.Returning:
                    {
                        var t = s.Block.transform;
                        t.SetPositionAndRotation(Vector3.MoveTowards(t.position, OrbitPosition(s), 9f * dt),
                            Quaternion.Slerp(t.rotation, OrbitRotation(s), 1f - Mathf.Exp(-6f * dt)));
                        s.Block.Glow = Mathf.MoveTowards(s.Block.Glow, 0f, dt * 2f);
                        if (Vector3.Distance(t.position, OrbitPosition(s)) < 0.25f)
                            s.State = ShieldState.Orbit;
                        break;
                    }
                }

                // Сбивает героиню, полезшую под плиту (на орбите)
                if ((s.State is ShieldState.Orbit or ShieldState.Rising) && TouchesShield(s.Block, 0.35f))
                {
                    Vector3 outward = Flat(_player.transform.position - _center);
                    Vector3 tangent = Vector3.Cross(Vector3.up, outward.normalized);
                    if (HurtPlayer(shieldContactDamage, (outward.normalized * 1.2f + tangent * 0.5f).normalized))
                        GameAudio.Play(Sfx.ShieldBlock, s.Block.transform.position, 1f, 0.85f);
                }
            }
        }

        /// <summary>Героиня под глыбой (с запасом margin).</summary>
        private bool TouchesShield(EarthBlock block, float margin)
        {
            if (_player == null || block == null)
                return false;
            Vector3 offset = _player.transform.position - block.transform.position;
            return Flat(offset).magnitude < shieldSize.x * 0.8f + margin && offset.y > -shieldHeight - 1f && offset.y < 0.5f;
        }

        private void OnShieldBroken(Shield shield)
        {
            shield.State = ShieldState.Absent;
            shield.Timer = Rage ? rageShieldRegrow : shieldRegrow;
            shield.Block = null;
            TopDownCamera.Shake(0.5f);
            GameAudio.Play(Sfx.BarrierDown, _center + Vector3.up * 2f, 0.7f, 0.8f);
            ScreenFx.Pulse(radial: 0.05f, split: 4f, duration: 0.3f, worldCenter: _center + Vector3.up * 2f);
            if (AliveShields() == 0)
            {
                if (!_brokenHintShown && !string.IsNullOrEmpty(brokenHint))
                {
                    _brokenHintShown = true;
                    GameHud.ShowHint(brokenHint, 3.5f);
                }
                // Ответ на разбитые щиты — земляная волна, скоро
                _forced = Attack.Quake;
                _gap = Mathf.Min(_gap, 1.6f);
            }
        }

        // =====================================================================
        // Общие кусочки
        // =====================================================================

        private Vector3 Core => _boss.LaunchPoint + Vector3.down * 3.4f;

        /// <summary>Серафим тянет землю: рыжее свечение в ядре, волна по полу, пыль, лёгкая тряска.</summary>
        private void Cast(float strength)
        {
            GlowFx.Star(Core, 2.4f * strength, Amber, 0.35f);
            GlowFx.Orb(Core, 3.2f * strength, EarthGlow * 0.6f, 0.4f);
            GlowFx.Ring(Floor(_center) + Vector3.up * 0.1f, Vector3.up, 1.5f, 5.5f * strength, Amber, 0.55f, default, true);
            ImpactVfx.Dust(Floor(_center), 3f, 6);
            TopDownCamera.Shake(0.15f * strength);
        }

        private EarthBlock SpawnPillar(Vector3 ground, float radius, float height, float eruptTime, float life)
        {
            var pillar = EarthBlock.Create("EarthPillar", transform, EarthMeshes.Prism(Random.Range(0, 6)),
                new Vector3(radius, height, radius), _top, _side, _glow, pillarHealth, Random.value < 0.5f ? 2 : 0);
            pillar.transform.rotation = Quaternion.Euler(Random.Range(-4f, 4f), Random.Range(0f, 360f), Random.Range(-4f, 4f));
            pillar.AddCollider(true, 0.9f);
            pillar.Erupt(ground, eruptTime);
            pillar.SinkAfter(life);
            AddObstacle(pillar);

            ImpactVfx.Dust(ground, radius, 2);
            ImpactVfx.Hit(ground + Vector3.up * 0.3f, Vector3.up, new Color(0.7f, 0.6f, 0.45f), 5);
            PillarHit(ground, radius + 0.1f, Flat(ground - _center).normalized);
            return pillar;
        }

        private void AddObstacle(EarthBlock block)
        {
            _obstacles.RemoveAll(o => o == null);
            _obstacles.Add(block);
            // Слишком много — старые уходят под пол
            for (int i = 0; i < _obstacles.Count - maxObstacles; i++)
                _obstacles[i].SinkAfter(0f, 0.35f);
        }

        /// <summary>Колонна вырвалась из-под героини: урон и подброс.</summary>
        private void PillarHit(Vector3 ground, float radius, Vector3 outward)
        {
            if (_player == null || _player.IsDead)
                return;
            Vector3 offset = Flat(_player.transform.position - ground);
            if (offset.magnitude > radius + 0.4f || Mathf.Abs(_player.transform.position.y - _floorY) > 1.6f)
                return;
            Vector3 away = offset.sqrMagnitude > 0.01f ? offset.normalized : outward;
            if (HurtPlayer(pillarDamage, away, 9f, 3.5f))
                return;
            // Неуязвима (рывок) — не даём застрять внутри колонны
            Vector3 safe = ground + away * (radius + 0.6f);
            safe.y = _player.transform.position.y;
            _player.Teleport(safe, _player.transform.rotation);
        }

        /// <summary>Урон героине с отбросом (и подбросом). false — неуязвима или мертва.</summary>
        private bool HurtPlayer(float damage, Vector3 direction, float launchUp = 0f, float launchOut = 0f)
        {
            if (_player == null || _player.IsDead || _player.Health == null || !_player.Health.IsAlive || _player.Health.Invulnerable)
                return false;
            direction = Flat(direction);
            direction = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
            Vector3 position = _player.transform.position;
            _player.Health.TakeDamage(new DamageInfo(damage, gameObject, Team.Enemy, position + Vector3.up, direction));
            if (launchUp > 0f && !_player.IsDead)
                _player.Launch(direction * launchOut + Vector3.up * launchUp, 0.25f);
            return true;
        }


        private Vector3 PredictPlayer(float ahead) => Floor(_player.transform.position + _playerVelocity * ahead);

        /// <summary>Точку — на пол арены, в кольцо [minRadius, arena − edge].</summary>
        private Vector3 ClampToArena(Vector3 point, float minRadius, float edge = 1.5f)
        {
            Vector3 offset = Flat(point - _center);
            float d = offset.magnitude;
            Vector3 dir = d > 0.01f ? offset / d : Vector3.forward;
            d = Mathf.Clamp(d, minRadius, _arena - edge);
            return Floor(_center + dir * d);
        }

        private Vector3 Floor(Vector3 v) => new(v.x, _floorY, v.z);

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        private T Track<T>(T component) where T : Component
        {
            if (component != null)
                _transient.Add(component.gameObject);
            return component;
        }

        // =====================================================================
        // 1 — Каменная клетка
        // =====================================================================

        private IEnumerator Cage()
        {
            bool rage = Rage;
            Cast(0.9f);
            const float ring = 4.3f;
            const int slots = 16;
            Vector3 center = ClampToArena(_player.transform.position, shieldOrbitRadius + ring + 2f, ring + 1f);
            Vector3 outward = Flat(center - _center).normalized;
            float outwardYaw = Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg;

            // Проходы: один (в ярости) или два, примерно напротив друг друга
            var gaps = new List<float> { outwardYaw + Random.Range(-70f, 70f) };
            if (!rage)
                gaps.Add(gaps[0] + 180f + Random.Range(-35f, 35f));
            var spots = new List<Vector3>();
            for (int i = 0; i < slots; i++)
            {
                float yaw = i * 360f / slots;
                bool gap = false;
                foreach (float g in gaps)
                    if (Mathf.Abs(Mathf.DeltaAngle(yaw, g)) < 360f / slots * 1.05f)
                        gap = true;
                if (gap)
                    continue;
                spots.Add(Floor(center + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * ring));
            }

            float telegraph = rage ? 0.7f : 0.85f;
            foreach (var spot in spots)
                Track(EarthMark.Disc(spot, 0.85f, telegraph, _outer, _fill));
            // Проходы подсвечены холодным светом
            foreach (float g in gaps)
            {
                Vector3 dir = Quaternion.Euler(0f, g, 0f) * Vector3.forward;
                Track(EarthMark.Line(Floor(center + dir * (ring - 1.2f)), Floor(center + dir * (ring + 1.4f)), 0.9f,
                    telegraph, _outer, _fill, 2.2f).Safe());
            }
            yield return new WaitForSeconds(telegraph);

            // Кольцо смыкается
            var cage = new List<EarthBlock>();
            float life = 6f;
            for (int i = 0; i < spots.Count; i++)
            {
                var pillar = SpawnPillar(spots[i], Random.Range(0.85f, 0.95f), Random.Range(2.6f, 3.2f), 0.12f, life);
                cage.Add(pillar);
                if (i % 2 == 1)
                    yield return null;
            }
            TopDownCamera.Shake(0.35f);

            // С края арены вырывается глыба и летит над клеткой
            Vector3 edge = Floor(_center + outward * (_arena + 2.5f)) + Vector3.down * 5f;
            ImpactVfx.Dust(Floor(_center + outward * (_arena + 1f)), 2.5f, 8);
            var boulder = Track(EarthBlock.Create("CageBoulder", transform, EarthMeshes.Chunk(Random.Range(0, 6)),
                new Vector3(2.4f, 1.7f, 2.4f), _top, _side, _glow, boulderHealth, 5));
            boulder.Breakable = false;
            Vector3 hover = center + Vector3.up * 11f;
            float rise = 0.85f;
            for (float t = 0f; t < rise; t += Time.deltaTime)
            {
                float u = t / rise;
                float e = 1f - (1f - u) * (1f - u);
                Vector3 position = Vector3.Lerp(edge, hover, e) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 5f;
                boulder.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, u * 120f, Mathf.Sin(u * 6f) * 10f));
                yield return null;
            }

            float hold = rage ? 1.05f : 1.3f;
            Track(EarthMark.Disc(center, ring - 0.2f, hold, _outer, _fill, 0.3f));
            for (float t = 0f; t < hold; t += Time.deltaTime)
            {
                float u = t / hold;
                boulder.Glow = u * 1.5f;
                boulder.Shake(0.05f + u * 0.12f);
                boulder.transform.SetPositionAndRotation(hover + Vector3.up * (1f - u) * 0.8f,
                    Quaternion.Euler(0f, 120f + u * 90f, 0f));
                yield return null;
            }

            // Удар
            Vector3 from = boulder.transform.position, to = center + Vector3.up * 1.2f;
            for (float t = 0f; t < 0.14f; t += Time.deltaTime)
            {
                boulder.transform.position = Vector3.Lerp(from, to, (t / 0.14f) * (t / 0.14f));
                yield return null;
            }
            boulder.Shatter(Vector3.zero, 1.6f);
            GameAudio.Play(Sfx.RamImpact, center, 1f, 0.85f);
            Vector3 toPlayer = Flat(_player.transform.position - center);
            if (toPlayer.magnitude < ring - 0.1f)
                HurtPlayer(slamDamage, toPlayer.sqrMagnitude > 0.01f ? toPlayer : outward, 6f, 2f);
            ImpactVfx.Ring(center, ring - 0.5f, 0.4f);
            ImpactVfx.Dust(center, ring * 0.7f, 14);
            GlowFx.Ring(center + Vector3.up * 0.1f, Vector3.up, 1f, ring + 2.5f, Amber, 0.5f, default, true);
            GlowFx.Orb(center + Vector3.up * 1f, 5f, EarthGlow, 0.3f);
            float near = Mathf.Clamp01(1f - toPlayer.magnitude / 25f);
            TopDownCamera.Shake(0.5f + 0.6f * near);
            ScreenFx.Pulse(radial: 0.1f * near, split: 8f * near, chromatic: 0.6f * near, white: 0.15f * near, duration: 0.45f,
                worldCenter: center + Vector3.up * 2f);
            ScreenFx.ImpactFrames(2, 0.05f, true, 0.6f, center + Vector3.up * 2f);

            // Клетка разлетается
            yield return new WaitForSeconds(0.08f);
            foreach (var pillar in cage)
            {
                if (pillar == null || pillar.Broken)
                    continue;
                pillar.Shatter(Flat(pillar.transform.position - center).normalized, 1.2f);
            }
            yield return new WaitForSeconds(0.6f);
        }

        // =====================================================================
        // 2 — Таран щитов
        // =====================================================================

        private IEnumerator Ram()
        {
            bool rage = Rage;
            Cast(0.6f);
            foreach (var s in _shields)
            {
                if (s == null || s.Block == null || s.State is ShieldState.Absent or ShieldState.Rising)
                    continue;
                s.State = ShieldState.Busy;
                s.Hit = false;
                var block = s.Block;
                var t = block.transform;

                // Замах: плита поворачивается к героине, отходит к Серафиму, прожилки разгораются
                float windup = rage ? 0.5f : 0.65f;
                Vector3 start = Floor(t.position) + Vector3.up * (shieldHeight - 0.6f);
                Vector3 dir = Flat(PredictPlayer(windup + 0.3f) - start);
                dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Flat(start - _center).normalized;
                float length = RayToEdge(start, dir) - 1f;
                length = Mathf.Clamp(length, 4f, 18f);
                Track(EarthMark.Line(Floor(start), Floor(start + dir * length), shieldSize.x * 0.85f, windup, _outer, _fill, 0.25f));
                Vector3 back = start - dir * 0.8f + Vector3.up * 0.6f;
                float spin = 0f;
                for (float w = 0f; w < windup && block != null; w += Time.deltaTime)
                {
                    float u = w / windup;
                    spin += Time.deltaTime * Mathf.Lerp(60f, 720f, u);
                    t.SetPositionAndRotation(Vector3.Lerp(t.position, back, 1f - Mathf.Exp(-10f * Time.deltaTime)),
                        Quaternion.Euler(0f, spin, 0f));
                    block.Glow = u * 1.6f;
                    block.Shake(0.04f + u * 0.08f);
                    yield return null;
                }
                if (block == null)
                    continue;

                // Бросок
                GlowFx.Star(t.position + Vector3.up * 1.4f, 2f, Amber, 0.15f);
                TopDownCamera.Shake(0.2f);
                GameAudio.Play(Sfx.Dash, t.position, 1f, 0.6f);
                float speed = rage ? 30f : 26f;
                float travelled = 0f, dust = 0f;
                Vector3 origin = back;
                while (travelled < length + 0.8f && block != null)
                {
                    float step = speed * Time.deltaTime;
                    travelled += step;
                    spin += Time.deltaTime * 900f;
                    // Ниже к полу: сбивает героиню на пути
                    t.SetPositionAndRotation(origin + dir * travelled + Vector3.down * Mathf.Min(0.6f, travelled * 0.2f),
                        Quaternion.Euler(0f, spin, 0f) * Quaternion.AngleAxis(-18f, Vector3.Cross(Vector3.up, dir)));
                    dust -= Time.deltaTime;
                    if (dust <= 0f)
                    {
                        dust = 0.05f;
                        ImpactVfx.Dust(Floor(t.position), 0.8f, 1);
                    }
                    // Сносит колонны на пути
                    foreach (var o in _obstacles)
                        if (o != null && !o.Broken && Flat(o.transform.position - t.position).magnitude < shieldSize.x * 0.8f + o.Radius * 0.6f)
                            o.Shatter(dir, 1.3f);
                    if (!s.Hit && TouchesShield(block, 0.5f))
                    {
                        s.Hit = true;
                        HurtPlayer(ramDamage, dir, 4f, 6f);
                    }
                    yield return null;
                }
                if (block == null)
                    continue;
                ImpactVfx.Dust(Floor(t.position), 1.5f, 5);
                block.Shake(0.15f);
                TopDownCamera.Shake(0.25f);
                GameAudio.Play(Sfx.RamImpact, t.position, 0.8f);
                yield return new WaitForSeconds(0.3f);
                s.State = ShieldState.Returning;
                yield return new WaitForSeconds(rage ? 0.15f : 0.3f);
            }
            yield return new WaitForSeconds(0.6f);
        }

        /// <summary>Расстояние по полу от точки до края арены в направлении dir.</summary>
        private float RayToEdge(Vector3 from, Vector3 dir)
        {
            Vector3 p = Flat(from - _center);
            float b = Vector3.Dot(p, dir);
            float c = p.sqrMagnitude - _arena * _arena;
            return -b + Mathf.Sqrt(Mathf.Max(0f, b * b - c));
        }

        // =====================================================================
        // 3 — Земляная волна
        // =====================================================================

        private IEnumerator Quake()
        {
            bool rage = Rage;
            float windup = rage ? 0.8f : 0.95f;

            // Проходы (холодный свет): там зубьев нет
            int gapCount = rage ? 1 : 2;
            const float gapWidth = 24f;
            var gaps = new List<float>();
            float baseYaw = Random.Range(0f, 360f);
            for (int i = 0; i < gapCount; i++)
                gaps.Add(baseYaw + i * 360f / gapCount + Random.Range(-30f, 30f));
            foreach (float g in gaps)
            {
                Vector3 dir = Quaternion.Euler(0f, g, 0f) * Vector3.forward;
                Track(EarthMark.Line(Floor(_center + dir * 4.6f), Floor(_center + dir * (_arena + 0.5f)), 1.3f,
                    windup, _outer, _fill, 2.4f).Safe());
            }

            // Замах: свет стягивается к Серафиму, земля дрожит
            for (float t = 0f; t < windup; t += Time.deltaTime)
            {
                if (Random.value < 0.25f)
                    GlowFx.Ring(Floor(_center) + Vector3.up * 0.12f, Vector3.up, 9f, 2.5f, Amber * 0.7f, 0.3f);
                if (Random.value < 0.2f)
                    ImpactVfx.Dust(Floor(_center + Flat(Random.onUnitSphere) * 6f), 1f, 1);
                TopDownCamera.Shake(0.04f + 0.1f * t / windup);
                yield return null;
            }
            Cast(1.4f);
            GameAudio.Play(Sfx.Quake, _center);
            GlowFx.Star(Core, 4f, Amber, 0.3f, true);
            ScreenFx.Pulse(radial: 0.08f, split: 6f, chromatic: 0.5f, duration: 0.4f, worldCenter: Core);

            // Кольцо зубьев: K сегментов едут от Серафима к краю
            const int segments = 44;
            const float startRadius = 4.4f;
            float speed = rage ? 12.5f : 10.5f;
            var teeth = new List<(EarthBlock Block, float Yaw)>();
            for (int i = 0; i < segments; i++)
            {
                float yaw = i * 360f / segments;
                bool inGap = false;
                foreach (float g in gaps)
                    if (Mathf.Abs(Mathf.DeltaAngle(yaw, g)) < gapWidth * 0.5f)
                        inGap = true;
                if (inGap)
                    continue;
                var tooth = Track(EarthBlock.Create("QuakeTooth", transform, EarthMeshes.Prism(i),
                    new Vector3(0.5f, 1.3f, 0.45f), _top, _side, _glow, 1f));
                tooth.Breakable = false;
                teeth.Add((tooth, yaw));
            }

            bool hit = false;
            float radius = startRadius, dust = 0f;
            while (radius < _arena + 1.5f)
            {
                radius += speed * Time.deltaTime;
                float width = 2f * Mathf.PI * radius / segments;
                foreach (var (tooth, yaw) in teeth)
                {
                    if (tooth == null)
                        continue;
                    Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    float wobble = Mathf.Sin(yaw * 3.1f + radius * 1.7f) * 0.18f;
                    tooth.transform.SetPositionAndRotation(Floor(_center + dir * radius) + Vector3.up * (wobble - 0.25f),
                        Quaternion.LookRotation(dir) * Quaternion.Euler(-14f, 0f, 0f));
                    tooth.Body.localScale = new Vector3(width * 0.62f, 1.3f + wobble, 0.45f);
                }
                dust -= Time.deltaTime;
                if (dust <= 0f)
                {
                    dust = 0.04f;
                    if (teeth.Count > 0)
                    {
                        float y = teeth[Random.Range(0, teeth.Count)].Yaw;
                        ImpactVfx.Dust(Floor(_center + Quaternion.Euler(0f, y, 0f) * Vector3.forward * radius), 0.8f, 1);
                    }
                }

                // Задело героиню на фронте волны (не в проходе)
                if (!hit && !_player.IsDead)
                {
                    Vector3 offset = Flat(_player.transform.position - _center);
                    float yawPlayer = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
                    bool inGap = false;
                    foreach (float g in gaps)
                        if (Mathf.Abs(Mathf.DeltaAngle(yawPlayer, g)) < gapWidth * 0.5f - 2f)
                            inGap = true;
                    if (!inGap && Mathf.Abs(offset.magnitude - radius) < 0.6f &&
                        _player.transform.position.y - _floorY < 1.2f)
                        hit = HurtPlayer(quakeDamage, offset, 8f, 5f);
                }
                yield return null;
            }
            // Волна оседает в пол
            foreach (var (tooth, _) in teeth)
                if (tooth != null)
                    tooth.SinkAfter(0f, 0.3f);
            yield return new WaitForSeconds(0.5f);
        }
    }
}
