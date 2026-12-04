using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Паутина на героине: замедление в липких лужах и кокон (полностью обездвижена, не стреляет и не делает рывок).
    /// Вешается на героиню сам при первом попадании. Пишет в TestPlayer.MoveSpeedMultiplier / DashLocked / AttacksLocked
    /// только своё — если значение успел поменять кто-то другой (супер-атака Велы), не перетирает его.
    /// </summary>
    public class WebbedPlayer : MonoBehaviour
    {
        private TestPlayer _player;
        private int _slowFrame = -1;
        private float _slowFactor = 1f;
        private float _rootTimer;
        private float _appliedSpeed = 1f;
        private bool _appliedLock;
        private Transform _cocoon;
        private Material _cocoonMaterial;
        private float _cocoonShow;
        private static bool _hintedSlow, _hintedCocoon;

        public bool Rooted => _rootTimer > 0f;

        public static WebbedPlayer For(TestPlayer player)
        {
            if (player == null)
                return null;
            var w = player.GetComponent<WebbedPlayer>();
            if (w == null)
            {
                w = player.gameObject.AddComponent<WebbedPlayer>();
                w._player = player;
            }
            return w;
        }

        /// <summary>Героиня стоит в паутине в этом кадре.</summary>
        public void Slow(float factor)
        {
            if (_slowFrame != Time.frameCount)
            {
                _slowFrame = Time.frameCount;
                _slowFactor = factor;
            }
            else
                _slowFactor = Mathf.Min(_slowFactor, factor);
            if (!_hintedSlow)
            {
                _hintedSlow = true;
                GameHud.ShowHint("Паутина липнет к ногам — обходи белые сети.", 2.5f);
            }
        }

        /// <summary>Замотать в кокон на duration секунд.</summary>
        public void Root(float duration, Material material)
        {
            if (_player == null || _player.IsDead)
                return;
            _rootTimer = Mathf.Max(_rootTimer, duration);
            _cocoonMaterial = material;
            EnsureCocoon();
            _cocoonShow = 0f;
            ImpactVfx.Hit(transform.position + Vector3.up, Vector3.up, new Color(0.9f, 0.92f, 0.95f), 14);
            if (!_hintedCocoon)
            {
                _hintedCocoon = true;
                GameHud.ShowHint("Кокон! Уклоняйся от нити — она летит по красной полосе.", 3f);
            }
        }

        private void LateUpdate()
        {
            if (_player == null)
                _player = GetComponent<TestPlayer>();
            if (_player == null)
                return;
            float dt = Time.deltaTime;

            if (_rootTimer > 0f)
            {
                _rootTimer -= dt;
                if (_rootTimer <= 0f || _player.IsDead)
                    BreakFree();
            }

            bool rooted = _rootTimer > 0f;
            float speed = rooted ? 0f : _slowFrame == Time.frameCount ? _slowFactor : 1f;
            if (!Mathf.Approximately(speed, _appliedSpeed))
            {
                if (Mathf.Approximately(_player.MoveSpeedMultiplier, _appliedSpeed))
                    _player.MoveSpeedMultiplier = speed;
                _appliedSpeed = speed;
            }
            if (rooted != _appliedLock)
            {
                // Снимаем замок, только если его ставили мы (и никто не держит его сейчас сам)
                if (rooted || _player.DashLocked == _appliedLock)
                    _player.DashLocked = rooted;
                if (rooted || _player.AttacksLocked == _appliedLock)
                    _player.AttacksLocked = rooted;
                _appliedLock = rooted;
            }

            if (_cocoon != null)
            {
                bool show = rooted;
                if (_cocoon.gameObject.activeSelf != show)
                    _cocoon.gameObject.SetActive(show);
                if (show)
                {
                    _cocoonShow = Mathf.MoveTowards(_cocoonShow, 1f, dt * 8f);
                    float wobble = 1f + Mathf.Sin(Time.time * 22f) * 0.03f;
                    _cocoon.localScale = new Vector3(1.15f * wobble, 1.9f / wobble, 1.15f * wobble) * _cocoonShow;
                    _cocoon.position = transform.position + Vector3.up * 0.95f;
                    _cocoon.rotation = Quaternion.Euler(0f, Time.time * 40f, Mathf.Sin(Time.time * 9f) * 4f);
                }
            }
        }

        private void BreakFree()
        {
            _rootTimer = 0f;
            if (_cocoon != null && _cocoon.gameObject.activeSelf)
            {
                Vector3 p = transform.position + Vector3.up;
                ImpactVfx.Hit(p, Vector3.up, new Color(0.92f, 0.94f, 0.96f), 16);
                GlowFx.Ring(p, Vector3.up, 0.3f, 1.8f, new Color(0.9f, 0.95f, 1f), 0.3f);
            }
        }

        private void EnsureCocoon()
        {
            if (_cocoon != null)
                return;
            var go = new GameObject("WebCocoon");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = VfxMeshes.Sphere;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _cocoonMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _cocoon = go.transform;
            go.SetActive(false);
        }

        private void OnDisable()
        {
            if (_player == null)
                return;
            if (Mathf.Approximately(_player.MoveSpeedMultiplier, _appliedSpeed))
                _player.MoveSpeedMultiplier = 1f;
            if (_appliedLock)
            {
                _player.DashLocked = false;
                _player.AttacksLocked = false;
            }
            _appliedSpeed = 1f;
            _appliedLock = false;
            _rootTimer = 0f;
        }
    }
}
