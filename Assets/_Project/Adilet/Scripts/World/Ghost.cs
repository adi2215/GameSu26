using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Adilet
{
    /// <summary>
    /// Призрак — душа, запертая Башней. Без тела: круглая белая голова с огоньком-завитком на макушке
    /// и два вытянутых глазка. Это плоский спрайт, всегда повёрнутый к камере; форму рисует шейдер Adilet/Ghost.
    /// Плавно бродит вокруг своей точки (шум Перлина), покачивается. Огонёк на макушке живёт как пламя (это делает
    /// шейдер): гнётся волнами, вытягивается и опадает, с кончика отрываются куски. При движении он пружинисто
    /// отстаёт (кончик позже середины), а обрывки пламени (частицы Adilet/GhostScrap) остаются висеть позади.
    /// Голова поворачивается по ходу полёта; если герой рядом — подлетает ближе и смотрит на него. Иногда моргает.
    ///   GiveSoul(цель, время, onAbsorbed) — покружить вокруг героя и влететь в него, отдав силу (лифт).
    ///   Ghost.ReleaseAll(центр, радиус)   — души свободны: взлетают по спирали и тают (после победы над Стражем).
    /// Всё видимое собирается из кода при старте — нужен только материал (и тень по желанию).
    /// </summary>
    public class Ghost : MonoBehaviour
    {
        private enum Mode { Wander, Gift, Release }

        [Header("Материалы")]
        [Tooltip("Материал на шейдере Adilet/Ghost: голова, огонёк и глазки рисуются им.")]
        [SerializeField] private Material bodyMaterial;
        [SerializeField] private Material shadowMaterial;

        [Header("Вид")]
        [Tooltip("Размер: радиус головы = 0.45 × size м (вместе с огоньком ≈ 1.6 м при size 1).")]
        [SerializeField] private float size = 0.85f;
        [Tooltip("Цвет заливки, альфа — плотность.")]
        [SerializeField] private Color tint = new(1f, 1f, 1f, 0.93f);

        [Header("Обрывки огонька")]
        [Tooltip("Материал частиц на шейдере Adilet/GhostScrap. Пусто — без обрывков.")]
        [SerializeField] private Material scrapMaterial;
        [Tooltip("Обрывков в секунду, когда призрак почти висит на месте.")]
        [SerializeField] private float scrapRate = 1.6f;
        [Tooltip("Сколько обрывков в секунду добавляется на каждый м/с скорости.")]
        [SerializeField] private float scrapPerSpeed = 5f;

        [Header("Полёт")]
        [SerializeField] private float wanderRadius = 4f;
        [SerializeField] private Vector2 heightRange = new(1.4f, 3.2f);
        [SerializeField] private float wanderSpeed = 0.12f;
        [SerializeField] private float smoothTime = 1.1f;
        [Tooltip("Если герой ближе — призрак подлетает посмотреть на него.")]
        [SerializeField] private float curiosityRadius = 7f;
        [SerializeField] private float keepDistance = 2.4f;

        private static readonly List<Ghost> All = new();
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int PhaseId = Shader.PropertyToID("_Phase");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LookId = Shader.PropertyToID("_Look");
        private static readonly int MotionId = Shader.PropertyToID("_Motion");
        private const float HeadRadius = 0.45f;
        private static Mesh _spriteMesh;

        // Осевая линия огонька (x, y, полутолщина) — как kWisp в Ghost.shader
        private static readonly Vector3[] Wisp =
        {
            new(0.10f, 0.60f, 0.42f), new(0.45f, 1.20f, 0.42f), new(0.56f, 1.60f, 0.35f),
            new(0.30f, 1.98f, 0.24f), new(0.00f, 2.25f, 0.19f), new(0.10f, 2.55f, 0.16f),
            new(0.35f, 2.80f, 0.10f), new(0.42f, 3.00f, 0.045f), new(0.30f, 3.14f, 0f),
        };

        private Mode _mode = Mode.Wander;
        private Vector3 _anchor, _position, _velocity;
        private float _seed, _curious, _fade = 1f, _scale = 1f;
        private Transform _player;
        private Camera _camera;

        private Transform _sprite, _shadow;
        private Renderer _spriteRenderer, _shadowRenderer;
        private MaterialPropertyBlock _block;
        private float _blinkTimer, _blink;
        private float _flip = 1f, _flipTarget = 1f;
        private float _leanMid, _leanMidVelocity, _leanTip, _leanTipVelocity;
        private float _turn, _turnVelocity;
        private Vector2 _look;
        private float _wispLength = 0.9f, _sway = 0.3f, _swaySpeed = 3f, _flicker = 0.14f;
        private ParticleSystem _scraps;
        private float _scrapBudget;

        // Дар силы
        private Transform _giftTarget;
        private float _giftTimer, _giftOrbitTime, _giftAngle, _diveT;
        private bool _diving;
        private Vector3 _diveStart;
        private Action _onAbsorbed;

        // Освобождение
        private float _releaseDelay, _releaseTime;

        /// <summary>Отпустить души рядом с точкой: взлетают и тают.</summary>
        public static void ReleaseAll(Vector3 center, float radius)
        {
            foreach (var ghost in All.ToArray())
            {
                if (ghost == null || ghost._mode != Mode.Wander)
                    continue;
                Vector3 d = ghost._position - center;
                d.y = 0f;
                if (d.magnitude <= radius)
                    ghost.Release(Random.Range(0f, 1.2f));
            }
        }

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            _seed = Random.Range(0f, 100f);
            _anchor = transform.position;
            _position = transform.position;
            _blinkTimer = Random.Range(1f, 4f);
            _flip = _flipTarget = Random.value < 0.5f ? -1f : 1f; // огонёк загнут в разные стороны
            ReadShapeSettings();
            BuildVisuals();
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Start()
        {
            var player = FindAnyObjectByType<TestPlayer>();
            if (player != null)
                _player = player.transform;
        }

        // =====================================================================
        // Команды
        // =====================================================================

        /// <summary>Покружить вокруг цели orbitTime секунд и влететь в неё (дар силы).</summary>
        public void GiveSoul(Transform target, float orbitTime, Action onAbsorbed)
        {
            _mode = Mode.Gift;
            _giftTarget = target;
            _giftTimer = 0f;
            _giftOrbitTime = orbitTime;
            _giftAngle = Random.Range(0f, 360f);
            _diving = false;
            _onAbsorbed = onAbsorbed;
        }

        /// <summary>
        /// Проводник (GhostGuide): если задано — призрак летит к этой точке и смотрит на героя.
        /// null — снова бродит вокруг своего места.
        /// </summary>
        public Vector3? GuidePoint { get; set; }

        /// <summary>Просто бродит (не отдаёт душу и не улетает на свободу).</summary>
        public bool IsWandering => _mode == Mode.Wander;

        /// <summary>Сменить место, вокруг которого призрак бродит.</summary>
        public void SetAnchor(Vector3 anchor) => _anchor = anchor;

        /// <summary>Освободить: через delay секунд взлетает по спирали и тает.</summary>
        public void Release(float delay)
        {
            _mode = Mode.Release;
            _releaseDelay = delay;
            _releaseTime = 0f;
        }

        // =====================================================================
        // Полёт
        // =====================================================================

        private void Update()
        {
            float dt = Time.deltaTime;
            switch (_mode)
            {
                case Mode.Wander:
                    UpdateWander(dt);
                    break;
                case Mode.Gift:
                    UpdateGift(dt);
                    break;
                case Mode.Release:
                    UpdateRelease(dt);
                    break;
            }
        }

        private void UpdateWander(float dt)
        {
            // Проводник: летит к точке, чуть покачиваясь, и смотрит на героя
            if (GuidePoint.HasValue)
            {
                float time = Time.time;
                Vector3 goal = GuidePoint.Value + new Vector3(
                    Mathf.Sin(time * 0.9f + _seed) * 0.25f,
                    Mathf.Sin(time * 1.3f + _seed) * 0.15f,
                    Mathf.Cos(time * 0.7f + _seed) * 0.25f);
                _curious = Mathf.MoveTowards(_curious, 1f, dt);
                _position = Vector3.SmoothDamp(_position, goal, ref _velocity, 0.45f, 9f, dt);
                return;
            }

            float t = Time.time * wanderSpeed;
            var target = _anchor + new Vector3(
                (Mathf.PerlinNoise(t, _seed) - 0.5f) * 2.5f * wanderRadius,
                Mathf.Lerp(heightRange.x, heightRange.y, Mathf.PerlinNoise(_seed + 7.3f, t * 0.8f)),
                (Mathf.PerlinNoise(_seed + 3.1f, t) - 0.5f) * 2.5f * wanderRadius);

            // Любопытство: герой рядом — подлететь, но держаться на расстоянии
            float curiousGoal = 0f;
            if (_player != null)
            {
                Vector3 to = _player.position - _position;
                to.y = 0f;
                float distance = to.magnitude;
                if (distance < curiosityRadius && distance > 0.01f)
                {
                    curiousGoal = 1f - distance / curiosityRadius;
                    Vector3 near = _player.position - to.normalized * keepDistance + Vector3.up * 2.2f;
                    target = Vector3.Lerp(target, near, curiousGoal * 0.6f);
                }
            }
            _curious = Mathf.MoveTowards(_curious, curiousGoal, dt);

            _position = Vector3.SmoothDamp(_position, target, ref _velocity, smoothTime, 4f, dt);
        }

        private void UpdateGift(float dt)
        {
            if (_giftTarget == null)
            {
                _mode = Mode.Wander;
                return;
            }

            _giftTimer += dt;
            Vector3 center = _giftTarget.position + Vector3.up * 1.6f;

            if (!_diving)
            {
                // Кружат вокруг героя, сужая круг
                _giftAngle += 80f * dt;
                float k = Mathf.SmoothStep(0f, 1f, _giftTimer / Mathf.Max(0.1f, _giftOrbitTime));
                float radius = Mathf.Lerp(4.5f, 2.2f, k);
                float a = _giftAngle * Mathf.Deg2Rad;
                Vector3 goal = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius +
                               Vector3.up * (0.6f + 0.4f * Mathf.Sin(a * 2f + _seed));
                _position = Vector3.SmoothDamp(_position, goal, ref _velocity, 0.45f, 14f, dt);
                _curious = 1f;

                if (_giftTimer >= _giftOrbitTime)
                {
                    _diving = true;
                    _diveStart = _position;
                    _diveT = 0f;
                }
                return;
            }

            // Влетает в героя
            _diveT += dt / 0.4f;
            float e = Mathf.Clamp01(_diveT);
            _position = Vector3.Lerp(_diveStart, center, e * e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.8f);
            _scale = Mathf.Lerp(1f, 0.25f, e);
            if (_diveT >= 1f)
            {
                var glow = new Color(0.7f, 0.9f, 1f);
                GlowFx.Star(center, 1.3f, glow * 4f, 0.28f, false, 60f);
                GlowFx.Ring(center, Vector3.zero, 0.2f, 1.8f, glow * 2.5f, 0.35f);
                ImpactVfx.Hit(center, Vector3.up, glow, 10);
                ScreenFx.Pulse(split: 4f, chromatic: 0.5f, duration: 0.3f, worldCenter: center);
                _onAbsorbed?.Invoke();
                Vanish();
            }
        }

        private void UpdateRelease(float dt)
        {
            if (_releaseDelay > 0f)
            {
                _releaseDelay -= dt;
                UpdateWander(dt);
                return;
            }

            _releaseTime += dt;
            float k = _releaseTime;
            // Вверх по спирали, всё быстрее, и тает
            _giftAngle += 200f * dt;
            float a = _giftAngle * Mathf.Deg2Rad;
            Vector3 swirl = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.6f * dt * 6f);
            _velocity = Vector3.Lerp(_velocity, Vector3.up * (2f + 6f * k), dt * 2f);
            _position += _velocity * dt + swirl;
            _fade = Mathf.Clamp01(1f - (k - 0.8f) / 1.6f);

            if (Random.value < dt * 8f)
                GlowFx.Star(_position + Random.insideUnitSphere * 0.4f, 0.4f, new Color(0.8f, 0.95f, 1f) * 3f, 0.25f, false, 45f);

            if (_fade <= 0f)
                Vanish();
        }

        private void Vanish()
        {
            // Обрывки пусть дотают сами
            if (_scraps != null)
            {
                _scraps.transform.SetParent(null, true);
                Destroy(_scraps.gameObject, 2.5f);
                _scraps = null;
            }
            Destroy(gameObject);
        }

        // =====================================================================
        // Отрисовка
        // =====================================================================

        private void LateUpdate()
        {
            if (_camera == null)
                _camera = Camera.main;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float time = Time.time;
            float bob = Mathf.Sin(time * 1.7f + _seed) * 0.12f;
            transform.position = _position + Vector3.up * bob;
            transform.localScale = Vector3.one * _scale;

            Vector3 camRight = Vector3.right, camUp = Vector3.up;
            Quaternion camRotation = Quaternion.identity;
            if (_camera != null)
            {
                camRotation = _camera.transform.rotation;
                camRight = camRotation * Vector3.right;
                camUp = camRotation * Vector3.up;
            }

            float screenSpeed = Vector3.Dot(_velocity, camRight); // скорость вбок по экрану
            float speed = _velocity.magnitude;

            // Хвост: две пружины — середина догоняет быстро, кончик медленнее и с захлёстом
            float leanGoal = Mathf.Clamp(-screenSpeed * 0.22f, -0.6f, 0.6f);
            Spring(ref _leanMid, ref _leanMidVelocity, leanGoal, 18f, 5f, dt);
            Spring(ref _leanTip, ref _leanTipVelocity, leanGoal * 1.3f, 7f, 2.2f, dt);

            // Долго летит вбок — завиток плавно перекладывается назад
            if (Mathf.Abs(screenSpeed) > 0.6f)
                _flipTarget = -Mathf.Sign(screenSpeed);
            _flip = Mathf.MoveTowards(_flip, _flipTarget, dt * 1.2f);

            // Поворот головы: по ходу полёта; почти на месте — оглядывается; герой рядом — смотрит на него
            float turnGoal = Mathf.Clamp(screenSpeed * 0.9f, -1f, 1f);
            float still = 1f - Mathf.Clamp01(Mathf.Abs(screenSpeed));
            turnGoal += (Mathf.PerlinNoise(time * 0.25f, _seed) - 0.5f) * 0.9f * still;
            float lookUp = Vector3.Dot(_velocity, camUp) * 0.05f + (Mathf.PerlinNoise(_seed, time * 0.3f) - 0.5f) * 0.08f;
            if (_player != null && _curious > 0f)
            {
                Vector3 toPlayer = _player.position + Vector3.up * 1.4f - transform.position;
                var onScreen = new Vector2(Vector3.Dot(toPlayer, camRight), Vector3.Dot(toPlayer, camUp));
                if (onScreen.sqrMagnitude > 0.0001f)
                {
                    onScreen.Normalize();
                    turnGoal = Mathf.Lerp(turnGoal, onScreen.x * 0.8f, _curious * 0.8f);
                    lookUp = Mathf.Lerp(lookUp, onScreen.y * 0.12f, _curious);
                }
            }
            _turn = Mathf.SmoothDamp(_turn, Mathf.Clamp(turnGoal, -1f, 1f), ref _turnVelocity, 0.35f, 6f, dt);
            _look = Vector2.Lerp(_look, new Vector2(0f, Mathf.Clamp(lookUp, -0.12f, 0.12f)), 1f - Mathf.Exp(-6f * dt));

            // Спрайт смотрит в камеру и чуть наклоняется в сторону полёта
            if (_camera != null)
                _sprite.rotation = camRotation * Quaternion.Euler(0f, 0f, -_turn * 6f);

            // Моргание
            _blinkTimer -= dt;
            if (_blinkTimer <= 0f)
            {
                _blink += dt / 0.14f;
                if (_blink >= 1f)
                {
                    _blink = 0f;
                    _blinkTimer = Random.Range(2f, 5f);
                }
            }
            float open = 1f - Mathf.Sin(Mathf.Clamp01(_blink) * Mathf.PI) * 0.92f;

            _spriteRenderer.GetPropertyBlock(_block);
            _block.SetColor(ColorId, tint);
            _block.SetFloat(PhaseId, _seed);
            _block.SetVector(LookId, new Vector4(_look.x, _look.y, open, _fade));
            _block.SetVector(MotionId, new Vector4(_leanMid, _flip, _leanTip, _turn));
            _spriteRenderer.SetPropertyBlock(_block);

            EmitScraps(dt, speed);
            UpdateShadow(size * _scale);
        }

        private static void Spring(ref float value, ref float velocity, float target, float stiffness, float damping, float dt)
        {
            velocity += ((target - value) * stiffness - velocity * damping) * dt;
            value += velocity * dt;
        }

        /// <summary>
        /// Точка осевой линии огонька в «единицах головы» (xy) и её полутолщина (z) —
        /// тот же расчёт, что WispPoint в Ghost.shader (кроме ряби краёв).
        /// </summary>
        private Vector3 WispPoint(int i, float t)
        {
            Vector3 w = Wisp[i];
            float ft = t * _swaySpeed;
            float stretch = 1f + _flicker * (Mathf.Sin(ft * 1.3f + _seed) * 0.65f + Mathf.Sin(ft * 2.9f + _seed * 3f) * 0.35f);
            float y = 0.6f + (w.y - 0.6f) * _wispLength * stretch;
            float k = Mathf.Clamp01((y - 0.8f) / 2.2f);
            float wave = Mathf.Sin(ft - y * 2.6f + _seed) * 0.7f + Mathf.Sin(ft * 1.9f - y * 4.3f + _seed * 2f) * 0.3f;
            float x = w.x * _flip - _turn * 0.25f * (1f - k) + wave * _sway * k * (0.3f + 0.7f * k) +
                      Mathf.Lerp(_leanMid, _leanTip, k) * k;
            float radius = w.z * (1f + _flicker * 0.8f * Mathf.Sin(ft * 2f - y * 3f + _seed));
            return new Vector3(x, y, radius);
        }

        /// <summary>Обрывки пламени с верхушки огонька; в полёте — чаще, и они остаются позади.</summary>
        private void EmitScraps(float dt, float speed)
        {
            if (_scraps == null || _sprite == null || _fade <= 0.02f)
                return;

            _scrapBudget += dt * Mathf.Min(scrapRate + speed * scrapPerSpeed, 30f);
            if (_scrapBudget < 1f)
                return;

            float t = Time.timeSinceLevelLoad; // как _Time.y в шейдере
            float s = size * _scale;
            while (_scrapBudget >= 1f)
            {
                _scrapBudget -= 1f;
                int i = Random.Range(5, Wisp.Length - 1);
                Vector3 a = WispPoint(i, t), b = WispPoint(i + 1, t);
                Vector3 point = Vector3.Lerp(a, b, Random.value);
                var local = new Vector3(point.x + Random.Range(-1f, 1f) * point.z, point.y, 0.02f);

                var emit = new ParticleSystem.EmitParams
                {
                    position = _sprite.TransformPoint(local),
                    velocity = Vector3.up * Random.Range(0.3f, 0.7f) - _velocity * 0.3f + Random.insideUnitSphere * 0.2f,
                    startSize = Random.Range(0.28f, 0.48f) * s,
                    startLifetime = Random.Range(1f, 1.8f),
                    startColor = new Color(tint.r, tint.g, tint.b, _fade),
                    rotation = Random.Range(-20f, 20f),
                };
                _scraps.Emit(emit, 1);
            }
        }

        private void UpdateShadow(float s)
        {
            if (_shadow == null)
                return;

            bool hit = Physics.Raycast(transform.position, Vector3.down, out var info, 14f, ~0, QueryTriggerInteraction.Ignore);
            _shadowRenderer.enabled = hit && _fade > 0.05f;
            if (!hit)
                return;

            float height = info.distance;
            _shadow.SetPositionAndRotation(info.point + Vector3.up * 0.03f, Quaternion.Euler(90f, 0f, 0f));
            _shadow.localScale = Vector3.one * (Mathf.Lerp(1.1f, 0.5f, height / 7f) * s / Mathf.Max(0.01f, _scale));

            _shadowRenderer.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, new Color(0.02f, 0.02f, 0.06f, Mathf.Lerp(0.45f, 0.1f, height / 7f) * _fade));
            _shadowRenderer.SetPropertyBlock(_block);
        }

        // =====================================================================
        // Сборка
        // =====================================================================

        private void BuildVisuals()
        {
            _sprite = MakePart("Sprite", SpriteMesh, bodyMaterial, Vector3.one * (HeadRadius * size)).transform;
            _spriteRenderer = _sprite.GetComponent<Renderer>();

            if (shadowMaterial != null)
            {
                var shadow = MakePart("Shadow", Resources.GetBuiltinResource<Mesh>("Quad.fbx"), shadowMaterial, Vector3.one);
                _shadow = shadow.transform;
                _shadowRenderer = shadow.GetComponent<Renderer>();
            }

            if (scrapMaterial != null)
                BuildScraps();
        }

        private void ReadShapeSettings()
        {
            if (bodyMaterial == null)
                return;
            if (bodyMaterial.HasProperty("_WispLength"))
                _wispLength = bodyMaterial.GetFloat("_WispLength");
            if (bodyMaterial.HasProperty("_Sway"))
                _sway = bodyMaterial.GetFloat("_Sway");
            if (bodyMaterial.HasProperty("_SwaySpeed"))
                _swaySpeed = bodyMaterial.GetFloat("_SwaySpeed");
            if (bodyMaterial.HasProperty("_Flicker"))
                _flicker = bodyMaterial.GetFloat("_Flicker");
        }

        private void BuildScraps()
        {
            var go = new GameObject("WispScraps");
            go.transform.SetParent(transform, false);
            _scraps = go.AddComponent<ParticleSystem>();
            _scraps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _scraps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = 1.4f;
            main.startSpeed = 0f;
            main.startSize = 0.3f;
            main.gravityModifier = -0.04f;                              // понемногу всплывают
            main.simulationSpace = ParticleSystemSimulationSpace.World; // остаются позади
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.maxParticles = 40;

            // Выпускаем вручную (EmitScraps) — с верхушки огонька
            var emission = _scraps.emission;
            emission.enabled = false;
            var shape = _scraps.shape;
            shape.enabled = false;

            // Обрывок тает: держит размер, потом съёживается
            var sizeOverLifetime = _scraps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            var shrink = new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(0.15f, 1f), new Keyframe(0.6f, 0.85f),
                new Keyframe(1f, 0.25f));
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, shrink);

            var color = _scraps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.9f, 0.6f),
                    new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);

            var rotation = _scraps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f); // рад/с — чуть покачиваются

            // Лёгкая турбулентность и сопротивление воздуха: обрывки притормаживают и плывут
            var noise = _scraps.noise;
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.4f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var limit = _scraps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 3f;
            limit.drag = 1.6f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = scrapMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortingFudge = 10f; // рисуются позади головы
            // Шейдеру нужны: UV → TEXCOORD0.xy, случайное число частицы → .z, возраст 0..1 → .w
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.StableRandomX,
                ParticleSystemVertexStream.AgePercent,
            });

            _scraps.Play();
        }

        private GameObject MakePart(string partName, Mesh mesh, Material material, Vector3 scale)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(transform, false);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        /// <summary>
        /// Квад в «единицах головы»: центр головы в (0, 0), радиус головы 1, сверху место под огонёк,
        /// по бокам — под его изгибы и ореол, сверху — под отрывающиеся куски. Шейдер берёт форму прямо из этих координат.
        /// </summary>
        private static Mesh SpriteMesh => _spriteMesh != null ? _spriteMesh : _spriteMesh = BuildSpriteMesh();

        private static Mesh BuildSpriteMesh()
        {
            const float left = -2.3f, right = 2.3f, bottom = -1.35f, top = 4.8f;
            var mesh = new Mesh { name = "GhostSprite" };
            mesh.vertices = new[]
            {
                new Vector3(left, bottom, 0f), new Vector3(right, bottom, 0f),
                new Vector3(left, top, 0f), new Vector3(right, top, 0f),
            };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            mesh.hideFlags = HideFlags.HideAndDontSave;
            return mesh;
        }
    }
}
