using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Взрыв-крест в духе «Евангелиона»: из точки удара вверх бьёт столб света, на верхней трети —
    /// поперечина; крест всегда стоит прямо и повёрнут к камере. Два слоя на каждую планку: яркое ядро и широкий
    /// мягкий ореол. Вспыхивает (столб вырастает, планки раздуваются с перелётом), держится, истончается и гаснет.
    /// Аддитивный материал Adilet/Glow (M_FX_Glow); живёт в игровом времени (замирает в хит-стоп и на паузе).
    ///   CrossBlast.Spawn(точка, масштаб, ядро, ореол, материал)
    /// </summary>
    public class CrossBlast : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private static Texture2D _softTexture;
        private static Mesh _quad;

        private Transform _pillarCore, _pillarHalo, _armCore, _armHalo;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private Color _core, _halo;
        private float _scale, _time, _life;

        // Размеры при масштабе 1 (метры)
        private const float PillarHeight = 24f;
        private const float PillarWidth = 1.6f;
        private const float ArmLength = 11f;
        private const float ArmHeight = 15f;

        public static CrossBlast Spawn(Vector3 groundPoint, float scale, Color core, Color halo, Material glow, float life = 1.25f)
        {
            if (glow == null)
                return null;
            var go = new GameObject("CrossBlast");
            go.transform.position = groundPoint;
            var blast = go.AddComponent<CrossBlast>();
            blast.Build(glow, scale, core, halo, life);
            return blast;
        }

        private void Build(Material glow, float scale, Color core, Color halo, float life)
        {
            _scale = Mathf.Max(0.1f, scale);
            _core = core;
            _halo = halo;
            _life = Mathf.Max(0.2f, life);
            _block = new MaterialPropertyBlock();

            _pillarHalo = Part("PillarHalo", glow);
            _armHalo = Part("ArmHalo", glow);
            _pillarCore = Part("PillarCore", glow);
            _armCore = Part("ArmCore", glow);
            // Поперечина — тот же квад, повёрнутый на 90°: мягкий край идёт поперёк планки
            _armHalo.localRotation = _armCore.localRotation = Quaternion.Euler(0f, 0f, 90f);
            _renderers = GetComponentsInChildren<Renderer>();
            Animate(Camera.main);
        }

        private Transform Part(string partName, Material glow)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = Quad;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = glow;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        private void LateUpdate()
        {
            _time += Time.deltaTime;
            if (_time >= _life)
            {
                Destroy(gameObject);
                return;
            }
            Animate(Camera.main);
        }

        private void Animate(Camera camera)
        {
            // Крест стоит прямо и смотрит на камеру
            if (camera != null)
            {
                Vector3 facing = camera.transform.forward;
                facing.y = 0f;
                if (facing.sqrMagnitude < 0.001f)
                    facing = camera.transform.up;
                facing.y = 0f;
                if (facing.sqrMagnitude > 0.001f)
                    transform.rotation = Quaternion.LookRotation(facing.normalized);
            }

            float u = Mathf.Clamp01(_time / _life);
            // Вырастает за 0,07 жизни, раздувается с перелётом, потом истончается
            float rise = EaseOut(Mathf.Clamp01(u / 0.07f));
            float width = u < 0.1f ? Mathf.Lerp(0.2f, 1.45f, u / 0.1f)
                : u < 0.3f ? Mathf.Lerp(1.45f, 1f, (u - 0.1f) / 0.2f)
                : Mathf.Lerp(1f, 0.08f, EaseIn((u - 0.3f) / 0.7f));
            float fade = u < 0.45f ? 1f : 1f - EaseIn((u - 0.45f) / 0.55f);
            float flash = u < 0.12f ? 1.6f - u * 5f : 1f;

            float s = _scale;
            float height = PillarHeight * s * Mathf.Lerp(0.25f, 1f, rise);
            float armY = Mathf.Min(ArmHeight * s, height * 0.62f);
            float armLength = ArmLength * s * Mathf.Lerp(0.3f, 1f, rise);

            Place(_pillarCore, new Vector3(0f, height * 0.5f, 0f), new Vector3(PillarWidth * s * width, height, 1f));
            Place(_pillarHalo, new Vector3(0f, height * 0.5f, 0.02f), new Vector3(PillarWidth * s * width * 3.4f, height * 1.04f, 1f));
            // Повёрнутый квад: X — толщина (поперёк), Y — длина (вдоль)
            Place(_armCore, new Vector3(0f, armY, -0.02f), new Vector3(PillarWidth * s * width, armLength, 1f));
            Place(_armHalo, new Vector3(0f, armY, 0.04f), new Vector3(PillarWidth * s * width * 3.4f, armLength * 1.06f, 1f));

            Paint(_pillarCore, _core, fade * flash);
            Paint(_armCore, _core, fade * flash);
            Paint(_pillarHalo, _halo, fade * 0.55f);
            Paint(_armHalo, _halo, fade * 0.55f);
        }

        private static void Place(Transform part, Vector3 localPosition, Vector3 scale)
        {
            part.localPosition = localPosition;
            part.localScale = scale;
        }

        private void Paint(Transform part, Color color, float strength)
        {
            var renderer = part.GetComponent<Renderer>();
            _block.Clear();
            var c = color;
            c.a = Mathf.Clamp01(color.a * strength);
            // Glow: яркость = альфа × HDR-цвет; вспышку даём через сам цвет
            float boost = Mathf.Max(1f, strength);
            c.r *= boost; c.g *= boost; c.b *= boost;
            _block.SetColor(ColorId, c);
            _block.SetTexture(MainTexId, SoftTexture);
            renderer.SetPropertyBlock(_block);
        }

        // =====================================================================
        // Общие ресурсы
        // =====================================================================

        /// <summary>Мягкая полоса: яркая середина поперёк (U), концы по длине (V) тают.</summary>
        private static Texture2D SoftTexture
        {
            get
            {
                if (_softTexture != null)
                    return _softTexture;
                const int width = 64, height = 64;
                _softTexture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave,
                    name = "CrossBlastSoft",
                };
                for (int y = 0; y < height; y++)
                {
                    float v = y / (height - 1f);
                    float ends = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v / 0.06f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - v) / 0.18f));
                    for (int x = 0; x < width; x++)
                    {
                        float u = (x / (width - 1f)) * 2f - 1f;
                        float across = Mathf.Exp(-u * u * 5f);
                        float core = Mathf.Exp(-u * u * 40f) * 0.6f;
                        float a = Mathf.Clamp01((across + core) * ends);
                        _softTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                _softTexture.Apply();
                return _softTexture;
            }
        }

        /// <summary>Квад 1×1 в плоскости XY, центр в нуле, белые цвета вершин.</summary>
        private static Mesh Quad
        {
            get
            {
                if (_quad != null)
                    return _quad;
                _quad = new Mesh { name = "CrossBlastQuad", hideFlags = HideFlags.DontSave };
                _quad.SetVertices(new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
                });
                _quad.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) });
                _quad.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
                _quad.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
                _quad.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0);
                _quad.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 0.1f));
                return _quad;
            }
        }

        private static float EaseOut(float x) => 1f - (1f - x) * (1f - x);
        private static float EaseIn(float x) => x * x;
    }
}
