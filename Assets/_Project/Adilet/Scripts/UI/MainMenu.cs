using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Adilet
{
    /// <summary>
    /// Главное меню поверх общего плана Башни (IntroDirector держит камеру, пока меню открыто).
    /// Слева: название «DUNGEON TOWER», под ним пункты ИГРАТЬ / НАСТРОЙКИ / ВЫХОД — светящийся текст
    /// с мягко светящейся полоской снизу; наведённый пункт ярче, полоска длиннее.
    /// Настройки: музыка, общая громкость, полный экран (сохраняются, GameSettings).
    /// Управление: мышь, W/S или стрелки, Enter/Space/E, Esc — назад; геймпад — крестовина, South, East.
    /// «Играть» → меню гаснет, PlayPressed = true, пролог продолжается.
    /// Пауза: в игре Esc (геймпад — Start) — то же меню, но ПАУЗА / ПРОДОЛЖИТЬ / НАСТРОЙКИ / ВЫЙТИ ИЗ ИГРЫ поверх
    /// затемнённого мира; время стоит (Time.timeScale = 0), героиня не слушается. Esc — продолжить.
    /// Меню-пауза появляется в любой сцене само (если сборщик не поставил MainMenu — создаётся при загрузке сцены).
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        private enum Page { Hidden, Main, Settings, Leaving, Resuming }
        private enum ItemKind { Button, Slider, Toggle }

        private sealed class Item
        {
            public string Label;
            public ItemKind Kind;
            public Action OnSubmit;
            public Func<float> GetValue;
            public Action<float> SetValue;
            public float Hover;
            public Rect Rect, Track;
        }

        [SerializeField] private string gameTitle = "DUNGEON TOWER";
        [SerializeField] private string tagline = "Башня ждёт своего наследника";
        [SerializeField] private Color glowColor = new(0.55f, 0.85f, 1f);
        [SerializeField] private Color textColor = Color.white;
        [Tooltip("Пауза перед появлением (пока экран проявляется из белого).")]
        [SerializeField] private float appearDelay = 1.2f;
        [SerializeField] private float appearTime = 1.4f;
        [SerializeField] private string footer = "W / S — выбор   ·   Enter — подтвердить   ·   Esc — назад";

        [Header("Пауза (Esc в игре)")]
        [SerializeField] private string pauseTitle = "ПАУЗА";
        [SerializeField] private string pauseTagline = "Башня подождёт";
        [SerializeField] private string pauseFooter = "W / S — выбор   ·   Enter — подтвердить   ·   Esc — продолжить";
        [SerializeField, Range(0f, 1f)] private float pauseVeil = 0.5f;

        /// <summary>Открыто меню (главное или пауза).</summary>
        public static bool IsOpen { get; private set; }
        /// <summary>Игра на паузе (меню Esc).</summary>
        public static bool IsPaused { get; private set; }
        public bool PlayPressed { get; private set; }

        private Page _page = Page.Hidden;
        private float _openTime, _leaveTime;
        private int _focus;
        private bool _mouseMoved;
        private Vector2 _lastMouse;
        private Item _dragging;

        private List<Item> _mainItems, _settingsItems, _pauseItems;
        private InputAction _up, _down, _left, _right, _confirm, _back, _pause;

        // Пауза
        private bool _paused;
        private float _pauseRequest;
        private float _resumeScale = 1f;
        private TestPlayer _pausedPlayer;
        private bool _playerInputBefore;

        private Font _font;
        private GUIStyle _titleStyle, _taglineStyle, _itemStyle, _valueStyle, _footerStyle, _headerStyle, _glowStyle;
        private float _styleScale = -1f;
        private Texture2D _sideShade, _glowBar;

        private List<Item> Items => _page == Page.Settings ? _settingsItems : _paused ? _pauseItems : _mainItems;

        // =====================================================================
        // Меню-пауза есть в каждой сцене
        // =====================================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsOpen = false;
            IsPaused = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallPause()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureInstance();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureInstance();

        private static void EnsureInstance()
        {
            if (FindAnyObjectByType<MainMenu>(FindObjectsInactive.Include) == null)
                new GameObject("PauseMenu").AddComponent<MainMenu>();
        }

        /// <summary>Показать меню (вызывает IntroDirector).</summary>
        public void Open()
        {
            if (_paused)
                FinishResume();
            _page = Page.Main;
            _openTime = Time.unscaledTime;
            _focus = 0;
            PlayPressed = false;
            IsOpen = true;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private void Awake()
        {
            _mainItems = new List<Item>
            {
                new() { Label = "ИГРАТЬ", Kind = ItemKind.Button, OnSubmit = Play },
                new() { Label = "НАСТРОЙКИ", Kind = ItemKind.Button, OnSubmit = () => SwitchPage(Page.Settings) },
                new() { Label = "ВЫХОД", Kind = ItemKind.Button, OnSubmit = Quit },
            };
            _settingsItems = new List<Item>
            {
                new() { Label = "МУЗЫКА", Kind = ItemKind.Slider, GetValue = () => GameSettings.MusicVolume, SetValue = GameSettings.SetMusicVolume },
                new() { Label = "ГРОМКОСТЬ", Kind = ItemKind.Slider, GetValue = () => GameSettings.MasterVolume, SetValue = GameSettings.SetMasterVolume },
                new() { Label = "ПОЛНЫЙ ЭКРАН", Kind = ItemKind.Toggle, GetValue = () => GameSettings.Fullscreen ? 1f : 0f,
                        SetValue = v => GameSettings.SetFullscreen(v > 0.5f) },
                new() { Label = "НАЗАД", Kind = ItemKind.Button, OnSubmit = () => SwitchPage(Page.Main) },
            };
            _pauseItems = new List<Item>
            {
                new() { Label = "ПРОДОЛЖИТЬ", Kind = ItemKind.Button, OnSubmit = Resume },
                new() { Label = "НАСТРОЙКИ", Kind = ItemKind.Button, OnSubmit = () => SwitchPage(Page.Settings) },
                new() { Label = "ВЫЙТИ ИЗ ИГРЫ", Kind = ItemKind.Button, OnSubmit = Quit },
            };

            _up = TestInput.CreateButton("MenuUp", "<Keyboard>/w", "<Keyboard>/upArrow", "<Gamepad>/dpad/up", "<Gamepad>/leftStick/up");
            _down = TestInput.CreateButton("MenuDown", "<Keyboard>/s", "<Keyboard>/downArrow", "<Gamepad>/dpad/down", "<Gamepad>/leftStick/down");
            _left = TestInput.CreateButton("MenuLeft", "<Keyboard>/a", "<Keyboard>/leftArrow", "<Gamepad>/dpad/left");
            _right = TestInput.CreateButton("MenuRight", "<Keyboard>/d", "<Keyboard>/rightArrow", "<Gamepad>/dpad/right");
            _confirm = TestInput.CreateButton("MenuConfirm", "<Keyboard>/enter", "<Keyboard>/space", "<Keyboard>/e", "<Gamepad>/buttonSouth");
            _back = TestInput.CreateButton("MenuBack", "<Keyboard>/escape", "<Gamepad>/buttonEast");
            _pause = TestInput.CreateButton("Pause", "<Keyboard>/escape", "<Gamepad>/start");

            _font = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Cambria", "Palatino Linotype", "Times New Roman", "Arial" }, 48);
            _sideShade = CreateSideShade();
            _glowBar = CreateGlowBar();
        }

        private InputAction[] Actions() => new[] { _up, _down, _left, _right, _confirm, _back, _pause };

        private void OnEnable()
        {
            foreach (var a in Actions())
                a?.Enable();
        }

        private void OnDisable()
        {
            foreach (var a in Actions())
                a?.Disable();
            if (_paused)
                FinishResume();
            IsOpen = false;
        }

        private void OnDestroy()
        {
            foreach (var a in Actions())
                a?.Dispose();
            if (_sideShade != null) Destroy(_sideShade);
            if (_glowBar != null) Destroy(_glowBar);
        }

        // =====================================================================
        // Ввод
        // =====================================================================

        private float Appear => _paused
            ? Mathf.Clamp01((Time.unscaledTime - _openTime) / 0.25f)
            : Mathf.Clamp01((Time.unscaledTime - _openTime - appearDelay) / appearTime);

        /// <summary>Доля ухода меню (0 — открыто, 1 — ушло).</summary>
        private float LeaveProgress => _page switch
        {
            Page.Leaving => Mathf.Clamp01((Time.unscaledTime - _leaveTime) / 0.9f),
            Page.Resuming => Mathf.Clamp01((Time.unscaledTime - _leaveTime) / 0.2f),
            _ => 0f,
        };

        private void Update()
        {
            if (_page == Page.Hidden)
            {
                TryOpenPause();
                return;
            }

            float dt = Time.unscaledDeltaTime;
            var items = Items;
            for (int i = 0; i < items.Count; i++)
                items[i].Hover = Mathf.MoveTowards(items[i].Hover, i == _focus && _page != Page.Leaving ? 1f : 0f, dt * 6f);

            if (_page == Page.Leaving)
            {
                if (Time.unscaledTime - _leaveTime > 0.9f)
                {
                    _page = Page.Hidden;
                    IsOpen = false;
                    PlayPressed = true;
                }
                return;
            }

            if (_page == Page.Resuming)
            {
                if (Time.unscaledTime - _leaveTime > 0.2f)
                    FinishResume();
                return;
            }

            if (Appear < 0.6f)
                return;

            // Esc / Start на паузе — продолжить (в настройках Esc — назад)
            if (_paused && _page == Page.Main && _pause.WasPressedThisFrame())
            {
                Resume();
                return;
            }

            // Мышь
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 position = mouse.position.ReadValue();
                if ((position - _lastMouse).sqrMagnitude > 4f)
                    _mouseMoved = true;
                _lastMouse = position;
                var gui = new Vector2(position.x, Screen.height - position.y);

                int hovered = -1;
                for (int i = 0; i < items.Count; i++)
                    if (items[i].Rect.Contains(gui) || items[i].Track.Contains(gui))
                        hovered = i;
                if (_mouseMoved && hovered >= 0)
                    _focus = hovered;

                if (mouse.leftButton.wasPressedThisFrame && hovered >= 0)
                {
                    var item = items[hovered];
                    if (item.Kind == ItemKind.Slider)
                        _dragging = item;
                    else
                        Submit(item);
                }
                if (!mouse.leftButton.isPressed)
                    _dragging = null;
                if (_dragging != null && _dragging.Track.width > 0f)
                    _dragging.SetValue(Mathf.Clamp01((gui.x - _dragging.Track.x) / _dragging.Track.width));
            }

            // Клавиатура и геймпад
            if (_up.WasPressedThisFrame())
                _focus = (_focus - 1 + items.Count) % items.Count;
            if (_down.WasPressedThisFrame())
                _focus = (_focus + 1) % items.Count;

            var focused = items[Mathf.Clamp(_focus, 0, items.Count - 1)];
            if (focused.Kind == ItemKind.Slider)
            {
                if (_left.IsPressed()) focused.SetValue(focused.GetValue() - dt * 0.6f);
                if (_right.IsPressed()) focused.SetValue(focused.GetValue() + dt * 0.6f);
            }
            else if (focused.Kind == ItemKind.Toggle && (_left.WasPressedThisFrame() || _right.WasPressedThisFrame()))
            {
                Submit(focused);
            }

            if (_confirm.WasPressedThisFrame() && focused.Kind != ItemKind.Slider)
                Submit(focused);

            if (_back.WasPressedThisFrame() && _page == Page.Settings)
                SwitchPage(Page.Main);
        }

        private void Submit(Item item)
        {
            if (item.Kind == ItemKind.Toggle)
                item.SetValue(item.GetValue() > 0.5f ? 0f : 1f);
            else
                item.OnSubmit?.Invoke();
        }

        private void SwitchPage(Page page)
        {
            if (page != Page.Main && page != Page.Settings)
                return;
            if (_page == Page.Settings && page == Page.Main)
                GameSettings.Save();
            _page = page;
            _focus = 0;
            _dragging = null;
            foreach (var item in Items)
                item.Hover = 0f;
        }

        // =====================================================================
        // Пауза
        // =====================================================================

        private void TryOpenPause()
        {
            if (_pause == null)
                return;
            // Нажатие запоминаем ненадолго: во время хит-стопа или замедления пауза откроется сразу после
            if (_pause.WasPressedThisFrame())
                _pauseRequest = Time.unscaledTime + 0.3f;
            if (_pauseRequest <= 0f)
                return;
            if (Time.unscaledTime > _pauseRequest)
            {
                _pauseRequest = 0f;
                return;
            }

            var player = FindAnyObjectByType<TestPlayer>();
            if (!CanPause(player))
                return;
            _pauseRequest = 0f;
            OpenPause(player);
        }

        /// <summary>Пауза — только в обычной игре: не в катсцене, диалоге, карточках, замедлении и не после смерти.</summary>
        private static bool CanPause(TestPlayer player) =>
            !IsOpen && player != null && player.InputEnabled && !player.IsDead && !UpgradeCardsUI.IsOpen &&
            !GameHud.DialogueActive && !GameHud.LetterboxOn && Time.timeScale > 0.99f;

        private void OpenPause(TestPlayer player)
        {
            _paused = true;
            IsPaused = true;
            IsOpen = true;
            _pausedPlayer = player;
            _playerInputBefore = player.InputEnabled;
            player.InputEnabled = false;
            _resumeScale = Time.timeScale;
            Time.timeScale = 0f;

            _page = Page.Main;
            _openTime = Time.unscaledTime;
            _focus = 0;
            _dragging = null;
            _mouseMoved = false;
            foreach (var item in _pauseItems)
                item.Hover = 0f;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private void Resume()
        {
            if (!_paused || _page == Page.Resuming)
                return;
            GameSettings.Save();
            _page = Page.Resuming;
            _leaveTime = Time.unscaledTime;
            _dragging = null;
        }

        /// <summary>Вернуть время и управление (через 0,2 с после «Продолжить» — клик по меню не станет ударом).</summary>
        private void FinishResume()
        {
            if (!_paused)
                return;
            _paused = false;
            IsPaused = false;
            IsOpen = false;
            _page = Page.Hidden;
            Time.timeScale = _resumeScale > 0.001f ? _resumeScale : 1f;
            if (_pausedPlayer != null)
                _pausedPlayer.InputEnabled = _playerInputBefore;
            _pausedPlayer = null;
        }

        private void LateUpdate()
        {
            // Пока пауза, время стоит. Если кто-то сменил его (конец хит-стопа и т.п.) — запомним это для «Продолжить»
            if (_paused && _page != Page.Hidden && Time.timeScale != 0f)
            {
                _resumeScale = Time.timeScale;
                Time.timeScale = 0f;
            }
        }

        private void Play()
        {
            RunStats.Reset(); // время забега — с «Играть»
            _page = Page.Leaving;
            _leaveTime = Time.unscaledTime;
            ScreenFx.Pulse(radial: 0.15f, split: 6f, chromatic: 0.6f, white: 0.25f, duration: 0.8f);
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
            if (_page == Page.Hidden)
                return;

            GUI.depth = -20;
            // «Под эффекты» (UiStylize); при появлении и уходе меню — помехи
            bool fx = UiStylize.Begin();
            try
            {
                DrawMenu();
            }
            finally
            {
                if (fx)
                    UiStylize.End(Mathf.Max((1f - Appear) * 0.6f, LeaveProgress * 0.8f));
            }
        }

        private void DrawMenu()
        {
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);

            float appear = Appear;
            float leave = LeaveProgress;
            float alpha = appear * (1f - leave);
            if (alpha <= 0.001f)
                return;

            float t = Time.unscaledTime;
            float breathe = 0.85f + 0.15f * Mathf.Sin(t * 2f);
            var previous = GUI.color;

            // Пауза: весь мир притемнён (видно, что игра стоит)
            if (_paused)
                DrawRect(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.02f, 0.03f, 0.07f, pauseVeil * alpha));

            // Тёмная дымка слева — чтобы текст читался на светлом мире
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width * 0.62f, Screen.height), _sideShade);
            GUI.color = previous;

            float left = Screen.width * 0.08f - leave * 60f * scale;

            // Название
            float titleY = Screen.height * 0.18f;
            string title = Spaced(_paused ? pauseTitle : gameTitle, 1);
            Vector2 titleSize = _titleStyle.CalcSize(new GUIContent(title));
            var titleRect = new Rect(left, titleY, titleSize.x + 20f, titleSize.y);
            GlowText(titleRect, title, _titleStyle, new Color(textColor.r, textColor.g, textColor.b, alpha),
                alpha, 0.9f * breathe + leave * 2f, 5f * scale);

            float lineWidth = titleSize.x * Mathf.SmoothStep(0f, 1f, appear);
            GlowBar(new Rect(left, titleRect.yMax + 4f * scale, lineWidth, 3f * scale), alpha * breathe, scale);

            _taglineStyle.normal.textColor = new Color(0.85f, 0.9f, 1f, 0.85f * alpha);
            GUI.Label(new Rect(left, titleRect.yMax + 16f * scale, Screen.width * 0.5f, 34f * scale), _paused ? pauseTagline : tagline,
                _taglineStyle);

            // Пункты
            var items = Items;
            float y = Screen.height * 0.46f;
            if (_page == Page.Settings)
            {
                _headerStyle.normal.textColor = new Color(glowColor.r, glowColor.g, glowColor.b, 0.9f * alpha);
                GUI.Label(new Rect(left, y - 64f * scale, 400f * scale, 40f * scale), Spaced("НАСТРОЙКИ", 1), _headerStyle);
            }

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                float h = item.Hover;
                float itemAlpha = alpha * Mathf.Clamp01(appear * 3f - i * 0.4f);
                float x = left + 22f * scale * h;

                string label = Spaced(item.Label, 1);
                Vector2 size = _itemStyle.CalcSize(new GUIContent(label));
                var rect = new Rect(x, y, size.x, size.y);
                item.Rect = new Rect(left - 30f * scale, y - 6f * scale, Mathf.Max(size.x + 60f * scale, 420f * scale), size.y + 22f * scale);
                item.Track = new Rect();

                // Ромбик у выбранного пункта
                if (h > 0.01f)
                {
                    _valueStyle.normal.textColor = new Color(glowColor.r, glowColor.g, glowColor.b, itemAlpha * h);
                    GUI.Label(new Rect(x - 30f * scale, y + size.y * 0.5f - 14f * scale, 24f * scale, 28f * scale), "◆", _valueStyle);
                }

                GlowText(rect, label, _itemStyle, new Color(textColor.r, textColor.g, textColor.b, itemAlpha * (0.65f + 0.35f * h)),
                    itemAlpha, (0.3f + 0.7f * h) * breathe, 3f * scale);

                // Светящаяся полоска снизу
                float barWidth = size.x * (0.35f + 0.75f * h);
                GlowBar(new Rect(x, rect.yMax + 2f * scale, barWidth, 2f * scale), itemAlpha * (0.35f + 0.65f * h) * breathe, scale);

                // Значение настройки
                if (item.Kind == ItemKind.Slider)
                {
                    float value = item.GetValue();
                    var track = new Rect(left + 360f * scale, y + size.y * 0.5f - 2f * scale, 260f * scale, 4f * scale);
                    item.Track = new Rect(track.x - 8f * scale, track.y - 16f * scale, track.width + 16f * scale, 36f * scale);
                    DrawRect(track, new Color(1f, 1f, 1f, 0.18f * itemAlpha));
                    GlowBar(new Rect(track.x, track.y, track.width * value, track.height), itemAlpha * (0.6f + 0.4f * h), scale);
                    _valueStyle.normal.textColor = new Color(1f, 1f, 1f, itemAlpha * 0.9f);
                    GUI.Label(new Rect(track.xMax + 16f * scale, y, 80f * scale, size.y), $"{Mathf.RoundToInt(value * 100f)}%", _valueStyle);
                }
                else if (item.Kind == ItemKind.Toggle)
                {
                    bool on = item.GetValue() > 0.5f;
                    _valueStyle.normal.textColor = on
                        ? new Color(glowColor.r, glowColor.g, glowColor.b, itemAlpha)
                        : new Color(1f, 1f, 1f, itemAlpha * 0.6f);
                    GUI.Label(new Rect(left + 360f * scale, y, 160f * scale, size.y), on ? "ВКЛ" : "ВЫКЛ", _valueStyle);
                }

                y += 78f * scale;
            }

            _footerStyle.normal.textColor = new Color(1f, 1f, 1f, 0.55f * alpha);
            GUI.Label(new Rect(left, Screen.height - 60f * scale, Screen.width * 0.6f, 30f * scale), _paused ? pauseFooter : footer,
                _footerStyle);
            GUI.color = previous;
        }

        /// <summary>Текст с мягким свечением: несколько полупрозрачных копий вокруг, сверху — сам текст.</summary>
        private void GlowText(Rect rect, string text, GUIStyle style, Color main, float alpha, float glow, float radius)
        {
            var glowStyle = _glowStyle;
            glowStyle.font = style.font;
            glowStyle.fontSize = style.fontSize;
            glowStyle.fontStyle = style.fontStyle;
            glowStyle.normal.textColor = new Color(glowColor.r, glowColor.g, glowColor.b, 0.09f * glow * alpha);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                var offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                GUI.Label(new Rect(rect.x + offset.x, rect.y + offset.y, rect.width, rect.height), text, glowStyle);
            }
            glowStyle.normal.textColor = new Color(glowColor.r, glowColor.g, glowColor.b, 0.18f * glow * alpha);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f + 0.3f;
                var offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius * 0.45f;
                GUI.Label(new Rect(rect.x + offset.x, rect.y + offset.y, rect.width, rect.height), text, glowStyle);
            }

            style.normal.textColor = main;
            GUI.Label(rect, text, style);
        }

        /// <summary>Полоска со свечением: яркая середина и мягкий ореол, концы тают.</summary>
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

        private static void DrawRect(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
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

            _titleStyle = Make(78, FontStyle.Normal, _font);
            _taglineStyle = Make(22, FontStyle.Italic, _font);
            _itemStyle = Make(36, FontStyle.Normal, _font);
            _headerStyle = Make(22, FontStyle.Normal, _font);
            _valueStyle = Make(22, FontStyle.Normal, _font);
            _footerStyle = Make(16, FontStyle.Normal, null);
            _glowStyle = Make(36, FontStyle.Normal, _font);
        }

        private static Texture2D CreateSideShade()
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
                float a = Mathf.Lerp(0.62f, 0f, Mathf.SmoothStep(0f, 1f, k));
                texture.SetPixel(x, 0, new Color(0.03f, 0.04f, 0.08f, a));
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
