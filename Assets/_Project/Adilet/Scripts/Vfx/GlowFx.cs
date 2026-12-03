using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Короткие светящиеся вспышки в аниме-стиле (пул объектов, анимация в реальном времени —
    /// работает и во время замедления/хит-стопа):
    ///   GlowFx.Star(точка, размер, цвет, длительность)        — четырёхконечная звезда «кира»
    ///   GlowFx.Flare(точка, длина, толщина, цвет, длительность) — длинный блик-полоса
    ///   GlowFx.Ring(точка, нормаль, r0, r1, цвет, длительность) — кольцо-волна (нормаль 0 = к камере)
    ///   GlowFx.Orb(точка, размер, цвет, длительность)          — шар-вспышка
    ///   GlowFx.Glow(точка, размер, цвет, длительность)         — мягкое пятно света
    /// Материалы: GlowFx.Init(обычный, поверх всего) — иначе создаются из шейдера Adilet/Glow.
    /// </summary>
    public class GlowFx : MonoBehaviour
    {
        private enum Kind { Star, Flare, Ring, Orb, Glow }

        private sealed class Effect
        {
            public Transform Transform;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public bool Active;
            public Kind Kind;
            public Vector3 Position, Velocity, Normal;
            public float From, To, Thickness, Angle, Spin;
            public float Time, Duration;
            public Color Color;
        }

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static GlowFx _instance;

        private Material _glow, _overlay;
        private MaterialPropertyBlock _block;
        private readonly List<Effect> _effects = new();

        /// <summary>Задать материалы-ассеты (чтобы шейдер точно попал в билд).</summary>
        public static void Init(Material glow, Material overlay)
        {
            var fx = Instance;
            if (glow != null) fx._glow = glow;
            if (overlay != null) fx._overlay = overlay;
        }

        public static void Star(Vector3 position, float size, Color color, float duration, bool overlay = false, float spin = 45f, float angle = 0f) =>
            Instance.Spawn(Kind.Star, position, Vector3.zero, Vector3.zero, 0f, size, size, angle, spin, color, duration, overlay, VfxMeshes.Star4);

        public static void Flare(Vector3 position, float length, float thickness, Color color, float duration, float angle = 0f, bool overlay = true) =>
            Instance.Spawn(Kind.Flare, position, Vector3.zero, Vector3.zero, 0f, length, thickness, angle, 0f, color, duration, overlay, VfxMeshes.Star4);

        public static void Ring(Vector3 position, Vector3 normal, float fromRadius, float toRadius, Color color, float duration,
            Vector3 velocity = default, bool thick = false, bool overlay = false) =>
            Instance.Spawn(Kind.Ring, position, normal, velocity, fromRadius, toRadius, 0f, 0f, 0f, color, duration, overlay,
                thick ? VfxMeshes.RingThick : VfxMeshes.Ring);

        public static void Orb(Vector3 position, float size, Color color, float duration) =>
            Instance.Spawn(Kind.Orb, position, Vector3.zero, Vector3.zero, size * 0.5f, size, 0f, 0f, 0f, color, duration, false, VfxMeshes.Sphere);

        public static void Glow(Vector3 position, float size, Color color, float duration, bool overlay = false) =>
            Instance.Spawn(Kind.Glow, position, Vector3.zero, Vector3.zero, size * 0.7f, size, 0f, 0f, 0f, color, duration, overlay, VfxMeshes.Disc);

        private static GlowFx Instance
        {
            get
            {
                if (_instance == null)
                    new GameObject("GlowFx").AddComponent<GlowFx>();
                return _instance;
            }
        }

        private void Awake()
        {
            _instance = this;
            _block = new MaterialPropertyBlock();
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        private void EnsureMaterials()
        {
            if (_glow != null && _overlay != null)
                return;

            var shader = Shader.Find("Adilet/Glow");
            if (shader == null)
                return;
            if (_glow == null)
                _glow = new Material(shader) { name = "Glow (runtime)" };
            if (_overlay == null)
            {
                _overlay = new Material(shader) { name = "Glow Overlay (runtime)" };
                _overlay.SetFloat("_ZTest", (float)CompareFunction.Always);
            }
        }

        private void Spawn(Kind kind, Vector3 position, Vector3 normal, Vector3 velocity, float from, float to, float thickness,
            float angle, float spin, Color color, float duration, bool overlay, Mesh mesh)
        {
            EnsureMaterials();
            var material = overlay ? _overlay : _glow;
            if (material == null || mesh == null)
                return;

            Effect effect = null;
            foreach (var e in _effects)
            {
                if (!e.Active)
                {
                    effect = e;
                    break;
                }
            }

            if (effect == null)
            {
                var go = new GameObject("Fx");
                go.transform.SetParent(transform, false);
                effect = new Effect
                {
                    Transform = go.transform,
                    Filter = go.AddComponent<MeshFilter>(),
                    Renderer = go.AddComponent<MeshRenderer>(),
                };
                effect.Renderer.shadowCastingMode = ShadowCastingMode.Off;
                effect.Renderer.receiveShadows = false;
                _effects.Add(effect);
            }

            effect.Active = true;
            effect.Kind = kind;
            effect.Position = position;
            effect.Normal = normal;
            effect.Velocity = velocity;
            effect.From = from;
            effect.To = to;
            effect.Thickness = thickness;
            effect.Angle = angle;
            effect.Spin = spin;
            effect.Color = color;
            effect.Time = 0f;
            effect.Duration = Mathf.Max(0.01f, duration);
            effect.Filter.sharedMesh = mesh;
            effect.Renderer.sharedMaterial = material;
            effect.Transform.gameObject.SetActive(true);
            Animate(effect, Camera.main);
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            var camera = Camera.main;

            foreach (var effect in _effects)
            {
                if (!effect.Active)
                    continue;

                effect.Time += dt;
                if (effect.Time >= effect.Duration)
                {
                    effect.Active = false;
                    effect.Transform.gameObject.SetActive(false);
                    continue;
                }

                effect.Position += effect.Velocity * dt;
                Animate(effect, camera);
            }
        }

        private void Animate(Effect effect, Camera camera)
        {
            float u = Mathf.Clamp01(effect.Time / effect.Duration);
            Quaternion facing = camera != null ? Quaternion.LookRotation(camera.transform.forward, camera.transform.up) : Quaternion.identity;
            Vector3 scale;
            float fade;
            Quaternion rotation;

            switch (effect.Kind)
            {
                case Kind.Star:
                {
                    // Резко вспыхивает (с перелётом), потом сжимается в точку, поворачиваясь
                    float grow = u < 0.18f ? EaseOutBack(u / 0.18f) : 1f - Mathf.Pow((u - 0.18f) / 0.82f, 1.6f);
                    float size = effect.To * Mathf.Max(0f, grow);
                    scale = new Vector3(size, size, 1f);
                    fade = u < 0.7f ? 1f : 1f - (u - 0.7f) / 0.3f;
                    rotation = facing * Quaternion.Euler(0f, 0f, effect.Angle + effect.Spin * EaseOut(u));
                    break;
                }
                case Kind.Flare:
                {
                    float length = effect.From + (effect.To - effect.From) * EaseOut(Mathf.Min(1f, u * 3f));
                    float thickness = effect.Thickness * (1f - u * u);
                    scale = new Vector3(Mathf.Max(0.001f, length), Mathf.Max(0.001f, thickness), 1f);
                    fade = 1f - u * u;
                    rotation = facing * Quaternion.Euler(0f, 0f, effect.Angle);
                    break;
                }
                case Kind.Ring:
                {
                    float radius = Mathf.Lerp(effect.From, effect.To, EaseOut(u));
                    scale = new Vector3(radius, radius, 1f);
                    fade = Mathf.Pow(1f - u, 1.5f);
                    rotation = effect.Normal.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(effect.Normal) : facing;
                    break;
                }
                case Kind.Orb:
                {
                    float size = Mathf.Lerp(effect.From, effect.To, EaseOut(u));
                    scale = Vector3.one * size;
                    fade = 1f - u;
                    rotation = Quaternion.identity;
                    break;
                }
                default:
                {
                    float size = Mathf.Lerp(effect.From, effect.To, EaseOut(u));
                    scale = new Vector3(size, size, 1f);
                    fade = 1f - u;
                    rotation = facing;
                    break;
                }
            }

            effect.Transform.SetPositionAndRotation(effect.Position, rotation);
            effect.Transform.localScale = scale;

            Color c = effect.Color;
            c.r *= fade; c.g *= fade; c.b *= fade;
            c.a = Mathf.Clamp01(effect.Color.a) * fade;
            _block.SetColor(ColorId, c);
            effect.Renderer.SetPropertyBlock(_block);
        }

        private static float EaseOut(float x) => 1f - (1f - x) * (1f - x);

        private static float EaseOutBack(float x)
        {
            const float c1 = 1.9f, c3 = c1 + 1f;
            float t = x - 1f;
            return 1f + c3 * t * t * t + c1 * t * t;
        }
    }
}
