using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Учебный кристалл/мишень: парит и вращается, мигает от ударов,
    /// разлетается искрами при разрушении.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class BreakableTarget : MonoBehaviour
    {
        [SerializeField] private Transform visual;
        [SerializeField] private Color sparkColor = new(0.8f, 0.9f, 1f);
        [SerializeField] private float spinSpeed = 60f;

        private Health _health;
        private Vector3 _baseScale = Vector3.one;
        private Vector3 _basePosition;
        private float _phase;

        private void Awake()
        {
            _health = GetComponent<Health>();
            if (visual != null)
            {
                _baseScale = visual.localScale;
                _basePosition = visual.localPosition;
            }
            _phase = Random.value * 10f;
        }

        private void OnEnable()
        {
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
        }

        private void OnDisable()
        {
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
        }

        private void Update()
        {
            if (visual == null || !_health.IsAlive)
                return;

            visual.localPosition = _basePosition + Vector3.up * (Mathf.Sin(Time.time * 1.6f + _phase) * 0.2f);
            visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
            visual.localScale = Vector3.Lerp(visual.localScale, _baseScale, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }

        private void OnDamaged(DamageInfo info)
        {
            if (visual != null)
                visual.localScale = _baseScale * 1.25f;
            ImpactVfx.Hit(info.HitPoint, info.Direction, sparkColor, 6);
        }

        private void OnDied()
        {
            Vector3 center = visual != null ? visual.position : transform.position + Vector3.up;
            ImpactVfx.Hit(center, Vector3.up, sparkColor, 30);
            ImpactVfx.Dust(transform.position, 0.8f, 6);
            ScreenFx.Pulse(radial: 0.06f, split: 4f, duration: 0.3f, worldCenter: center);
            TopDownCamera.Shake(0.25f);

            if (visual != null)
                visual.gameObject.SetActive(false);
            foreach (var collider in GetComponentsInChildren<Collider>())
                collider.enabled = false;
        }
    }
}
