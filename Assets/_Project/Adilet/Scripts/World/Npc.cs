using System;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Персонаж с диалогом: подойди и нажми E. Во время разговора управление выключено,
    /// сверху и снизу киношные полосы. После разговора HasTalked = true и событие Finished.
    /// Над головой — имя (speakerName), пока не поговорили — ещё и метка «!», чтобы было видно, к кому идти.
    /// </summary>
    public class Npc : ProximityInteractable
    {
        [SerializeField] private string speakerName = "Хранитель";
        [SerializeField, TextArea(2, 4)] private string[] lines =
        {
            "Ещё один путник..."
        };
        [Tooltip("Повторная реплика после первого разговора. Пусто = повторить весь диалог.")]
        [SerializeField, TextArea(2, 4)] private string[] repeatLines;
        [Tooltip("Визуальная часть: покачивается и поворачивается к игроку.")]
        [SerializeField] private Transform visual;
        [SerializeField] private float lookAtDistance = 9f;

        [Header("Имя над головой")]
        [Tooltip("Показывать имя над персонажем (и метку «!», пока с ним не поговорили).")]
        [SerializeField] private bool showNameLabel = true;
        [Tooltip("Высота надписи над точкой персонажа, м. 0 = сама по верху модели (с нимбом).")]
        [SerializeField] private float nameLabelHeight = 0f;
        [Tooltip("С какого расстояния видно имя, м (ближе — плавно проявляется).")]
        [SerializeField] private float nameLabelDistance = 26f;
        [SerializeField] private Color nameLabelColor = new(0.94f, 0.96f, 1f, 1f);
        [SerializeField] private Color nameLabelAccent = new(0.55f, 0.95f, 1f, 1f);

        public event Action Finished;
        public bool HasTalked { get; private set; }

        private Vector3 _visualBase;

        // Имя над головой
        private float _labelAlpha;
        private float _labelTop = -1f;
        private string _labelText;
        private GUIStyle _labelStyle, _markStyle;
        private float _labelStyleScale;

        protected override void Awake()
        {
            base.Awake();
            if (string.IsNullOrEmpty(promptText) || promptText == "Взаимодействовать")
                promptText = "Говорить";
            if (visual != null)
                _visualBase = visual.localPosition;
        }

        protected override void Start()
        {
            base.Start();
            MeasureLabelHeight();
        }

        protected override void Update()
        {
            base.Update();
            UpdateNameLabel();

            if (visual != null)
                visual.localPosition = _visualBase + Vector3.up * (Mathf.Sin(Time.time * 1.3f) * 0.06f);

            if (Player == null)
                return;

            Vector3 delta = Player.transform.position - transform.position;
            delta.y = 0f;
            if (delta.magnitude < lookAtDistance && delta.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(delta),
                    1f - Mathf.Exp(-4f * Time.deltaTime));
        }

        protected override void Interact()
        {
            var toSay = HasTalked && repeatLines != null && repeatLines.Length > 0 ? repeatLines : lines;

            Player.InputEnabled = false;
            GameHud.SetLetterbox(true);
            GameHud.StartDialogue(speakerName, toSay, () =>
            {
                Player.InputEnabled = true;
                GameHud.SetLetterbox(false);
                bool first = !HasTalked;
                HasTalked = true;
                if (first)
                    Finished?.Invoke();
            });
        }

        // ---------------- Имя над головой ----------------

        /// <summary>Верх модели (вместе с нимбом) над точкой персонажа — туда ставим имя.</summary>
        private void MeasureLabelHeight()
        {
            var root = visual != null ? visual : transform;
            bool any = false;
            var bounds = new Bounds();
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
                    continue;
                if (any)
                    bounds.Encapsulate(r.bounds);
                else
                {
                    bounds = r.bounds;
                    any = true;
                }
            }

            _labelTop = any ? Mathf.Clamp(bounds.max.y - transform.position.y, 1.6f, 7f) : 3.6f;
        }

        private void UpdateNameLabel()
        {
            float target = 0f;
            bool busy = GameHud.DialogueActive || GameHud.LetterboxOn || MainMenu.IsOpen || MainMenu.IsPaused ||
                        UpgradeCardsUI.IsOpen || SoulDiceRoll.IsOpen || EndingScreen.IsOpen;
            if (showNameLabel && !busy && !string.IsNullOrEmpty(speakerName))
            {
                var cam = Camera.main;
                Vector3 from = Player != null ? Player.transform.position
                    : cam != null ? cam.transform.position : transform.position;
                Vector3 delta = from - transform.position;
                delta.y = 0f;
                float fade = Mathf.InverseLerp(nameLabelDistance, nameLabelDistance * 0.75f, delta.magnitude);
                target = Mathf.SmoothStep(0f, 1f, fade);
            }

            _labelAlpha = Mathf.MoveTowards(_labelAlpha, target, Time.unscaledDeltaTime * 3f);
        }

        private Vector3 LabelAnchor()
        {
            if (_labelTop < 0f)
                MeasureLabelHeight();
            float height = nameLabelHeight > 0f ? nameLabelHeight : _labelTop + 0.45f;
            float bob = visual != null ? (visual.localPosition - _visualBase).y : 0f;
            return transform.position + Vector3.up * (height + bob);
        }

        private void EnsureLabelStyles(float scale)
        {
            if (_labelStyle != null && Mathf.Approximately(_labelStyleScale, scale))
                return;
            _labelStyleScale = scale;

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(30f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                richText = false
            };
            _markStyle = new GUIStyle(_labelStyle) { fontSize = Mathf.RoundToInt(24f * scale) };
        }

        private void OnGUI()
        {
            if (_labelAlpha <= 0.01f || Event.current == null || Event.current.type != EventType.Repaint)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;

            Vector3 screen = cam.WorldToScreenPoint(LabelAnchor());
            if (screen.z <= 0.2f)
                return;

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureLabelStyles(scale);
            if (_labelText == null)
                _labelText = speakerName.ToUpperInvariant();

            GUI.depth = 10; // под остальным интерфейсом
            bool fx = UiStylize.Begin();
            try
            {
                DrawNameLabel(screen.x, Screen.height - screen.y, scale);
            }
            finally
            {
                if (fx)
                    UiStylize.End();
            }
        }

        private void DrawNameLabel(float x, float bottom, float scale)
        {
            var previousColor = GUI.color;
            float a = _labelAlpha;
            var outline = new Color(0.02f, 0.03f, 0.07f, 0.9f);

            // Имя вразрядку с тёмной обводкой
            float tracking = 4f * scale;
            float textWidth = TrackedText.Measure(_labelStyle, _labelText, tracking);
            float textHeight = 40f * scale;
            var textRect = new Rect(x - textWidth * 0.5f - 30f * scale, bottom - textHeight, textWidth + 60f * scale, textHeight);
            GUI.color = new Color(1f, 1f, 1f, a);
            OutlinedTracked(textRect, _labelText, _labelStyle, nameLabelColor, outline, 2f * scale, tracking);

            // Тонкая черта с ромбом под именем
            float lineY = bottom + 3f * scale;
            float half = textWidth * 0.5f + 14f * scale;
            float gap = 9f * scale;
            var line = new Color(nameLabelColor.r, nameLabelColor.g, nameLabelColor.b, 0.55f * a);
            Fill(new Rect(x - half - 1f, lineY - 1f, half - gap + 2f, 2f * scale + 2f), new Color(outline.r, outline.g, outline.b, 0.6f * a));
            Fill(new Rect(x + gap - 1f, lineY - 1f, half - gap + 2f, 2f * scale + 2f), new Color(outline.r, outline.g, outline.b, 0.6f * a));
            Fill(new Rect(x - half, lineY, half - gap, 2f * scale), line);
            Fill(new Rect(x + gap, lineY, half - gap, 2f * scale), line);
            Diamond(new Vector2(x, lineY + scale), 11f * scale, new Color(outline.r, outline.g, outline.b, 0.9f * a));
            Diamond(new Vector2(x, lineY + scale), 7f * scale, new Color(nameLabelAccent.r, nameLabelAccent.g, nameLabelAccent.b, a));

            // Пока не поговорили — парящая метка «!» над именем
            if (!HasTalked)
            {
                float t = Time.unscaledTime;
                float bob = Mathf.Sin(t * 3.2f) * 4f * scale;
                float pulse = 0.5f + 0.5f * Mathf.Sin(t * 4.5f);
                var center = new Vector2(x, bottom - textHeight - 22f * scale + bob);

                Diamond(center, (40f + 8f * pulse) * scale, new Color(nameLabelAccent.r, nameLabelAccent.g, nameLabelAccent.b, 0.16f * a * (0.6f + 0.4f * pulse)));
                Diamond(center, 32f * scale, new Color(outline.r, outline.g, outline.b, 0.95f * a));
                Diamond(center, 28f * scale, new Color(nameLabelAccent.r, nameLabelAccent.g, nameLabelAccent.b, (0.75f + 0.25f * pulse) * a));
                Diamond(center, 23f * scale, new Color(0.05f, 0.07f, 0.14f, 0.96f * a));

                var markRect = new Rect(center.x - 20f * scale, center.y - 16f * scale, 40f * scale, 32f * scale);
                GUI.color = new Color(1f, 1f, 1f, a);
                _markStyle.normal.textColor = Color.white;
                GUI.Label(markRect, "!", _markStyle);
            }

            GUI.color = previousColor;
        }

        private static void OutlinedTracked(Rect rect, string text, GUIStyle style, Color color, Color outline, float thickness, float tracking)
        {
            var previous = style.normal.textColor;
            style.normal.textColor = outline;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 0.25f;
                var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * thickness;
                TrackedText.Label(new Rect(rect.x + offset.x, rect.y + offset.y, rect.width, rect.height), text, style, tracking);
            }
            style.normal.textColor = color;
            TrackedText.Label(rect, text, style, tracking);
            style.normal.textColor = previous;
        }

        private static void Fill(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        /// <summary>Ромб (повёрнутый квадрат) с диагональю size.</summary>
        private static void Diamond(Vector2 center, float size, Color color)
        {
            float side = size / 1.41421356f;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, center);
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - side * 0.5f, center.y - side * 0.5f, side, side), Texture2D.whiteTexture);
            GUI.color = previous;
            GUI.matrix = matrix;
        }
    }
}
