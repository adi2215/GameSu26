using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Аниме-рывок Велы (вешается на TestPlayer; если сборщик не поставил — TestPlayer добавит сам):
    ///   • на старте — тёмный силуэт-послеобраз в позе отрыва, «размазанный» назад полосами;
    ///     по пути — ещё несколько силуэтов, каждый тает дизерингом и тянется сильнее;
    ///   • вертикальное чернильное кольцо + светящаяся волна там, откуда сорвалась (будто пробила воздух);
    ///   • белые мультяшные клубы пыли из-под ног (назад и в стороны), на финише — поменьше вперёд;
    ///   • тёмные чернильные линии скорости и тонкие голубые энергетические — вдоль пути, втягиваются вперёд;
    ///   • на финише — голубая дуга-разрез перед героиней с тёмной подложкой и искрой;
    ///   • экран: лёгкая тряска, RGB-сдвиг и радиальный рывок.
    /// Всё живёт в игровом времени: хит-стоп и замедление «замораживают» эффект вместе с героиней.
    /// Шейдер Adilet/DashInk (силуэты, чернила, пыль) + материал Adilet/Glow (энергия).
    /// </summary>
    [DisallowMultipleComponent]
    public class DashFx : MonoBehaviour
    {
        [Tooltip("Adilet/DashInk. Пусто — найдётся по имени (в билде нужна ссылка: её ставит сборщик).")]
        [SerializeField] private Shader inkShader;
        [Tooltip("Светящийся материал (M_FX_Glow). Пусто — создастся из Adilet/Glow.")]
        [SerializeField] private Material glowMaterial;

        [Header("Цвета")]
        [SerializeField] private Color inkColor = new(0.03f, 0.035f, 0.085f, 0.92f);
        [SerializeField] private Color rimColor = new(0.42f, 0.88f, 1f, 1f);
        [SerializeField, ColorUsage(true, true)] private Color energyColor = new(0.55f, 1.6f, 2.6f, 1f);
        [SerializeField] private Color puffColor = new(0.97f, 0.98f, 1f, 1f);
        [SerializeField] private Color puffShade = new(0.66f, 0.72f, 0.87f, 1f);
        [SerializeField] private Color puffOutline = new(0.1f, 0.12f, 0.22f, 1f);

        [Header("Силуэты-послеобразы")]
        [SerializeField, Range(0, 8)] private int afterimages = 4;
        [SerializeField] private float afterimageLife = 0.36f;
        [Tooltip("Насколько силуэт «тянется» назад (м).")]
        [SerializeField] private float smearLength = 1.6f;
        [SerializeField, Range(0f, 1f)] private float afterimageOpacity = 0.85f;

        [Header("Линии скорости")]
        [SerializeField] private int streaks = 16;
        [SerializeField, Range(0f, 1f)] private float energyStreakShare = 0.3f;

        [Header("Кольцо, дуга, пыль")]
        [SerializeField] private bool departureRing = true;
        [SerializeField] private bool arrivalSlash = true;
        [SerializeField] private int departurePuffs = 7;
        [SerializeField] private int arrivalPuffs = 4;

        [Header("Экран")]
        [SerializeField] private float cameraShake = 0.14f;
        [SerializeField, Range(0f, 2f)] private float screenPulse = 1f;

        private enum Kind { Afterimage, Streak, Crescent, Puff }

        private sealed class Piece
        {
            public Transform Transform;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Mesh Baked;
            public bool Active;
            public Kind Kind;
            public bool Glow;
            public float Time, Life;
            public Vector3 Position, Velocity, Direction;
            public Quaternion Rotation;
            public float From, To, Width, Opacity, Spin;
            public Color Color;
        }

        private const int MaxPieces = 220;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int ShadeColorId = Shader.PropertyToID("_ShadeColor");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int SmearId = Shader.PropertyToID("_Smear");

        private TestPlayer _player;
        private readonly List<Piece> _pieces = new();
        private readonly List<Renderer> _sources = new();
        private readonly Dictionary<int, Material[]> _materialArrays = new();
        private readonly Dictionary<int, Mesh> _crescents = new();
        private MaterialPropertyBlock _block;
        private Material _silhouette, _ink, _puff, _glow;
        private bool _ownsGlow, _failed;
        private Mesh _streakMesh, _quadMesh;
        private Transform _root;

        private bool _dashing;
        private Vector3 _direction;
        private float _elapsed, _nextSnapshot, _streakBudget;
        private int _snapshots;

        // =====================================================================
        // Жизненный цикл
        // =====================================================================

        private void Awake()
        {
            _player = GetComponent<TestPlayer>();
            _block = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            if (_player == null)
                _player = GetComponent<TestPlayer>();
            if (_player != null)
            {
                _player.DashStarted += OnDashStarted;
                _player.DashEnded += OnDashEnded;
            }
        }

        private void OnDisable()
        {
            if (_player != null)
            {
                _player.DashStarted -= OnDashStarted;
                _player.DashEnded -= OnDashEnded;
            }
            _dashing = false;
            foreach (var piece in _pieces)
                Hide(piece);
        }

        private void OnDestroy()
        {
            foreach (var piece in _pieces)
                if (piece.Baked != null)
                    Destroy(piece.Baked);
            foreach (var mesh in _crescents.Values)
                Destroy(mesh);
            if (_streakMesh != null) Destroy(_streakMesh);
            if (_quadMesh != null) Destroy(_quadMesh);
            if (_silhouette != null) Destroy(_silhouette);
            if (_ink != null) Destroy(_ink);
            if (_puff != null) Destroy(_puff);
            if (_ownsGlow && _glow != null) Destroy(_glow);
            if (_root != null) Destroy(_root.gameObject);
        }

        private bool EnsureResources()
        {
            if (_silhouette != null)
                return true;
            if (_failed)
                return false;

            var shader = inkShader != null ? inkShader : Shader.Find("Adilet/DashInk");
            if (shader == null)
            {
                _failed = true;
                Debug.LogWarning("[Adilet] DashFx: нет шейдера Adilet/DashInk — эффекты рывка выключены.");
                return false;
            }

            // Силуэты и пыль — «твёрдые» с дизерингом (пишут глубину, без сортировки);
            // чернильные мазки — обычная прозрачность
            _silhouette = MakeMaterial(shader, "DashFx Silhouette", 0f, BlendMode.One, BlendMode.Zero, true, CullMode.Off, 2460);
            _ink = MakeMaterial(shader, "DashFx Ink", 1f, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, false, CullMode.Off, 3010);
            _puff = MakeMaterial(shader, "DashFx Puff", 2f, BlendMode.One, BlendMode.Zero, true, CullMode.Off, 2465);

            _glow = glowMaterial;
            if (_glow == null)
            {
                var glowShader = Shader.Find("Adilet/Glow");
                if (glowShader != null)
                {
                    _glow = new Material(glowShader) { name = "DashFx Glow (runtime)", hideFlags = HideFlags.DontSave, renderQueue = 3050 };
                    _ownsGlow = true;
                }
            }

            _streakMesh = BuildStreak();
            _quadMesh = BuildQuad();
            _root = new GameObject("DashFx (pieces)").transform;
            _root.gameObject.hideFlags = HideFlags.DontSave;
            return true;
        }

        private static Material MakeMaterial(Shader shader, string name, float mode, BlendMode src, BlendMode dst, bool zWrite,
            CullMode cull, int queue)
        {
            var material = new Material(shader) { name = name, hideFlags = HideFlags.DontSave, renderQueue = queue };
            material.SetFloat("_Mode", mode);
            material.SetFloat("_SrcBlend", (float)src);
            material.SetFloat("_DstBlend", (float)dst);
            material.SetFloat("_ZWrite", zWrite ? 1f : 0f);
            material.SetFloat("_Cull", (float)cull);
            return material;
        }

        // =====================================================================
        // Рывок
        // =====================================================================

        private void OnDashStarted(Vector3 direction)
        {
            if (!isActiveAndEnabled || !EnsureResources())
                return;

            direction.y = 0f;
            _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            _dashing = true;
            _elapsed = 0f;
            _snapshots = 0;
            _streakBudget = 0f;
            float duration = Mathf.Max(0.05f, _player != null ? _player.DashDuration : 0.16f);
            _nextSnapshot = afterimages > 1 ? duration / afterimages : float.MaxValue;

            Vector3 origin = transform.position;
            Vector3 chest = origin + Vector3.up * 1.25f;

            // Послеобраз в позе отрыва — держится дольше остальных
            if (afterimages > 0)
            {
                Snapshot(afterimageOpacity, afterimageLife * 1.25f, inkColor);
                _snapshots = 1;
            }

            // Кольцо «пробитого воздуха»: вертикальное, поперёк рывка
            if (departureRing)
            {
                var facing = Quaternion.LookRotation(_direction, Vector3.up);
                SpawnCrescent(chest - _direction * 0.2f, facing, 320f, 0.2f, 0.55f, 2f, 0.3f, inkColor, 0.95f, 0f, false);
                SpawnCrescent(chest - _direction * 1f, facing * Quaternion.Euler(0f, 0f, 40f), 280f, 0.1f, 0.4f, 1.45f, 0.24f,
                    inkColor, 0.7f, -35f, false);
                GlowFx.Ring(chest, _direction, 0.4f, 1.7f, energyColor * 0.55f, 0.22f);
            }

            // Клубы пыли из-под ног — назад и в стороны
            for (int i = 0; i < departurePuffs; i++)
            {
                float angle = Random.Range(-105f, 105f);
                Vector3 outward = Quaternion.AngleAxis(angle, Vector3.up) * -_direction;
                Vector3 at = origin + outward * Random.Range(0.2f, 0.7f) + Vector3.up * Random.Range(0.15f, 0.55f);
                Vector3 velocity = outward * Random.Range(2f, 4.5f) + Vector3.up * Random.Range(0.4f, 1.4f);
                SpawnPuff(at, velocity, Random.Range(0.5f, 1.05f), Random.Range(0.35f, 0.55f));
            }

            // Первая пачка линий скорости
            for (int i = 0; i < 5; i++)
                SpawnStreak(origin, _direction, Random.value < energyStreakShare);

            TopDownCamera.Shake(cameraShake);
            if (screenPulse > 0f)
                ScreenFx.Pulse(radial: 0.06f * screenPulse, split: 4f * screenPulse, chromatic: 0.4f * screenPulse,
                    duration: 0.2f, worldCenter: chest);
        }

        private void OnDashEnded(Vector3 direction, bool completed)
        {
            _dashing = false;
            if (!completed || !isActiveAndEnabled || _silhouette == null)
                return;

            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
                _direction = direction.normalized;
            Vector3 end = transform.position;

            // Дуга-разрез перед героиней: тёмная подложка + голубая энергия, передний край чуть приподнят
            if (arrivalSlash)
            {
                Vector3 normal = (Vector3.up * 0.9f - _direction * 0.45f).normalized;
                var plane = Quaternion.LookRotation(normal, _direction);
                Vector3 center = end + Vector3.up * 1f;
                SpawnCrescent(center, plane, 165f, 0.24f, 1.0f, 1.95f, 0.24f, inkColor, 0.8f, 28f, false);
                SpawnCrescent(center + Vector3.up * 0.05f, plane, 155f, 0.3f, 0.9f, 1.8f, 0.2f, energyColor, 1f, 28f, true);
                GlowFx.Star(center + Vector3.up * 0.2f + _direction * 1.3f, 1.1f, energyColor, 0.18f);
            }

            // Пыль на торможении — вперёд и в стороны
            for (int i = 0; i < arrivalPuffs; i++)
            {
                float angle = Random.Range(-75f, 75f);
                Vector3 outward = Quaternion.AngleAxis(angle, Vector3.up) * _direction;
                Vector3 at = end + outward * Random.Range(0.3f, 0.7f) + Vector3.up * Random.Range(0.12f, 0.4f);
                Vector3 velocity = outward * Random.Range(1.5f, 3f) + _direction * 1.5f + Vector3.up * Random.Range(0.3f, 0.9f);
                SpawnPuff(at, velocity, Random.Range(0.35f, 0.75f), Random.Range(0.3f, 0.45f));
            }

            TopDownCamera.Shake(cameraShake * 0.4f);
        }

        // =====================================================================
        // Кадр
        // =====================================================================

        private void LateUpdate()
        {
            float dt = Time.deltaTime;

            if (_dashing)
            {
                if (_player == null || !_player.IsDashing)
                {
                    _dashing = false;
                }
                else
                {
                    _elapsed += dt;
                    float duration = Mathf.Max(0.05f, _player.DashDuration);

                    // Силуэты по пути
                    if (_snapshots < afterimages && _elapsed >= _nextSnapshot)
                    {
                        float k = (float)_snapshots / Mathf.Max(1, afterimages);
                        Snapshot(afterimageOpacity * Mathf.Lerp(0.9f, 0.7f, k), afterimageLife,
                            Color.Lerp(inkColor, new Color(rimColor.r * 0.4f, rimColor.g * 0.4f, rimColor.b * 0.6f, inkColor.a), 0.25f * k));
                        _snapshots++;
                        _nextSnapshot += duration / Mathf.Max(1, afterimages);
                    }

                    // Линии скорости — поровну на весь рывок
                    _streakBudget += streaks * dt / duration;
                    while (_streakBudget >= 1f)
                    {
                        _streakBudget -= 1f;
                        SpawnStreak(transform.position, _direction, Random.value < energyStreakShare);
                    }
                }
            }

            if (_pieces.Count == 0)
                return;

            var camera = Camera.main;
            foreach (var piece in _pieces)
            {
                if (!piece.Active)
                    continue;
                piece.Time += dt;
                if (piece.Time >= piece.Life)
                {
                    Hide(piece);
                    continue;
                }
                Animate(piece, camera, dt);
            }
        }

        private void Animate(Piece piece, Camera camera, float dt)
        {
            float u = Mathf.Clamp01(piece.Time / piece.Life);
            _block.Clear();

            switch (piece.Kind)
            {
                case Kind.Afterimage:
                {
                    // Тает и тянется назад всё сильнее
                    float fade = piece.Opacity * Mathf.Pow(1f - u, 1.15f);
                    float smear = smearLength * (0.3f + 0.9f * EaseOut(u));
                    _block.SetColor(ColorId, piece.Color);
                    _block.SetColor(RimColorId, rimColor);
                    _block.SetFloat(FadeId, fade);
                    _block.SetVector(SmearId, new Vector4(piece.Direction.x, piece.Direction.y, piece.Direction.z, smear));
                    break;
                }
                case Kind.Streak:
                {
                    // Вытягивается назад, потом хвост «догоняет» голову
                    float grow = u < 0.25f ? EaseOut(u / 0.25f) : 1f - EaseIn((u - 0.25f) / 0.75f);
                    Vector3 head = piece.Position + piece.Velocity * piece.Time;
                    Vector3 up = camera != null ? camera.transform.position - head : Vector3.up;
                    piece.Transform.SetPositionAndRotation(head, Quaternion.LookRotation(piece.Direction, up));
                    piece.Transform.localScale = new Vector3(piece.Width * (1f - 0.5f * u), 1f, Mathf.Max(0.001f, piece.To * grow));
                    SetColor(piece, piece.Color, 1f);
                    break;
                }
                case Kind.Crescent:
                {
                    float radius = Mathf.Lerp(piece.From, piece.To, EaseOut(u));
                    var rotation = piece.Rotation * Quaternion.Euler(0f, 0f, piece.Spin * EaseOut(u));
                    piece.Transform.SetPositionAndRotation(piece.Position, rotation);
                    piece.Transform.localScale = new Vector3(radius, radius, 1f);
                    SetColor(piece, piece.Color, piece.Opacity * Mathf.Pow(1f - u, 1.3f));
                    break;
                }
                case Kind.Puff:
                {
                    // Выпрыгивает (с перелётом), летит, тормозит, сдувается и тает
                    piece.Position += piece.Velocity * dt;
                    piece.Velocity *= Mathf.Exp(-5f * dt);
                    float pop = u < 0.18f ? EaseOutBack(u / 0.18f) : 1f - 0.65f * EaseIn((u - 0.18f) / 0.82f);
                    float size = piece.To * Mathf.Max(0f, pop);
                    var facing = camera != null
                        ? Quaternion.LookRotation(camera.transform.forward, camera.transform.up)
                        : Quaternion.identity;
                    piece.Transform.SetPositionAndRotation(piece.Position, facing);
                    piece.Transform.localScale = new Vector3(size, size, 1f);
                    _block.SetColor(ColorId, puffColor);
                    _block.SetColor(ShadeColorId, puffShade);
                    _block.SetColor(RimColorId, puffOutline);
                    _block.SetFloat(FadeId, u < 0.55f ? 1f : 1f - (u - 0.55f) / 0.45f);
                    break;
                }
            }

            piece.Renderer.SetPropertyBlock(_block);
        }

        private void SetColor(Piece piece, Color color, float fade)
        {
            if (piece.Glow)
            {
                // Glow: яркость = альфа
                var c = color;
                c.a = Mathf.Clamp01(color.a) * fade;
                _block.SetColor(ColorId, c);
            }
            else
            {
                _block.SetColor(ColorId, color);
                _block.SetFloat(FadeId, fade);
            }
        }

        // =====================================================================
        // Рождение кусочков
        // =====================================================================

        /// <summary>Снимок позы: все меши Велы запекаются и остаются в мире тёмным силуэтом.</summary>
        private void Snapshot(float opacity, float life, Color color)
        {
            CollectSources();
            foreach (var source in _sources)
            {
                if (source == null || !source.enabled || !source.gameObject.activeInHierarchy)
                    continue;

                Mesh mesh = null;
                var piece = Take(Kind.Afterimage, _silhouette, false);
                if (piece == null)
                    return;

                if (source is SkinnedMeshRenderer skinned)
                {
                    if (piece.Baked == null)
                    {
                        piece.Baked = new Mesh { name = "Dash Afterimage", hideFlags = HideFlags.DontSave };
                        piece.Baked.MarkDynamic();
                    }
                    // true — меш без масштаба: масштаб ставим трансформом, как у оригинала
                    skinned.BakeMesh(piece.Baked, true);
                    mesh = piece.Baked;
                }
                else if (source.TryGetComponent(out MeshFilter filter))
                {
                    mesh = filter.sharedMesh;
                }

                if (mesh == null)
                {
                    Hide(piece);
                    continue;
                }

                var t = source.transform;
                piece.Transform.SetPositionAndRotation(t.position, t.rotation);
                piece.Transform.localScale = t.lossyScale;
                piece.Filter.sharedMesh = mesh;
                piece.Renderer.sharedMaterials = Materials(_silhouette, Mathf.Max(1, mesh.subMeshCount));
                piece.Life = life;
                piece.Opacity = opacity;
                piece.Color = color;
                piece.Direction = _direction;
                Animate(piece, Camera.main, 0f);
            }
        }

        private void SpawnStreak(Vector3 center, Vector3 direction, bool energy)
        {
            var material = energy && _glow != null ? _glow : _ink;
            var piece = Take(Kind.Streak, material, energy && _glow != null);
            if (piece == null)
                return;

            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            piece.Position = center + side * Random.Range(-1.25f, 1.25f) + Vector3.up * Random.Range(0.15f, 2.7f) +
                             direction * Random.Range(-1.2f, 0.6f);
            piece.Direction = direction;
            piece.Velocity = direction * Random.Range(2f, 6f);
            piece.To = Random.Range(1.6f, 4.4f) * (piece.Glow ? 0.8f : 1f);
            piece.Width = piece.Glow ? Random.Range(0.035f, 0.07f) : Random.Range(0.05f, 0.15f);
            piece.Life = Random.Range(0.2f, 0.32f);
            piece.Color = piece.Glow ? energyColor : inkColor;
            piece.Filter.sharedMesh = _streakMesh;
            Animate(piece, Camera.main, 0f);
        }

        private void SpawnCrescent(Vector3 position, Quaternion rotation, float span, float thickness, float from, float to,
            float life, Color color, float opacity, float spin, bool glow)
        {
            var material = glow && _glow != null ? _glow : _ink;
            var piece = Take(Kind.Crescent, material, glow && _glow != null);
            if (piece == null)
                return;

            piece.Position = position;
            piece.Rotation = rotation;
            piece.From = from;
            piece.To = to;
            piece.Life = life;
            piece.Color = color;
            piece.Opacity = opacity;
            piece.Spin = spin;
            piece.Filter.sharedMesh = Crescent(span, thickness);
            Animate(piece, Camera.main, 0f);
        }

        private void SpawnPuff(Vector3 position, Vector3 velocity, float size, float life)
        {
            var piece = Take(Kind.Puff, _puff, false);
            if (piece == null)
                return;

            piece.Position = position;
            piece.Velocity = velocity;
            piece.To = size;
            piece.Life = life;
            piece.Filter.sharedMesh = _quadMesh;
            Animate(piece, Camera.main, 0f);
        }

        private Piece Take(Kind kind, Material material, bool glow)
        {
            Piece piece = null;
            foreach (var p in _pieces)
            {
                if (!p.Active)
                {
                    piece = p;
                    break;
                }
            }

            if (piece == null)
            {
                if (_pieces.Count >= MaxPieces)
                    return null;
                var go = new GameObject("DashPiece");
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(_root, false);
                piece = new Piece
                {
                    Transform = go.transform,
                    Filter = go.AddComponent<MeshFilter>(),
                    Renderer = go.AddComponent<MeshRenderer>(),
                };
                piece.Renderer.shadowCastingMode = ShadowCastingMode.Off;
                piece.Renderer.receiveShadows = false;
                piece.Renderer.lightProbeUsage = LightProbeUsage.Off;
                piece.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                _pieces.Add(piece);
            }

            piece.Active = true;
            piece.Kind = kind;
            piece.Glow = glow;
            piece.Time = 0f;
            piece.Velocity = Vector3.zero;
            piece.Spin = 0f;
            piece.Opacity = 1f;
            piece.Transform.localScale = Vector3.one;
            piece.Renderer.sharedMaterials = Materials(material, 1);
            piece.Transform.gameObject.SetActive(true);
            return piece;
        }

        private static void Hide(Piece piece)
        {
            piece.Active = false;
            if (piece.Transform != null)
                piece.Transform.gameObject.SetActive(false);
        }

        private Material[] Materials(Material material, int count)
        {
            int key = material.GetInstanceID() * 31 + count;
            if (!_materialArrays.TryGetValue(key, out var array))
            {
                array = new Material[count];
                for (int i = 0; i < count; i++)
                    array[i] = material;
                _materialArrays[key] = array;
            }
            return array;
        }

        /// <summary>Меши героини: всё под визуалом, кроме теней, частиц и светящихся деталей.</summary>
        private void CollectSources()
        {
            _sources.Clear();
            Transform root = _player != null && _player.Animator != null ? _player.Animator.transform
                : _player != null && _player.Visual != null ? _player.Visual : transform;
            foreach (var candidate in root.GetComponentsInChildren<Renderer>())
            {
                if (candidate is not SkinnedMeshRenderer && candidate is not MeshRenderer)
                    continue;
                if (candidate.name.Contains("Shadow"))
                    continue;
                var material = candidate.sharedMaterial;
                if (material != null && material.shader != null &&
                    (material.shader.name.Contains("Glow") || material.shader.name.Contains("Particle")))
                    continue;
                _sources.Add(candidate);
            }
        }

        // =====================================================================
        // Меши
        // =====================================================================

        /// <summary>Линия скорости: голова в нуле, хвост на -Z (длина 1), ширина по X, сужается к хвосту.</summary>
        private static Mesh BuildStreak()
        {
            var mesh = new Mesh { name = "DashStreak", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(new[]
            {
                new Vector3(0f, 0f, 0.06f),
                new Vector3(-0.5f, 0f, -0.14f),
                new Vector3(0.5f, 0f, -0.14f),
                new Vector3(0f, 0f, -1f),
            });
            mesh.SetColors(new[] { Color.white, Color.white, Color.white, new Color(1f, 1f, 1f, 0f) });
            mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.SetUVs(0, new[] { new Vector2(0.5f, 1f), new Vector2(0f, 0.8f), new Vector2(1f, 0.8f), new Vector2(0.5f, 0f) });
            mesh.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 0f, -0.5f), new Vector3(1f, 0.1f, 1.2f));
            return mesh;
        }

        /// <summary>Квад 1×1 в плоскости XY (для пыли: круг вырезает шейдер).</summary>
        private static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "DashPuff", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
            });
            mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) });
            mesh.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
            mesh.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
            mesh.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0);
            return mesh;
        }

        /// <summary>Дуга-полумесяц радиуса 1 в плоскости XY, по центру — ось +Y; толще посередине, концы острые.</summary>
        private Mesh Crescent(float span, float thickness)
        {
            int key = Mathf.RoundToInt(span) * 1000 + Mathf.RoundToInt(thickness * 100f);
            if (_crescents.TryGetValue(key, out var cached))
                return cached;

            const int segments = 32;
            var vertices = new Vector3[(segments + 1) * 2];
            var colors = new Color[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float angle = (t - 0.5f) * span * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
                float shape = Mathf.Sin(Mathf.PI * t);
                float width = thickness * Mathf.Pow(shape, 0.7f);
                vertices[i * 2] = dir;
                vertices[i * 2 + 1] = dir * (1f - width);
                var color = new Color(1f, 1f, 1f, Mathf.Pow(shape, 0.35f));
                colors[i * 2] = colors[i * 2 + 1] = color;
                uvs[i * 2] = new Vector2(t, 1f);
                uvs[i * 2 + 1] = new Vector2(t, 0f);
                normals[i * 2] = normals[i * 2 + 1] = Vector3.back;
            }

            for (int i = 0; i < segments; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                int k = i * 6;
                triangles[k] = a; triangles[k + 1] = c; triangles[k + 2] = b;
                triangles[k + 3] = b; triangles[k + 4] = c; triangles[k + 5] = d;
            }

            var mesh = new Mesh { name = $"DashCrescent {span:0}", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            _crescents[key] = mesh;
            return mesh;
        }

        // =====================================================================
        // Кривые
        // =====================================================================

        private static float EaseOut(float x) => 1f - (1f - x) * (1f - x);
        private static float EaseIn(float x) => x * x;

        private static float EaseOutBack(float x)
        {
            const float c1 = 1.9f, c3 = c1 + 1f;
            float t = x - 1f;
            return 1f + c3 * t * t * t + c1 * t * t;
        }
    }
}
