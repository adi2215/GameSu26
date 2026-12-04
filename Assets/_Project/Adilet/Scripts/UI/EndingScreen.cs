using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Adilet
{
    /// <summary>
    /// Финальный экран (IMGUI «под эффекты», в стиле главного меню) поверх общего плана Башни:
    /// «КОНЕЦ», подзаголовок, итоги забега — сколько душ собрано (SoulBank.TotalCollected), сколько времени заняла игра
    /// (RunStats.PlayTime), сколько даров взято — и пункты ГЛАВНОЕ МЕНЮ / ВЫЙТИ ИЗ ИГРЫ.
    /// Управление: мышь, W/S или стрелки, Enter / Space / E; геймпад — крестовина и South.
    /// «Главное меню» — новый забег: души, дары и время обнуляются, грузится этаж 1 (там пролог и меню).
    /// Показывает Floor03Finale в конце финальной катсцены: Show().
    /// </summary>
    public class EndingScreen : MonoBehaviour
    {
        private sealed class Item
        {
            public string Label;
            public Action OnSubmit;
            public float Hover;
            public Rect Rect;
        }

        [SerializeField] private string title = "КОНЕЦ";
        [SerializeField] private string tagline = "Вела поднялась на вершину Башни";
        [SerializeField] private string thanks = "Спасибо за игру";
        [SerializeField] private string menuScene = "Adilet_Floor01";
        [SerializeField] private Color glowColor = new(1f, 0.86f, 0.5f);
        [SerializeField] private float appearTime = 2f;

        public static bool IsOpen { get; private set; }

        private bool _shown;
        private float _showTime;
        private int _focus;
        private bool _mouseMoved;
        private Vector2 _lastMouse;
        private bool _leaving;
        private int _souls, _gifts;
        private float _time;
        private Item[] _items;

        private Font _font;
        private GUIStyle _titleStyle, _taglineStyle, _itemStyle, _statStyle, _statValueStyle, _glowStyle, _footerStyle, _outlineStyle;
        private float _styleScale = -1f;
        private Texture2D _shade, _glowBar;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => IsOpen = false;

        private void Awake()
        {
            _items = new[]
            {
                new Item { Label = "ГЛАВНОЕ МЕНЮ", OnSubmit = ToMenu },
                new Item { Label = "ВЫЙТИ ИЗ ИГРЫ", OnSubmit = Quit },
            };
            _font = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Cambria", "Palatino Linotype", "Times New Roman", "Arial" }, 48);
            _shade = CreateShade();
            _glowBar = CreateGlowBar();
        }

        private void OnDestroy()
        {
            if (_shown)
                IsOpen = false;
            if (_shade != null) Destroy(_shade);
            if (_glowBar != null) Destroy(_glowBar);
        }

        /// <summary>Показать итоги (время забега останавливается).</summary>
        public void Show()
        {
            if (_shown)
                return;
            RunStats.Stop();
            _shown = true;
            IsOpen = true;
            _showTime = Time.unscaledTime;
            _focus = 0;
            _souls = SoulBank.TotalCollected;
            _gifts = RunUpgrades.Taken.Count;
            _time = RunStats.PlayTime;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            ScreenFx.Pulse(split: 6f, chromatic: 0.6f, duration: 0.8f);
        }

        private float Appear => _shown ? Mathf.Clamp01((Time.unscaledTime - _showTime) / appearTime) : 0f;

        // =====================================================================
        // Ввод
        // =====================================================================

        private void Update()
        {
            if (!_shown || _leaving)
                return;

            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < _items.Length; i++)
                _items[i].Hover = Mathf.MoveTowards(_items[i].Hover, i == _focus ? 1f : 0f, dt * 6f);
            if (Appear < 0.7f)
                return;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 position = mouse.position.ReadValue();
                if ((position - _lastMouse).sqrMagnitude > 4f)
                    _mouseMoved = true;
                _lastMouse = position;
                var gui = new Vector2(position.x, Screen.height - position.y);
                int hovered = -1;
                for (int i = 0; i < _items.Length; i++)
                    if (_items[i].Rect.Contains(gui))
                        hovered = i;
                if (_mouseMoved && hovered >= 0)
                    _focus = hovered;
                if (mouse.leftButton.wasPressedThisFrame && hovered >= 0)
                {
                    _items[hovered].OnSubmit?.Invoke();
                    return;
                }
            }

            var keyboard = Keyboard.current;
            var gamepad = Gamepad.current;
            bool up = (keyboard != null && (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame)) ||
                      (gamepad != null && gamepad.dpad.up.wasPressedThisFrame);
            bool down = (keyboard != null && (keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame)) ||
                        (gamepad != null && gamepad.dpad.down.wasPressedThisFrame);
            bool confirm = (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame ||
                                                 keyboard.eKey.wasPressedThisFrame)) ||
                           (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);
            if (up) _focus = (_focus - 1 + _items.Length) % _items.Length;
            if (down) _focus = (_focus + 1) % _items.Length;
            if (confirm)
                _items[_focus].OnSubmit?.Invoke();
        }

        /// <summary>Новый забег: итоги обнуляются, грузится этаж 1 (пролог и главное меню).</summary>
        private void ToMenu()
        {
            _leaving = true;
            SoulBank.Clear();
            RunUpgrades.Clear();
            RunStats.Reset();
            Time.timeScale = 1f;
            IsOpen = false;
            SceneManager.LoadScene(menuScene);
        }

        private static void Quit()
        {
            GameSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // =====================================================================
        // Отрисовка
        // =====================================================================

        private void OnGUI()
        {
            if (!_shown)
                return;
            GUI.depth = -30;
            bool fx = UiStylize.Begin();
            try
            {
                Draw();
            }
            finally
            {
                if (fx)
                    UiStylize.End((1f - Appear) * 0.5f);
            }
        }

        private void Draw()
        {
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);
            float appear = Mathf.SmoothStep(0f, 1f, Appear);
            if (appear <= 0.001f)
                return;
            float t = Time.unscaledTime;
            float breathe = 0.85f + 0.15f * Mathf.Sin(t * 2f);
            var previous = GUI.color;

            // Плотная тёмная панель слева (текст читается на любом небе), справа видно Башню вдали
            GUI.color = new Color(1f, 1f, 1f, appear);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width * 0.72f, Screen.height), _shade);
            GUI.color = previous;

            float left = Screen.width * 0.08f;
            float y = Screen.height * 0.16f;

            // «КОНЕЦ»
            string titleText = Spaced(title, 2);
            Vector2 titleSize = _titleStyle.CalcSize(new GUIContent(titleText));
            var titleRect = new Rect(left, y, titleSize.x + 20f, titleSize.y);
            GlowText(titleRect, titleText, _titleStyle, new Color(1f, 1f, 1f, appear), appear, breathe, 6f * scale);
            GlowBar(new Rect(left, titleRect.yMax + 4f * scale, titleSize.x * appear, 3f * scale), appear * breathe, scale);
            OutlinedLabel(new Rect(left, titleRect.yMax + 18f * scale, Screen.width * 0.55f, 40f * scale), tagline, _taglineStyle,
                new Color(1f, 0.96f, 0.88f, appear), scale);

            // Итоги
            y = titleRect.yMax + 90f * scale;
            float stats = Mathf.Clamp01(Appear * 2f - 0.4f);
            StatLine(left, ref y, scale, UpgradeIcons.Soul, "Душ собрано", _souls.ToString(), stats);
            StatLine(left, ref y, scale, UpgradeIcons.For(UpgradeStat.DashCooldown), "Время в игре", RunStats.Format(_time), stats);
            StatLine(left, ref y, scale, UpgradeIcons.For(UpgradeStat.ShotDamage), "Даров получено", _gifts.ToString(), stats);

            // Пункты
            y += 40f * scale;
            float items = Mathf.Clamp01(Appear * 2f - 1f);
            for (int i = 0; i < _items.Length; i++)
            {
                var item = _items[i];
                float h = item.Hover;
                float x = left + 22f * scale * h;
                string label = Spaced(item.Label, 1);
                Vector2 size = _itemStyle.CalcSize(new GUIContent(label));
                var rect = new Rect(x, y, size.x, size.y);
                item.Rect = new Rect(left - 30f * scale, y - 6f * scale, Mathf.Max(size.x + 60f * scale, 420f * scale), size.y + 22f * scale);
                if (h > 0.01f)
                    OutlinedLabel(new Rect(x - 30f * scale, y + size.y * 0.5f - 16f * scale, 28f * scale, 32f * scale), "◆", _statValueStyle,
                        new Color(glowColor.r, glowColor.g, glowColor.b, items * h), scale);
                var itemColor = Color.Lerp(new Color(0.86f, 0.88f, 0.95f), Color.white, h);
                itemColor.a = items;
                GlowText(rect, label, _itemStyle, itemColor, items, (0.3f + 0.7f * h) * breathe, 3f * scale);
                GlowBar(new Rect(x, rect.yMax + 2f * scale, size.x * (0.35f + 0.75f * h), 2f * scale), items * (0.35f + 0.65f * h) * breathe, scale);
                y += 74f * scale;
            }

            OutlinedLabel(new Rect(left, Screen.height - 64f * scale, Screen.width * 0.6f, 34f * scale), thanks, _footerStyle,
                new Color(1f, 0.95f, 0.85f, 0.9f * items), scale);
            GUI.color = previous;
        }

        private void StatLine(float left, ref float y, float scale, Texture2D icon, string label, string value, float alpha)
        {
            if (alpha > 0.001f)
            {
                var previous = GUI.color;
                float icon32 = 34f * scale;
                GUI.color = new Color(1f, 1f, 1f, alpha);
                if (icon != null)
                    GUI.DrawTexture(new Rect(left, y + 2f * scale, icon32, icon32), icon);
                GUI.color = previous;
                OutlinedLabel(new Rect(left + 50f * scale, y, 360f * scale, 44f * scale), label, _statStyle, new Color(1f, 1f, 1f, alpha), scale);
                OutlinedLabel(new Rect(left + 360f * scale, y - 3f * scale, 280f * scale, 48f * scale), value, _statValueStyle,
                    new Color(glowColor.r, glowColor.g, glowColor.b, alpha), scale);
            }
            y += 56f * scale;
        }

        private void GlowText(Rect rect, string text, GUIStyle style, Color main, float alpha, float glow, float radius)
        {
            _glowStyle.font = style.font;
            _glowStyle.fontSize = style.fontSize;
            _glowStyle.fontStyle = style.fontStyle;
            _glowStyle.normal.textColor = new Color(glowColor.r, glowColor.g, glowColor.b, 0.09f * glow * alpha);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                var offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                GUI.Label(new Rect(rect.x + offset.x, rect.y + offset.y, rect.width, rect.height), text, _glowStyle);
            }
            Outline(rect, text, style, main.a, Mathf.Max(1f, radius * 0.4f));
            style.normal.textColor = main;
            GUI.Label(rect, text, style);
        }

        /// <summary>Текст с тёмной обводкой — читается и на светлом небе.</summary>
        private void OutlinedLabel(Rect rect, string text, GUIStyle style, Color color, float scale)
        {
            if (color.a <= 0.001f)
                return;
            Outline(rect, text, style, color.a, Mathf.Max(1.5f, 2f * scale));
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }

        private void Outline(Rect rect, string text, GUIStyle style, float alpha, float width)
        {
            _outlineStyle.font = style.font;
            _outlineStyle.fontSize = style.fontSize;
            _outlineStyle.fontStyle = style.fontStyle;
            _outlineStyle.alignment = style.alignment;
            _outlineStyle.normal.textColor = new Color(0.02f, 0.02f, 0.05f, 0.75f * alpha);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                var offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * width;
                GUI.Label(new Rect(rect.x + offset.x, rect.y + offset.y, rect.width, rect.height), text, _outlineStyle);
            }
            // Мягкая тень вниз-вправо
            _outlineStyle.normal.textColor = new Color(0f, 0f, 0f, 0.5f * alpha);
            GUI.Label(new Rect(rect.x + width * 1.5f, rect.y + width * 2f, rect.width, rect.height), text, _outlineStyle);
        }

        private void GlowBar(Rect line, float alpha, float scale)
        {
            if (line.width <= 1f || alpha <= 0f)
                return;
            var previous = GUI.color;
            float halo = 14f * scale;
            GUI.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0.55f * alpha);
            GUI.DrawTexture(new Rect(line.x - halo * 0.5f, line.center.y - halo * 0.5f, line.width + halo, halo), _glowBar);
            GUI.color = new Color(1f, 1f, 1f, 0.9f * alpha);
            GUI.DrawTexture(new Rect(line.x, line.center.y - line.height * 0.5f, line.width, line.height), _glowBar);
            GUI.color = previous;
        }

        private static string Spaced(string text, int spaces) =>
            string.IsNullOrEmpty(text) ? text : string.Join(new string(' ', spaces), text.ToCharArray());

        private void EnsureStyles(float scale)
        {
            if (Mathf.Approximately(_styleScale, scale) && _titleStyle != null)
                return;
            _styleScale = scale;

            GUIStyle Make(int size, FontStyle fontStyle, Font font)
            {
                var style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.RoundToInt(size * scale),
                    fontStyle = fontStyle,
                    alignment = TextAnchor.UpperLeft,
                    wordWrap = false,
                    font = font,
                };
                style.normal.textColor = Color.white;
                return style;
            }

            _titleStyle = Make(96, FontStyle.Normal, _font);
            _taglineStyle = Make(30, FontStyle.Italic, _font);
            _itemStyle = Make(36, FontStyle.Normal, _font);
            _statStyle = Make(30, FontStyle.Normal, _font);
            _statValueStyle = Make(34, FontStyle.Bold, _font);
            _glowStyle = Make(34, FontStyle.Normal, _font);
            _footerStyle = Make(22, FontStyle.Italic, _font);
            _outlineStyle = Make(30, FontStyle.Normal, _font);
        }

        private static Texture2D CreateShade()
        {
            const int width = 256;
            var texture = new Texture2D(width, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            for (int x = 0; x < width; x++)
            {
                float k = x / (width - 1f);
                // Плотно до ~45 % ширины экрана, дальше мягко исчезает
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, k));
                texture.SetPixel(x, 0, new Color(0.02f, 0.02f, 0.045f, Mathf.Lerp(0.88f, 0f, fade)));
            }
            texture.Apply();
            return texture;
        }

        private static Texture2D CreateGlowBar()
        {
            const int width = 128, height = 16;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            for (int y = 0; y < height; y++)
            {
                float v = Mathf.Abs(y / (height - 1f) * 2f - 1f);
                float vertical = Mathf.Exp(-v * v * 4f);
                for (int x = 0; x < width; x++)
                {
                    float u = x / (width - 1f);
                    float ends = Mathf.SmoothStep(0f, 0.15f, u) * Mathf.SmoothStep(0f, 0.15f, 1f - u);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, vertical * ends));
                }
            }
            texture.Apply();
            return texture;
        }
    }
}
