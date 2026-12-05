using System.Reflection;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Плашка клавиши TAB («Дар душ») справа внизу — в том же стиле, что плашка супер-атаки Q (VelaSuperLaser):
    /// большая клавиша, название, состояние и полоска душ до следующего дара. Когда душ хватает, клавиша «дышит»
    /// и от неё расходятся рамки. Стоит над плашкой Q (или внизу, если Q не показана).
    /// Живёт отдельным объектом — файлы Адилета не тронуты.
    /// </summary>
    public class GiftKeyHud : MonoBehaviour
    {
        private static readonly Color Accent = new(0.85f, 0.9f, 1f);
        private static readonly Color Ink = new(0.05f, 0.06f, 0.1f);
        private static readonly Color GiftColor = new(1f, 0.85f, 0.45f);

        private GUIStyle _labelStyle, _statusStyle, _keyStyle;
        private TestPlayer _player;
        private VelaSuperLaser _laser;
        private float _nextSearch, _readyFlash;
        private bool _wasReady;

        // Обучение TAB: пока на экране большая подсказка (SoulGifts._tutorialTimer > 0), время замедляется,
        // чтобы игрок наверняка успел нажать клавишу. Файл Адилета не тронут — читаем поле через рефлексию.
        private const float SlowScale = 0.1f;
        private const float SlowRamp = 0.35f;
        private static readonly FieldInfo GiftInstanceField = typeof(SoulGifts).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly FieldInfo TutorialTimerField = typeof(SoulGifts).GetField("_tutorialTimer", BindingFlags.Instance | BindingFlags.NonPublic);
        private float _slow;            // 0..1 — насколько включено замедление
        private bool _slowing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var go = new GameObject("[GiftKeyHud]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<GiftKeyHud>();
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + 1f;
                if (_player == null)
                    _player = FindFirstObjectByType<TestPlayer>();
                if (_laser == null)
                    _laser = FindFirstObjectByType<VelaSuperLaser>();
            }
            bool ready = SoulBank.CanBuy;
            if (ready && !_wasReady)
                _readyFlash = 1f;
            _wasReady = ready;
            _readyFlash = Mathf.MoveTowards(_readyFlash, 0f, Time.unscaledDeltaTime * 1.5f);
            UpdateTutorialSlowmo();
        }

        private static bool TutorialOn()
        {
            if (GiftInstanceField == null || TutorialTimerField == null)
                return false;
            var gifts = GiftInstanceField.GetValue(null);
            return gifts != null && (float)TutorialTimerField.GetValue(gifts) > 0f;
        }

        private void UpdateTutorialSlowmo()
        {
            bool want = TutorialOn() && !MainMenu.IsPaused && !MainMenu.IsOpen && !UpgradeCardsUI.IsOpen && !SoulDiceRoll.IsOpen;
            if (want)
            {
                // Не перебиваем чужие замедления/паузу (катсцены, удар-стоп): включаемся, только когда время идёт нормально
                if (!_slowing && Time.timeScale < 0.99f)
                    return;
                _slowing = true;
                _slow = Mathf.MoveTowards(_slow, 1f, Time.unscaledDeltaTime / SlowRamp);
                Time.timeScale = Mathf.Lerp(1f, SlowScale, _slow);
            }
            else if (_slowing)
            {
                _slow = Mathf.MoveTowards(_slow, 0f, Time.unscaledDeltaTime / SlowRamp);
                if (!MainMenu.IsPaused)
                    Time.timeScale = Mathf.Lerp(1f, SlowScale, _slow);
                if (_slow <= 0f)
                {
                    _slowing = false;
                    if (!MainMenu.IsPaused && Time.timeScale < 1f)
                        Time.timeScale = 1f;
                }
            }
        }

        private void OnDisable()
        {
            if (_slowing)
                Time.timeScale = 1f;
            _slowing = false;
            _slow = 0f;
        }

        private void OnGUI()
        {
            if (!SoulGifts.Exists || _player == null || !_player.InputEnabled || _player.IsDead
                || UpgradeCardsUI.IsOpen || SoulDiceRoll.IsOpen || MainMenu.IsOpen || MainMenu.IsPaused)
                return;

            bool fx = UiStylize.Begin();
            try
            {
                Draw();
            }
            finally
            {
                if (fx)
                    UiStylize.End();
            }
        }

        private void Draw()
        {
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            float now = Time.unscaledTime;
            _labelStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _statusStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _keyStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _labelStyle.fontSize = Mathf.RoundToInt(20 * scale);
            _statusStyle.fontSize = Mathf.RoundToInt(16 * scale);
            _keyStyle.fontSize = Mathf.RoundToInt(24 * scale);

            float width = 340f * scale, height = 94f * scale, margin = 28f * scale;
            float y = Screen.height - height - margin;
            if (_laser != null && !_laser.Locked)
                y -= height + 14f * scale;   // над плашкой Q
            var rect = new Rect(Screen.width - width - margin, y, width, height);

            DrawRect(new Rect(rect.x + 6f * scale, rect.y + 6f * scale, rect.width, rect.height), new Color(0f, 0f, 0f, 0.4f));
            DrawRect(rect, new Color(0.05f, 0.06f, 0.1f, 0.86f));
            DrawFrame(rect, Mathf.Max(1f, 2f * scale), new Color(Accent.r, Accent.g, Accent.b, 0.55f));

            bool ready = SoulBank.CanBuy;
            int cost = SoulBank.NextCost;
            float fill = Mathf.Clamp01(SoulBank.Souls / (float)cost);
            string status = ready ? "ГОТОВО — ЖМИ TAB" : $"ДУШИ  {SoulBank.Souls} / {cost}";
            Color barColor = ready
                ? Color.Lerp(GiftColor, Color.white, 0.4f * Mathf.PingPong(now * 1.5f, 1f) + _readyFlash)
                : new Color(0.55f, 0.62f, 0.78f);
            Color keyFill = ready ? new Color(0.92f, 0.95f, 1f) : new Color(0.13f, 0.15f, 0.22f);
            Color keyText = ready ? Ink : new Color(0.55f, 0.6f, 0.7f);

            // Клавиша TAB (шире квадрата): готова — «дышит» и от неё расходятся рамки
            float breathe = ready ? 1f + 0.04f * Mathf.Sin(now * 5f) : 1f;
            float keyW = 78f * scale * breathe, keyH = 64f * scale * breathe;
            var cap = new Rect(rect.x + 16f * scale + (78f * scale - keyW) * 0.5f, rect.center.y - keyH * 0.5f, keyW, keyH);
            if (ready)
            {
                for (int i = 0; i < 2; i++)
                {
                    float k = Mathf.Repeat(now * 0.8f + i * 0.5f, 1f);
                    float grow = 1f + k * 0.6f;
                    var ring = new Rect(cap.center.x - keyW * grow * 0.5f, cap.center.y - keyH * grow * 0.5f, keyW * grow, keyH * grow);
                    DrawFrame(ring, Mathf.Max(1f, 2f * scale), new Color(GiftColor.r, GiftColor.g, GiftColor.b, (1f - k) * 0.6f));
                }
            }
            DrawRect(new Rect(cap.x, cap.y + 5f * scale, cap.width, cap.height), new Color(0f, 0f, 0f, 0.55f));
            DrawRect(cap, keyFill);
            DrawFrame(cap, Mathf.Max(2f, 3f * scale), ready ? GiftColor : new Color(Accent.r, Accent.g, Accent.b, 0.6f));
            _keyStyle.normal.textColor = keyText;
            GUI.Label(cap, "TAB", _keyStyle);

            // Название, состояние, полоска
            float textX = rect.x + 16f * scale + 78f * scale + 16f * scale;
            float textWidth = rect.xMax - textX - 16f * scale;
            _labelStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(textX, rect.y + 10f * scale, textWidth, 26f * scale), "Д А Р   Д У Ш", _labelStyle);
            _statusStyle.normal.textColor = ready
                ? new Color(GiftColor.r, GiftColor.g, GiftColor.b, 0.75f + 0.25f * Mathf.Sin(now * 5f))
                : new Color(0.85f, 0.88f, 0.95f, 0.9f);
            GUI.Label(new Rect(textX, rect.y + 36f * scale, textWidth, 22f * scale), status, _statusStyle);

            var bar = new Rect(textX, rect.yMax - 24f * scale, textWidth, 10f * scale);
            DrawRect(bar, new Color(0f, 0f, 0f, 0.7f));
            DrawRect(new Rect(bar.x, bar.y, bar.width * fill, bar.height), barColor);
            DrawRect(new Rect(bar.x, bar.y, bar.width * fill, Mathf.Max(1f, 2f * scale)), new Color(1f, 1f, 1f, 0.5f));
        }

        private static void DrawFrame(Rect rect, float width, Color color)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, width), color);
            DrawRect(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
            DrawRect(new Rect(rect.x, rect.y, width, rect.height), color);
            DrawRect(new Rect(rect.xMax - width, rect.y, width, rect.height), color);
        }

        private static void DrawRect(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
