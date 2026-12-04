using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Лучи света из открытой двери: веер мягких лучей разной ширины и длины бьёт из проёма наружу и чуть вниз,
    /// на пол балкона и в небо. Каждый луч — полоса, повёрнутая к камере вокруг своей оси (видна объёмной с любого ракурса);
    /// лучи вырастают из проёма, пока открываются створки (Target 0 → 1), медленно колышутся и мерцают.
    /// Рядом с камерой луч гаснет — кадр не заливает светом. Аддитивный материал Adilet/Glow (M_FX_Glow).
    ///   var rays = DoorRays.Spawn(центр проёма, поворот (вперёд — наружу), размер проёма, материал, цвет);  rays.Target = 1;
    /// </summary>
    public class DoorRays : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private const int Segments = 10;

        private static Texture2D _texture;

        private struct Beam
        {
            public Vector3 Start;     // локально: в плоскости проёма
            public float Yaw, Pitch;  // направление от «наружу»
            public float Length, Width0, Width1, Brightness;
            public float Phase, Speed, Sway;
        }

        private Beam[] _beams;
        private Mesh _mesh;
        private Transform _meshTransform;
        private MaterialPropertyBlock _block;
        private Renderer _renderer;
        private Vector3[] _vertices, _normals;
        private Vector2[] _uvs;
        private Color[] _colors;
        private Color _color;
        private float _reveal, _flash, _time;

        /// <summary>0 — лучей нет, 1 — во всю силу. Лучи догоняют значение плавно.</summary>
        public float Target { get; set; }

        public static DoorRays Spawn(Vector3 center, Quaternion rotation, Vector2 doorSize, Material glow, Color color, int count = 16, int seed = 77)
        {
            if (glow == null)
                return null;
            var go = new GameObject("DoorRays");
            go.transform.SetPositionAndRotation(center, rotation);
            var rays = go.AddComponent<DoorRays>();
            rays.Build(glow, doorSize, color, count, seed);
            return rays;
        }

        private void Build(Material glow, Vector2 doorSize, Color color, int count, int seed)
        {
            _color = color;
            var rng = new System.Random(seed);
            float R(float min, float max) => min + (float)rng.NextDouble() * (max - min);

            int broad = Mathf.Max(2, count / 5);
            _beams = new Beam[count + broad];
            for (int i = 0; i < count; i++)
            {
                // Лучи равномерно по ширине проёма с разбросом; крайние расходятся веером
                float sx = (i + 0.5f) / count * 2f - 1f + R(-0.08f, 0.08f);
                float sy = R(-0.42f, 0.46f);
                _beams[i] = new Beam
                {
                    Start = new Vector3(sx * doorSize.x * 0.45f, sy * doorSize.y, 0f),
                    Yaw = sx * 20f + R(-7f, 7f),
                    Pitch = R(-24f, 4f) - sy * 6f,
                    Length = R(34f, 78f),
                    Width0 = R(0.8f, 2.6f),
                    Width1 = R(4f, 13f),
                    Brightness = R(0.25f, 0.65f),
                    Phase = R(0f, 100f),
                    Speed = R(0.5f, 1.4f),
                    Sway = R(1.2f, 3f),
                };
            }
            // Широкие тусклые лучи — «объём» света
            for (int i = 0; i < broad; i++)
            {
                float sx = broad == 1 ? 0f : i / (broad - 1f) * 2f - 1f;
                _beams[count + i] = new Beam
                {
                    Start = new Vector3(sx * doorSize.x * 0.25f, R(-0.1f, 0.2f) * doorSize.y, 0f),
                    Yaw = sx * 10f,
                    Pitch = R(-14f, -4f),
                    Length = R(55f, 80f),
                    Width0 = doorSize.x * 0.55f,
                    Width1 = R(22f, 34f),
                    Brightness = R(0.1f, 0.16f),
                    Phase = R(0f, 100f),
                    Speed = R(0.3f, 0.6f),
                    Sway = R(0.6f, 1.2f),
                };
            }

            int rows = Segments + 1;
            int vertexCount = _beams.Length * rows * 2;
            _vertices = new Vector3[vertexCount];
            _normals = new Vector3[vertexCount];
            _uvs = new Vector2[vertexCount];
            _colors = new Color[vertexCount];
            var triangles = new int[_beams.Length * Segments * 6];
            int t = 0;
            for (int b = 0; b < _beams.Length; b++)
            {
                int baseIndex = b * rows * 2;
                for (int s = 0; s < rows; s++)
                {
                    float v = s / (float)Segments;
                    _uvs[baseIndex + s * 2] = new Vector2(0f, v);
                    _uvs[baseIndex + s * 2 + 1] = new Vector2(1f, v);
                }
                for (int s = 0; s < Segments; s++)
                {
                    int i0 = baseIndex + s * 2;
                    triangles[t++] = i0; triangles[t++] = i0 + 2; triangles[t++] = i0 + 1;
                    triangles[t++] = i0 + 1; triangles[t++] = i0 + 2; triangles[t++] = i0 + 3;
                }
            }

            _mesh = new Mesh { name = "DoorRays", hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.uv = _uvs;
            _mesh.colors = _colors;
            _mesh.normals = _normals;
            _mesh.triangles = triangles;

            // Сетка — в мировых координатах, поэтому отдельный объект в нуле
            var meshGo = new GameObject("RaysMesh");
            meshGo.transform.SetParent(transform, false);
            _meshTransform = meshGo.transform;
            meshGo.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = meshGo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = glow;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _renderer = renderer;
            _block = new MaterialPropertyBlock();
            _block.SetTexture(MainTexId, Texture);
            _block.SetColor(ColorId, _color);
            renderer.SetPropertyBlock(_block);
            renderer.enabled = false;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            _time += dt;
            float previous = _reveal;
            _reveal = Mathf.MoveTowards(_reveal, Mathf.Clamp01(Target), dt / 1.2f);
            if (previous < 0.02f && _reveal >= 0.02f)
                _flash = 1f;
            _flash = Mathf.Max(0f, _flash - dt * 0.8f);

            bool visible = _reveal > 0.001f;
            _renderer.enabled = visible;
            if (!visible)
                return;

            var camera = Camera.main;
            Vector3 cameraPosition = camera != null ? camera.transform.position : transform.position + transform.forward * 50f;
            _meshTransform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _meshTransform.localScale = Vector3.one;

            float grow = Mathf.SmoothStep(0f, 1f, _reveal);
            float strength = grow * (1f + _flash * 0.8f);
            int rows = Segments + 1;
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            for (int b = 0; b < _beams.Length; b++)
            {
                ref var beam = ref _beams[b];
                float sway = Mathf.Sin(_time * 0.35f * beam.Speed + beam.Phase) * beam.Sway;
                float flicker = 0.72f + 0.28f * Mathf.Sin(_time * 1.7f * beam.Speed + beam.Phase * 1.3f)
                                      * Mathf.Sin(_time * 0.9f + beam.Phase);
                Vector3 direction = transform.rotation * (Quaternion.Euler(-beam.Pitch, beam.Yaw + sway, 0f) * Vector3.forward);
                Vector3 start = transform.TransformPoint(beam.Start);
                float length = beam.Length * Mathf.Lerp(0.05f, 1f, grow);
                Vector3 middle = start + direction * (length * 0.5f);
                Vector3 toCamera = cameraPosition - middle;
                Vector3 right = Vector3.Cross(direction, toCamera);
                if (right.sqrMagnitude < 1e-4f)
                    right = transform.right;
                right.Normalize();
                Vector3 normal = Vector3.Cross(right, direction).normalized;
                if (Vector3.Dot(normal, toCamera) < 0f)
                    normal = -normal;

                float alpha = beam.Brightness * flicker * strength;
                int baseIndex = b * rows * 2;
                for (int s = 0; s < rows; s++)
                {
                    float v = s / (float)Segments;
                    Vector3 center = start + direction * (length * v);
                    float halfWidth = Mathf.Lerp(beam.Width0, beam.Width1, Mathf.Pow(v, 0.8f)) * 0.5f * Mathf.Lerp(0.6f, 1f, grow);
                    // Вдоль: появляется у самого проёма, к концу тает; у камеры гаснет
                    float along = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v / 0.06f)) * Mathf.Pow(1f - v, 1.5f);
                    float nearCamera = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 16f, Vector3.Distance(center, cameraPosition)));
                    var color = new Color(1f, 1f, 1f, alpha * along * nearCamera);

                    Vector3 a = center - right * halfWidth, c = center + right * halfWidth;
                    _vertices[baseIndex + s * 2] = a;
                    _vertices[baseIndex + s * 2 + 1] = c;
                    _normals[baseIndex + s * 2] = normal;
                    _normals[baseIndex + s * 2 + 1] = normal;
                    _colors[baseIndex + s * 2] = color;
                    _colors[baseIndex + s * 2 + 1] = color;
                    min = Vector3.Min(min, Vector3.Min(a, c));
                    max = Vector3.Max(max, Vector3.Max(a, c));
                }
            }

            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.colors = _colors;
            _mesh.bounds = new Bounds((min + max) * 0.5f, max - min + Vector3.one);
        }

        private void OnDestroy()
        {
            if (_mesh != null)
                Destroy(_mesh);
        }

        /// <summary>Мягкий профиль поперёк луча: широкий ореол и яркая середина.</summary>
        private static Texture2D Texture
        {
            get
            {
                if (_texture != null)
                    return _texture;
                const int width = 64;
                _texture = new Texture2D(width, 4, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave,
                    name = "DoorRaysProfile",
                };
                for (int x = 0; x < width; x++)
                {
                    float u = x / (width - 1f) * 2f - 1f;
                    float a = Mathf.Clamp01(Mathf.Exp(-u * u * 4.5f) * 0.75f + Mathf.Exp(-u * u * 28f) * 0.35f);
                    a *= Mathf.SmoothStep(0f, 1f, (1f - Mathf.Abs(u)) / 0.15f);
                    for (int y = 0; y < 4; y++)
                        _texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                _texture.Apply();
                return _texture;
            }
        }
    }
}
