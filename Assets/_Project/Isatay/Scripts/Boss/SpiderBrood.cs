using System.Collections;
using System.Collections.Generic;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Отход Инкубатора: на порогах здоровья паук отпрыгивает на стену логова, забирается под самый верх
    /// (там его не достать — неуязвим) и сбрасывает выводок паучат. Каждый живой паучонок связан с матерью
    /// светящейся нитью и лечит её. Перебила выводок — паук сразу спрыгивает; не успела — спрыгивает сам
    /// через maxHangTime, а оставшиеся паучата продолжают охоту, но уже не лечат.
    /// Мозг Адилета на время отхода выключен (без правок его кода), арена при сбросе всё возвращает.
    /// </summary>
    [RequireComponent(typeof(SpiderBoss))]
    public class SpiderBrood : MonoBehaviour
    {
        [SerializeField] private Spiderling template;
        [SerializeField] private Material tetherMaterial;

        [Header("Когда отходит")]
        [Tooltip("Доли здоровья, на которых паук уходит на стену (каждая — один раз за бой).")]
        [SerializeField] private float[] thresholds = { 0.6f, 0.3f };
        [Tooltip("Сколько паучат на каждом пороге.")]
        [SerializeField] private int[] broodSize = { 4, 6 };

        [Header("Стена")]
        [SerializeField] private float hangHeight = 8.5f;
        [SerializeField] private float jumpTime = 0.7f;
        [SerializeField] private float climbTime = 1.3f;
        [SerializeField] private float descendTime = 0.8f;
        [Tooltip("Дольше этого на стене не сидит, даже если выводок жив.")]
        [SerializeField] private float maxHangTime = 18f;

        [Header("Выводок")]
        [SerializeField] private float dropInterval = 0.3f;
        [SerializeField] private float dropTime = 0.9f;
        [Tooltip("Лечение от одного живого паучонка: доля максимума здоровья в секунду.")]
        [SerializeField] private float healPerSpiderling = 0.008f;
        [SerializeField] private float tetherSag = 1.4f;

        public bool Retreating { get; private set; }

        private BossBrain _brain;
        private SpiderBoss _spider;
        private SpiderLegs _legs;
        private Health _health;
        private TestPlayer _player;
        private int _nextThreshold;
        private Coroutine _routine;
        private readonly List<Spiderling> _brood = new();
        private readonly List<LineRenderer> _tethers = new();
        private const int TetherPoints = 10;

        private void Awake()
        {
            _brain = GetComponent<BossBrain>();
            _spider = GetComponent<SpiderBoss>();
            _legs = GetComponent<SpiderLegs>();
            _health = GetComponent<Health>();
        }

        private void Start() => _player = FindAnyObjectByType<TestPlayer>();

        private void OnEnable() => _brain.Defeated += OnDefeated;
        private void OnDisable() => _brain.Defeated -= OnDefeated;

        private void OnDestroy() => ClearBrood(false);

        private void Update()
        {
            // Арена сброшена (героиня погибла) — всё сначала
            if (!_brain.FightStarted)
            {
                if (Retreating)
                    Abort();
                // Здоровье после гибели героини не сбрасывается (отметки BossCheckpoints) —
                // пройденные пороги, что остались выше текущего здоровья, второй раз не срабатывают
                _nextThreshold = 0;
                while (_nextThreshold < thresholds.Length && _health.Normalized <= thresholds[_nextThreshold])
                    _nextThreshold++;
                if (_brood.Count > 0)
                    ClearBrood(false);
                SpiderWebPatch.ClearAll();
                return;
            }

            if (Retreating || template == null || !_spider.HasWalls || _brain.IsDead || _brain.IsFlying)
                return;
            if (_nextThreshold >= thresholds.Length || _brain.StateName != "Chase")
                return;
            if (_health.Normalized > thresholds[_nextThreshold])
                return;

            int count = broodSize.Length > 0 ? broodSize[Mathf.Min(_nextThreshold, broodSize.Length - 1)] : 4;
            _nextThreshold++;
            _routine = StartCoroutine(Retreat(count));
        }

        // ---------------------------------------------------------------------

        private IEnumerator Retreat(int count)
        {
            Retreating = true;
            _health.Invulnerable = true;
            _brain.enabled = false;            // мозг на паузе: ни атак, ни погони
            _brain.BeginFlight();
            _spider.Roar(0.9f);
            GameHud.ShowHint("Арахнид-инкубатор уходит на стену — выводок кормит его. Перебей паучат!", 3.5f);
            yield return new WaitForSeconds(0.9f);

            // Прыжок на ближайшую стену
            float u = _spider.WallAngleOf(transform.position);
            Vector3 start = transform.position;
            Quaternion startRotation = transform.rotation;
            Vector3 wall = _spider.WallPoint(u, 3.5f);
            Quaternion wallRotation = _spider.WallRotation(u, 0f);
            _spider.OnLeapStart();
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / jumpTime);
                _brain.SetFlightPosition(Vector3.Lerp(start, wall, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 3f));
                transform.rotation = Quaternion.Slerp(startRotation, wallRotation, t * t);
                yield return null;
            }
            _spider.OnWallLanded();

            // Вверх по стене, под самый карниз
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / climbTime);
                float h = Mathf.Lerp(3.5f, hangHeight, t * t * (3f - 2f * t));
                _brain.SetFlightPosition(_spider.WallPoint(u, h));
                transform.rotation = Quaternion.Slerp(transform.rotation, wallRotation, Time.deltaTime * 8f);
                yield return null;
            }

            // Выводок падает из брюшка
            _spider.Roar(0.6f);
            for (int i = 0; i < count; i++)
            {
                SpawnSpiderling();
                yield return new WaitForSeconds(dropInterval);
            }

            // Висит и кормится, пока жив выводок
            Vector3 hang = _spider.WallPoint(u, hangHeight);
            float hangTime = 0f, pulse = 0f;
            while (hangTime < maxHangTime && AliveCount() > 0)
            {
                float dt = Time.deltaTime;
                hangTime += dt;
                int alive = AliveCount();
                _health.Heal(healPerSpiderling * _health.Max * alive * dt);
                _brain.SetFlightPosition(hang + Vector3.up * (Mathf.Sin(Time.time * 1.3f) * 0.25f));
                UpdateTethers();
                pulse -= dt;
                if (pulse <= 0f)
                {
                    pulse = 0.8f;
                    _spider.GlowPulse(1.2f);
                    GlowFx.Star(_spider.AbdomenCenter, 2.2f, new Color(1f, 0.4f, 0.25f) * 1.5f, 0.3f);
                }
                yield return null;
            }
            HideTethers();

            if (AliveCount() == 0)
                GameHud.ShowHint("Выводок перебит — Арахнид-инкубатор срывается со стены!", 2.5f);

            // Прыжок вниз, в арену
            _spider.OnWallLeft();
            Vector3 from = transform.position;
            Quaternion fromRotation = transform.rotation;
            Vector3 landing = _spider.WallPoint(u, 0f, 7f);
            landing.y = _spider.FloorY;
            Vector3 face = _player != null ? _player.transform.position - landing : _spider.ArenaCenter - landing;
            face.y = 0f;
            Quaternion upright = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : Quaternion.identity;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / descendTime);
                _brain.SetFlightPosition(Vector3.Lerp(from, landing, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 2.5f));
                transform.rotation = Quaternion.Slerp(fromRotation, upright, Mathf.Clamp01(t * 1.6f));
                yield return null;
            }
            transform.rotation = upright;
            Land(landing);

            _brain.EndFlight();
            _health.Invulnerable = false;
            _brain.enabled = true;
            Retreating = false;
            _routine = null;
        }

        private void Land(Vector3 p)
        {
            if (_legs != null)
                _legs.Snap();
            ImpactVfx.Ring(p, 4f, 0.5f);
            ImpactVfx.Dust(p, 4f, 24);
            TopDownCamera.Shake(0.8f);
            GameAudio.Play(Sfx.RamImpact, p, 1f, 0.85f);
            // Не бьёт — только отталкивает, если героиня стоит в точке приземления
            if (_player != null)
            {
                Vector3 d = _player.transform.position - p;
                d.y = 0f;
                if (d.magnitude < 4.5f)
                    _player.Push((d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward) * 10f);
            }
        }

        private void Abort()
        {
            if (_routine != null)
                StopCoroutine(_routine);
            _routine = null;
            HideTethers();
            ClearBrood(false);
            _spider.OnWallLeft();
            _health.Invulnerable = false;
            _brain.enabled = true;
            Retreating = false;
        }

        private void OnDefeated()
        {
            ClearBrood(true);
            SpiderWebPatch.ClearAll();
        }

        // ---------------------------------------------------------------------
        // Выводок и нити
        // ---------------------------------------------------------------------

        private void SpawnSpiderling()
        {
            Vector3 from = _spider.AbdomenCenter;
            Vector3 center = _spider.ArenaCenter;
            float radius = _spider.WallRadius - 2.5f;
            GameAudio.Play(Sfx.EggHatch, from);
            // Падают вокруг героини, но не прямо на неё
            Vector3 around = _player != null ? _player.transform.position : center;
            Vector2 r = Random.insideUnitCircle.normalized * Random.Range(4f, 8f);
            Vector3 to = new(around.x + r.x, center.y, around.z + r.y);
            Vector3 d = to - center;
            d.y = 0f;
            if (d.magnitude > radius - 1f)
                to = center + d.normalized * (radius - 1f);

            var ling = Instantiate(template, from, Quaternion.identity);
            ling.name = "Spiderling";
            ling.gameObject.SetActive(true);
            ling.Drop(from, to, dropTime, _player, center, radius);
            ling.Died += OnSpiderlingDied;
            _brood.Add(ling);
            _spider.GlowPulse(2f);
            ImpactVfx.Hit(from, Vector3.down, new Color(1f, 0.4f, 0.25f), 6);
        }

        private void OnSpiderlingDied(Spiderling ling)
        {
            int i = _brood.IndexOf(ling);
            if (i >= 0 && i < _tethers.Count && _tethers[i] != null)
                _tethers[i].enabled = false;
            // Нить рвётся — мать вздрагивает
            if (Retreating)
                _spider.GlowPulse(0.8f);
        }

        private int AliveCount()
        {
            int n = 0;
            foreach (var ling in _brood)
                if (ling != null && ling.IsAlive)
                    n++;
            return n;
        }

        private void UpdateTethers()
        {
            Vector3 from = _spider.AbdomenCenter;
            for (int i = 0; i < _brood.Count; i++)
            {
                var ling = _brood[i];
                var line = GetTether(i);
                if (ling == null || !ling.IsAlive)
                {
                    line.enabled = false;
                    continue;
                }
                line.enabled = true;
                Vector3 to = ling.TetherPoint;
                for (int k = 0; k < TetherPoints; k++)
                {
                    float t = k / (TetherPoints - 1f);
                    line.SetPosition(k, Vector3.Lerp(from, to, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * tetherSag));
                }
                line.widthMultiplier = 0.07f + 0.03f * Mathf.Sin(Time.time * 6f + i);
            }
        }

        private LineRenderer GetTether(int i)
        {
            while (_tethers.Count <= i)
            {
                var go = new GameObject("BroodTether");
                go.transform.SetParent(transform, false);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = tetherMaterial;
                line.positionCount = TetherPoints;
                line.useWorldSpace = true;
                line.numCapVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                _tethers.Add(line);
            }
            return _tethers[i];
        }

        private void HideTethers()
        {
            foreach (var line in _tethers)
                if (line != null)
                    line.enabled = false;
        }

        private void ClearBrood(bool withPuff)
        {
            foreach (var ling in _brood)
                if (ling != null)
                {
                    ling.Died -= OnSpiderlingDied;
                    ling.Despawn(withPuff);
                }
            _brood.Clear();
            HideTethers();
        }
    }
}
