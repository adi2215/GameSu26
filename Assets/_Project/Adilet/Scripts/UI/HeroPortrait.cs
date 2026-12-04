using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Мини-окошко героини: анимированный портрет слева внизу и рядом «пузырь» с репликой (печатается по буквам).
    ///   HeroPortrait.Say("Вот я и добралась до Башни…") — показать реплику (окно выезжает, потом само уходит).
    /// Портрет: кадры frames с частотой framesPerSecond; после последнего кадра — пауза loopDelay на первом кадре,
    /// затем анимация снова. Пока идёт большой диалог (GameHud.StartDialogue), окно прячется.
    /// IMGUI, как и GameHud. F6 — повторить последнюю реплику (для проверки окна).
    /// </summary>
    public class HeroPortrait : MonoBehaviour
    {
        [Header("Портрет")]
        [Tooltip("Кадры анимации портрета по порядку (Art/Sprites/Vela_Idle_00…11, назначает сборщик).")]
        [SerializeField] private Texture2D[] frames;
        [SerializeField] private float framesPerSecond = 10f;
        [Tooltip("Пауза после окончания анимации (на первом кадре), прежде чем она начнётся снова.")]
        [SerializeField] private float loopDelay = 2.5f;
        [SerializeField] private string speakerName = "Вела";
        [Tooltip("Портрет в духе пиксель-арта: сколько пикселей экрана (на 1080p) на один пиксель картинки. 1 — чёткий.")]
        [SerializeField, Range(1, 6)] private int portraitPixel = 2;

        [Header("Реплика")]
        [SerializeField] private float charactersPerSecond = 30f;
        [Tooltip("Сколько окно держится после того, как реплика напечатана.")]
        [SerializeField] private float holdTime = 3.5f;

        [Header("Вид")]
        [SerializeField] private Color bubbleColor = new(0.06f, 0.07f, 0.11f, 0.86f);
        [SerializeField] private Color accentColor = new(0.85f, 0.9f, 1f, 1f);
        [Tooltip("Фон за портретом: светлый холодный градиент (сверху вниз).")]
        [SerializeField] private Color backdropTop = new(0.5f, 0.55f, 0.7f, 1f);
        [SerializeField] private Color backdropBottom = new(0.17f, 0.19f, 0.28f, 1f);
        [SerializeField, Range(0f, 1f)] private float portraitGlow = 0.4f;

        [Header("Тест")]
        [Tooltip("F6 — повторить последнюю реплику.")]
        [SerializeField] private bool testKey = true;
        [SerializeField] private string testLine = "Вот я и добралась до Башни…";

        private static HeroPortrait _instance;

        private string _text;        // текущая реплика (null — сказано, окно уходит)
        private string _shownText;   // что рисуем (остаётся, пока окно уезжает)
        private float _visibleChars;
        private float _holdTimer;
        private float _show;         // 0..1 — окно выехало
        private float _animClock;

        private Texture2D _gradient, _glow, _tail;
        private RenderTexture _pixelMid, _pixelSmall; // пиксельный портрет
        private Texture2D _pixelSource;
        private Texture _portraitShown;
        private GUIStyle _speakerStyle, _textStyle;
        private float _styleScale = -1f;
        private InputAction _test;

        /// <summary>Есть ли окно в сцене.</summary>
        public static bool Exists => _instance != null;

        /// <summary>Реплика ещё печатается.</summary>
        public static bool IsTyping => _instance != null && _instance._text != null &&
                                       _instance._visibleChars < _instance._text.Length;

        /// <summary>Окно занято репликой (печатается или ещё держится на экране).</summary>
        public static bool IsSpeaking => _instance != null && _instance._text != null;

        /// <summary>Показать реплику героини. hold &lt; 0 — время из настроек.</summary>
        public static void Say(string text, float hold = -1f)
        {
            if (_instance != null && !string.IsNullOrEmpty(text))
                _instance.Begin(text, hold);
        }

        private void Awake()
        {
            _instance = this;
            _gradient = MakeGradient(backdropTop, backdropBottom);
            _glow = MakeGlow();
            _tail = MakeTail();
            _test = TestInput.CreateButton("PortraitTest", "<Keyboard>/f6");
        }

        private void OnEnable() => _test.Enable();
        private void OnDisable() => _test.Disable();

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            _test?.Dispose();
            Destroy(_gradient);
            Destroy(_glow);
            Destroy(_tail);
            ReleasePixelPortrait();
        }

        private void Begin(string text, float hold)
        {
            _text = text;
            _shownText = text;
            _visibleChars = 0f;
            _holdTimer = hold >= 0f ? hold : holdTime;
            _animClock = 0f; // анимация начинается вместе с репликой
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _animClock += dt;

            if (testKey && _test.WasPressedThisFrame())
                Begin(string.IsNullOrEmpty(_shownText) ? testLine : _shownText, -1f);

            if (_text != null)
            {
                _visibleChars = Mathf.Min(_text.Length, _visibleChars + charactersPerSecond * dt);
                if (_visibleChars >= _text.Length)
                {
                    _holdTimer -= dt;
                    if (_holdTimer <= 0f)
                        _text = null;
                }
            }

            bool visible = _text != null && !GameHud.DialogueActive;
            _show = Mathf.MoveTowards(_show, visible ? 1f : 0f, dt / 0.4f);
        }

        private void LateUpdate()
        {
            // Пиксельный портрет готовим до OnGUI (Blit меняет активную цель рендера)
            _portraitShown = _show > 0.001f ? PixelPortrait(CurrentFrame()) : null;
        }

        /// <summary>
        /// Уменьшает кадр в маленькую текстуру с «жёсткими» пикселями: на экране портрет выглядит как пиксель-арт,
        /// а текст рядом остаётся чётким. Пересчитывается только при смене кадра или размера экрана.
        /// </summary>
        private Texture PixelPortrait(Texture2D frame)
        {
            if (frame == null)
                return null;
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            int pixel = Mathf.RoundToInt(portraitPixel * scale);
            if (pixel <= 1)
                return frame;

            int size = Mathf.Max(8, Mathf.RoundToInt((196f - 6f) * scale / pixel));
            if (_pixelSmall == null || _pixelSmall.width != size)
            {
                ReleasePixelPortrait();
                _pixelMid = MakeTarget(size * 2, FilterMode.Bilinear);
                _pixelSmall = MakeTarget(size, FilterMode.Point);
            }

            if (_pixelSource != frame)
            {
                _pixelSource = frame;
                // Квадрат из середины кадра, в два шага (мягкое уменьшение без «дыр»)
                float aspect = frame.width / (float)Mathf.Max(1, frame.height);
                var crop = aspect >= 1f ? new Vector2(1f / aspect, 1f) : new Vector2(1f, aspect);
                var offset = new Vector2((1f - crop.x) * 0.5f, (1f - crop.y) * 0.5f);
                var previous = RenderTexture.active;
                Graphics.Blit(frame, _pixelMid, crop, offset);
                Graphics.Blit(_pixelMid, _pixelSmall);
                RenderTexture.active = previous;
            }
            return _pixelSmall;
        }

        private static RenderTexture MakeTarget(int size, FilterMode filter)
        {
            var target = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
            {
                filterMode = filter,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                hideFlags = HideFlags.DontSave,
            };
            target.Create();
            return target;
        }

        private void ReleasePixelPortrait()
        {
            if (_pixelMid != null)
            {
                _pixelMid.Release();
                Destroy(_pixelMid);
            }
            if (_pixelSmall != null)
            {
                _pixelSmall.Release();
                Destroy(_pixelSmall);
            }
            _pixelMid = _pixelSmall = null;
            _pixelSource = null;
        }

        /// <summary>Кадр портрета: анимация, затем пауза на первом кадре.</summary>
        private Texture2D CurrentFrame()
        {
            if (frames == null || frames.Length == 0)
                return null;

            float fps = Mathf.Max(1f, framesPerSecond);
            float playTime = frames.Length / fps;
            float cycle = playTime + Mathf.Max(0f, loopDelay);
            float t = Mathf.Repeat(_animClock, cycle);
            int index = t < playTime ? Mathf.Min(frames.Length - 1, Mathf.FloorToInt(t * fps)) : 0;
            return frames[index];
        }

        // =====================================================================
        // Отрисовка
        // =====================================================================

        private void OnGUI()
        {
            if (_show <= 0.001f || string.IsNullOrEmpty(_shownText))
                return;

            GUI.depth = -5; // поверх HUD и киношных полос
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);

            // «Под эффекты»; пока окно выезжает или уезжает — помехи, будто сигнал ловится
            bool fx = UiStylize.Begin();
            try
            {
                DrawWindow(scale);
            }
            finally
            {
                if (fx)
                    UiStylize.End(_show < 1f ? (1f - _show) * 0.9f : 0f);
            }
        }

        private void DrawWindow(float scale)
        {
            var previousColor = GUI.color;

            // Портрет выезжает слева, пузырь — чуть позже
            float portraitIn = Mathf.SmoothStep(0f, 1f, _show);
            float panelIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_show * 1.5f - 0.5f));

            float margin = 44f * scale;
            float size = 196f * scale;
            // В катсцене снизу чёрная полоса — окно встаёт над ней, текст не прячется
            float lift = Mathf.Max(0f, GameHud.LetterboxBar - margin * 0.5f);
            var portrait = new Rect(margin - (1f - portraitIn) * 80f * scale, Screen.height - margin - size - lift, size, size);

            float panelHeight = 118f * scale;
            float panelX = portrait.xMax + 22f * scale - (1f - panelIn) * 40f * scale;
            float panelWidth = Mathf.Min(600f * scale, Screen.width - panelX - margin);
            var panel = new Rect(panelX, portrait.yMax - panelHeight - 18f * scale, panelWidth, panelHeight);

            DrawPortrait(portrait, scale, portraitIn);
            DrawSpeech(panel, scale, panelIn);

            GUI.color = previousColor;
        }

        private void DrawPortrait(Rect rect, float scale, float alpha)
        {
            Fill(Offset(rect, 6f * scale), new Color(0f, 0f, 0f, 0.4f), alpha);

            // Фон: холодный градиент и мягкое свечение за головой
            Tint(Color.white, alpha);
            GUI.DrawTexture(rect, _gradient, ScaleMode.StretchToFill);
            Tint(new Color(accentColor.r, accentColor.g, accentColor.b, portraitGlow), alpha);
            float glowSize = rect.width * 1.1f;
            DrawClipped(new Rect(rect.center.x - glowSize * 0.5f, rect.y - glowSize * 0.2f, glowSize, glowSize), rect, _glow);

            // Пока печатается реплика — портрет чуть «подпрыгивает», будто говорит
            float bob = IsTyping ? Mathf.Abs(Mathf.Sin(Time.unscaledTime * 11f)) * 2f * scale : 0f;
            var frame = _portraitShown != null ? _portraitShown : CurrentFrame();
            if (frame != null)
            {
                Tint(Color.white, alpha);
                float inset = 3f * scale;
                // Сверху картинка на bob пикселей заходит под рамку (рамка рисуется позже и её прячет)
                var area = new Rect(rect.x + inset, rect.y + inset - bob, rect.width - inset * 2f, rect.height - inset * 2f + bob);
                GUI.DrawTextureWithTexCoords(area, frame, CropToFill(frame, area), true);
            }

            // Рамка и уголки
            float border = Mathf.Max(1f, 2f * scale);
            Border(rect, border, new Color(accentColor.r, accentColor.g, accentColor.b, 0.75f), alpha);
            Corners(rect, 16f * scale, Mathf.Max(2f, 4f * scale), accentColor, alpha);
        }

        private void DrawSpeech(Rect panel, float scale, float alpha)
        {
            if (alpha <= 0.001f)
                return;

            Fill(Offset(panel, 5f * scale), new Color(0f, 0f, 0f, 0.35f), alpha);

            // Хвостик к портрету
            float tailHeight = 26f * scale;
            float tailWidth = 16f * scale;
            float tailY = panel.y + panel.height * 0.62f - tailHeight * 0.5f;
            float edge = Mathf.Max(1f, 1.5f * scale);
            Tint(new Color(accentColor.r, accentColor.g, accentColor.b, 0.6f), alpha);
            GUI.DrawTexture(new Rect(panel.x - tailWidth - edge * 2f, tailY - edge * 1.5f, tailWidth + edge * 2f, tailHeight + edge * 3f), _tail);
            Tint(bubbleColor, alpha);
            GUI.DrawTexture(new Rect(panel.x - tailWidth, tailY, tailWidth, tailHeight), _tail);

            Fill(panel, bubbleColor, alpha);
            Border(panel, edge, new Color(accentColor.r, accentColor.g, accentColor.b, 0.6f), alpha);
            Fill(new Rect(panel.x, tailY + edge, edge, tailHeight - edge * 2f), bubbleColor, alpha); // шов с хвостиком

            // Имя и реплика
            Tint(Color.white, alpha);
            var nameRect = new Rect(panel.x + 22f * scale, panel.y + 12f * scale, panel.width - 44f * scale, 28f * scale);
            GUI.Label(nameRect, Spaced(speakerName.ToUpperInvariant()), _speakerStyle);

            int visible = Mathf.Clamp(Mathf.FloorToInt(_text != null ? _visibleChars : _shownText.Length), 0, _shownText.Length);
            var textRect = new Rect(panel.x + 22f * scale, panel.y + 44f * scale, panel.width - 44f * scale, panel.height - 52f * scale);
            GUI.Label(textRect, _shownText.Substring(0, visible), _textStyle);

            // Светящаяся полоска снизу (как в меню) — вырастает слева направо
            float bar = Mathf.SmoothStep(0f, 1f, alpha);
            float barY = panel.yMax + 8f * scale;
            float barWidth = panel.width * bar;
            for (int i = 3; i >= 1; i--)
            {
                float h = Mathf.Max(1f, 2f * scale) + i * 3f * scale;
                Fill(new Rect(panel.x, barY - (h - 2f * scale) * 0.5f, barWidth, h),
                    new Color(accentColor.r, accentColor.g, accentColor.b, 0.07f), alpha);
            }
            Fill(new Rect(panel.x, barY, barWidth, Mathf.Max(1f, 2f * scale)), accentColor, alpha);
        }

        // =====================================================================
        // Помощники
        // =====================================================================

        private static void Tint(Color color, float alpha) => GUI.color = new Color(color.r, color.g, color.b, color.a * alpha);

        private static void Fill(Rect rect, Color color, float alpha)
        {
            Tint(color, alpha);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }

        private static void Border(Rect rect, float width, Color color, float alpha)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, width), color, alpha);
            Fill(new Rect(rect.x, rect.yMax - width, rect.width, width), color, alpha);
            Fill(new Rect(rect.x, rect.y, width, rect.height), color, alpha);
            Fill(new Rect(rect.xMax - width, rect.y, width, rect.height), color, alpha);
        }

        private static void Corners(Rect rect, float length, float width, Color color, float alpha)
        {
            Fill(new Rect(rect.x - width * 0.5f, rect.y - width * 0.5f, length, width), color, alpha);
            Fill(new Rect(rect.x - width * 0.5f, rect.y - width * 0.5f, width, length), color, alpha);
            Fill(new Rect(rect.xMax - length + width * 0.5f, rect.y - width * 0.5f, length, width), color, alpha);
            Fill(new Rect(rect.xMax - width * 0.5f, rect.y - width * 0.5f, width, length), color, alpha);
            Fill(new Rect(rect.x - width * 0.5f, rect.yMax - width * 0.5f, length, width), color, alpha);
            Fill(new Rect(rect.x - width * 0.5f, rect.yMax - length + width * 0.5f, width, length), color, alpha);
            Fill(new Rect(rect.xMax - length + width * 0.5f, rect.yMax - width * 0.5f, length, width), color, alpha);
            Fill(new Rect(rect.xMax - width * 0.5f, rect.yMax - length + width * 0.5f, width, length), color, alpha);
        }

        private static Rect Offset(Rect rect, float amount) => new(rect.x + amount, rect.y + amount, rect.width, rect.height);

        /// <summary>Нарисовать текстуру в area, но только ту часть, что внутри clip.</summary>
        private static void DrawClipped(Rect area, Rect clip, Texture texture)
        {
            float xMin = Mathf.Max(area.xMin, clip.xMin), xMax = Mathf.Min(area.xMax, clip.xMax);
            float yMin = Mathf.Max(area.yMin, clip.yMin), yMax = Mathf.Min(area.yMax, clip.yMax);
            if (xMax <= xMin || yMax <= yMin)
                return;
            var visible = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            // У координат текстуры v растёт снизу вверх, у экрана y — сверху вниз
            var coords = new Rect(
                (xMin - area.x) / area.width,
                1f - (yMax - area.y) / area.height,
                visible.width / area.width,
                visible.height / area.height);
            GUI.DrawTextureWithTexCoords(visible, texture, coords, true);
        }

        /// <summary>Координаты текстуры, чтобы заполнить область без искажений (как ScaleAndCrop), по центру.</summary>
        private static Rect CropToFill(Texture texture, Rect area)
        {
            float textureAspect = texture.width / (float)Mathf.Max(1, texture.height);
            float areaAspect = area.width / Mathf.Max(1f, area.height);
            if (textureAspect > areaAspect)
            {
                float width = areaAspect / textureAspect;
                return new Rect((1f - width) * 0.5f, 0f, width, 1f);
            }
            float height = textureAspect / areaAspect;
            return new Rect(0f, (1f - height) * 0.5f, 1f, height);
        }

        private static string Spaced(string text) => string.Join(" ", text.ToCharArray());

        private void EnsureStyles(float scale)
        {
            if (Mathf.Approximately(_styleScale, scale) && _textStyle != null)
                return;
            _styleScale = scale;

            _speakerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(19f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft,
                wordWrap = false,
            };
            _speakerStyle.normal.textColor = accentColor;

            _textStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(27f * scale),
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
            };
            _textStyle.normal.textColor = Color.white;
        }

        private static Texture2D MakeGradient(Color top, Color bottom)
        {
            var texture = new Texture2D(1, 64, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            for (int y = 0; y < 64; y++)
                texture.SetPixel(0, y, Color.Lerp(bottom, top, y / 63f)); // у текстуры y = 0 — низ
            texture.Apply();
            return texture;
        }

        private static Texture2D MakeGlow()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            texture.Apply();
            return texture;
        }

        /// <summary>Треугольник остриём влево (хвостик «пузыря»).</summary>
        private static Texture2D MakeTail()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;               // 0 — остриё, 1 — основание
                float v = Mathf.Abs((y + 0.5f) / size - 0.5f) * 2f;
                float a = Mathf.Clamp01((u - v) * size * 0.5f + 0.5f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            texture.Apply();
            return texture;
        }
    }
}
