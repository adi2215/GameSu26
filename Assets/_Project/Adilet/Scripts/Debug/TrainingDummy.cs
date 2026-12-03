using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Манекен для проверки ударов: пишет урон в Console, мигает при попадании
    /// и оживает через пару секунд после смерти.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class TrainingDummy : MonoBehaviour
    {
        [SerializeField] private float respawnDelay = 2f;
        [SerializeField] private Renderer flashRenderer;
        [SerializeField] private Color flashColor = Color.white;
        [SerializeField] private float flashTime = 0.1f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Health _health;
        private MaterialPropertyBlock _block;
        private float _flashTimer;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _block = new MaterialPropertyBlock();
            if (flashRenderer == null)
                flashRenderer = GetComponentInChildren<Renderer>();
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
            if (_flashTimer <= 0f)
                return;

            _flashTimer -= Time.deltaTime;
            if (_flashTimer <= 0f && flashRenderer != null)
            {
                _block.Clear();
                flashRenderer.SetPropertyBlock(_block);
            }
        }

        private void OnDamaged(DamageInfo info)
        {
            string source = info.Source != null ? info.Source.name : "неизвестно";
            Debug.Log($"[{name}] -{info.Amount} HP от {source}. Осталось {_health.Current}/{_health.Max}");

            if (flashRenderer != null)
            {
                _block.SetColor(BaseColorId, flashColor);
                flashRenderer.SetPropertyBlock(_block);
                _flashTimer = flashTime;
            }
        }

        private void OnDied()
        {
            Debug.Log($"[{name}] уничтожен, оживёт через {respawnDelay} с");
            Invoke(nameof(Respawn), respawnDelay);
        }

        private void Respawn()
        {
            _health.ResetHealth();
        }
    }
}
