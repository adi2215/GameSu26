using System.Collections;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Душа, запертая в полом брюшке паука-инкубатора. Рисуется тем же шейдером, что и призраки
    /// Адилета (M_FX_Ghost): спрайт смотрит в камеру, моргает и медленно плавает внутри клетки-брюшка.
    /// Когда паука бьют — души мечутся; Free() — сота лопается, на её месте появляется
    /// настоящий призрак (Adilet.Ghost), вылетает наружу и, свободный, улетает вверх.
    /// </summary>
    public class CagedSoul : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int PhaseId = Shader.PropertyToID("_Phase");
        private static readonly int LookId = Shader.PropertyToID("_Look");
        private static readonly int MotionId = Shader.PropertyToID("_Motion");
        private const float HeadRadius = 0.45f;

        [SerializeField] private Material bodyMaterial;
        [SerializeField] private float size = 0.42f;
        [SerializeField] private Color tint = new(0.85f, 0.97f, 1f, 0.95f);
        [Tooltip("Неактивный шаблон призрака (Adilet.Ghost) — копия вылетает при освобождении.")]
        [SerializeField] private GameObject ghostTemplate;
        [Tooltip("Наружу от соты (в мире) — куда душа вырывается.")]
        [SerializeField] private Vector3 outwardLocal = Vector3.up;
        [Tooltip("Как далеко душа отплывает от своей точки (локально к брюшку).")]
        [SerializeField] private Vector3 wanderRadius = new(0.9f, 0.5f, 1.2f);
        [SerializeField] private float wanderSpeed = 0.25f;

        public bool IsFree { get; private set; }

        private Transform _sprite;
        private Renderer _renderer;
        private MaterialPropertyBlock _block;
        private Camera _camera;
        private float _seed;
        private float _agitation;
        private float _blinkTimer, _blink;
        private float _flip = 1f;
        private float _wanderTime;

        public void Setup(Material material, GameObject template, Vector3 outward)
        {
            bodyMaterial = material;
            ghostTemplate = template;
            outwardLocal = outward;
        }

        /// <summary>Дёрнуться (паук получил удар или ревёт).</summary>
        public void Agitate(float amount) => _agitation = Mathf.Clamp01(_agitation + amount);

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            _seed = Random.Range(0f, 100f);
            _wanderTime = Random.Range(0f, 50f);
            _blinkTimer = Random.Range(1f, 4f);
            _flip = Random.value < 0.5f ? -1f : 1f;
            BuildSprite();
        }

        private void BuildSprite()
        {
            if (_sprite != null || bodyMaterial == null)
                return;
            var go = new GameObject("SoulSprite");
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * (HeadRadius * size);
            go.AddComponent<MeshFilter>().sharedMesh = SpriteMesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = bodyMaterial;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _sprite = go.transform;
        }

        /// <summary>Вернуть душу в клетку (сброс арены).</summary>
        public void Restore()
        {
            StopAllCoroutines();
            IsFree = false;
            _agitation = 0f;
            BuildSprite();
            if (_sprite != null)
                _sprite.gameObject.SetActive(true);
        }

        public void Free(float releaseDelay)
        {
            if (IsFree)
                return;
            IsFree = true;
            Vector3 p = _sprite != null ? _sprite.position : transform.position;
            if (_sprite != null)
                _sprite.gameObject.SetActive(false);

            Vector3 outward = transform.TransformDirection(outwardLocal).normalized;
            ImpactVfx.Hit(p, outward, new Color(0.55f, 0.95f, 1f), 10);
            GameAudio.Play(Sfx.EggHatch, p, 0.6f, 1.25f);
            GameAudio.Play(Sfx.GhostWhisper, p, 0.6f, 1.1f);
            GlowFx.Ring(p, outward, 0.1f, 1.1f, new Color(0.7f, 0.95f, 1f) * 2.5f, 0.35f);
            GlowFx.Star(p, 0.9f, new Color(0.8f, 1f, 1f) * 3f, 0.3f);

            if (ghostTemplate == null)
                return;
            // Призрак берёт «дом» из позиции в Awake — ставим чуть снаружи соты, потом включаем
            var ghost = Instantiate(ghostTemplate, p + outward * 0.6f, Quaternion.identity);
            ghost.name = "FreedSoul";
            ghost.SetActive(true);
            if (ghost.TryGetComponent<Ghost>(out var g))
                g.Release(releaseDelay);
        }

        /// <summary>
        /// Душа ослабла и не улетает: выпадает из брюшка на пол (home) и остаётся там призраком,
        /// которого героиня может забрать (Adilet.SoulPickup — +1 душа в копилку SoulBank).
        /// </summary>
        public void Drop(Vector3 home, float delay, float flightTime = 0.8f) => Escape(home, delay, true, 0.25f, flightTime);

        /// <summary>
        /// Вырваться из соты с анимацией: душа прижимается к стенке и дрожит (накал), сота трескается вспышкой,
        /// душа кометой со светящимся хвостом вылетает по спирали. drop — дугой падает на пол в home и становится
        /// призраком-подбиралкой (SoulPickup); иначе взмывает вверх и улетает свободным призраком.
        /// </summary>
        public void Escape(Vector3 home, float delay, bool drop, float windup = 0.55f, float flightTime = 1f)
        {
            if (IsFree)
                return;
            IsFree = true;
            BuildSprite();
            StartCoroutine(EscapeRoutine(home, delay, drop, windup, flightTime));
        }

        private static readonly Color SoulGlow = new(0.6f, 0.95f, 1f);

        private IEnumerator EscapeRoutine(Vector3 home, float delay, bool drop, float windup, float flightTime)
        {
            if (_camera == null)
                _camera = Camera.main;
            if (_sprite == null)
                yield break;
            Vector3 baseScale = Vector3.one * (HeadRadius * size);
            Vector3 outwardL = outwardLocal.sqrMagnitude > 0.001f ? outwardLocal.normalized : Vector3.up;

            // Пока ждёт очереди — мечется
            for (float t = 0f; t < delay; t += Time.deltaTime)
            {
                _sprite.localPosition += Random.insideUnitSphere * 0.02f;
                FaceCamera(Mathf.Sin(Time.time * 14f + _seed) * 10f);
                yield return null;
            }

            // 1. Накал: прижимается к стенке соты, дрожь и свечение нарастают
            Vector3 fromLocal = _sprite.localPosition;
            Vector3 exitLocal = outwardL * 0.25f;
            float nextSpark = 0f;
            for (float t = 0f; t < windup; t += Time.deltaTime)
            {
                float k = t / windup;
                float e = k * k;
                _sprite.localPosition = Vector3.Lerp(fromLocal, exitLocal, 1f - (1f - k) * (1f - k))
                                        + Random.insideUnitSphere * (0.03f + 0.09f * e);
                float pulse = 1f + 0.22f * e * Mathf.Sin(t * 38f);
                _sprite.localScale = new Vector3(baseScale.x * pulse, baseScale.y * (2f - pulse), baseScale.z);
                FaceCamera(Mathf.Sin(t * 30f + _seed) * 14f * e);
                SetLook(Color.Lerp(tint, Color.white, 0.5f * e) * (1f + 0.25f * e), open: 1f, sway: Mathf.Sin(t * 25f) * e);
                if (t >= nextSpark)
                {
                    nextSpark = t + 0.09f;
                    GlowFx.Glow(_sprite.position, 0.3f + 0.3f * e, SoulGlow * (0.25f + 0.45f * e), 0.18f);
                }
                yield return null;
            }

            // 2. Сота трескается
            Vector3 p = _sprite.position;
            Vector3 outward = transform.TransformDirection(outwardL).normalized;
            ImpactVfx.Hit(p, outward, SoulGlow, 12);
            GameAudio.Play(Sfx.EggHatch, p, 0.7f, 1.1f);
            GlowFx.Star(p, 1.3f, SoulGlow * 2.2f, 0.32f, spin: 120f, angle: Random.Range(0f, 90f));
            GlowFx.Ring(p, outward, 0.1f, 1.4f, SoulGlow * 2.5f, 0.35f, thick: true);
            GlowFx.Glow(p, 0.9f, SoulGlow * 0.7f, 0.2f);
            TopDownCamera.Shake(0.12f);

            // 3. Полёт кометой: квадратичная дуга, спираль вокруг пути, хвост из огоньков, вытягивание по скорости
            _sprite.SetParent(null, true);
            // Камера сверху-сзади: вылет вбок и к зрителю, а не вверх-назад за край кадра
            Vector3 side = Flat(outward);
            if (_camera != null)
                side = Flat(side + Flat(-_camera.transform.forward) * 0.8f);
            Vector3 end = drop ? home : p + side * 4f + Vector3.up * 1.6f;
            Vector3 control = drop
                ? p + side * 2f + Vector3.up * 3f
                : p + side * 2.5f + Vector3.up * 2.4f;
            baseScale *= 1.35f;   // в полёте крупнее — читается на экране
            float spin = (Random.value < 0.5f ? -1f : 1f) * Random.Range(540f, 760f);
            Vector3 previous = p;
            float nextTrail = 0f;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / flightTime);
                // быстро вылетает, у цели притормаживает (для падения — наоборот, разгон вниз)
                float u = drop ? Mathf.SmoothStep(0f, 1f, t) : 1f - (1f - t) * (1f - t) * (1f - t);
                Vector3 path = Bezier(p, control, end, u);
                Vector3 offset = Vector3.zero;
                if (_camera != null)
                {
                    float a = u * spin * Mathf.Deg2Rad;
                    float r = 0.55f * Mathf.Sin(u * Mathf.PI);
                    offset = (_camera.transform.right * Mathf.Cos(a) + _camera.transform.up * Mathf.Sin(a)) * r;
                }
                Vector3 position = path + offset;
                Vector3 velocity = (position - previous) / Mathf.Max(Time.deltaTime, 0.0001f);
                previous = position;
                _sprite.position = position;

                // Вытянуть вдоль скорости (в плоскости экрана) — макушкой вперёд
                float speed01 = Mathf.Clamp01(velocity.magnitude / 18f);
                float angle = 0f;
                if (_camera != null && velocity.sqrMagnitude > 0.01f)
                {
                    var cam = _camera.transform;
                    angle = Mathf.Atan2(-Vector3.Dot(velocity, cam.right), Vector3.Dot(velocity, cam.up)) * Mathf.Rad2Deg;
                }
                FaceCamera(Mathf.LerpAngle(0f, angle, speed01));
                _sprite.localScale = new Vector3(baseScale.x * (1f - 0.15f * speed01), baseScale.y * (1f + 0.3f * speed01), baseScale.z);
                SetLook(Color.Lerp(tint, Color.white, 0.35f * (1f - t)), open: Mathf.Lerp(0.55f, 1f, t), sway: speed01 * 0.6f);

                if (t >= nextTrail)
                {
                    nextTrail = t + 0.035f;
                    GlowFx.Glow(position, 0.4f * (1f - 0.4f * t), SoulGlow * 0.5f, 0.35f);
                    if (Random.value < 0.35f)
                        GlowFx.Star(position, 0.3f, SoulGlow * 1.6f, 0.25f, spin: 200f);
                }
                yield return null;
            }

            if (drop)
            {
                // 4а. Приземление: сплющилась, отпружинила
                GlowFx.Ring(home + Vector3.down * 1.1f, Vector3.up, 0.2f, 1.6f, SoulGlow * 2f, 0.45f);
                ImpactVfx.Hit(home, Vector3.up, SoulGlow, 8);
                ImpactVfx.Dust(home + Vector3.down * 1.1f, 0.9f, 6);
                for (float t = 0f; t < 0.35f; t += Time.deltaTime)
                {
                    float k = t / 0.35f;
                    float squash = Mathf.Exp(-6f * k) * Mathf.Cos(k * 18f) * 0.45f;
                    float shrink = Mathf.Lerp(1f, 1f / 1.35f, k);   // к обычному размеру призрака
                    _sprite.localScale = new Vector3(baseScale.x * (1f + squash), baseScale.y * (1f - squash), baseScale.z) * shrink;
                    _sprite.position = home + Vector3.down * (squash * 0.2f);
                    FaceCamera(0f);
                    SetLook(tint, open: 1f, sway: squash);
                    yield return null;
                }
            }
            else
            {
                // 4б. Свободна: вспышка и дальше летит уже настоящим призраком
                GlowFx.Star(end, 0.9f, SoulGlow * 3f, 0.3f);
                GlowFx.Ring(end, Vector3.up, 0.1f, 1f, SoulGlow * 2f, 0.3f);
            }

            Destroy(_sprite.gameObject);
            _sprite = null;
            _renderer = null;
            if (ghostTemplate == null)
                yield break;
            var ghost = Instantiate(ghostTemplate, end, Quaternion.identity);
            if (drop)
            {
                ghost.name = "FallenSoul";
                if (ghost.GetComponent<SoulPickup>() == null)
                    ghost.AddComponent<SoulPickup>();
                ghost.SetActive(true);
            }
            else
            {
                ghost.name = "FreedSoul";
                ghost.SetActive(true);
                if (ghost.TryGetComponent<Ghost>(out var g))
                    g.Release(0f);
            }
        }

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float s = 1f - t;
            return s * s * a + 2f * s * t * b + t * t * c;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward;
        }

        private void FaceCamera(float roll)
        {
            if (_camera == null)
                _camera = Camera.main;
            if (_camera != null && _sprite != null)
                _sprite.rotation = _camera.transform.rotation * Quaternion.Euler(0f, 0f, roll);
        }

        private void SetLook(Color color, float open, float sway)
        {
            if (_renderer == null)
                return;
            _renderer.GetPropertyBlock(_block);
            _block.SetColor(ColorId, color);
            _block.SetFloat(PhaseId, _seed);
            _block.SetVector(LookId, new Vector4(0f, -0.04f, open, 1f));
            _block.SetVector(MotionId, new Vector4(sway, _flip, sway * 1.3f, 0f));
            _renderer.SetPropertyBlock(_block);
        }

        private void OnDestroy()
        {
            // Душа в полёте уже не дочерняя — не оставлять её висеть
            if (_sprite != null && _sprite.parent != transform)
                Destroy(_sprite.gameObject);
        }

        private void LateUpdate()
        {
            if (IsFree || _sprite == null)
                return;
            if (_camera == null)
                _camera = Camera.main;

            float time = Time.time;
            float dt = Time.deltaTime;
            _agitation = Mathf.MoveTowards(_agitation, 0f, dt * 0.6f);

            // Плавает внутри брюшка; в тревоге — быстрее, с дрожью и рывками к прутьям
            float speed = wanderSpeed * (1f + 2.5f * _agitation);
            _wanderTime += dt * speed;
            Vector3 wander = new(
                (Mathf.PerlinNoise(_wanderTime, _seed) - 0.5f) * 2f * wanderRadius.x,
                (Mathf.PerlinNoise(_seed, _wanderTime * 1.3f) - 0.5f) * 2f * wanderRadius.y,
                (Mathf.PerlinNoise(_wanderTime * 0.8f, _seed + 17f) - 0.5f) * 2f * wanderRadius.z);
            Vector3 jitter = Random.insideUnitSphere * (0.08f * _agitation);
            float bob = Mathf.Sin(time * 1.9f + _seed) * 0.08f;
            _sprite.localPosition = wander + new Vector3(0f, bob, 0f) + jitter;
            if (_camera != null)
            {
                float lean = Mathf.Sin(time * 2.3f + _seed) * (0.1f + 0.5f * _agitation);
                _sprite.rotation = _camera.transform.rotation * Quaternion.Euler(0f, 0f, lean * 8f);
            }

            _blinkTimer -= dt;
            if (_blinkTimer <= 0f)
            {
                _blink += dt / 0.14f;
                if (_blink >= 1f)
                {
                    _blink = 0f;
                    _blinkTimer = Random.Range(1.5f, 4.5f) * Mathf.Lerp(1f, 0.3f, _agitation);
                }
            }
            float open = 1f - Mathf.Sin(Mathf.Clamp01(_blink) * Mathf.PI) * 0.92f;
            float sway = Mathf.Sin(time * (1.4f + 3f * _agitation) + _seed) * (0.15f + 0.4f * _agitation);
            float look = Mathf.PerlinNoise(time * 0.3f, _seed) - 0.5f;

            _renderer.GetPropertyBlock(_block);
            _block.SetColor(ColorId, tint);
            _block.SetFloat(PhaseId, _seed);
            _block.SetVector(LookId, new Vector4(look * 0.1f, -0.04f, open, 1f));
            _block.SetVector(MotionId, new Vector4(sway, _flip, sway * 1.3f, look * 0.8f));
            _renderer.SetPropertyBlock(_block);
        }

        // Тот же квад, что у Adilet.Ghost: голова в (0,0), радиус 1, сверху место под огонёк
        private static Mesh _spriteMesh;
        private static Mesh SpriteMesh
        {
            get
            {
                if (_spriteMesh != null)
                    return _spriteMesh;
                const float left = -2.3f, right = 2.3f, bottom = -1.35f, top = 4.8f;
                _spriteMesh = new Mesh { name = "CagedSoulSprite", hideFlags = HideFlags.HideAndDontSave };
                _spriteMesh.vertices = new[]
                {
                    new Vector3(left, bottom, 0f), new Vector3(right, bottom, 0f),
                    new Vector3(left, top, 0f), new Vector3(right, top, 0f),
                };
                _spriteMesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
                _spriteMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                _spriteMesh.RecalculateBounds();
                return _spriteMesh;
            }
        }
    }
}
