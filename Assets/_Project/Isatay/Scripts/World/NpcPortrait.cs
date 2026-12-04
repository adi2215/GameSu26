using System.Reflection;
using Adilet;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Isatay
{
    /// <summary>
    /// Иконка-портрет NPC над панелью диалога (Adilet.Npc / GameHud не меняем): пока говорит NPC с именем speakerName,
    /// отдельная камера снимает его «лицо» в маленькую пиксельную текстуру, она рисуется в рамке над левым краем панели.
    /// Камера — дочерняя объекту с компонентом: NPC поворачивается к героине — портрет тоже смотрит в лицо.
    /// Чей диалог — читаем у GameHud (только чтение, через отражение).
    /// </summary>
    public class NpcPortrait : MonoBehaviour
    {
        [SerializeField] private string speakerName = "Хранитель";

        [Header("Камера портрета (локально, до масштаба)")]
        [SerializeField] private int resolution = 112;
        [SerializeField] private Vector3 cameraLocal = new(0.4f, 2.62f, 1.85f);
        [SerializeField] private Vector3 lookLocal = new(0f, 2.55f, 0f);
        [SerializeField] private float fov = 40f;
        [Tooltip("Сколько метров за точкой взгляда ещё рисовать (дальше — фон).")]
        [SerializeField] private float depthBehind = 2.5f;

        [Header("Оформление")]
        [SerializeField] private Color backdropTop = new(0.42f, 0.5f, 0.62f, 1f);
        [SerializeField] private Color backdropBottom = new(0.1f, 0.12f, 0.17f, 1f);
        [SerializeField] private Color accentColor = new(0.85f, 0.9f, 1f, 1f);

        private static FieldInfo _hudInstance, _hudSpeaker, _hudLines;

        private Camera _camera;
        private RenderTexture _texture;
        private Texture2D _gradient;
        private float _show;
        private bool _talking;

        private void OnDestroy()
        {
            if (_gradient != null)
                Destroy(_gradient);
            if (_texture != null)
                _texture.Release();
        }

        private static string CurrentSpeaker()
        {
            if (_hudInstance == null)
            {
                const BindingFlags s = BindingFlags.Static | BindingFlags.NonPublic;
                const BindingFlags i = BindingFlags.Instance | BindingFlags.NonPublic;
                _hudInstance = typeof(GameHud).GetField("_instance", s);
                _hudSpeaker = typeof(GameHud).GetField("_speaker", i);
                _hudLines = typeof(GameHud).GetField("_lines", i);
            }
            var hud = _hudInstance?.GetValue(null);
            if (hud == null || _hudSpeaker == null || _hudLines?.GetValue(hud) == null)
                return null;
            return _hudSpeaker.GetValue(hud) as string;
        }

        private void Update()
        {
            _talking = CurrentSpeaker() == speakerName;
            if (_talking)
                Ensure();
            _show = Mathf.MoveTowards(_show, _talking ? 1f : 0f, Time.unscaledDeltaTime / 0.35f);
            if (_camera != null)
                _camera.enabled = _show > 0.001f;
        }

        private void Ensure()
        {
            if (_camera != null)
                return;
            _gradient = new Texture2D(1, 32) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 32; y++)
                _gradient.SetPixel(0, y, Color.Lerp(backdropBottom, backdropTop, y / 31f));
            _gradient.Apply();

            _texture = new RenderTexture(resolution, resolution, 16, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point, // пиксельный, как портрет героини
                name = "NpcPortrait_" + speakerName
            };
            var go = new GameObject("PortraitCamera");
            go.transform.SetParent(transform, false);
            _camera = go.AddComponent<Camera>();
            _camera.targetTexture = _texture;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.Lerp(backdropBottom, backdropTop, 0.55f);
            _camera.fieldOfView = fov;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            _camera.depth = -100;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            _camera.enabled = false;
        }

        private void LateUpdate()
        {
            if (_camera == null || !_camera.enabled)
                return;
            var t = _camera.transform;
            t.localPosition = cameraLocal;
            Vector3 look = transform.TransformPoint(lookLocal);
            t.rotation = Quaternion.LookRotation(look - t.position, Vector3.up);
            float distance = Vector3.Distance(t.position, look);
            _camera.nearClipPlane = 0.3f;
            _camera.farClipPlane = distance + depthBehind * transform.lossyScale.y;
        }

        private void OnGUI()
        {
            if (_show <= 0.001f || _texture == null || !GameHud.DialogueActive)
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
            GUI.DrawTexture(rect, _texture, ScaleMode.ScaleAndCrop, false);
            GUI.color = new Color(1f, 1f, 1f, 0.2f * ease);
            GUI.DrawTexture(rect, _gradient, ScaleMode.StretchToFill);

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
