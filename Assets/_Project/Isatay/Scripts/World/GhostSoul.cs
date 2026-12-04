using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Душа-призрак, которая сама тянется к героине: когда Вела подходит ближе magnetRadius,
    /// призрак (Adilet.Ghost) коротко кружит вокруг неё, вселяется и добавляет немного силы ульте (SoulCharge).
    /// Нажимать ничего не нужно. Если шкала уже полна (с учётом душ, которые летят), призрак остаётся ждать.
    /// Потом на его месте появляется новый (GhostSoulSpawner). Висит на том же объекте, что и Ghost.
    /// </summary>
    [RequireComponent(typeof(Ghost))]
    public class GhostSoul : MonoBehaviour
    {
        [Tooltip("Сколько силы ульты даёт одна душа (1 = полная шкала).")]
        [SerializeField] private float amount = 0.1f;
        [SerializeField] private float magnetRadius = 4.5f;
        [Tooltip("Случайная задержка перед рывком — души из кучки тянутся не разом, а вереницей.")]
        [SerializeField] private Vector2 delay = new(0f, 0.6f);
        [SerializeField] private Vector2 orbitTime = new(0.25f, 0.7f);

        private Ghost _ghost;
        private GhostSoulSpawner _spawner;
        private Transform _player;
        private float _goAt = -1f;
        private bool _given;
        private static float _nextFullHint;

        public void Init(GhostSoulSpawner spawner) => _spawner = spawner;

        private void Awake() => _ghost = GetComponent<Ghost>();

        private void Start()
        {
            var p = FindAnyObjectByType<TestPlayer>();
            if (p != null)
                _player = p.transform;
        }

        private void Update()
        {
            if (_given || _player == null || SoulCharge.Instance == null)
                return;

            if (_goAt < 0f)
            {
                Vector3 d = _player.position - transform.position;
                if (Mathf.Abs(d.y) > 6f)
                    return;
                d.y = 0f;
                if (d.magnitude > magnetRadius)
                    return;
                // Место в шкале занимаем сразу — чтобы кучка не «перелила» ульту
                if (!SoulCharge.Instance.Reserve(amount))
                {
                    // Шкала полна (или идёт супер-атака) — душа ждёт. Объясняем, почему она не летит
                    if (SoulCharge.Instance.IsFull && Time.unscaledTime >= _nextFullHint)
                    {
                        _nextFullHint = Time.unscaledTime + 12f;
                        GameHud.ShowHint("Сила душ полна — потрать её супер-атакой [Q], и души снова потянутся", 3.5f);
                    }
                    return;
                }
                _goAt = Time.time + Random.Range(delay.x, delay.y);
                return;
            }

            if (Time.time < _goAt)
                return;

            _given = true;
            var spawner = _spawner;
            float value = amount;
            _ghost.GiveSoul(_player, Random.Range(orbitTime.x, orbitTime.y), () =>
            {
                if (SoulCharge.Instance != null)
                    SoulCharge.Instance.AddSoul(value);
                if (spawner != null)
                    spawner.Respawn();
            });
        }

        private void OnDestroy()
        {
            // Зарезервировал, но не долетел (сцена выгружается) — вернуть место
            if (_goAt >= 0f && !_given && SoulCharge.Instance != null)
                SoulCharge.Instance.Unreserve(amount);
        }
    }
}
