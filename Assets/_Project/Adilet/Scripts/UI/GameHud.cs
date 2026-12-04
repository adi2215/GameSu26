using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Простой экранный интерфейс прототипа (IMGUI — сразу показывает кириллицу системным шрифтом):
    ///   GameHud.ShowHint("текст", секунды) — подсказка обучения внизу
    ///   GameHud.SetPrompt("Открыть") — подсказка действия [E], ставится каждый кадр
    ///   GameHud.ShowTitle("БАШНЯ", "Этаж I", секунды) — большой заголовок по центру
    ///   GameHud.StartDialogue("Хранитель", строки, onEnd) — диалог с печатью текста
    ///   GameHud.SetLetterbox(true) — киношные чёрные полосы
    /// Весь интерфейс рисуется «под эффекты» (UiStylize): здесь же его настройки, галочка Stylize Ui — выключить.
    /// Позже можно заменить на UI Toolkit, не трогая вызовы.
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        [SerializeField] private float charactersPerSecond = 45f;
        [SerializeField] private Color panelColor = new(0.04f, 0.04f, 0.07f, 0.82f);
        [SerializeField] private Color accentColor = new(0.85f, 0.9f, 1f, 1f);

        [Header("Интерфейс под эффекты (UiStylize)")]
        [Tooltip("Пиксели, дизеринг PS1, строки ЭЛТ, RGB-сдвиг и вспышки мира на всём интерфейсе. Сними — чёткий интерфейс.")]
        [SerializeField] private bool stylizeUi = true;
        [SerializeField] private Shader uiStylizeShader;
        [Tooltip("Пикселизация самого интерфейса: 1080 — нет (текст читается), 540 — пиксель 2×2 на 1080p (текст хуже).")]
        [SerializeField] private int uiPixelHeight = 1080;
        [Tooltip("Размер узора дизеринга и строк ЭЛТ: 540 — клетка 2×2 на 1080p.")]
        [SerializeField] private int uiPatternHeight = 540;
        [SerializeField, Range(0f, 1f)] private float uiScanlineStrength = 0.1f;
        [Tooltip("Постоянный RGB-сдвиг в пикселях (на 1080p).")]
        [SerializeField, Range(0f, 4f)] private float uiSplit = 1f;
        [SerializeField, Range(0f, 0.2f)] private float uiFlicker = 0.04f;
        [Tooltip("Случайные короткие помехи раз в несколько секунд (0 — без них).")]
        [SerializeField, Range(0f, 1f)] private float uiAmbientGlitch = 0.3f;

        private static GameHud _instance;

        private string _hint;
        private float _hintTimer;
        private float _hintAlpha;

        private string _prompt;
        private int _promptFrame = -10;

        private string _title, _subtitle;
        private float _titleTimer, _titleDuration;

        private string _speaker;
        private string[] _lines;
        private int _lineIndex;
        private float _visibleChars;
        private Action _onDialogueEnd;
        private int _dialogueStartFrame;

        private bool _letterboxOn;
        private float _letterbox;

        private InputAction _advance;
        private GUIStyle _hintStyle, _promptStyle, _titleStyle, _subtitleStyle, _speakerStyle, _textStyle, _smallStyle;
        private float _styleScale = -1f;

        public static bool DialogueActive => _instance != null && _instance._lines != null;

        /// <summary>Когда закончился последний диалог (чтобы то же нажатие E не начало новый).</summary>
        public static float LastDialogueEndTime { get; private set; } = -10f;

        public static void ShowHint(string text, float duration = 6f)
        {
            if (_instance == null)
                return;
            _instance._hint = text;
            _instance._hintTimer = duration;
        }

        public static void ClearHint()
        {
            if (_instance != null)
                _instance._hintTimer = 0f;
        }

        public static void SetPrompt(string text)
        {
            if (_instance == null)
                return;
            _instance._prompt = text;
            _instance._promptFrame = Time.frameCount;
        }

        public static void ShowTitle(string title, string subtitle, float duration)
        {
            if (_instance == null)
                return;
            _instance._title = title;
            _instance._subtitle = subtitle;
            _instance._titleDuration = Mathf.Max(0.5f, duration);
            _instance._titleTimer = _instance._titleDuration;
        }

        public static void StartDialogue(string speaker, string[] lines, Action onEnd)
        {
            if (_instance == null || lines == null || lines.Length == 0)
            {
                onEnd?.Invoke();
                return;
            }

            _instance._speaker = speaker;
            _instance._lines = lines;
            _instance._lineIndex = 0;
            _instance._visibleChars = 0f;
            _instance._onDialogueEnd = onEnd;
            _instance._dialogueStartFrame = Time.frameCount;
        }

        public static void SetLetterbox(bool on)
        {
            if (_instance != null)
                _instance._letterboxOn = on;
        }

        private void Awake()
        {
            _instance = this;
            ApplyUiStylize();
            _advance = TestInput.CreateButton("DialogueNext", "<Keyboard>/e", "<Keyboard>/space",
                "<Keyboard>/enter", "<Mouse>/leftButton", "<Gamepad>/buttonSouth");
        }

        private void OnEnable() => _advance.Enable();
        private void OnDisable() => _advance.Disable();

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            _advance?.Dispose();
        }

        private void ApplyUiStylize()
        {
            UiStylize.Enabled = stylizeUi;
            if (uiStylizeShader != null)
                UiStylize.ShaderAsset = uiStylizeShader;
            UiStylize.TargetHeight = uiPixelHeight;
            UiStylize.PatternHeight = uiPatternHeight;
            UiStylize.Scanlines = uiScanlineStrength;
            UiStylize.BaseSplit = uiSplit;
            UiStylize.Flicker = uiFlicker;
            UiStylize.AmbientGlitch = uiAmbientGlitch;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            ApplyUiStylize(); // чтобы правки в инспекторе применялись сразу

            if (_hintTimer > 0f)
                _hintTimer -= dt;
            _hintAlpha = Mathf.MoveTowards(_hintAlpha, _hintTimer > 0f ? 1f : 0f, dt * 4f);

            if (_titleTimer > 0f)
                _titleTimer -= dt;

            _letterbox = Mathf.MoveTowards(_letterbox, _letterboxOn || DialogueActive ? 1f : 0f, dt * 2.5f);

            if (_lines != null)
                UpdateDialogue(dt);
        }

        private void UpdateDialogue(float dt)
        {
            string line = _lines[_lineIndex];
            _visibleChars = Mathf.Min(line.Length, _visibleChars + charactersPerSecond * dt);

            if (Time.frameCount == _dialogueStartFrame || !_advance.WasPressedThisFrame())
                return;

            if (_visibleChars < line.Length)
            {
                _visibleChars = line.Length; // сначала показать строку целиком
                return;
            }

            _lineIndex++;
            _visibleChars = 0f;
            if (_lineIndex < _lines.Length)
                return;

            var callback = _onDialogueEnd;
            LastDialogueEndTime = Time.unscaledTime;
            _lines = null;
            _onDialogueEnd = null;
            callback?.Invoke();
        }

        // =====================================================================
        // Отрисовка
        // =====================================================================

        private void OnGUI()
        {
            bool anything = _letterbox > 0.001f || (_titleTimer > 0f && !string.IsNullOrEmpty(_title)) ||
                            _hintAlpha > 0.001f || Time.frameCount - _promptFrame <= 1 || _lines != null;
            if (!anything)
                return;

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);

            bool fx = UiStylize.Begin();
            try
            {
                DrawLetterbox();
                DrawTitle(scale);
                DrawHint(scale);
                DrawPrompt(scale);
                DrawDialogue(scale);
            }
            finally
            {
                if (fx)
                    UiStylize.End(TitleGlitch());
            }
        }

        /// <summary>Помехи, когда появляется заголовок.</summary>
        private float TitleGlitch()
        {
            if (_titleTimer <= 0f || string.IsNullOrEmpty(_title))
                return 0f;
            float elapsed = _titleDuration - _titleTimer;
            return elapsed < 0.5f ? (1f - elapsed / 0.5f) * 0.7f : 0f;
        }

        private void DrawLetterbox()
        {
            if (_letterbox <= 0.001f)
                return;

            float bar = Screen.height * 0.11f * Mathf.SmoothStep(0f, 1f, _letterbox);
            DrawRect(new Rect(0f, 0f, Screen.width, bar), Color.black);
            DrawRect(new Rect(0f, Screen.height - bar, Screen.width, bar), Color.black);
        }

        private void DrawTitle(float scale)
        {
            if (_titleTimer <= 0f || string.IsNullOrEmpty(_title))
                return;

            float elapsed = _titleDuration - _titleTimer;
            float alpha = Mathf.Clamp01(elapsed / 0.8f) * Mathf.Clamp01(_titleTimer / 0.8f);
            float spread = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(elapsed / _titleDuration));

            var previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            float y = Screen.height * 0.36f;
            var titleRect = new Rect(0f, y, Screen.width, 120f * scale);
            GUI.Label(Offset(titleRect, 4f * scale), Spaced(_title, spread), Shadowed(_titleStyle));
            GUI.Label(titleRect, Spaced(_title, spread), _titleStyle);

            if (!string.IsNullOrEmpty(_subtitle))
            {
                var subRect = new Rect(0f, y + 120f * scale, Screen.width, 50f * scale);
                GUI.Label(Offset(subRect, 2f * scale), _subtitle, Shadowed(_subtitleStyle));
                GUI.Label(subRect, _subtitle, _subtitleStyle);
            }

            GUI.color = previous;
        }

        private void DrawHint(float scale)
        {
            if (_hintAlpha <= 0.001f || string.IsNullOrEmpty(_hint) || DialogueActive)
                return;

            var previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _hintAlpha);

            Vector2 size = _hintStyle.CalcSize(new GUIContent(_hint));
            float width = Mathf.Min(Screen.width * 0.8f, size.x + 60f * scale);
            float height = size.y + 26f * scale;
            var rect = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.8f - height, width, height);
            DrawPanel(rect, scale);
            GUI.Label(rect, _hint, _hintStyle);

            GUI.color = previous;
        }

        private void DrawPrompt(float scale)
        {
            if (Time.frameCount - _promptFrame > 1 || string.IsNullOrEmpty(_prompt) || DialogueActive)
                return;

            string text = "[E]  " + _prompt;
            Vector2 size = _promptStyle.CalcSize(new GUIContent(text));
            float width = size.x + 40f * scale;
            float height = size.y + 18f * scale;
            var rect = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.64f, width, height);
            DrawPanel(rect, scale);
            GUI.Label(rect, text, _promptStyle);
        }

        private void DrawDialogue(float scale)
        {
            if (_lines == null)
                return;

            float margin = 80f * scale;
            float height = 200f * scale;
            var rect = new Rect(margin, Screen.height - height - Screen.height * 0.12f, Screen.width - margin * 2f, height);
            DrawPanel(rect, scale);

            var speakerRect = new Rect(rect.x + 30f * scale, rect.y + 16f * scale, rect.width - 60f * scale, 40f * scale);
            GUI.Label(speakerRect, _speaker, _speakerStyle);

            string line = _lines[_lineIndex];
            int visible = Mathf.Clamp(Mathf.FloorToInt(_visibleChars), 0, line.Length);
            var textRect = new Rect(rect.x + 30f * scale, rect.y + 62f * scale, rect.width - 60f * scale, rect.height - 80f * scale);
            GUI.Label(textRect, line.Substring(0, visible), _textStyle);

            if (visible >= line.Length && Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f)
            {
                var nextRect = new Rect(rect.xMax - 220f * scale, rect.yMax - 40f * scale, 200f * scale, 30f * scale);
                GUI.Label(nextRect, "▼  E / ЛКМ", _smallStyle);
            }
        }

        private void DrawPanel(Rect rect, float scale)
        {
            var previous = GUI.color;
            float alpha = previous.a;
            DrawRect(rect, new Color(panelColor.r, panelColor.g, panelColor.b, panelColor.a * alpha));

            float border = Mathf.Max(1f, 2f * scale);
            var edge = new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f * alpha);
            DrawRect(new Rect(rect.x, rect.y, rect.width, border), edge);
            DrawRect(new Rect(rect.x, rect.yMax - border, rect.width, border), edge);
            DrawRect(new Rect(rect.x, rect.y, border, rect.height), edge);
            DrawRect(new Rect(rect.xMax - border, rect.y, border, rect.height), edge);
            GUI.color = previous;
        }

        private static void DrawRect(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private static Rect Offset(Rect rect, float amount) =>
            new(rect.x + amount, rect.y + amount, rect.width, rect.height);

        private static string Spaced(string text, float spread)
        {
            int spaces = Mathf.RoundToInt(spread * 2f);
            string gap = new(' ', Mathf.Max(0, spaces));
            return string.Join(gap, text.ToCharArray());
        }

        private static GUIStyle Shadowed(GUIStyle style)
        {
            var shadow = new GUIStyle(style);
            shadow.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
            return shadow;
        }

        private void EnsureStyles(float scale)
        {
            if (Mathf.Approximately(_styleScale, scale) && _hintStyle != null)
                return;
            _styleScale = scale;

            GUIStyle Make(int size, FontStyle fontStyle, TextAnchor anchor, Color color)
            {
                var style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.RoundToInt(size * scale),
                    fontStyle = fontStyle,
                    alignment = anchor,
                    wordWrap = true,
                    richText = true
                };
                style.normal.textColor = color;
                return style;
            }

            _hintStyle = Make(26, FontStyle.Normal, TextAnchor.MiddleCenter, Color.white);
            _hintStyle.wordWrap = false;
            _promptStyle = Make(24, FontStyle.Bold, TextAnchor.MiddleCenter, accentColor);
            _promptStyle.wordWrap = false;
            _titleStyle = Make(88, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            _titleStyle.wordWrap = false;
            _subtitleStyle = Make(30, FontStyle.Italic, TextAnchor.MiddleCenter, new Color(0.9f, 0.92f, 1f));
            _speakerStyle = Make(28, FontStyle.Bold, TextAnchor.UpperLeft, accentColor);
            _textStyle = Make(28, FontStyle.Normal, TextAnchor.UpperLeft, Color.white);
            _smallStyle = Make(20, FontStyle.Normal, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.8f));
        }
    }
}
