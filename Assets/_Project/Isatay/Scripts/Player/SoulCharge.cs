using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Ульта (супер-лазер Велы, Adilet.VelaSuperLaser) копится не по таймеру, а душами:
    /// призраки (GhostSoul) сами тянутся к героине и вселяются, каждый добавляет немного силы;
    /// полная шкала — можно стрелять (Q), выстрел тратит всё.
    ///
    /// Лазер Адилета не меняем: пока шкала не полна, его компонент просто выключен (Q не работает),
    /// а его собственная полоска скрыта (showMeter = false в сборщике этажа) — рисуем свою.
    /// Заряд статический — переживает смену сцены и падение в бездну.
    /// </summary>
    [RequireComponent(typeof(VelaSuperLaser))]
    public class SoulCharge : MonoBehaviour
    {
        [SerializeField] private Color energyColor = new(0.45f, 0.85f, 1f);
        [SerializeField] private Color soulColor = new(0.8f, 0.92f, 1f);

        private static float _charge;
        private float _pending; // души уже летят в героиню, но ещё не вселились

        private VelaSuperLaser _laser;
        private TestPlayer _player;
        private bool _wasBusy;
        private float _flash;
        private float _shownFill;
        private GUIStyle _labelStyle;

        public static SoulCharge Instance { get; private set; }
        public float Charge => _charge;
        public bool IsFull => _charge >= 0.999f;

        private void Awake()
        {
            Instance = this;
            _laser = GetComponent<VelaSuperLaser>();
            _player = GetComponent<TestPlayer>();
            _shownFill = _charge;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>Душа хочет влететь: есть ли место в шкале (с учётом летящих). Если да — место занято.</summary>
        public bool Reserve(float amount)
        {
            if (_laser.IsBusy || _charge + _pending + amount * 0.5f > 1f)
                return false;
            _pending += amount;
            return true;
        }

        public void Unreserve(float amount) => _pending = Mathf.Max(0f, _pending - amount);

        /// <summary>Душа влилась в героиню.</summary>
        public void AddSoul(float amount)
        {
            _pending = Mathf.Max(0f, _pending - amount);
            bool wasFull = IsFull;
            _charge = Mathf.Min(1f, _charge + amount);
            _flash = 1f;
            if (!wasFull && IsFull)
            {
                GameHud.ShowHint("Сила душ собрана — СУПЕР [Q]", 3f);
                GlowFx.Ring(transform.position + Vector3.up * 1.2f, Vector3.zero, 0.3f, 3f, energyColor * 3f, 0.5f);
                TopDownCamera.Shake(0.25f);
            }
        }

        private void Update()
        {
            bool busy = _laser.IsBusy;

            // Выстрел закончился (лазер ушёл на перезарядку) — сила потрачена. Отмена заряда (рывком) ничего не тратит.
            if (_wasBusy && !busy && _laser.CooldownLeft > 0f)
                _charge = 0f;
            _wasBusy = busy;

            // Пока лазер стреляет или остывает — не трогаем. Иначе он доступен только при полной шкале.
            bool allow = busy || _laser.CooldownLeft > 0f || IsFull;
            if (_laser.enabled != allow)
                _laser.enabled = allow;

            _flash = Mathf.MoveTowards(_flash, 0f, Time.unscaledDeltaTime * 1.5f);
            _shownFill = Mathf.MoveTowards(_shownFill, _charge, Time.unscaledDeltaTime * 1.2f);
        }

        // ------------------------------------------------------------------ полоска (как у лазера, внизу справа)

        private void OnGUI()
        {
            if (UpgradeCardsUI.IsOpen || (!_player.InputEnabled && !_laser.IsBusy))
                return;
            bool fx = UiStylize.Begin();
            try
            {
                DrawMeter();
            }
            finally
            {
                if (fx)
                    UiStylize.End();
            }
        }

        private void DrawMeter()
        {
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            _labelStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _labelStyle.fontSize = Mathf.RoundToInt(18 * scale);

            float width = 240f * scale, height = 54f * scale;
            var rect = new Rect(Screen.width - width - 24f * scale, Screen.height - height - 24f * scale, width, height);
            DrawRect(rect, new Color(0.04f, 0.04f, 0.07f, 0.7f));

            string label;
            float fill = _shownFill;
            Color bar;
            if (_laser.IsBusy)
            {
                label = "СУПЕР";
                fill = 1f;
                bar = Color.white;
            }
            else if (_laser.CooldownLeft > 0f && IsFull)
            {
                label = $"СУПЕР  {Mathf.CeilToInt(_laser.CooldownLeft)} с";
                bar = new Color(0.45f, 0.5f, 0.6f);
            }
            else if (IsFull)
            {
                label = "СУПЕР  [Q]";
                bar = Color.Lerp(energyColor, Color.white, 0.4f * Mathf.PingPong(Time.unscaledTime * 1.5f, 1f) + _flash);
            }
            else
            {
                label = $"СИЛА ДУШ  {Mathf.RoundToInt(_charge * 100f)}%";
                bar = Color.Lerp(soulColor * 0.75f, Color.white, _flash);
            }

            _labelStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(rect.x + 12f * scale, rect.y + 4f * scale, width - 24f * scale, 24f * scale), label, _labelStyle);
            var barRect = new Rect(rect.x + 12f * scale, rect.yMax - 18f * scale, width - 24f * scale, 8f * scale);
            DrawRect(barRect, new Color(0f, 0f, 0f, 0.6f));
            DrawRect(new Rect(barRect.x, barRect.y, barRect.width * Mathf.Clamp01(fill), barRect.height), bar);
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
