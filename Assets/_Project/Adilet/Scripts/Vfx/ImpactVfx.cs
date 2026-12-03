using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Частицы ударов из любого места кода, без префабов:
    ///   ImpactVfx.Hit(точка, направление, цвет)  — искры-пиксели при попадании
    ///   ImpactVfx.Dust(точка, радиус, количество) — облачко пыли (рывок, приземление)
    ///   ImpactVfx.Ring(центр, радиус)             — кольцо пыли и искр (удар босса по земле)
    /// В сцене нужен один объект с этим компонентом и двумя ParticleSystem.
    /// Если его нет, вызовы просто ничего не делают.
    /// </summary>
    public class ImpactVfx : MonoBehaviour
    {
        [SerializeField] private ParticleSystem sparks;
        [SerializeField] private ParticleSystem dust;
        [SerializeField] private Color dustColor = new(0.62f, 0.68f, 0.8f, 0.55f);
        [SerializeField] private Color ringSparkColor = new(1f, 0.3f, 0.3f, 1f);

        private static ImpactVfx _instance;

        private void Awake() => _instance = this;

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        public static void Hit(Vector3 point, Vector3 direction, Color color, int count = 14)
        {
            if (_instance == null || _instance.sparks == null)
                return;

            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (direction + Random.insideUnitSphere * 0.9f + Vector3.up * 0.4f).normalized;
                emit.position = point;
                emit.velocity = dir * Random.Range(4f, 11f);
                emit.startColor = color;
                emit.startSize = Random.Range(0.06f, 0.16f);
                emit.startLifetime = Random.Range(0.25f, 0.55f);
                _instance.sparks.Emit(emit, 1);
            }
        }

        public static void Dust(Vector3 point, float radius, int count)
        {
            if (_instance == null || _instance.dust == null)
                return;

            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector2 offset = Random.insideUnitCircle * radius;
                Vector3 outward = new Vector3(offset.x, 0f, offset.y);
                emit.position = point + outward + Vector3.up * 0.3f;
                emit.velocity = outward.normalized * Random.Range(0.5f, 2f) + Vector3.up * Random.Range(0.3f, 1.2f);
                emit.startColor = _instance.dustColor;
                emit.startSize = Random.Range(0.8f, 1.8f);
                emit.startLifetime = Random.Range(0.6f, 1.2f);
                _instance.dust.Emit(emit, 1);
            }
        }

        public static void Ring(Vector3 center, float radius, float sparkChance = 0.5f)
        {
            if (_instance == null)
                return;

            int count = Mathf.Clamp(Mathf.RoundToInt(radius * 6f), 8, 60);
            var emit = new ParticleSystem.EmitParams();

            for (int i = 0; i < count; i++)
            {
                float angle = (i + Random.value * 0.5f) / count * Mathf.PI * 2f;
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 position = center + outward * radius + Vector3.up * 0.2f;

                if (_instance.dust != null)
                {
                    emit.position = position;
                    emit.velocity = outward * Random.Range(1.5f, 3.5f) + Vector3.up * Random.Range(0.5f, 1.5f);
                    emit.startColor = _instance.dustColor;
                    emit.startSize = Random.Range(1f, 2.2f);
                    emit.startLifetime = Random.Range(0.7f, 1.3f);
                    _instance.dust.Emit(emit, 1);
                }

                if (_instance.sparks != null && Random.value < sparkChance)
                {
                    emit.position = position;
                    emit.velocity = (outward + Vector3.up * Random.Range(0.8f, 2f)).normalized * Random.Range(4f, 9f);
                    emit.startColor = _instance.ringSparkColor;
                    emit.startSize = Random.Range(0.08f, 0.2f);
                    emit.startLifetime = Random.Range(0.4f, 0.8f);
                    _instance.sparks.Emit(emit, 1);
                }
            }
        }
    }
}
