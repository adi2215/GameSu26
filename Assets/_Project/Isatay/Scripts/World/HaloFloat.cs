using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Нимб над головой Хранителя: медленно вращается, покачивается вверх-вниз и чуть наклоняется.
    /// Яркость эмиссии мягко «дышит» (через MaterialPropertyBlock, общий материал не меняется).
    /// </summary>
    public class HaloFloat : MonoBehaviour
    {
        [SerializeField] private float spinSpeed = 25f;
        [SerializeField] private float bobHeight = 0.06f;
        [SerializeField] private float bobSpeed = 1.3f;
        [SerializeField] private float tilt = 6f;
        [SerializeField, ColorUsage(false, true)] private Color glow = new(0.55f, 0.95f, 1f, 1f);
        [SerializeField] private float glowMin = 2.5f;
        [SerializeField] private float glowMax = 4.5f;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private Vector3 _base;
        private float _phase;
        private Renderer _renderer;
        private MaterialPropertyBlock _block;

        private void Awake()
        {
            _base = transform.localPosition;
            _phase = Random.value * 10f;
            _renderer = GetComponent<Renderer>();
            _block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            float t = Time.time + _phase;
            transform.localPosition = _base + Vector3.up * (Mathf.Sin(t * bobSpeed) * bobHeight);
            transform.localRotation = Quaternion.Euler(Mathf.Sin(t * 0.7f) * tilt, t * spinSpeed, Mathf.Cos(t * 0.5f) * tilt);
            if (_renderer != null)
            {
                float k = Mathf.Lerp(glowMin, glowMax, 0.5f + 0.5f * Mathf.Sin(t * 2.1f));
                _renderer.GetPropertyBlock(_block);
                _block.SetColor(EmissionId, glow * k);
                _renderer.SetPropertyBlock(_block);
            }
        }
    }
}
