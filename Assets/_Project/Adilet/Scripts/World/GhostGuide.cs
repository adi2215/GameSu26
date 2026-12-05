using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Призрак-проводник у начала пути (вешается на призрака). После первой реплики героини
    /// (IntroDirector → GhostGuide.Begin()) подлетает к ней и в окошке рядом с собой показывает управление:
    ///   1) «Ходить» — клавиши W A S D (подсвечиваются, когда нажаты), пока героиня не пройдёт несколько метров;
    ///   2) «Рывок» — SPACE: пока героиня не сделает 2 рывка;
    ///   3) «Взаимодействовать» — E: летит впереди к Хранителю; после трёх нажатий E (подойти, заговорить,
    ///      листать реплики) призрак прощается и улетает.
    /// Окошко — IMGUI «под эффекты» (UiStylize), привязано к призраку на экране.
    /// </summary>
    [RequireComponent(typeof(Ghost))]
    public class GhostGuide : MonoBehaviour
    {
        private enum Stage { Waiting, Move, Dash, Interact, Done }

        [Header("Реплики")]
        [SerializeField] private string greeting = "Наследница! Мы ждали тебя…";
        [SerializeField] private string moveLabel = "Ходить";
        [SerializeField] private string dashLine = "Рывок спасёт от удара — попробуй!";
        [SerializeField] private string dashLabel = "Рывок";
        [SerializeField] private string interactLine = "Хранитель у врат знает дорогу.";
        [SerializeField] private string interactLabel = "Взаимодействовать";
        [Tooltip("Подсказка внизу экрана, когда проводник ведёт к Хранителю. Пусто — без неё.")]
        [SerializeField] private string keeperHint = "Подойди к Хранителю у врат";

        [Header("Поведение")]
        [Tooltip("Сколько метров пройти, чтобы урок «Ходить» засчитался.")]
        [SerializeField] private float moveDistance = 5f;
        [SerializeField] private float minMoveTime = 2.5f;
        [Tooltip("Сколько рывков сделать на уроке «Рывок».")]
        [SerializeField] private int dashCount = 2;
        [Tooltip("Сколько раз нажать E (подойти к Хранителю, листать реплики), чтобы призрак улетел.")]
        [SerializeField] private int interactPresses = 3;
        [Tooltip("Сколько секунд призрак улетает вверх, прежде чем исчезнуть.")]
        [SerializeField] private float leaveTime = 2.5f;
        [Tooltip("Где держаться от героини: вбок по экрану и вверх, м.")]
        [SerializeField] private Vector2 sideOffset = new(2.2f, 2.3f);
        [Tooltip("Хранитель. Пусто — найдётся сам (Npc в сцене).")]
        [SerializeField] private Transform keeper;

        [Header("Вид")]
        [SerializeField] private Color bubbleColor = new(0.06f, 0.07f, 0.11f, 0.88f);
        [SerializeField] private Color accentColor = new(0.85f, 0.9f, 1f, 1f);
        [SerializeField] private float charactersPerSecond = 32f;

        private static GhostGuide _instance;

        /// <summary>Есть ли проводник в сцене.</summary>
        public static bool Exists => _instance != null;

        /// <summary>Начать урок (один раз).</summary>
        public static void Begin()
        {
            if (_instance != null)
                _instance.StartGuiding();
        }

        private Ghost _ghost;
        private TestPlayer _player;
        private Camera _camera;
        private Stage _stage = Stage.Waiting;
        private float _stageTime, _show, _typed, _walked;
        private int _presses, _dashes;
        private bool _wasDashing;
        private Vector3 _lastPlayerPosition;
        private string _line, _label;
        private string[] _keys;

        private Texture2D _tailLeft, _tailRight;
        private GUIStyle _lineStyle, _labelStyle, _keyStyle;
        private float _styleScale = -1f;

        private void Awake()
        {
            _instance = this;
            _ghost = GetComponent<Ghost>();
            _tailLeft = MakeTail(true);
            _tailRight = MakeTail(false);
        }

        private void Start()
        {
            _player = FindAnyObjectByType<TestPlayer>();
            if (keeper == null)
            {
                var npc = FindAnyObjectByType<Npc>();
                if (npc != null)
                    keeper = npc.transform;
            }
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            Destroy(_tailLeft);
            Destroy(_tailRight);
        }

        private void StartGuiding()
        {
            if (_stage == Stage.Waiting)
                SetStage(Stage.Move);
        }

        private void SetStage(Stage stage)
        {
            _stage = stage;
            _stageTime = 0f;
            _typed = 0f;

            switch (stage)
            {
                case Stage.Move:
                    _line = greeting;
                    _label = moveLabel;
                    _keys = new[] { "W", "A", "S", "D" };
                    _walked = 0f;
                    if (_player != null)
                        _lastPlayerPosition = _player.transform.position;
                    break;

                case Stage.Dash:
                    _line = dashLine;
                    _label = dashLabel;
                    _keys = new[] { "SPACE" };
                    _dashes = 0;
                    _wasDashing = _player != null && _player.IsDashing;
                    break;

                case Stage.Interact:
                    _presses = 0;
                    _line = interactLine;
                    _label = interactLabel;
                    _keys = new[] { "E" };
                    if (!string.IsNullOrEmpty(keeperHint))
                        GameHud.ShowHint(keeperHint, 6f);
                    break;

                case Stage.Done:
                    // Прощается: взмывает вверх и исчезает со вспышкой
                    if (_player != null)
                        _ghost.GuidePoint = _player.transform.position + Vector3.up * 30f + Vector3.back * 6f;
                    break;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_stage == Stage.Done)
            {
                _stageTime += dt;
                if (_stageTime >= leaveTime)
                {
                    GlowFx.Glow(transform.position, 3f, new Color(0.8f, 0.95f, 1f) * 2f, 0.6f);
                    gameObject.SetActive(false);
                }
                _show = Mathf.MoveTowards(_show, 0f, dt / 0.35f);
                return;
            }
            bool active = (_stage is Stage.Move or Stage.Dash or Stage.Interact) && _player != null;
            bool visible = active && !GameHud.DialogueActive && !UpgradeCardsUI.IsOpen;
            _show = Mathf.MoveTowards(_show, visible ? 1f : 0f, dt / 0.35f);
            if (!active)
                return;

            if (_camera == null)
                _camera = Camera.main;

            _stageTime += dt;
            _typed += charactersPerSecond * dt;

            Vector3 playerPosition = _player.transform.position;
            Vector3 side = Vector3.right;
            if (_camera != null)
            {
                side = _camera.transform.right;
                side.y = 0f;
                side = side.sqrMagnitude > 0.001f ? side.normalized : Vector3.right;
            }
            Vector3 point = playerPosition + side * sideOffset.x + Vector3.up * sideOffset.y;

            switch (_stage)
            {
                case Stage.Move:
                {
                    Vector3 step = playerPosition - _lastPlayerPosition;
                    step.y = 0f;
                    if (_player.InputEnabled && step.magnitude < 2f) // телепорт не в счёт
                        _walked += step.magnitude;
                    _lastPlayerPosition = playerPosition;

                    if (GameHud.DialogueActive)
                        SetStage(Stage.Interact); // уже заговорила с Хранителем — остаётся досчитать E
                    else if (_walked >= moveDistance && _stageTime >= minMoveTime)
                        SetStage(Stage.Dash);
                    break;
                }

                case Stage.Dash:
                {
                    bool dashing = _player.IsDashing;
                    if (dashing && !_wasDashing)
                        _dashes++;
                    if (GameHud.DialogueActive || _dashes >= dashCount)
                        SetStage(Stage.Interact);
                    _wasDashing = dashing;
                    break;
                }

                case Stage.Interact:
                {
                    if (keeper != null)
                    {
                        Vector3 toKeeper = keeper.position - playerPosition;
                        toKeeper.y = 0f;
                        if (toKeeper.magnitude > 7f)
                        {
                            // Летит впереди героини, показывая дорогу
                            point = playerPosition + toKeeper.normalized * 3.2f + Vector3.up * sideOffset.y;
                        }
                        else
                        {
                            // Рядом с Хранителем: ждёт, пока с ним заговорят
                            Vector3 fromKeeper = playerPosition - keeper.position;
                            fromKeeper.y = 0f;
                            fromKeeper = fromKeeper.sqrMagnitude > 0.01f ? fromKeeper.normalized : -keeper.forward;
                            point = keeper.position + fromKeeper * 1.5f + side * 1.8f + Vector3.up * 2.7f;
                        }
                    }

                    var pressed = Keyboard.current;
                    if (pressed != null && pressed.eKey.wasPressedThisFrame)
                        _presses++;
                    if (_presses >= interactPresses)
                        SetStage(Stage.Done);
                    break;
                }
            }

            if (_stage != Stage.Done)
                _ghost.GuidePoint = point;
        }

        // =====================================================================
        // Окошко
        // =====================================================================

        private void OnGUI()
        {
            if (_show <= 0.001f || string.IsNullOrEmpty(_line) || _camera == null)
                return;

            Vector3 screen = _camera.WorldToScreenPoint(transform.position);
            if (screen.z < 0.5f)
                return;

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);

            // Помехи при появлении и при смене урока
            float glitch = _show < 1f ? (1f - _show) * 0.8f : _stageTime < 0.25f ? 0.5f : 0f;
            bool fx = UiStylize.Begin();
            try
            {
                DrawBubble(new Vector2(screen.x, Screen.height - screen.y), scale);
            }
            finally
            {
                if (fx)
                    UiStylize.End(glitch);
            }
        }

        private void DrawBubble(Vector2 ghost, float scale)
        {
            var previousColor = GUI.color;
            float alpha = Mathf.SmoothStep(0f, 1f, _show);

            float width = 410f * scale, height = 112f * scale;
            float gap = 52f * scale;
            bool right = ghost.x + gap + width < Screen.width - 16f * scale;
            float x = right ? ghost.x + gap : ghost.x - gap - width;
            x += (right ? -1f : 1f) * (1f - alpha) * 24f * scale; // выезжает от призрака
            float y = Mathf.Clamp(ghost.y - height * 0.55f, 16f * scale, Screen.height - height - 16f * scale);
            var panel = new Rect(x, y, width, height);

            Fill(new Rect(panel.x + 5f * scale, panel.y + 5f * scale, panel.width, panel.height), new Color(0f, 0f, 0f, 0.35f), alpha);

            // Хвостик к призраку
            float tailHeight = 24f * scale, tailWidth = 16f * scale, edge = Mathf.Max(1f, 1.5f * scale);
            float tailY = Mathf.Clamp(ghost.y - tailHeight * 0.5f, panel.y + 8f * scale, panel.yMax - tailHeight - 8f * scale);
            var tail = right ? _tailLeft : _tailRight;
            float tailX = right ? panel.x - tailWidth : panel.xMax;
            Tint(new Color(accentColor.r, accentColor.g, accentColor.b, 0.6f), alpha);
            GUI.DrawTexture(new Rect(right ? tailX - edge * 2f : tailX, tailY - edge * 1.5f, tailWidth + edge * 2f, tailHeight + edge * 3f), tail);
            Tint(bubbleColor, alpha);
            GUI.DrawTexture(new Rect(tailX, tailY, tailWidth, tailHeight), tail);

            Fill(panel, bubbleColor, alpha);
            Border(panel, edge, new Color(accentColor.r, accentColor.g, accentColor.b, 0.6f), alpha);
            Fill(new Rect(right ? panel.x : panel.xMax - edge, tailY + edge, edge, tailHeight - edge * 2f), bubbleColor, alpha);

            // Реплика (печатается)
            int visible = Mathf.Clamp(Mathf.FloorToInt(_typed), 0, _line.Length);
            Tint(Color.white, alpha);
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 10f * scale, panel.width - 36f * scale, 32f * scale),
                _line.Substring(0, visible), _lineStyle);

            // Клавиши + подпись
            float key = 38f * scale, keyGap = 6f * scale;
            float keyY = panel.y + 56f * scale;
            float keyX = panel.x + 18f * scale;
            var keyboard = Keyboard.current;
            if (_keys != null)
            {
                for (int i = 0; i < _keys.Length; i++)
                {
                    bool down = IsDown(keyboard, _keys[i]);
                    float press = down ? 2f * scale : 0f;
                    float capWidth = _keys[i].Length > 1 ? key * 2.6f : key;
                    var cap = new Rect(keyX, keyY + press, capWidth, key);
                    Fill(new Rect(cap.x, cap.y + 3f * scale - press, cap.width, cap.height), new Color(0f, 0f, 0f, 0.5f), alpha);
                    Fill(cap, down ? accentColor : new Color(0.13f, 0.15f, 0.22f, 1f), alpha);
                    Border(cap, Mathf.Max(1f, 2f * scale), accentColor, alpha);
                    _keyStyle.normal.textColor = down ? new Color(0.06f, 0.07f, 0.11f) : Color.white;
                    Tint(Color.white, alpha);
                    GUI.Label(cap, _keys[i], _keyStyle);
                    keyX += capWidth + keyGap;
                }
            }

            // Пульс, пока урок не пройден
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
            _labelStyle.normal.textColor = new Color(accentColor.r, accentColor.g, accentColor.b, pulse);
            Tint(Color.white, alpha);
            string label = _stage == Stage.Interact && interactPresses > 1
                ? $"— {_label}  {Mathf.Min(_presses, interactPresses)}/{interactPresses}"
                : _stage == Stage.Dash && dashCount > 1
                    ? $"— {_label}  {Mathf.Min(_dashes, dashCount)}/{dashCount}"
                    : "— " + _label;
            GUI.Label(new Rect(keyX + 10f * scale, keyY, panel.xMax - keyX - 20f * scale, key), label, _labelStyle);

            GUI.color = previousColor;
        }

        private static bool IsDown(Keyboard keyboard, string key)
        {
            if (keyboard == null)
                return false;
            return key switch
            {
                "W" => keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed,
                "A" => keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed,
                "S" => keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed,
                "D" => keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed,
                "E" => keyboard.eKey.isPressed,
                "SPACE" => keyboard.spaceKey.isPressed || keyboard.leftShiftKey.isPressed,
                _ => false,
            };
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

        private void EnsureStyles(float scale)
        {
            if (Mathf.Approximately(_styleScale, scale) && _lineStyle != null)
                return;
            _styleScale = scale;

            _lineStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(23f * scale),
                alignment = TextAnchor.UpperLeft,
                wordWrap = false,
            };
            _lineStyle.normal.textColor = Color.white;

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(22f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
            };

            _keyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(20f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };
        }

        /// <summary>Треугольник-хвостик: остриём влево (окошко справа от призрака) или вправо.</summary>
        private static Texture2D MakeTail(bool pointLeft)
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
                float u = (x + 0.5f) / size;
                if (!pointLeft)
                    u = 1f - u;                            // 0 — остриё, 1 — основание
                float v = Mathf.Abs((y + 0.5f) / size - 0.5f) * 2f;
                float a = Mathf.Clamp01((u - v) * size * 0.5f + 0.5f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            texture.Apply();
            return texture;
        }
    }
}
