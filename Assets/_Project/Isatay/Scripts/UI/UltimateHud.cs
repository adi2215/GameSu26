using System.Reflection;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Индикатор супер-атаки в стиле Overwatch: круглый значок внизу по центру. Кольцо из делений заполняется по мере
    /// зарядки (процент в центре), а когда ульта готова — в центре светится клавиша Q, кольцо пульсирует и от него
    /// расходятся круги. Заменяет прямоугольную плашку VelaSuperLaser: ту выключаем её же полем showMeter (рефлексия),
    /// файлы Адилета не тронуты.
    /// </summary>
    public class UltimateHud : MonoBehaviour
    {
        private const int Ticks = 64;
        private static readonly Color Ink = new(0.05f, 0.06f, 0.1f);

        private static readonly FieldInfo PhaseField = typeof(VelaSuperLaser).GetField("_phase", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CooldownField = typeof(VelaSuperLaser).GetField("cooldown", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ColorField = typeof(VelaSuperLaser).GetField("energyColor", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo MeterField = typeof(VelaSuperLaser).GetField("showMeter", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo OneClickField = typeof(VelaSuperLaser).GetField("oneClick", BindingFlags.Instance | BindingFlags.NonPublic);
        private const int PhaseCharging = 1, PhaseFiring = 2, PhaseCooldown = 3;

        private VelaSuperLaser _laser;
        private TestPlayer _player;
        private float _nextSearch, _flash;
        private bool _wasReady;
        private Texture2D _disc;
        private GUIStyle _percentStyle, _keyStyle, _labelStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var go = new GameObject("[UltimateHud]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<UltimateHud>();
        }

        private void Awake()
        {
            const int size = 128;
            _disc = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    _disc.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(c - d)));
                }
            _disc.Apply();
        }

        private void OnDestroy()
        {
            if (_disc != null)
                Destroy(_disc);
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
                // Старую прямоугольную плашку прячем — её заменяет круглый значок
                if (_laser != null && MeterField != null && (bool)MeterField.GetValue(_laser))
                    MeterField.SetValue(_laser, false);
            }
            bool ready = _laser != null && State(out _, out _, out _) == Mode.Ready;
            if (ready && !_wasReady)
                _flash = 1f;
            _wasReady = ready;
            _flash = Mathf.MoveTowards(_flash, 0f, Time.unscaledDeltaTime * 1.4f);
        }

        private enum Mode { Ready, Charging, Firing, Recharging }

        /// <summary>Режим значка, доля заполнения кольца (0–1) и цвет энергии.</summary>
        private Mode State(out float fill, out Color energy, out string status)
        {
            energy = ColorField != null ? (Color)ColorField.GetValue(_laser) : new Color(0.45f, 0.85f, 1f);
            int phase = PhaseField != null ? (int)PhaseField.GetValue(_laser) : 0;
            bool oneClick = OneClickField == null || (bool)OneClickField.GetValue(_laser);
            switch (phase)
            {
                case PhaseCharging:
                    fill = _laser.ChargeAmount;
                    status = !oneClick && fill >= 1f ? "ОТПУСТИ!" : "ЗАРЯД…";
                    return Mode.Charging;
                case PhaseFiring:
                    fill = 1f;
                    status = "ЛАЗЕР!";
                    return Mode.Firing;
                case PhaseCooldown:
                    float total = CooldownField != null ? Mathf.Max(0.01f, (float)CooldownField.GetValue(_laser)) : 4f;
                    fill = 1f - Mathf.Clamp01(_laser.CooldownLeft / total);
                    status = "ЗАРЯЖАЕТСЯ";
                    return Mode.Recharging;
                default:
                    fill = 1f;
                    status = oneClick ? "УЛЬТА ГОТОВА" : "УЛЬТА ГОТОВА — ЗАЖМИ";
                    return Mode.Ready;
            }
        }

        private void OnGUI()
        {
            if (_laser == null || _player == null || _laser.Locked || UpgradeCardsUI.IsOpen || SoulDiceRoll.IsOpen
                || MainMenu.IsOpen || MainMenu.IsPaused || (!_player.InputEnabled && !_laser.IsBusy) || _player.IsDead)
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
            float s = Mathf.Max(0.5f, Screen.height / 1080f);
            float now = Time.unscaledTime;
            _percentStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _keyStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _labelStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _percentStyle.fontSize = Mathf.RoundToInt(34 * s);
            _keyStyle.fontSize = Mathf.RoundToInt(58 * s);
            _labelStyle.fontSize = Mathf.RoundToInt(15 * s);

            var mode = State(out float fill, out Color energy, out string status);
            bool ready = mode == Mode.Ready;
            float diameter = 132f * s;
            var center = new Vector2(Screen.width * 0.5f, Screen.height - 40f * s - diameter * 0.5f - 24f * s);
            float radius = diameter * 0.5f;

            // Расходящиеся круги — ульта готова
            if (ready)
                for (int i = 0; i < 2; i++)
                {
                    float k = Mathf.Repeat(now * 0.7f + i * 0.5f, 1f);
                    DrawDisc(center, radius * (1f + k * 0.55f), new Color(energy.r, energy.g, energy.b, (1f - k) * 0.28f));
                }

            // Подложка
            float breathe = ready ? 1f + 0.03f * Mathf.Sin(now * 5f) : 1f;
            DrawDisc(center + new Vector2(0f, 5f * s), radius * 1.02f, new Color(0f, 0f, 0f, 0.5f));
            DrawDisc(center, radius * breathe, new Color(0.05f, 0.06f, 0.1f, 0.9f));

            // Кольцо из делений: заполненные яркие, остальные тёмные
            float tickLength = 15f * s, tickWidth = 4.5f * s, ringRadius = radius * breathe - tickLength * 0.5f - 3f * s;
            int lit = Mathf.RoundToInt(fill * Ticks);
            Color litColor = mode switch
            {
                Mode.Firing => Color.white,
                Mode.Ready => Color.Lerp(energy, Color.white, 0.35f * (0.5f + 0.5f * Mathf.Sin(now * 5f)) + _flash),
                Mode.Charging => Color.Lerp(energy, Color.white, 0.5f),
                _ => Color.Lerp(energy, new Color(0.55f, 0.6f, 0.7f), 0.55f),
            };
            var matrix = GUI.matrix;
            for (int i = 0; i < Ticks; i++)
            {
                float angle = i * 360f / Ticks;
                GUI.matrix = matrix;
                GUIUtility.RotateAroundPivot(angle, center);
                var tick = new Rect(center.x - tickWidth * 0.5f, center.y - ringRadius - tickLength * 0.5f, tickWidth, tickLength);
                DrawRect(tick, i < lit ? litColor : new Color(0.25f, 0.28f, 0.36f, 0.75f));
            }
            GUI.matrix = matrix;

            // Центр: готово — клавиша Q, иначе процент заряда
            if (ready || mode == Mode.Firing)
            {
                float capSize = 70f * s * breathe;
                var cap = new Rect(center.x - capSize * 0.5f, center.y - capSize * 0.5f, capSize, capSize);
                DrawDisc(center, capSize * 0.52f, new Color(energy.r, energy.g, energy.b, 0.35f + 0.25f * Mathf.Sin(now * 5f)));
                DrawDisc(center, capSize * 0.46f, mode == Mode.Firing ? Color.white : new Color(0.92f, 0.95f, 1f));
                _keyStyle.normal.textColor = Ink;
                GUI.Label(cap, "Q", _keyStyle);
            }
            else
            {
                int percent = Mathf.Clamp(Mathf.FloorToInt(fill * 100f), 0, 99);
                _percentStyle.normal.textColor = new Color(0.9f, 0.93f, 1f);
                GUI.Label(new Rect(center.x - radius, center.y - 24f * s, diameter, 48f * s), $"{percent}%", _percentStyle);
            }

            // Подпись под значком
            _labelStyle.normal.textColor = ready
                ? new Color(energy.r, energy.g, energy.b, 0.8f + 0.2f * Mathf.Sin(now * 5f))
                : new Color(0.85f, 0.88f, 0.95f, 0.85f);
            var label = new Rect(center.x - 120f * s, center.y + radius + 4f * s, 240f * s, 22f * s);
            var shadow = label;
            shadow.position += new Vector2(1.5f * s, 1.5f * s);
            var color = _labelStyle.normal.textColor;
            _labelStyle.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(shadow, status, _labelStyle);
            _labelStyle.normal.textColor = color;
            GUI.Label(label, status, _labelStyle);
        }

        private void DrawDisc(Vector2 center, float radius, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), _disc);
            GUI.color = previous;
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
