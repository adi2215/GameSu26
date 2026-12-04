using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Обучающая метка над мишенью: прыгающая стрелка вниз, пиксельная иконка мыши с подсвеченной кнопкой
    /// (ЛКМ / ПКМ) и подпись. Видна, пока мишень цела и героиня рядом; гаснет в катсценах и диалогах.
    /// Вешается на корень мишени (рядом с Adilet.Health / BreakableTarget).
    /// </summary>
    public class TutorialTargetMarker : MonoBehaviour
    {
        public enum MouseButton { Left, Right }

        [SerializeField] private MouseButton button = MouseButton.Right;
        [SerializeField] private string label = "Попади";
        [SerializeField] private float height = 3f;
        [SerializeField] private float showDistance = 22f;
        [SerializeField] private Color accent = new(1f, 0.55f, 0.35f, 1f);
        [SerializeField] private Color ink = new(0.85f, 0.9f, 1f, 1f);

        private Health _health;
        private TestPlayer _player;
        private float _show;
        private float _phase;

        private static Texture2D _mouseLeft, _mouseRight, _arrow;
        private static GUIStyle _style, _shadow;
        private static float _styleScale;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _phase = Random.value * 3f;
        }

        private void Update()
        {
            if (_player == null)
                _player = FindAnyObjectByType<TestPlayer>();
            bool alive = _health == null || _health.IsAlive;
            bool near = _player != null && Vector3.Distance(_player.transform.position, transform.position) < showDistance;
            bool free = !GameHud.LetterboxOn && !GameHud.DialogueActive;
            _show = Mathf.MoveTowards(_show, alive && near && free ? 1f : 0f, Time.unscaledDeltaTime / 0.3f);
        }

        private void OnGUI()
        {
            if (_show <= 0.001f || Event.current.type != EventType.Repaint)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;
            Vector3 world = transform.position + Vector3.up * height;
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f)
                return;

            bool fx = UiStylize.Begin();
            try
            {
                Draw(new Vector2(sp.x, Screen.height - sp.y));
            }
            finally
            {
                if (fx)
                    UiStylize.End();
            }
        }

        private void Draw(Vector2 anchor)
        {
            EnsureAssets();
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyle(scale);
            float t = Time.unscaledTime + _phase;
            float ease = Mathf.SmoothStep(0f, 1f, _show);
            float bob = Mathf.Sin(t * 4f) * 6f * scale;

            var previous = GUI.color;

            // Стрелка вниз — на мишень
            float arrowSize = 34f * scale;
            var arrow = new Rect(anchor.x - arrowSize * 0.5f, anchor.y - arrowSize + bob, arrowSize, arrowSize);
            GUI.color = new Color(accent.r, accent.g, accent.b, ease);
            GUI.DrawTexture(arrow, _arrow, ScaleMode.StretchToFill);

            // Иконка мыши: кнопка мигает
            float mouseH = 68f * scale, mouseW = mouseH * 14f / 20f;
            var mouse = new Rect(anchor.x - mouseW - 6f * scale, arrow.y - mouseH - 10f * scale, mouseW, mouseH);
            float blink = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 3.2f));
            GUI.color = new Color(1f, 1f, 1f, ease);
            GUI.DrawTexture(mouse, button == MouseButton.Right ? _mouseRight : _mouseLeft, ScaleMode.StretchToFill);
            // подсветка кнопки поверх (цвет акцента, мигает)
            var btn = button == MouseButton.Right
                ? new Rect(mouse.x + mouse.width * 8f / 14f, mouse.y + mouse.height * 1f / 20f, mouse.width * 5f / 14f, mouse.height * 7f / 20f)
                : new Rect(mouse.x + mouse.width * 1f / 14f, mouse.y + mouse.height * 1f / 20f, mouse.width * 5f / 14f, mouse.height * 7f / 20f);
            GUI.color = new Color(accent.r, accent.g, accent.b, ease * blink);
            GUI.DrawTexture(btn, Texture2D.whiteTexture);

            // Подпись: «ПКМ» крупно и действие
            var text = new Rect(mouse.xMax + 10f * scale, mouse.y, 320f * scale, mouseH + 40f * scale);
            string content = (button == MouseButton.Right ? "ПКМ" : "ЛКМ") + "\n" + label;
            GUI.color = new Color(1f, 1f, 1f, ease);
            GUI.Label(new Rect(text.x + 2f * scale, text.y + 2f * scale, text.width, text.height), content, _shadow);
            _style.normal.textColor = ink;
            GUI.Label(text, content, _style);

            GUI.color = previous;
        }

        private static void EnsureStyle(float scale)
        {
            if (_style != null && Mathf.Approximately(scale, _styleScale))
                return;
            _styleScale = scale;
            _style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(26 * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft,
                wordWrap = false,
            };
            _shadow = new GUIStyle(_style);
            _shadow.normal.textColor = new Color(0f, 0f, 0f, 0.7f);
        }

        /// <summary>Пиксельные текстуры: мышь 14×20 (контур, кнопки, колесо) и стрелка 9×9.</summary>
        private static void EnsureAssets()
        {
            if (_mouseLeft != null)
                return;
            _mouseLeft = MakeMouse(false);
            _mouseRight = MakeMouse(true);

            const int a = 9;
            _arrow = new Texture2D(a, a, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < a; y++)
                for (int x = 0; x < a; x++)
                {
                    // острие внизу (y = 0): треугольник шириной 2*y+1, поверх — стержень
                    int half = y;
                    bool tri = y <= 4 && Mathf.Abs(x - 4) <= half;
                    bool stem = y > 4 && Mathf.Abs(x - 4) <= 1;
                    _arrow.SetPixel(x, y, tri || stem ? Color.white : Color.clear);
                }
            _arrow.Apply();
        }

        private static Texture2D MakeMouse(bool right)
        {
            const int w = 14, h = 20;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var outline = new Color(0.9f, 0.93f, 1f, 1f);
            var body = new Color(0.08f, 0.09f, 0.13f, 0.92f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int ty = h - 1 - y; // сверху вниз
                    // скруглённый прямоугольник
                    float cx = x + 0.5f - w * 0.5f, cy = ty + 0.5f - h * 0.5f;
                    float rx = w * 0.5f - 0.5f, ry = h * 0.5f - 0.5f;
                    float corner = 4.5f;
                    float dx = Mathf.Max(0f, Mathf.Abs(cx) - (rx - corner));
                    float dy = Mathf.Max(0f, Mathf.Abs(cy) - (ry - corner));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    Color c = Color.clear;
                    if (d <= corner)
                        c = d > corner - 1.2f ? outline : body;
                    // разделитель кнопок и низ кнопок
                    if (c == body && (ty == 8 || (x == 6 || x == 7) && ty < 8))
                        c = outline;
                    // колесо
                    if ((x == 6 || x == 7) && ty >= 2 && ty <= 5)
                        c = outline;
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            return tex;
        }
    }
}
