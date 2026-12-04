using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Ловчая нить: летит прямо из пасти паука. Попала — героиню заматывает в кокон и подтягивает к пауку;
    /// нить держится, пока кокон цел. Промах — нить втягивается обратно.
    /// </summary>
    public class SpiderWebStrand : MonoBehaviour
    {
        private Transform _mouthSource;
        private SpiderBoss _spider;
        private Vector3 _dir, _tip;
        private float _speed, _range, _travelled;
        private float _hitRadius, _damage, _rootTime, _pull;
        private Material _cocoonMaterial;
        private TestPlayer _player;
        private LineRenderer _line;
        private enum State { Flying, Holding, Retracting }
        private State _state;
        private float _timer;

        public static void Shoot(SpiderBoss spider, Vector3 direction, float speed, float range, float hitRadius, float damage,
            float rootTime, float pull, Material lineMaterial, Material cocoonMaterial, TestPlayer player)
        {
            var go = new GameObject("WebStrand");
            var strand = go.AddComponent<SpiderWebStrand>();
            strand._spider = spider;
            strand._dir = new Vector3(direction.x, 0f, direction.z).normalized;
            strand._tip = spider.MouthPosition;
            strand._speed = speed;
            strand._range = range;
            strand._hitRadius = hitRadius;
            strand._damage = damage;
            strand._rootTime = rootTime;
            strand._pull = pull;
            strand._cocoonMaterial = cocoonMaterial;
            strand._player = player;

            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = lineMaterial;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.widthMultiplier = 0.09f;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            strand._line = line;
        }

        private void Update()
        {
            if (_spider == null)
            {
                Destroy(gameObject);
                return;
            }
            float dt = Time.deltaTime;
            _timer += dt;
            Vector3 mouth = _spider.MouthPosition;

            switch (_state)
            {
                case State.Flying:
                {
                    float step = _speed * dt;
                    Vector3 from = _tip;
                    // Нить летит на высоте груди героини
                    Vector3 next = _tip + _dir * step;
                    next.y = Mathf.MoveTowards(next.y, _spider.FloorY + 1.1f, step * 0.5f);
                    _tip = next;
                    _travelled += step;
                    if (TryHit(from, _tip))
                        break;
                    if (_travelled >= _range)
                    {
                        _state = State.Retracting;
                        _timer = 0f;
                    }
                    break;
                }
                case State.Holding:
                {
                    var webbed = _player != null ? WebbedPlayer.For(_player) : null;
                    _tip = _player != null ? _player.transform.position + Vector3.up * 1f : _tip;
                    if (webbed == null || !webbed.Rooted || _player.IsDead)
                    {
                        _state = State.Retracting;
                        _timer = 0f;
                    }
                    break;
                }
                case State.Retracting:
                {
                    _tip = Vector3.MoveTowards(_tip, mouth, _speed * 1.4f * dt);
                    if ((_tip - mouth).sqrMagnitude < 0.25f)
                    {
                        Destroy(gameObject);
                        return;
                    }
                    break;
                }
            }

            _line.SetPosition(0, mouth);
            _line.SetPosition(1, _tip);
            _line.widthMultiplier = _state == State.Holding ? 0.06f + 0.02f * Mathf.Sin(Time.time * 25f) : 0.09f;
        }

        private bool TryHit(Vector3 from, Vector3 to)
        {
            if (_player == null || _player.IsDead || _player.Health == null)
                return false;
            Vector3 p = _player.transform.position + Vector3.up * 1f;
            Vector3 seg = to - from;
            float k = seg.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - from, seg) / seg.sqrMagnitude) : 0f;
            Vector3 closest = from + seg * k;
            Vector3 d = p - closest;
            if (Mathf.Abs(d.y) > 1.6f)
                return false;
            d.y = 0f;
            if (d.magnitude > _hitRadius)
                return false;
            // Рывок с неуязвимостью проскакивает сквозь нить
            if (_player.IsDashing || _player.Health.Invulnerable)
                return false;

            // Подтягивает к пауку (направление урона — к пауку, иначе отброс от удара толкнёт прочь)
            Vector3 toSpider = _spider.transform.position - _player.transform.position;
            toSpider.y = 0f;
            Vector3 pullDir = toSpider.sqrMagnitude > 0.01f ? toSpider.normalized : -_dir;
            _player.Health.TakeDamage(new DamageInfo(_damage, _spider.gameObject, Team.Enemy, p, pullDir));
            WebbedPlayer.For(_player).Root(_rootTime, _cocoonMaterial);
            _player.Push(pullDir * _pull);
            TopDownCamera.Shake(0.35f);
            _state = State.Holding;
            _timer = 0f;
            _tip = p;
            return true;
        }
    }
}
