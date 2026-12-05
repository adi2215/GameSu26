using System.Collections.Generic;
using System.Reflection;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Новый облик Серафима (босс этажа 3, Adilet.AngelBoss): каменный обруч с крестом и золотым ядром, три обруча
    /// внутри крутятся гироскопом, над головой нимб, по бокам шесть перьевых крыльев (три пары) машут крыльями.
    /// Модель — ArtSource/Isatay/Seraph (BuildSeraph.py), префаб Resources/IsatayModels/SeraphModel.prefab
    /// (Tools → Isatay → Build Seraph Prefab). Код Адилета не тронут: старый облик (октаэдр, пояс, нимб, ромбы)
    /// выключаем, а новую модель ставим внутрь его Visual — она парит и подпрыгивает вместе с боссом.
    /// Во время замаха мечей (заряд) обручи раскручиваются, крылья раскрываются, свет ярче; при ударе — вспышка.
    /// </summary>
    public class SeraphSkin : MonoBehaviour
    {
        private const string PrefabResource = "IsatayModels/SeraphModel";
        private static readonly string[] OldParts = { "Body", "Belt", "Halo", "Orbiters" };
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        [Header("Вид")]
        [SerializeField] private float modelScale = 1f;
        [Tooltip("Наклон лица вверх, к камере сверху, градусы.")]
        [SerializeField] private float tilt = 24f;
        [SerializeField] private float turnSharpness = 3.5f;

        [Header("Обручи внутри (градусов в секунду)")]
        [SerializeField] private float hoopA = 55f;
        [SerializeField] private float hoopB = -85f;
        [SerializeField] private float hoopC = 130f;

        [Header("Крылья")]
        [SerializeField] private float flapAngle = 8f;
        [SerializeField] private float flapSpeed = 1.5f;
        [SerializeField] private float spreadAngle = 20f;

        private struct Wing
        {
            public Transform T;
            public Quaternion Base;
            public float Sign;   // знак поворота вокруг оси лица, при котором кончик крыла идёт вверх
            public float Phase;
        }

        private static FieldInfo _visualField, _chargeField, _hitField;

        private AngelBoss _boss;
        private Transform _visual, _model;
        private Transform _hoopA, _hoopB, _hoopC;
        private Quaternion _hoopABase, _hoopBBase, _hoopCBase;
        private readonly List<Wing> _wings = new();
        private readonly List<(Renderer renderer, Color emission)> _glows = new();
        private Light _light;
        private float _lightBase;
        private float _spin, _charge, _hit;
        private Vector3 _frontAxis = Vector3.forward;
        private MaterialPropertyBlock _block;
        private Transform _player;

        // =====================================================================
        // Установка на босса: следим, не появился ли AngelBoss без нового облика
        // =====================================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var go = new GameObject("[SeraphSkinWatcher]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<Watcher>();
        }

        private class Watcher : MonoBehaviour
        {
            private float _next;

            private void Update()
            {
                if (Time.unscaledTime < _next)
                    return;
                _next = Time.unscaledTime + 1f;
                foreach (var boss in FindObjectsByType<AngelBoss>(FindObjectsSortMode.None))
                    if (boss.GetComponent<SeraphSkin>() == null)
                        boss.gameObject.AddComponent<SeraphSkin>();
            }
        }

        // =====================================================================
        // Сборка
        // =====================================================================

        private void Start()
        {
            _boss = GetComponent<AngelBoss>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            _visualField ??= typeof(AngelBoss).GetField("_visual", flags);
            _chargeField ??= typeof(AngelBoss).GetField("_charge", flags);
            _hitField ??= typeof(AngelBoss).GetField("_hitFlash", flags);
            _visual = _visualField?.GetValue(_boss) as Transform;
            var prefab = Resources.Load<GameObject>(PrefabResource);
            if (_visual == null || prefab == null)
            {
                if (prefab == null)
                    Debug.LogWarning("[SeraphSkin] Нет префаба Resources/" + PrefabResource + " — Tools → Isatay → Build Seraph Prefab.");
                enabled = false;
                return;
            }

            foreach (var part in OldParts)
            {
                var old = _visual.Find(part);
                if (old != null)
                    old.gameObject.SetActive(false);
            }

            var instance = Instantiate(prefab, _visual);
            instance.name = "SeraphModel (Isatay)";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * modelScale;
            _model = instance.transform;
            _block = new MaterialPropertyBlock();
            _light = instance.GetComponentInChildren<Light>();
            _lightBase = _light != null ? _light.intensity : 0f;
            DetectFront();
            CollectParts();
        }

        /// <summary>Какая локальная ось — «лицо»: ядро Seraph_Core стоит позади креста.</summary>
        private void DetectFront()
        {
            var core = FindDeep(_model, "Seraph_Core");
            if (core == null)
                return;
            // Ядро чуть позади креста (в Blender +Y), значит «лицо» — противоположная сторона по оси глубины
            Vector3 local = _model.InverseTransformPoint(core.position);
            _frontAxis = local.z > 0f ? Vector3.back : Vector3.forward;
        }

        private void CollectParts()
        {
            _hoopA = FindDeep(_model, "Seraph_HoopA");
            _hoopB = FindDeep(_model, "Seraph_HoopB");
            _hoopC = FindDeep(_model, "Seraph_HoopC");
            if (_hoopA != null) _hoopABase = _hoopA.localRotation;
            if (_hoopB != null) _hoopBBase = _hoopB.localRotation;
            if (_hoopC != null) _hoopCBase = _hoopC.localRotation;

            foreach (var wingName in new[] { "UR", "UL", "MR", "ML", "LR", "LL" })
            {
                var t = FindDeep(_model, "Seraph_Wing_" + wingName);
                if (t == null)
                    continue;
                var renderer = t.GetComponent<Renderer>();
                Vector3 tip = renderer != null ? _model.InverseTransformPoint(renderer.bounds.center) - _model.InverseTransformPoint(t.position) : Vector3.right;
                // Знак: поворот на +1° вокруг оси лица должен поднимать кончик крыла
                float rise = (Quaternion.AngleAxis(1f, _frontAxis) * tip).y - tip.y;
                _wings.Add(new Wing { T = t, Base = t.localRotation, Sign = rise >= 0f ? 1f : -1f, Phase = _wings.Count * 0.9f });
            }

            // Светящиеся части: яркость меняется на заряде и при ударе
            foreach (var partName in new[] { "Seraph_Core", "Seraph_Inlays", "Seraph_HoopC" })
            {
                var t = FindDeep(_model, partName);
                if (t != null && t.TryGetComponent<Renderer>(out var r) && r.sharedMaterial != null && r.sharedMaterial.HasProperty(EmissionId))
                    _glows.Add((r, r.sharedMaterial.GetColor(EmissionId)));
            }
        }

        // =====================================================================
        // Анимация
        // =====================================================================

        private void LateUpdate()
        {
            if (_model == null)
                return;
            float dt = Time.deltaTime;
            float time = Time.time;
            _charge = _chargeField != null ? Mathf.Max(0f, (float)_chargeField.GetValue(_boss)) : 0f;
            _hit = _hitField != null ? Mathf.Max(0f, (float)_hitField.GetValue(_boss)) : 0f;
            float rage = _boss.PhaseIndex > 0 ? 1.25f : 1f;

            FacePlayer(dt, time);

            // Обручи крутятся внутри вокруг разных осей — гироскоп; на замахе быстрее
            _spin += dt * (1f + _charge * 3f) * rage;
            if (_hoopA != null) _hoopA.localRotation = Quaternion.AngleAxis(_spin * hoopA, Vector3.right) * _hoopABase;
            if (_hoopB != null) _hoopB.localRotation = Quaternion.AngleAxis(_spin * hoopB, Vector3.up) * _hoopBBase;
            if (_hoopC != null) _hoopC.localRotation = Quaternion.AngleAxis(_spin * hoopC, new Vector3(1f, -1f, 0f).normalized) * _hoopCBase;

            // Крылья: взмахи (быстрее и шире на замахе) и раскрытие вверх на заряде
            float speed = flapSpeed * (1f + _charge * 2.5f) * rage;
            foreach (var wing in _wings)
            {
                float flap = Mathf.Sin(time * speed * Mathf.PI * 2f * 0.5f + wing.Phase) * flapAngle * (1f + _charge)
                             + _charge * spreadAngle;
                wing.T.localRotation = Quaternion.AngleAxis(wing.Sign * flap, _frontAxis) * wing.Base;
            }

            // Свечение: ярче на заряде и в гневе, вспышка при ударе
            float glow = (1f + _charge * 1.6f) * rage + _hit * 2.5f;
            foreach (var (renderer, emission) in _glows)
            {
                _block.Clear();
                _block.SetColor(EmissionId, emission * glow);
                renderer.SetPropertyBlock(_block);
            }
            if (_light != null)
                _light.intensity = _lightBase * glow;
        }

        /// <summary>Лицом к героине, с наклоном вверх к камере; чуть покачивается.</summary>
        private void FacePlayer(float dt, float time)
        {
            if (_player == null && _boss != null)
                _player = _boss.Player != null ? _boss.Player.transform : null;
            Vector3 flat = Vector3.forward;
            if (_player != null)
            {
                flat = _player.position - _model.position;
                flat.y = 0f;
                flat = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.forward;
            }
            float t = tilt * Mathf.Deg2Rad;
            Vector3 face = flat * Mathf.Cos(t) + Vector3.up * Mathf.Sin(t);
            var target = Quaternion.LookRotation(face, Vector3.up);
            // Лицо модели — локальная ось _frontAxis: если это −Z, разворачиваем на 180°
            if (_frontAxis.z < 0f)
                target *= Quaternion.Euler(0f, 180f, 0f);
            target *= Quaternion.AngleAxis(Mathf.Sin(time * 0.8f) * 3f, _frontAxis);
            _model.rotation = Quaternion.Slerp(_model.rotation, target, 1f - Mathf.Exp(-turnSharpness * dt));
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t == null) return null;
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
        }
    }
}
