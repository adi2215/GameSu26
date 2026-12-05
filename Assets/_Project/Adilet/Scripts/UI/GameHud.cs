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

        // Плашка босса (в духе Persona)
        private string _cardName, _cardSubtitle;
        private float _cardTimer, _cardDuration;
        private GUIStyle _cardNameStyle, _cardSubStyle;

        // Большая подсказка клавиши (обучение)
        private string _keyPrompt, _keyPromptTitle, _keyPromptText;
        private bool _keyPromptOn, _keyPromptCompact;
        private float _keyPromptAlpha, _keyPromptTime;
        private GUIStyle _keyCapStyle, _keyTitleStyle, _keyTextStyle, _keyCapSmallStyle, _keyTitleSmallStyle, _keyTextSmallStyle;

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

        /// <summary>
        /// Представление босса в духе Persona: красная наклонная полоса въезжает справа, крупное имя с обводкой,
        /// подзаголовок на белой плашке; потом всё уезжает влево.
        /// </summary>
        public static void ShowBossCard(string name, string subtitle, float duration = 3f)
        {
            if (_instance == null)
                return;
            _instance._cardName = name;
            _instance._cardSubtitle = subtitle;
            _instance._cardDuration = Mathf.Max(0.9f, duration);
            _instance._cardTimer = _instance._cardDuration;
        }

        /// <summary>
        /// Подсказка клавиши (обучение): клавиша пульсирует, от неё расходятся рамки. compact = false — большая, посреди
        /// экрана (как у Q); true — небольшая плашка сверху по центру (клавиша слева, заголовок и текст справа), не закрывает игру.
        /// </summary>
        public static void ShowKeyPrompt(string key, string title, string text, bool compact = false)
        {
            if (_instance == null)
                return;
            _instance._keyPromptCompact = compact;
            _instance._keyPrompt = key;
            _instance._keyPromptTitle = title;
            _instance._keyPromptText = text;
            _instance._keyPromptOn = true;
            _instance._keyPromptTime = 0f;
        }

        public static void HideKeyPrompt()
        {
            if (_instance != null)
                _instance._keyPromptOn = false;
        }

        /// <summary>Сейчас на экране большая подсказка клавиши (не показывать вторую поверх).</summary>
        public static bool KeyPromptOn => _instance != null && (_instance._keyPromptOn || _instance._keyPromptAlpha > 0.05f);

        /// <summary>Сейчас киношные полосы (катсцена или диалог) — игровой HUD прячется.</summary>
        public static bool LetterboxOn => _instance != null && _instance._letterbox > 0.02f;

        /// <summary>Высота нижней киношной полосы в пикселях сейчас (окно реплик поднимается над ней).</summary>
        public static float LetterboxBar => _instance == null || _instance._letterbox <= 0.001f
            ? 0f
            : Screen.height * 0.11f * Mathf.SmoothStep(0f, 1f, _instance._letterbox);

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
            if (_cardTimer > 0f)
                _cardTimer -= dt;
            _keyPromptTime += dt;
            _keyPromptAlpha = Mathf.MoveTowards(_keyPromptAlpha, _keyPromptOn ? 1f : 0f, dt * 5f);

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
                            _hintAlpha > 0.001f || Time.frameCount - _promptFrame <= 1 || _lines != null ||
                            _cardTimer > 0f || _keyPromptAlpha > 0.001f;
            if (!anything)
                return;

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);

            bool fx = UiStylize.Begin();
            try
            {
                DrawLetterbox();
                DrawTitle(scale);
                DrawBossCard(scale);
                DrawHint(scale);
                DrawPrompt(scale);
                DrawDialogue(scale);
                DrawKeyPrompt(scale);
            }
            finally
            {
                if (fx)
                    UiStylize.End(TitleGlitch());
            }
        }

        /// <summary>Помехи, когда появляется заголовок, плашка босса или подсказка клавиши.</summary>
        private float TitleGlitch()
        {
            float glitch = 0f;
            if (_titleTimer > 0f && !string.IsNullOrEmpty(_title))
            {
                float elapsed = _titleDuration - _titleTimer;
                glitch = elapsed < 0.5f ? (1f - elapsed / 0.5f) * 0.7f : 0f;
            }
            if (_cardTimer > 0f)
            {
                float elapsed = _cardDuration - _cardTimer;
                if (elapsed < 0.3f)
                    glitch = Mathf.Max(glitch, (1f - elapsed / 0.3f) * 0.9f);
                else if (_cardTimer < 0.3f)
                    glitch = Mathf.Max(glitch, 0.5f);
            }
            if (_keyPromptOn && _keyPromptTime < 0.3f)
                glitch = Mathf.Max(glitch, (1f - _keyPromptTime / 0.3f) * 0.8f);
            return glitch;
        }

        private void DrawBossCard(float scale)
        {
            if (_cardTimer <= 0f || string.IsNullOrEmpty(_cardName))
                return;

            float t = _cardDuration - _cardTimer;
            float enter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.28f));
            float exit = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (_cardDuration - 0.35f)) / 0.35f));
            float width = Screen.width, height = Screen.height;

            var previousMatrix = GUI.matrix;
            var pivot = new Vector2(width * 0.5f, height * 0.58f);
            GUIUtility.RotateAroundPivot(-7f, pivot);

            // Полосы въезжают справа (с разной скоростью — «слоями») и уезжают влево
            float slide = (1f - enter) * width * 1.2f - exit * width * 1.4f;
            float bandHeight = 150f * scale;
            float bandY = pivot.y - bandHeight * 0.5f;
            float left = -width * 0.4f;
            // Чёрная полоса в стиле игры, под ней — светлая «тень»
            DrawRect(new Rect(left + slide * 0.85f, bandY + 16f * scale, width * 1.8f, bandHeight + 12f * scale), new Color(0.9f, 0.93f, 1f, 0.9f));
            DrawRect(new Rect(left + slide, bandY, width * 1.8f, bandHeight), new Color(0.02f, 0.02f, 0.03f, 1f));
            DrawRect(new Rect(left + slide * 1.15f, bandY - 12f * scale, width * 1.8f, 4f * scale), Color.white);
            DrawRect(new Rect(left + slide * 1.3f, bandY + bandHeight + 36f * scale, width * 1.8f, 3f * scale), new Color(1f, 1f, 1f, 0.85f));

            // Имя «влетает» чуть позже полосы
            float nameIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.12f) / 0.25f));
            float nameX = width * 0.15f + (1f - nameIn) * 320f * scale - exit * width * 1.5f;
            var nameRect = new Rect(nameX, bandY - 20f * scale, width, bandHeight + 40f * scale);
            var shake = nameIn < 1f ? UnityEngine.Random.insideUnitCircle * 4f * scale : Vector2.zero;
            // Чёрное имя на чёрной полосе с белой обводкой — буквы как вырезанные контуры
            OutlinedLabel(new Rect(nameRect.x + shake.x, nameRect.y + shake.y, nameRect.width, nameRect.height),
                _cardName, _cardNameStyle, Color.black, Color.white, 4f * scale);

            // Подзаголовок: чёрным по белой плашке над полосой
            if (!string.IsNullOrEmpty(_cardSubtitle))
            {
                Vector2 size = _cardSubStyle.CalcSize(new GUIContent(_cardSubtitle));
                var box = new Rect(nameX + 14f * scale, bandY - size.y - 30f * scale, size.x + 36f * scale, size.y + 10f * scale);
                DrawRect(new Rect(box.x + 6f * scale, box.y + 6f * scale, box.width, box.height), Color.black);
                DrawRect(box, Color.white);
                _cardSubStyle.normal.textColor = Color.black;
                GUI.Label(new Rect(box.x + 18f * scale, box.y + 5f * scale, size.x + 4f, size.y), _cardSubtitle, _cardSubStyle);
            }

            GUI.matrix = previousMatrix;
        }

        private void DrawKeyPrompt(float scale)
        {
            if (_keyPromptAlpha <= 0.001f || string.IsNullOrEmpty(_keyPrompt))
                return;
            if (_keyPromptCompact)
            {
                DrawKeyPromptCompact(scale);
                return;
            }

            var previous = GUI.color;
            float alpha = Mathf.SmoothStep(0f, 1f, _keyPromptAlpha);
            float t = _keyPromptTime;

            // Затемнённая полоса для фокуса (выше нижней подсказки, чтобы текст под клавишей с ней не пересекался)
            float centerY = Screen.height * KeyPromptCenter;
            DrawRect(new Rect(0f, centerY - 160f * scale, Screen.width, 320f * scale), new Color(0f, 0f, 0f, 0.5f * alpha));
            DrawRect(new Rect(0f, centerY - 160f * scale, Screen.width, 3f * scale), new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f * alpha));
            DrawRect(new Rect(0f, centerY + 157f * scale, Screen.width, 3f * scale), new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f * alpha));

            // Заголовок
            _keyTitleStyle.normal.textColor = new Color(accentColor.r, accentColor.g, accentColor.b, alpha);
            GUI.Label(new Rect(0f, centerY - 150f * scale, Screen.width, 52f * scale), Spaced(_keyPromptTitle ?? "", 1f), _keyTitleStyle);

            // Клавиша: пульсирует, от неё расходятся рамки
            float pulse = 1f + 0.07f * Mathf.Sin(t * 9f);
            float cap = 140f * scale * pulse;
            // Длинная клавиша (TAB, SPACE) — шире, квадратная — как была
            float capWidth = _keyPrompt.Length > 1 ? cap * (0.55f + 0.5f * _keyPrompt.Length) : cap;
            var capRect = new Rect(Screen.width * 0.5f - capWidth * 0.5f, centerY - cap * 0.5f + 8f * scale, capWidth, cap);
            for (int i = 0; i < 3; i++)
            {
                float k = Mathf.Repeat(t * 0.9f + i / 3f, 1f);
                float growX = capWidth + cap * k * 1.4f, growY = cap * (1f + k * 1.4f);
                var ring = new Rect(capRect.center.x - growX * 0.5f, capRect.center.y - growY * 0.5f, growX, growY);
                DrawFrame(ring, Mathf.Max(1f, 3f * scale), new Color(accentColor.r, accentColor.g, accentColor.b, (1f - k) * 0.7f * alpha));
            }
            DrawRect(new Rect(capRect.x, capRect.y + 7f * scale, capRect.width, capRect.height), new Color(0f, 0f, 0f, 0.6f * alpha));
            DrawRect(capRect, new Color(0.92f, 0.95f, 1f, alpha));
            DrawFrame(capRect, Mathf.Max(2f, 4f * scale), new Color(accentColor.r * 0.6f, accentColor.g * 0.7f, accentColor.b, alpha));
            _keyCapStyle.normal.textColor = new Color(0.06f, 0.07f, 0.11f, alpha);
            GUI.Label(capRect, _keyPrompt, _keyCapStyle);

            // Текст под клавишей
            if (!string.IsNullOrEmpty(_keyPromptText))
            {
                _keyTextStyle.normal.textColor = new Color(1f, 1f, 1f, alpha * (0.75f + 0.25f * Mathf.Sin(t * 6f)));
                GUI.Label(new Rect(0f, capRect.yMax + 16f * scale, Screen.width, 48f * scale), _keyPromptText, _keyTextStyle);
            }

            GUI.color = previous;
        }

        /// <summary>Небольшая плашка сверху по центру: тёмная клавиша со светлой рамкой, справа — заголовок и текст.</summary>
        private void DrawKeyPromptCompact(float scale)
        {
            var previous = GUI.color;
            float alpha = Mathf.SmoothStep(0f, 1f, _keyPromptAlpha);
            float t = _keyPromptTime;
            float slide = (1f - alpha) * 24f * scale;

            float capHeight = 54f * scale;
            float capWidth = _keyPrompt.Length > 1 ? capHeight * (0.55f + 0.5f * _keyPrompt.Length) : capHeight;
            var textSize = _keyTextSmallStyle.CalcSize(new GUIContent(_keyPromptText ?? ""));
            var titleSize = _keyTitleSmallStyle.CalcSize(new GUIContent(Spaced(_keyPromptTitle ?? "", 0.5f)));
            float textWidth = Mathf.Max(textSize.x, titleSize.x);
            float panelWidth = 36f * scale + capWidth + 22f * scale + textWidth + 30f * scale;
            float panelHeight = 92f * scale;
            var panel = new Rect((Screen.width - panelWidth) * 0.5f, Screen.height * 0.13f - slide, panelWidth, panelHeight);

            DrawRect(panel, new Color(0.02f, 0.025f, 0.05f, 0.72f * alpha));
            DrawRect(new Rect(panel.x, panel.y, panel.width, Mathf.Max(1f, 2f * scale)), new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f * alpha));
            DrawRect(new Rect(panel.x, panel.yMax - Mathf.Max(1f, 2f * scale), panel.width, Mathf.Max(1f, 2f * scale)),
                new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f * alpha));

            float pulse = 1f + 0.05f * Mathf.Sin(t * 7f);
            var capRect = new Rect(panel.x + 30f * scale, panel.center.y - capHeight * 0.5f * pulse, capWidth * pulse, capHeight * pulse);
            for (int i = 0; i < 2; i++)
            {
                float k = Mathf.Repeat(t * 0.8f + i * 0.5f, 1f);
                float grow = 18f * scale * k;
                DrawFrame(new Rect(capRect.x - grow, capRect.y - grow, capRect.width + grow * 2f, capRect.height + grow * 2f), Mathf.Max(1f, 2f * scale),
                    new Color(accentColor.r, accentColor.g, accentColor.b, (1f - k) * 0.6f * alpha));
            }
            DrawRect(capRect, new Color(0.06f, 0.07f, 0.11f, 0.95f * alpha));
            DrawFrame(capRect, Mathf.Max(2f, 3f * scale), new Color(accentColor.r, accentColor.g, accentColor.b, alpha));
            GUI.color = Color.white;
            _keyCapSmallStyle.normal.textColor = new Color(1f, 1f, 1f, alpha);
            GUI.Label(capRect, Spaced(_keyPrompt, 0.5f), _keyCapSmallStyle);

            float textX = capRect.xMax + 22f * scale;
            _keyTitleSmallStyle.normal.textColor = new Color(accentColor.r, accentColor.g, accentColor.b, alpha);
            GUI.Label(new Rect(textX, panel.y + 12f * scale, textWidth + 10f * scale, 32f * scale), Spaced(_keyPromptTitle ?? "", 0.5f), _keyTitleSmallStyle);
            _keyTextSmallStyle.normal.textColor = new Color(1f, 1f, 1f, alpha * (0.8f + 0.2f * Mathf.Sin(t * 5f)));
            GUI.Label(new Rect(textX, panel.y + 44f * scale, textWidth + 10f * scale, 34f * scale), _keyPromptText ?? "", _keyTextSmallStyle);

            GUI.color = previous;
        }

        private static void DrawFrame(Rect rect, float width, Color color)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, width), color);
            DrawRect(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
            DrawRect(new Rect(rect.x, rect.y, width, rect.height), color);
            DrawRect(new Rect(rect.xMax - width, rect.y, width, rect.height), color);
        }

        /// <summary>Текст с обводкой (рисуется 8 раз со сдвигом, потом сам текст).</summary>
        private static void OutlinedLabel(Rect rect, string text, GUIStyle style, Color color, Color outline, float thickness)
        {
            var previous = style.normal.textColor;
            style.normal.textColor = outline;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 0.25f;
                var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * thickness;
                GUI.Label(new Rect(rect.x + offset.x, rect.y + offset.y, rect.width, rect.height), text, style);
            }
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
            style.normal.textColor = previous;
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
            // Разрядка плавная (по буквам), а не пробелами — иначе надпись прыгает при смене числа пробелов.
            TrackedText.Spaced(Offset(titleRect, 4f * scale), _title, Shadowed(_titleStyle), spread);
            TrackedText.Spaced(titleRect, _title, _titleStyle, spread);

            if (!string.IsNullOrEmpty(_subtitle))
            {
                var subRect = new Rect(0f, y + 120f * scale, Screen.width, 50f * scale);
                GUI.Label(Offset(subRect, 2f * scale), _subtitle, Shadowed(_subtitleStyle));
                GUI.Label(subRect, _subtitle, _subtitleStyle);
            }

            GUI.color = previous;
        }

        /// <summary>Центр полосы большой подсказки клавиши (доля высоты экрана) и её нижний край.</summary>
        private const float KeyPromptCenter = 0.57f;
        private static float KeyBandBottom(float scale) => Screen.height * KeyPromptCenter + 160f * scale;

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
            // Большая подсказка клавиши на экране и полоса задевает эту плашку — плашка на это время гаснет
            if (_keyPromptAlpha > 0.001f && !_keyPromptCompact && rect.y < KeyBandBottom(scale))
                GUI.color = new Color(1f, 1f, 1f, _hintAlpha * (1f - Mathf.SmoothStep(0f, 1f, _keyPromptAlpha)));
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

            _cardNameStyle = Make(118, FontStyle.BoldAndItalic, TextAnchor.MiddleLeft, Color.white);
            _cardNameStyle.wordWrap = false;
            _cardSubStyle = Make(30, FontStyle.BoldAndItalic, TextAnchor.MiddleLeft, Color.black);
            _cardSubStyle.wordWrap = false;
            _keyCapStyle = Make(84, FontStyle.Bold, TextAnchor.MiddleCenter, Color.black);
            _keyCapStyle.wordWrap = false;
            _keyTitleStyle = Make(42, FontStyle.Bold, TextAnchor.MiddleCenter, accentColor);
            _keyTitleStyle.wordWrap = false;
            _keyTextStyle = Make(34, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            _keyTextStyle.wordWrap = false;
            _keyCapSmallStyle = Make(26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            _keyCapSmallStyle.wordWrap = false;
            _keyTitleSmallStyle = Make(24, FontStyle.Bold, TextAnchor.MiddleLeft, accentColor);
            _keyTitleSmallStyle.wordWrap = false;
            _keyTextSmallStyle = Make(24, FontStyle.Normal, TextAnchor.MiddleLeft, Color.white);
            _keyTextSmallStyle.wordWrap = false;
        }
    }
}
