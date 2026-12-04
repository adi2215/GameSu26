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
        public void Drop(Vector3 home, float delay, float flightTime = 0.8f)
        {
            if (IsFree)
                return;
            IsFree = true;
            StartCoroutine(DropRoutine(home, delay, flightTime));
        }

        private IEnumerator DropRoutine(Vector3 home, float delay, float flightTime)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);
            Vector3 from = _sprite != null ? _sprite.position : transform.position;
            ImpactVfx.Hit(from, transform.TransformDirection(outwardLocal).normalized, new Color(0.55f, 0.95f, 1f), 8);

            // Спрайт вырывается из брюшка и дугой летит на пол
            if (_sprite != null)
            {
                _sprite.SetParent(null, true);
                for (float t = 0f; t < 1f;)
                {
                    t = Mathf.Min(1f, t + Time.deltaTime / flightTime);
                    _sprite.position = Vector3.Lerp(from, home, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 2.5f);
                    if (_camera != null)
                        _sprite.rotation = _camera.transform.rotation * Quaternion.Euler(0f, 0f, t * 360f);
                    yield return null;
                }
                Destroy(_sprite.gameObject);
                _sprite = null;
                _renderer = null;
            }

            GlowFx.Ring(home, Vector3.up, 0.2f, 1.4f, new Color(0.7f, 0.95f, 1f) * 2f, 0.4f);
            ImpactVfx.Hit(home, Vector3.up, new Color(0.7f, 0.95f, 1f), 8);
            if (ghostTemplate == null)
                yield break;
            var ghost = Instantiate(ghostTemplate, home, Quaternion.identity);
            ghost.name = "FallenSoul";
            if (ghost.GetComponent<SoulPickup>() == null)
                ghost.AddComponent<SoulPickup>();
            ghost.SetActive(true);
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
