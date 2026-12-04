using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Точка, где живёт душа. Держит неактивный шаблон призрака (Ghost + GhostSoul, настроен сборщиком этажа)
    /// и выпускает из него живого призрака: сразу при старте и снова через respawnDelay после того,
    /// как прежний вселился в героиню.
    /// </summary>
    public class GhostSoulSpawner : MonoBehaviour
    {
        [Tooltip("Неактивный настроенный призрак — копируется при появлении.")]
        [SerializeField] private GameObject template;
        [SerializeField] private float respawnDelay = 25f;

        private float _respawnAt = -1f;

        private void Start()
        {
            if (template != null)
                template.SetActive(false);
            Spawn(false);
        }

        public void Respawn() => _respawnAt = Time.time + respawnDelay;

        private void Update()
        {
            if (_respawnAt > 0f && Time.time >= _respawnAt)
            {
                _respawnAt = -1f;
                Spawn(true);
            }
        }

        private void Spawn(bool effects)
        {
            if (template == null)
                return;
            // Ghost берёт точку блуждания из позиции в Awake — ставим до включения
            var ghost = Instantiate(template, transform.position, Quaternion.identity, transform);
            ghost.name = template.name.Replace("(Template)", "").Trim();
            ghost.SetActive(true);
            if (ghost.TryGetComponent<GhostSoul>(out var soul))
                soul.Init(this);
            if (effects)
            {
                var c = transform.position + Vector3.up * 2f;
                GlowFx.Ring(c, Vector3.zero, 0.2f, 1.6f, new Color(0.8f, 0.95f, 1f) * 2f, 0.4f);
                ImpactVfx.Hit(c, Vector3.up, new Color(0.8f, 0.95f, 1f), 8);
            }
        }
    }
}
