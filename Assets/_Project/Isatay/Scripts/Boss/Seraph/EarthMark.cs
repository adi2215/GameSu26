using UnityEngine;
using UnityEngine.Rendering;

namespace Isatay
{
    /// <summary>
    /// Метка земляной атаки на полу — теми же материалами, что метки крестов Серафима, но рыже-земляная
    /// (кресты — золотые): контур проявляется сразу, заливка растёт к моменту удара, в конце мигает.
    ///   • Disc — круг (куда упадёт глыба);
    ///   • Line — полоса, заливка бежит от начала к концу (трещина разлома, путь тарана).
    /// Сама исчезает через duration + hold.
    /// </summary>
    public class EarthMark : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color OuterColor = new(0.36f, 0.14f, 0.03f);
        private static readonly Color FillColor = new(2.1f, 0.5f, 0.08f);
        private static readonly Color FlashColor = new(3.4f, 1.5f, 0.5f);
        private static int _serial;

        private enum Shape { Disc, Line }

        private Shape _shape;
        private float _duration, _hold, _time;
        private float _radius, _length, _halfWidth;
        private Renderer _outer, _fill;
        private MaterialPropertyBlock _block;
        private Color _outerColor = OuterColor, _fillColor = FillColor, _flashColor = FlashColor;
        private bool _safe;

        /// <summary>
        /// «Безопасная» метка — холодный белёсый цвет, без мигания (проходы в земляной волне).
        /// </summary>
        public EarthMark Safe()
        {
            _safe = true;
            _outerColor = new Color(0.08f, 0.12f, 0.18f);
            _fillColor = new Color(0.55f, 0.95f, 1.5f);
            _flashColor = _fillColor;
            Refresh();
            return this;
        }

        /// <summary>Прогресс 0..1 (1 — удар).</summary>
        public float Progress => Mathf.Clamp01(_time / _duration);

        public static EarthMark Disc(Vector3 center, float radius, float duration, Material outer, Material fill, float hold = 0f)
        {
            var mark = Create("EarthMark_Disc", center, Quaternion.identity, duration, hold);
            mark._shape = Shape.Disc;
            mark._radius = radius;
            const float border = 0.2f;
            mark._outer = mark.Part(PrimitiveType.Cylinder, outer, 0.025f, new Vector3(2f * (radius + border), 0.01f, 2f * (radius + border)));
            mark._fill = mark.Part(PrimitiveType.Cylinder, fill, 0.045f, Vector3.one * 0.05f);
            mark.Refresh();
            return mark;
        }

        public static EarthMark Line(Vector3 start, Vector3 end, float halfWidth, float duration, Material outer, Material fill, float hold = 0f)
        {
            Vector3 along = end - start;
            along.y = 0f;
            float length = Mathf.Max(0.1f, along.magnitude);
            var rotation = Quaternion.LookRotation(along.sqrMagnitude > 0.001f ? along.normalized : Vector3.forward);
            var mark = Create("EarthMark_Line", start, rotation, duration, hold);
            mark._shape = Shape.Line;
            mark._length = length;
            mark._halfWidth = halfWidth;
            const float border = 0.2f;
            mark._outer = mark.Part(PrimitiveType.Cube, outer, 0.025f, new Vector3(2f * (halfWidth + border), 0.02f, length + border * 2f));
            mark._outer.transform.localPosition += Vector3.forward * length * 0.5f;
            mark._fill = mark.Part(PrimitiveType.Cube, fill, 0.045f, Vector3.one * 0.05f);
            mark.Refresh();
            return mark;
        }

        private static EarthMark Create(string name, Vector3 position, Quaternion rotation, float duration, float hold)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(position + Vector3.up * ((_serial++ % 10) * 0.002f), rotation);
            var mark = go.AddComponent<EarthMark>();
            mark._duration = Mathf.Max(0.05f, duration);
            mark._hold = hold;
            mark._block = new MaterialPropertyBlock();
            return mark;
        }

        private Renderer Part(PrimitiveType type, Material material, float height, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * height;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (material != null)
                renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void Update()
        {
            _time += Time.deltaTime;
            Refresh();
            if (_time >= _duration + _hold)
                Destroy(gameObject);
        }

        private void Refresh()
        {
            float p = Progress;
            float grow = 1f - (1f - p) * (1f - p);
            if (_shape == Shape.Disc)
            {
                float d = 2f * _radius * Mathf.Max(0.05f, grow);
                _fill.transform.localScale = new Vector3(d, 0.01f, d);
            }
            else
            {
                float length = _length * Mathf.Max(0.02f, grow);
                _fill.transform.localScale = new Vector3(2f * _halfWidth * 0.8f, 0.02f, length);
                _fill.transform.localPosition = new Vector3(0f, 0.045f, length * 0.5f);
            }

            Color fill = _fillColor;
            if (p > 0.82f && !_safe)
                fill = Color.Lerp(_fillColor, _flashColor, 0.5f + 0.5f * Mathf.Sin(_time * 40f));
            // После удара (hold) — сжимается и исчезает (материал непрозрачный: затемнение дало бы чёрное пятно)
            float fade = _hold > 0f && _time > _duration ? 1f - Mathf.Clamp01((_time - _duration) / _hold) : 1f;
            fade = fade * fade * (3f - 2f * fade);
            transform.localScale = _shape == Shape.Disc ? new Vector3(fade, 1f, fade) : new Vector3(fade, 1f, 1f);
            SetColor(_fill, fill);
            SetColor(_outer, _outerColor * Mathf.Clamp01(p * 6f));
        }

        private void SetColor(Renderer target, Color color)
        {
            _block.Clear();
            _block.SetColor(BaseColorId, color);
            target.SetPropertyBlock(_block);
        }
    }
}
