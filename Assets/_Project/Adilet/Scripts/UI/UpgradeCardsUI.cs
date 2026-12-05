using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Выбор прокачки «одна из трёх карточек» (IMGUI, как GameHud — временно).
    ///   UpgradeCardsUI.Show(карточки, onPicked) — показать; игрок выбирает мышью, 1/2/3,
    ///   A/D или стрелками + Enter/Space/E, геймпад: крестовина + South.
    /// Карточки «раздаются» снизу и переворачиваются; выбранная вспыхивает, остальные падают.
    /// Пока карточек нет на экране — внизу слева маленькая панель: ОЗ героя и взятые дары.
    /// </summary>
    public class UpgradeCardsUI : MonoBehaviour
    {
        [SerializeField] private float inputDelay = 0.9f;
        [SerializeField] private float dealInterval = 0.14f;
        [Tooltip("Старая панель слева внизу (ОЗ и список даров). Теперь это показывает GameplayHud — выключено.")]
        [SerializeField] private bool showLegacyGiftsPanel = false;

        private static UpgradeCardsUI _instance;

        private PlayerUpgrade[] _options;
        private Action<PlayerUpgrade> _onPicked;
        private string _header, _subheader;
        private float _openTime;
        private int _focus = -1;
        private int _picked = -1;
        private float _pickTime;
        private float[] _hover = new float[3];
        private bool _mouseMoved;
        private Vector2 _lastMouse;

        private InputAction _left, _right, _confirm, _one, _two, _three;
        private GUIStyle _headerStyle, _subStyle, _rarityStyle, _valueStyle, _titleStyle, _descStyle, _keyStyle, _smallStyle;
        private float _styleScale = -1f;
        private Texture2D _diamond;
        private TestPlayer _player;

        public static bool IsOpen => _instance != null && _instance._options != null;

        /// <summary>Показать карточки. onPicked вызывается после анимации выбора.</summary>
        public static void Show(PlayerUpgrade[] options, Action<PlayerUpgrade> onPicked,
            string header = "ДАР СТРАЖА", string subheader = "Выбери одну силу")
        {
            if (options == null || options.Length == 0)
            {
                onPicked?.Invoke(null);
                return;
            }

            if (_instance == null)
                new GameObject("UpgradeCardsUI").AddComponent<UpgradeCardsUI>();

            if (options.Length > 3)
            {
                var trimmed = new PlayerUpgrade[3];
                Array.Copy(options, trimmed, 3);
                options = trimmed;
            }

            var ui = _instance;
            ui._options = options;
            ui._onPicked = onPicked;
            ui._header = header;
            ui._subheader = subheader;
            ui._openTime = Time.unscaledTime;
            ui._focus = -1;
            ui._picked = -1;
            ui._hover = new float[ui._options.Length];
            ui._mouseMoved = false;
            if (Mouse.current != null)
                ui._lastMouse = Mouse.current.position.ReadValue();
        }

        private void Awake()
        {
            _instance = this;
            _left = TestInput.CreateButton("CardLeft", "<Keyboard>/a", "<Keyboard>/leftArrow",
                "<Gamepad>/dpad/left", "<Gamepad>/leftStick/left");
            _right = TestInput.CreateButton("CardRight", "<Keyboard>/d", "<Keyboard>/rightArrow",
                "<Gamepad>/dpad/right", "<Gamepad>/leftStick/right");
            _confirm = TestInput.CreateButton("CardConfirm", "<Keyboard>/enter", "<Keyboard>/space",
                "<Keyboard>/e", "<Gamepad>/buttonSouth");
            _one = TestInput.CreateButton("Card1", "<Keyboard>/1", "<Keyboard>/numpad1");
            _two = TestInput.CreateButton("Card2", "<Keyboard>/2", "<Keyboard>/numpad2");
            _three = TestInput.CreateButton("Card3", "<Keyboard>/3", "<Keyboard>/numpad3");
            _diamond = CreateDiamond(40);
        }

        private InputAction[] Actions() => new[] { _left, _right, _confirm, _one, _two, _three };

        private void OnEnable()
        {
            foreach (var a in Actions())
                a?.Enable();
        }

        private void OnDisable()
        {
            foreach (var a in Actions())
                a?.Disable();
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            foreach (var a in Actions())
                a?.Dispose();
            if (_diamond != null)
                Destroy(_diamond);
        }

        // =====================================================================
        // Ввод
        // =====================================================================

        private void Update()
        {
            if (_options == null)
                return;

            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;

            for (int i = 0; i < _options.Length; i++)
                _hover[i] = Mathf.MoveTowards(_hover[i], i == _focus && _picked < 0 ? 1f : 0f, dt * 7f);

            // Выбрано — ждём конец анимации
            if (_picked >= 0)
            {
                if (now - _pickTime >= 1.05f)
                {
                    var chosen = _options[_picked];
                    var callback = _onPicked;
                    _options = null;
                    _onPicked = null;
                    callback?.Invoke(chosen);
                }
                return;
            }

            if (now - _openTime < inputDelay + dealInterval * (_options.Length - 1))
                return;

            // Мышь: наведение и клик
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 position = mouse.position.ReadValue();
                if ((position - _lastMouse).sqrMagnitude > 4f)
                    _mouseMoved = true;
                _lastMouse = position;

                var gui = new Vector2(position.x, Screen.height - position.y);
                int hovered = -1;
                for (int i = 0; i < _options.Length; i++)
                    if (CardRect(i).Contains(gui))
                        hovered = i;

                if (_mouseMoved && hovered >= 0)
                    _focus = hovered;
                if (mouse.leftButton.wasPressedThisFrame && hovered >= 0)
                {
                    Pick(hovered);
                    return;
                }
            }

            // Клавиатура и геймпад
            if (_one.WasPressedThisFrame()) { Pick(0); return; }
            if (_two.WasPressedThisFrame() && _options.Length > 1) { Pick(1); return; }
            if (_three.WasPressedThisFrame() && _options.Length > 2) { Pick(2); return; }

            if (_left.WasPressedThisFrame())
                _focus = _focus < 0 ? 0 : Mathf.Max(0, _focus - 1);
            if (_right.WasPressedThisFrame())
                _focus = _focus < 0 ? _options.Length - 1 : Mathf.Min(_options.Length - 1, _focus + 1);
            if (_confirm.WasPressedThisFrame())
            {
                if (_focus >= 0)
                    Pick(_focus);
                else
                    _focus = _options.Length / 2;
            }
        }

        private void Pick(int index)
        {
            if (index < 0 || index >= _options.Length)
                return;

            _picked = index;
            _focus = index;
            _pickTime = Time.unscaledTime;
            ScreenFx.Pulse(radial: 0.12f, split: 6f, chromatic: 0.6f, white: 0.25f, duration: 0.6f);
            TopDownCamera.Shake(0.25f);
        }

        // =====================================================================
        // Отрисовка
        // =====================================================================

        private Rect CardRect(int index)
        {
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            float width = 300f * scale;
            float height = 440f * scale;
            float gap = 46f * scale;
            int count = _options != null ? _options.Length : 3;
            float total = count * width + (count - 1) * gap;
            float x = (Screen.width - total) * 0.5f + index * (width + gap);
            float y = Screen.height * 0.5f - height * 0.42f;
            return new Rect(x, y, width, height);
        }

        private void OnGUI()
        {
            GUI.depth = -10; // поверх GameHud
            bool cards = _options != null;
            bool gifts = !cards && showLegacyGiftsPanel && RunUpgrades.Taken.Count > 0;
            if (!cards && !gifts)
                return;

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);

            bool fx = UiStylize.Begin();
            try
            {
                if (cards)
                    DrawCards(scale);
                else
                    DrawGiftsPanel(scale);
            }
            finally
            {
                if (fx)
                    UiStylize.End(cards ? CardsGlitch() : 0f);
            }
        }

        /// <summary>Помехи при появлении карточек и в момент выбора.</summary>
        private float CardsGlitch()
        {
            float opened = Time.unscaledTime - _openTime;
            float glitch = opened < 0.35f ? (1f - opened / 0.35f) * 0.8f : 0f;
            if (_picked >= 0)
            {
                float picked = Time.unscaledTime - _pickTime;
                if (picked < 0.25f)
                    glitch = Mathf.Max(glitch, 0.6f);
            }
            return glitch;
        }

        private void DrawCards(float scale)
        {
            float t = Time.unscaledTime - _openTime;
            float pickT = _picked >= 0 ? Time.unscaledTime - _pickTime : 0f;
            float fadeIn = Mathf.Clamp01(t / 0.4f);
            float fadeOut = _picked >= 0 ? 1f - Mathf.Clamp01((pickT - 0.6f) / 0.45f) : 1f;
            float alpha = fadeIn * fadeOut;

            // Затемнение
            DrawRect(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.01f, 0.01f, 0.03f, 0.6f * alpha));

            // Заголовок
            var previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            float spread = Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(t / 1.2f));
            var headerRect = new Rect(0f, Screen.height * 0.1f, Screen.width, 90f * scale);
            TrackedText.Spaced(Offset(headerRect, 3f * scale), _header, Shadow(_headerStyle), spread);
            TrackedText.Spaced(headerRect, _header, _headerStyle, spread);
            var subRect = new Rect(0f, headerRect.yMax, Screen.width, 40f * scale);
            string sub = _picked >= 0 ? "Дар принят" : _subheader + "   ·   1 / 2 / 3   ·   мышь";
            GUI.Label(subRect, sub, _subStyle);
            GUI.color = previous;

            for (int i = 0; i < _options.Length; i++)
                DrawCard(i, t, pickT, scale, fadeOut);
        }

        private void DrawCard(int index, float t, float pickT, float scale, float fadeOut)
        {
            var upgrade = _options[index];
            Rect baseRect = CardRect(index);
            Color rarity = upgrade.RarityColor;

            // Раздача снизу и переворот
            float local = t - 0.2f - index * dealInterval;
            float deal = Mathf.Clamp01(local / 0.45f);
            float dealEased = 1f - Mathf.Pow(1f - deal, 3f);
            float flip = Mathf.Clamp01((local - 0.35f) / 0.35f);
            float widthScale = Mathf.Abs(Mathf.Cos(flip * Mathf.PI));
            bool face = flip >= 0.5f;

            float hover = _hover[index];
            float lift = -18f * scale * hover;
            float grow = 1f + 0.04f * hover;
            float alpha = dealEased;
            float flash = 0f;

            if (_picked >= 0)
            {
                if (index == _picked)
                {
                    float k = Mathf.Clamp01(pickT / 0.35f);
                    grow = Mathf.Lerp(1.04f, 1.12f, k);
                    lift = -26f * scale;
                    flash = 1f - Mathf.Clamp01(pickT / 0.5f);
                    alpha *= fadeOut;
                }
                else
                {
                    float k = Mathf.Clamp01(pickT / 0.5f);
                    lift = 220f * scale * k * k;
                    alpha *= 1f - k;
                }
            }

            if (alpha <= 0.001f)
                return;

            float width = baseRect.width * grow * Mathf.Max(0.02f, widthScale);
            float height = baseRect.height * grow;
            var rect = new Rect(baseRect.center.x - width * 0.5f,
                baseRect.center.y - height * 0.5f + (1f - dealEased) * 320f * scale + lift, width, height);

            // Свечение вокруг выбранной/наведённой
            float glow = Mathf.Max(hover, _picked == index ? 1f : 0f);
            if (glow > 0.01f && face)
            {
                float g = 10f * scale;
                DrawRect(new Rect(rect.x - g, rect.y - g, rect.width + g * 2f, rect.height + g * 2f),
                    new Color(rarity.r, rarity.g, rarity.b, 0.22f * glow * alpha));
            }

            DrawRect(rect, new Color(0.05f, 0.05f, 0.08f, 0.95f * alpha));
            DrawBorder(rect, Mathf.Max(2f, 3f * scale), new Color(rarity.r, rarity.g, rarity.b, (face ? 0.75f + 0.25f * glow : 0.4f) * alpha));

            var previous = GUI.color;
            if (!face)
            {
                // Рубашка: тусклый ромб
                GUI.color = new Color(rarity.r, rarity.g, rarity.b, 0.35f * alpha);
                float d = Mathf.Min(rect.width, 110f * scale);
                GUI.DrawTexture(new Rect(rect.center.x - d * 0.5f, rect.center.y - d * 0.5f, d, d), _diamond);
                GUI.color = previous;
                return;
            }

            GUI.color = new Color(1f, 1f, 1f, alpha);
            float pad = 18f * scale;
            var inner = new Rect(rect.x + pad, rect.y + pad, rect.width - pad * 2f, rect.height - pad * 2f);

            _rarityStyle.normal.textColor = rarity;
            GUI.Label(new Rect(inner.x, inner.y, inner.width, 28f * scale), Spaced(upgrade.RarityName, 0.5f), _rarityStyle);

            // Эмблема: пиксельный ромб цвета редкости, в нём — пиксельная иконка улучшения (с тенью);
            // под ромбом — крупное значение
            float size = 132f * scale;
            var emblem = new Rect(inner.center.x - size * 0.5f, inner.y + 36f * scale, size, size);
            GUI.color = new Color(rarity.r, rarity.g, rarity.b, 0.95f * alpha);
            GUI.DrawTexture(emblem, _diamond);
            var icon = UpgradeIcons.For(upgrade.stat);
            float iconSize = 66f * scale * (1f + 0.08f * hover);
            var iconRect = new Rect(emblem.center.x - iconSize * 0.5f, emblem.center.y - iconSize * 0.5f, iconSize, iconSize);
            GUI.color = new Color(0f, 0f, 0f, 0.55f * alpha);
            GUI.DrawTexture(Offset(iconRect, 4f * scale), icon);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(iconRect, icon);

            var valueRect = new Rect(inner.x, emblem.yMax - 2f * scale, inner.width, 44f * scale);
            GUI.Label(Offset(valueRect, 3f * scale), upgrade.valueLabel, Shadow(_valueStyle));
            GUI.Label(valueRect, upgrade.valueLabel, _valueStyle);

            var titleRect = new Rect(inner.x, valueRect.yMax + 2f * scale, inner.width, 64f * scale);
            GUI.Label(titleRect, upgrade.title, _titleStyle);
            var descRect = new Rect(inner.x, titleRect.yMax, inner.width, inner.yMax - titleRect.yMax - 34f * scale);
            GUI.Label(descRect, upgrade.description, _descStyle);

            _keyStyle.normal.textColor = new Color(rarity.r, rarity.g, rarity.b, 0.9f);
            GUI.Label(new Rect(inner.x, inner.yMax - 28f * scale, inner.width, 28f * scale), $"[{index + 1}]", _keyStyle);

            if (flash > 0f)
                DrawRect(rect, new Color(1f, 1f, 1f, 0.85f * flash * alpha));

            GUI.color = previous;
        }

        private void DrawGiftsPanel(float scale)
        {
            if (_player == null)
                _player = FindAnyObjectByType<TestPlayer>();

            var taken = RunUpgrades.Taken;
            int shown = Mathf.Min(taken.Count, 6);
            float line = 24f * scale;
            float width = 300f * scale;
            float height = (shown + (taken.Count > shown ? 1 : 0)) * line + 74f * scale;
            var rect = new Rect(20f * scale, Screen.height - height - 20f * scale, width, height);
            DrawRect(rect, new Color(0.04f, 0.04f, 0.07f, 0.7f));
            DrawBorder(rect, Mathf.Max(1f, 2f * scale), new Color(0.85f, 0.9f, 1f, 0.4f));

            float y = rect.y + 10f * scale;
            if (_player != null && _player.Health != null)
            {
                var health = _player.Health;
                var bar = new Rect(rect.x + 12f * scale, y + 4f * scale, width - 24f * scale, 12f * scale);
                DrawRect(bar, new Color(0f, 0f, 0f, 0.6f));
                DrawRect(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(health.Normalized), bar.height), new Color(0.9f, 0.92f, 1f));
                GUI.Label(new Rect(bar.x, bar.yMax + 2f * scale, bar.width, line),
                    $"ОЗ  {Mathf.CeilToInt(health.Current)} / {Mathf.CeilToInt(health.Max)}", _smallStyle);
            }
            y += 50f * scale;

            for (int i = 0; i < shown; i++)
            {
                var upgrade = taken[taken.Count - 1 - i];
                _smallStyle.normal.textColor = upgrade.RarityColor;
                GUI.Label(new Rect(rect.x + 12f * scale, y, width - 24f * scale, line), "◆  " + upgrade.title, _smallStyle);
                y += line;
            }
            _smallStyle.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
            if (taken.Count > shown)
                GUI.Label(new Rect(rect.x + 12f * scale, y, width - 24f * scale, line), $"…и ещё {taken.Count - shown}", _smallStyle);
        }

        // =====================================================================
        // Помощники
        // =====================================================================

        private static void DrawRect(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private static void DrawBorder(Rect rect, float thickness, Color color)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        private static Rect Offset(Rect rect, float amount) => new(rect.x + amount, rect.y + amount, rect.width, rect.height);

        private static string Spaced(string text, float spread)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            int spaces = Mathf.RoundToInt(spread * 2f);
            return string.Join(new string(' ', Mathf.Max(0, spaces)), text.ToCharArray());
        }

        private static GUIStyle Shadow(GUIStyle style)
        {
            var shadow = new GUIStyle(style);
            shadow.normal.textColor = new Color(0f, 0f, 0f, 0.65f);
            return shadow;
        }

        private void EnsureStyles(float scale)
        {
            if (Mathf.Approximately(_styleScale, scale) && _headerStyle != null)
                return;
            _styleScale = scale;

            GUIStyle Make(int size, FontStyle fontStyle, TextAnchor anchor, Color color, bool wrap)
            {
                var style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.RoundToInt(size * scale),
                    fontStyle = fontStyle,
                    alignment = anchor,
                    wordWrap = wrap,
                    richText = true,
                };
                style.normal.textColor = color;
                return style;
            }

            _headerStyle = Make(64, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, false);
            _subStyle = Make(24, FontStyle.Italic, TextAnchor.MiddleCenter, new Color(0.85f, 0.88f, 0.96f), false);
            _rarityStyle = Make(16, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, false);
            _valueStyle = Make(40, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, false);
            _titleStyle = Make(28, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, true);
            _descStyle = Make(20, FontStyle.Normal, TextAnchor.UpperCenter, new Color(0.82f, 0.84f, 0.9f), true);
            _keyStyle = Make(18, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, false);
            _smallStyle = Make(18, FontStyle.Normal, TextAnchor.MiddleLeft, Color.white, false);
        }

        /// <summary>Пиксельный ромб с дизерингом (как PS1): плотнее к краям, сплошной контур.</summary>
        private static Texture2D CreateDiamond(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };

            int[] bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            float center = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = (Mathf.Abs(x - center) + Mathf.Abs(y - center)) / center;
                    byte a;
                    if (d > 1f)
                        a = 0;
                    else if (d > 0.84f || (d > 0.6f && d < 0.66f))
                        a = 255;
                    else
                    {
                        float density = Mathf.Lerp(0.12f, 0.7f, d);
                        float threshold = (bayer[(x & 3) + (y & 3) * 4] + 0.5f) / 16f;
                        a = density > threshold ? (byte)255 : (byte)0;
                    }
                    pixels[x + y * size] = new Color32(255, 255, 255, a);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
