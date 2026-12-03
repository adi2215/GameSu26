using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Adilet
{
    /// <summary>
    /// Эффекты экрана из кода — без ручной настройки профилей:
    ///   ScreenFx.Pulse(radial: 0.25f, split: 12f, chromatic: 1f, motion: 1f, lens: -0.5f, white: 0.2f, duration: 0.8f, worldCenter: точка)
    ///   ScreenFx.FadeWhite(1f, 0.8f) / ScreenFx.FadeWhite(0f, 1.2f) — белый переход
    /// Работает через свой Volume с высоким приоритетом: параметры включаются, только пока эффект идёт.
    /// В сцене нужен один объект с этим компонентом.
    /// </summary>
    [RequireComponent(typeof(Volume))]
    public class ScreenFx : MonoBehaviour
    {
        private struct Channel
        {
            private float _amplitude, _time, _duration;

            public float Value => _duration > 0f ? _amplitude * Mathf.Pow(_time / _duration, 2f) : 0f;

            public void Add(float amplitude, float duration)
            {
                if (Mathf.Abs(amplitude) < Mathf.Abs(Value))
                    return;
                _amplitude = amplitude;
                _duration = Mathf.Max(0.01f, duration);
                _time = _duration;
            }

            public void Tick(float dt) => _time = Mathf.Max(0f, _time - dt);
        }

        private static ScreenFx _instance;

        private Volume _volume;
        private VolumeProfile _profile;
        private StylizedPost _stylized;
        private ChromaticAberration _chromatic;
        private MotionBlur _motionBlur;
        private LensDistortion _lens;

        private Channel _radial, _split, _chromaticChannel, _motion, _lensChannel, _whitePulse;
        private Vector2 _radialCenter = new(0.5f, 0.5f);

        private float _white;
        private float _whiteTarget;
        private float _whiteSpeed = 1f;

        /// <summary>Белый переход дошёл до цели.</summary>
        public static bool WhiteSettled => _instance == null || Mathf.Approximately(_instance._white, _instance._whiteTarget);

        public static float White => _instance != null ? _instance._white : 0f;

        public static void Pulse(float radial = 0f, float split = 0f, float chromatic = 0f, float motion = 0f,
            float lens = 0f, float white = 0f, float duration = 0.5f, Vector3? worldCenter = null)
        {
            if (_instance == null)
                return;

            if (radial > 0f) _instance._radial.Add(radial, duration);
            if (split > 0f) _instance._split.Add(split, duration);
            if (chromatic > 0f) _instance._chromaticChannel.Add(chromatic, duration);
            if (motion > 0f) _instance._motion.Add(motion, duration);
            if (Mathf.Abs(lens) > 0f) _instance._lensChannel.Add(lens, duration);
            if (white > 0f) _instance._whitePulse.Add(white, duration);

            if (radial > 0f)
                _instance._radialCenter = WorldToScreenCenter(worldCenter);
        }

        public static void SetWhite(float value)
        {
            if (_instance == null)
                return;
            _instance._white = _instance._whiteTarget = Mathf.Clamp01(value);
        }

        public static void FadeWhite(float target, float duration)
        {
            if (_instance == null)
                return;
            _instance._whiteTarget = Mathf.Clamp01(target);
            _instance._whiteSpeed = Mathf.Abs(_instance._whiteTarget - _instance._white) / Mathf.Max(0.01f, duration);
        }

        private static Vector2 WorldToScreenCenter(Vector3? world)
        {
            var camera = Camera.main;
            if (world == null || camera == null)
                return new Vector2(0.5f, 0.5f);

            Vector3 viewport = camera.WorldToViewportPoint(world.Value);
            if (viewport.z < 0f)
                return new Vector2(0.5f, 0.5f);
            return new Vector2(Mathf.Clamp01(viewport.x), Mathf.Clamp01(viewport.y));
        }

        private void Awake()
        {
            _instance = this;

            _volume = GetComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 100f;
            _volume.weight = 1f;

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "ScreenFx (runtime)";
            _stylized = _profile.Add<StylizedPost>();
            _chromatic = _profile.Add<ChromaticAberration>();
            _motionBlur = _profile.Add<MotionBlur>();
            _lens = _profile.Add<LensDistortion>();
            _volume.sharedProfile = _profile;
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            if (_profile != null)
                Destroy(_profile);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            _radial.Tick(dt);
            _split.Tick(dt);
            _chromaticChannel.Tick(dt);
            _motion.Tick(dt);
            _lensChannel.Tick(dt);
            _whitePulse.Tick(dt);
            _white = Mathf.MoveTowards(_white, _whiteTarget, _whiteSpeed * dt);

            Apply(_stylized.radialBlur, _radial.Value);
            _stylized.radialCenter.overrideState = _radial.Value > 0.0001f;
            _stylized.radialCenter.value = _radialCenter;
            Apply(_stylized.rgbSplit, _split.Value);
            Apply(_stylized.whiteFade, Mathf.Max(_white, _whitePulse.Value));
            Apply(_chromatic.intensity, _chromaticChannel.Value);
            Apply(_motionBlur.intensity, _motion.Value);
            Apply(_lens.intensity, _lensChannel.Value);
        }

        private static void Apply(ClampedFloatParameter parameter, float value)
        {
            bool active = Mathf.Abs(value) > 0.0001f;
            parameter.overrideState = active;
            parameter.value = active ? value : 0f;
        }
    }
}
