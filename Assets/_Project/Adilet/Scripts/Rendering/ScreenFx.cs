using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Adilet
{
    /// <summary>
    /// Эффекты экрана из кода — без ручной настройки профилей:
    ///   ScreenFx.Pulse(radial: 0.25f, split: 12f, chromatic: 1f, motion: 1f, lens: -0.5f, white: 0.2f, duration: 0.8f, worldCenter: точка)
    ///   ScreenFx.FadeWhite(1f, 0.8f) / ScreenFx.FadeWhite(0f, 1.2f) — белый переход
    ///   ScreenFx.ImpactFrames(3, 0.05f, worldCenter: точка) — импакт-кадры как в аниме (два тона, через раз негатив)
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

        private int _impactFramesLeft;
        private float _impactTimer, _impactFrameTime;
        private bool _impactInvert;
        private float _impactLines;
        private Vector2 _impactCenter = new(0.5f, 0.5f);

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

        /// <summary>
        /// Импакт-кадры: frames смен картинки по frameTime секунд (реальное время), чередуя
        /// «чернила на бумаге» и негатив. lines — сила радиальных линий скорости от worldCenter.
        /// </summary>
        public static void ImpactFrames(int frames = 3, float frameTime = 0.05f, bool startInverted = true,
            float lines = 0.7f, Vector3? worldCenter = null)
        {
            if (_instance == null || frames <= 0)
                return;

            var fx = _instance;
            fx._impactFramesLeft = frames;
            fx._impactFrameTime = Mathf.Max(0.016f, frameTime);
            fx._impactTimer = fx._impactFrameTime;
            fx._impactInvert = startInverted;
            fx._impactLines = Mathf.Clamp01(lines);
            fx._impactCenter = WorldToScreenCenter(worldCenter);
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

            // Импакт-кадры: смена «чернила/негатив» каждые frameTime секунд
            if (_impactFramesLeft > 0)
            {
                _impactTimer -= dt;
                if (_impactTimer <= 0f)
                {
                    _impactFramesLeft--;
                    _impactInvert = !_impactInvert;
                    _impactTimer = _impactFrameTime;
                }
            }

            bool impact = _impactFramesLeft > 0;
            Apply(_stylized.impactFrame, impact ? 1f : 0f);
            _stylized.impactInvert.overrideState = impact;
            _stylized.impactInvert.value = _impactInvert;
            _stylized.impactLines.overrideState = impact;
            _stylized.impactLines.value = _impactLines;
            _stylized.impactCenter.overrideState = impact;
            _stylized.impactCenter.value = _impactCenter;
        }

        private static void Apply(ClampedFloatParameter parameter, float value)
        {
            bool active = Mathf.Abs(value) > 0.0001f;
            parameter.overrideState = active;
            parameter.value = active ? value : 0f;
        }
    }
}
