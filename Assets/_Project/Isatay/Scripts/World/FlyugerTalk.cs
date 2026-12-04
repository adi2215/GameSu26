using System.Reflection;
using Adilet;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Isatay
{
    /// <summary>
    /// Разговор с Флюгером (диалог — Adilet.Npc / GameHud, их не меняем):
    ///   • портрет над панелью диалога — живая картинка самого Флюгера с отдельной камеры (капюшон, пустота,
    ///     крутящаяся стрела), пиксельная, в рамке как у портрета героини;
    ///   • камера отъезжает и смещается туда, куда показывает стрела;
    ///   • на каждой реплике стрела делает своё: красиво прокручивается или указывает на доску / врата Стража.
    /// Какой диалог и какая реплика сейчас — читаем у GameHud (только чтение, через отражение).
    /// </summary>
    public class FlyugerTalk : MonoBehaviour
    {
        public enum Cue { None, Spin, Board, Gate, Current }

        [SerializeField] private string speakerName = "Флюгер";
        [SerializeField] private Weathervane vane;
        [SerializeField] private Transform board;
        [SerializeField] private Transform gate;
        [SerializeField] private Floor02Puzzle puzzle;
        [Tooltip("Что делает стрела на каждой реплике первого разговора (по порядку).")]
        [SerializeField] private Cue[] lineCues = { Cue.Spin, Cue.None, Cue.Spin, Cue.Board, Cue.Gate, Cue.Gate };
        [Tooltip("Для повторного разговора (другое число реплик): сначала разворот, потом текущая цель.")]
        [SerializeField] private Cue repeatCue = Cue.Current;

        [Header("Камера")]
        [SerializeField] private float cameraDistance = 30f;
        [SerializeField] private float cameraPitch = 40f;
        [SerializeField] private float lookShift = 7f;

        [Header("Портрет")]
        [SerializeField] private int portraitResolution = 112;
        [Tooltip("Камера портрета в локальных координатах Флюгера (до масштаба).")]
        [SerializeField] private Vector3 portraitCameraLocal = new(0.4f, 2.72f, 2.35f);
        [SerializeField] private Vector3 portraitLookLocal = new(0f, 2.58f, 0f);
        [SerializeField] private float portraitFov = 40f;
        [SerializeField] private Color backdropTop = new(0.42f, 0.46f, 0.6f, 1f);
        [SerializeField] private Color backdropBottom = new(0.1f, 0.11f, 0.17f, 1f);
        [SerializeField] private Color accentColor = new(0.85f, 0.9f, 1f, 1f);

        private static FieldInfo _hudInstance, _hudSpeaker, _hudLines, _hudLineIndex;

        private bool _talking;
        private int _line = -1;
        private string[] _lines;
        private int _shotId;
        private float _show;

        private Camera _portraitCamera;
        private RenderTexture _portrait;
        private Texture2D _gradient;

        private void Start()
        {
            _gradient = new Texture2D(1, 32) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 32; y++)
                _gradient.SetPixel(0, y, Color.Lerp(backdropBottom, backdropTop, y / 31f));
            _gradient.Apply();
        }

        private void OnDestroy()
        {
            if (_gradient != null)
                Destroy(_gradient);
            if (_portrait != null)
                _portrait.Release();
        }

        // ------------------------------------------------------------------ чей диалог и какая реплика

        private static bool ReadDialogue(out string speaker, out string[] lines, out int index)
        {
            speaker = null;
            lines = null;
            index = 0;
            if (_hudInstance == null)
            {
                const BindingFlags s = BindingFlags.Static | BindingFlags.NonPublic;
                const BindingFlags i = BindingFlags.Instance | BindingFlags.NonPublic;
                _hudInstance = typeof(GameHud).GetField("_instance", s);
                _hudSpeaker = typeof(GameHud).GetField("_speaker", i);
                _hudLines = typeof(GameHud).GetField("_lines", i);
                _hudLineIndex = typeof(GameHud).GetField("_lineIndex", i);
            }
            var hud = _hudInstance?.GetValue(null);
            if (hud == null || _hudSpeaker == null || _hudLines == null || _hudLineIndex == null)
                return false;
            lines = _hudLines.GetValue(hud) as string[];
            if (lines == null)
                return false;
            speaker = _hudSpeaker.GetValue(hud) as string;
            index = (int)_hudLineIndex.GetValue(hud);
            return true;
        }

        private void Update()
        {
            bool active = ReadDialogue(out string speaker, out string[] lines, out int index) && speaker == speakerName;

            if (active && !_talking)
                BeginTalk(lines);
            else if (!active && _talking)
                EndTalk();

            if (_talking && (index != _line || lines != _lines))
            {
                _lines = lines;
                _line = index;
                bool firstTalk = lineCues != null && lines.Length == lineCues.Length;
                Cue cue = firstTalk ? lineCues[Mathf.Clamp(index, 0, lineCues.Length - 1)]
                    : index == 0 ? Cue.Spin : repeatCue;
                if (!firstTalk && index == 0)
                    StartCoroutine(SpinThen(repeatCue));
                else
                    Apply(cue);
            }

            _show = Mathf.MoveTowards(_show, _talking ? 1f : 0f, Time.unscaledDeltaTime / 0.35f);
            if (_portraitCamera != null)
                _portraitCamera.enabled = _show > 0.001f;
        }

        private System.Collections.IEnumerator SpinThen(Cue next)
        {
            Apply(Cue.Spin);
            yield return new WaitForSeconds(1.3f);
            if (_talking)
                Apply(next);
        }

        private void BeginTalk(string[] lines)
        {
            _talking = true;
            _line = -1;
            _lines = null;
            EnsurePortraitCamera();
            _shotId = TopDownCamera.PlayShot(cameraPitch, cameraDistance, null, 0f, 0f, transform, Vector3.up * 3f, 1.2f);
        }

        private void EndTalk()
        {
            _talking = false;
            if (vane != null)
                vane.OverrideTarget = null;
            TopDownCamera.ClearShot(1.5f, _shotId);
        }

        private void Apply(Cue cue)
        {
            if (vane == null)
                return;
            Transform look = null;
            switch (cue)
            {
                case Cue.Spin:
                    vane.Flourish(2f, 1.3f);
                    break;
                case Cue.Board:
                    look = board;
                    vane.Flourish(1f, 0.8f);
                    break;
                case Cue.Gate:
                    look = gate;
                    vane.Flourish(1f, 0.8f);
                    break;
                case Cue.Current:
                    look = puzzle != null && puzzle.IsSolved ? gate : board;
                    break;
            }
            if (cue is Cue.Board or Cue.Gate or Cue.Current)
                vane.OverrideTarget = look;

            // Камера: отъезжаем и чуть смещаемся в ту сторону, куда показывает стрела
            Vector3 shift = Vector3.up * 3f;
            if (look != null)
            {
                Vector3 d = look.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.01f)
                    shift += d.normalized * lookShift;
            }
            if (_talking)
                _shotId = TopDownCamera.PlayShot(cameraPitch, cameraDistance, null, 0f, 0f, transform, shift, 1.2f);
        }

        // ------------------------------------------------------------------ портрет

        private void EnsurePortraitCamera()
        {
            if (_portraitCamera != null)
                return;
            _portrait = new RenderTexture(portraitResolution, portraitResolution, 16, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point, // пиксельный, как портрет героини
                name = "FlyugerPortrait"
            };
            var go = new GameObject("PortraitCamera");
            go.transform.SetParent(transform, false);
            _portraitCamera = go.AddComponent<Camera>();
            _portraitCamera.targetTexture = _portrait;
            _portraitCamera.clearFlags = CameraClearFlags.SolidColor;
            // Фон — сплошной цвет (не прозрачный: тёмный шейдер PS1 пишет неполную альфу, и мантия «просвечивала»)
            _portraitCamera.backgroundColor = Color.Lerp(backdropBottom, backdropTop, 0.55f);
            _portraitCamera.fieldOfView = portraitFov;
            _portraitCamera.allowHDR = false;
            _portraitCamera.allowMSAA = false;
            _portraitCamera.depth = -100;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            _portraitCamera.enabled = false;
        }

        private void LateUpdate()
        {
            if (_portraitCamera == null || !_portraitCamera.enabled)
                return;
            // Камера смотрит Флюгеру в «лицо» — он поворачивается к героине, камера вместе с ним
            var t = _portraitCamera.transform;
            t.localPosition = portraitCameraLocal;
            Vector3 look = transform.TransformPoint(portraitLookLocal);
            t.rotation = Quaternion.LookRotation(look - t.position, Vector3.up);
            float distance = Vector3.Distance(t.position, look);
            _portraitCamera.nearClipPlane = 0.3f;
            _portraitCamera.farClipPlane = distance + 3f * transform.lossyScale.y; // фон Башни не попадает
        }

        private void OnGUI()
        {
            if (_show <= 0.001f || _portrait == null || !GameHud.DialogueActive)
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
            float ease = Mathf.SmoothStep(0f, 1f, _show);
            // Панель диалога GameHud: отступ 80, высота 200, низ на 12% экрана выше края — портрет над её левым краем
            float panelY = Screen.height - 200f * scale - Screen.height * 0.12f;
            float size = 196f * scale;
            var rect = new Rect(80f * scale + 24f * scale - (1f - ease) * 60f * scale, panelY - size - 14f * scale, size, size);

            var previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, ease);

            GUI.DrawTexture(rect, _portrait, ScaleMode.ScaleAndCrop, false);
            // лёгкий градиент поверх: светлее сверху, темнее снизу — как фон у портрета героини
            var tint = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.2f * ease);
            GUI.DrawTexture(rect, _gradient, ScaleMode.StretchToFill);
            GUI.color = tint;

            float border = Mathf.Max(1f, 2f * scale);
            Fill(new Rect(rect.x, rect.y, rect.width, border), accentColor, ease * 0.8f);
            Fill(new Rect(rect.x, rect.yMax - border, rect.width, border), accentColor, ease * 0.8f);
            Fill(new Rect(rect.x, rect.y, border, rect.height), accentColor, ease * 0.8f);
            Fill(new Rect(rect.xMax - border, rect.y, border, rect.height), accentColor, ease * 0.8f);
            float len = 18f * scale, w = 4f * scale;
            foreach (var (x, y, sx, sy) in new[] { (rect.x, rect.y, 1, 1), (rect.xMax, rect.y, -1, 1), (rect.x, rect.yMax, 1, -1), (rect.xMax, rect.yMax, -1, -1) })
            {
                Fill(new Rect(sx > 0 ? x - w * 0.5f : x - len + w * 0.5f, y - w * 0.5f, len, w), accentColor, ease);
                Fill(new Rect(x - w * 0.5f, sy > 0 ? y - w * 0.5f : y - len + w * 0.5f, w, len), accentColor, ease);
            }

            GUI.color = previous;
        }

        private static void Fill(Rect rect, Color color, float alpha)
        {
            var previous = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, color.a * alpha);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
