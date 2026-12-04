using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Adilet
{
    /// <summary>
    /// Интерфейс «под эффекты»: IMGUI-окно рисуется в текстуру и выводится на экран шейдером Hidden/Adilet/UiStylize —
    /// пиксели, дизеринг и уровни цвета PS1, строки ЭЛТ, RGB-сдвиг, а также вспышки мира (сплит ударов, белый переход,
    /// импакт-кадры). Иногда сами собой пробегают помехи.
    /// Как пользоваться в OnGUI:
    ///   bool fx = UiStylize.Begin();
    ///   try { ...рисуем как обычно... } finally { if (fx) UiStylize.End(глитч 0..1); }
    /// Begin() срабатывает только на перерисовке и если эффект включён; иначе рисуется как обычно.
    /// Настройки задаёт GameHud (галочка «Stylize Ui» и параметры) — выключи, если нужно чёткое окно.
    /// </summary>
    public static class UiStylize
    {
        /// <summary>Включён ли эффект.</summary>
        public static bool Enabled = true;

        /// <summary>Высота сетки выборки: 1080 → интерфейс не пикселизуется (текст читается); 540 → пиксель 2×2 на 1080p.</summary>
        public static int TargetHeight = 1080;

        /// <summary>Высота сетки узора (дизеринг, строки ЭЛТ, полосы помех): 540 → клетка 2×2 на 1080p.</summary>
        public static int PatternHeight = 540;

        /// <summary>Постоянный RGB-сдвиг, в пикселях экрана (на 1080p).</summary>
        public static float BaseSplit = 1f;

        public static float Scanlines = 0.1f;
        public static float Flicker = 0.04f;

        /// <summary>Сила случайных помех, которые иногда пробегают сами (0 — без них).</summary>
        public static float AmbientGlitch = 0.3f;

        /// <summary>Шейдер (задаёт GameHud, чтобы он попал в сборку игры).</summary>
        public static Shader ShaderAsset;

        private static readonly int SizeId = Shader.PropertyToID("_UiSize");
        private static readonly int ColorId = Shader.PropertyToID("_UiColor");
        private static readonly int SplitId = Shader.PropertyToID("_UiSplit");
        private static readonly int FadeId = Shader.PropertyToID("_UiFade");
        private static readonly int FadeColorId = Shader.PropertyToID("_UiFadeColor");
        private static readonly int ImpactId = Shader.PropertyToID("_UiImpact");

        private static RenderTexture _target;
        private static RenderTexture _previous;
        private static Material _material;
        private static bool _active;
        private static bool _failed; // шейдер не найден / не поддерживается — молча рисуем без эффекта
        private static int _seed;

        private static float _nextGlitch = 3f, _glitchStart = -10f, _glitchLength, _glitchPower;

        /// <summary>Начать рисовать окно в текстуру. false — рисуем прямо на экран (эффект выключен / не перерисовка).</summary>
        public static bool Begin()
        {
            if (!Enabled || _active || Event.current == null || Event.current.type != EventType.Repaint)
                return false;
            if (!EnsureResources())
                return false;

            _previous = RenderTexture.active;
            RenderTexture.active = _target;
            GL.Clear(false, true, Color.clear);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, _target.width, _target.height, 0f);
            _active = true;
            return true;
        }

        /// <summary>Вывести нарисованное на экран с эффектами. glitch 0..1 — помехи (появление окна и т.п.).</summary>
        public static void End(float glitch = 0f)
        {
            if (!_active)
                return;
            _active = false;

            GL.PopMatrix();
            RenderTexture.active = _previous;
            _previous = null;

            UpdateMaterial(Mathf.Max(glitch, Ambient()));
            var previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _target, _material);
            GUI.matrix = previousMatrix;
        }

        private static bool EnsureResources()
        {
            if (_failed)
                return false;
            if (_material == null)
            {
                var shader = ShaderAsset != null ? ShaderAsset : Shader.Find("Hidden/Adilet/UiStylize");
                if (shader == null || !shader.isSupported)
                {
                    _failed = true;
                    Debug.LogWarning("[UiStylize] Не найден шейдер Hidden/Adilet/UiStylize — интерфейс без эффектов.");
                    return false;
                }
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            int width = Mathf.Max(1, Screen.width), height = Mathf.Max(1, Screen.height);
            if (_target == null || _target.width != width || _target.height != height)
            {
                if (_target != null)
                {
                    _target.Release();
                    Object.Destroy(_target);
                }
                _target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
                {
                    name = "Adilet_UiStylize",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                _target.Create();
            }
            return true;
        }

        /// <summary>Случайные короткие помехи раз в несколько секунд.</summary>
        private static float Ambient()
        {
            float now = Time.unscaledTime;
            if (now >= _nextGlitch)
            {
                _glitchStart = now;
                _glitchLength = Random.Range(0.06f, 0.18f);
                _glitchPower = Random.Range(0.5f, 1f) * AmbientGlitch;
                _nextGlitch = now + Random.Range(4f, 10f);
            }
            return now - _glitchStart < _glitchLength ? _glitchPower : 0f;
        }

        private static void UpdateMaterial(float glitch)
        {
            int pixel = Mathf.Max(1, Mathf.RoundToInt(Screen.height / (float)Mathf.Max(90, TargetHeight)));
            int pattern = Mathf.Max(1, Mathf.RoundToInt(Screen.height / (float)Mathf.Max(90, PatternHeight)));
            float screenScale = Mathf.Max(0.5f, Screen.height / 1080f);
            _material.SetVector(SizeId, new Vector4(Screen.width, Screen.height, pixel, Time.unscaledTime));

            // Берём то же, что сейчас у пост-эффекта мира
            float levels = 20f, dither = 1.2f;
            float splitPixels = 0f, splitAngle = 0f;
            float fade = 0f, impact = 0f, invert = 0f, low = 0.35f, high = 0.93f;
            Color fadeColor = Color.white;

            var stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
            var post = stack?.GetComponent<StylizedPost>();
            if (post != null && post.active)
            {
                levels = post.colorLevels.value;
                dither = post.ditherStrength.value;
                splitPixels = post.rgbSplit.value;
                splitAngle = post.rgbSplitAngle.value * Mathf.Deg2Rad;
                fade = post.whiteFade.value;
                fadeColor = post.fadeColor.value;
                impact = post.impactFrame.value;
                invert = post.impactInvert.value ? 1f : 0f;
                low = post.impactLow.value;
                high = post.impactHigh.value;
            }

            // Постоянный небольшой сдвиг + сплит ударов мира
            var split = new Vector2(Mathf.Max(BaseSplit * screenScale, BaseSplit > 0f ? 1f : 0f), 0f) +
                        new Vector2(Mathf.Cos(splitAngle), Mathf.Sin(splitAngle)) * splitPixels;

            _material.SetVector(ColorId, new Vector4(levels, dither, Scanlines, Flicker));
            _material.SetVector(SplitId, new Vector4(split.x, split.y, Mathf.Clamp01(glitch), ++_seed % 97));
            _material.SetVector(FadeId, new Vector4(fade, impact, invert, low));
            _material.SetColor(FadeColorId, fadeColor); // SetColor сам переводит в линейный цвет
            _material.SetVector(ImpactId, new Vector4(high, pattern, 0f, 0f));
        }
    }
}
