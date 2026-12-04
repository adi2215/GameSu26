using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Душа, которую можно собрать (вешается на призрака): когда героиня подходит ближе magnetRadius,
    /// призрак сам к ней тянется — коротко кружит, вселяется (Ghost.GiveSoul) и добавляет душу в копилку (SoulBank).
    /// Нажимать ничего не нужно. В катсценах не тянется. Как у душ второго этажа, только души копятся на дары.
    /// </summary>
    [RequireComponent(typeof(Ghost))]
    public class SoulPickup : MonoBehaviour
    {
        [SerializeField] private int value = 1;
        [SerializeField] private float magnetRadius = 4.5f;
        [Tooltip("Случайная задержка перед рывком — из кучки души тянутся вереницей.")]
        [SerializeField] private Vector2 delay = new(0f, 0.4f);
        [SerializeField] private Vector2 orbitTime = new(0.25f, 0.6f);

        private Ghost _ghost;
        private TestPlayer _player;
        private float _goAt = -1f;
        private bool _given;

        private void Awake() => _ghost = GetComponent<Ghost>();

        private void Start() => _player = FindAnyObjectByType<TestPlayer>();

        private void Update()
        {
            if (_given || _player == null || !_ghost.IsWandering || _ghost.GuidePoint.HasValue)
                return;

            // В катсценах и диалогах души ждут
            if (!_player.InputEnabled || _player.IsDead)
            {
                _goAt = -1f;
                return;
            }

            if (_goAt < 0f)
            {
                Vector3 d = _player.transform.position - transform.position;
                if (Mathf.Abs(d.y) > 6f)
                    return;
                d.y = 0f;
                if (d.magnitude <= magnetRadius)
                    _goAt = Time.time + Random.Range(delay.x, delay.y);
                return;
            }

            if (Time.time < _goAt)
                return;

            _given = true;
            int amount = value;
            _ghost.GiveSoul(_player.transform, Random.Range(orbitTime.x, orbitTime.y), () => SoulBank.Add(amount));
        }
    }
}
