using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Сгусток паутины, пущенный навесом: летит дугой в точку на полу, бьёт по площади и оставляет липкую сеть.
    /// </summary>
    public class SpiderWebGlob : MonoBehaviour
    {
        private Vector3 _from, _to;
        private float _time, _t, _arc;
        private float _radius, _damage, _patchRadius, _patchLife, _slow;
        private Material _material;
        private TestPlayer _player;
        private GameObject _owner;

        public static void Launch(Vector3 from, Vector3 to, float flightTime, float arc, float radius, float damage,
            float patchRadius, float patchLife, float slow, Material material, TestPlayer player, GameObject owner)
        {
            var go = new GameObject("WebGlob");
            go.transform.position = from;
            go.transform.localScale = Vector3.one * 0.9f;
            go.AddComponent<MeshFilter>().sharedMesh = VfxMeshes.Sphere;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var glob = go.AddComponent<SpiderWebGlob>();
            glob._from = from;
            glob._to = to;
            glob._time = Mathf.Max(0.1f, flightTime);
            glob._arc = arc;
            glob._radius = radius;
            glob._damage = damage;
            glob._patchRadius = patchRadius;
            glob._patchLife = patchLife;
            glob._slow = slow;
            glob._material = material;
            glob._player = player;
            glob._owner = owner;
        }

        private void Update()
        {
            _t += Time.deltaTime / _time;
            float t = Mathf.Min(1f, _t);
            Vector3 p = Vector3.Lerp(_from, _to, t) + Vector3.up * (4f * _arc * t * (1f - t));
            transform.position = p;
            // Тянется по ходу полёта и дрожит
            float wob = 1f + Mathf.Sin(Time.time * 30f) * 0.08f;
            transform.localScale = new Vector3(0.9f * wob, 0.9f / wob, 1.1f);
            if (t < 1f)
                return;

            Splat();
            Destroy(gameObject);
        }

        private void Splat()
        {
            ImpactVfx.Hit(_to + Vector3.up * 0.2f, Vector3.up, new Color(0.9f, 0.92f, 0.95f), 12);
            ImpactVfx.Dust(_to, _radius * 0.7f, 6);
            GlowFx.Ring(_to + Vector3.up * 0.05f, Vector3.up, 0.3f, _radius, new Color(0.85f, 0.9f, 1f), 0.25f);
            TopDownCamera.Shake(0.15f);

            if (_player != null && !_player.IsDead && _player.Health != null)
            {
                Vector3 d = _player.transform.position - _to;
                float dy = d.y;
                d.y = 0f;
                if (Mathf.Abs(dy) < 2f && d.magnitude < _radius)
                {
                    Vector3 dir = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
                    _player.Health.TakeDamage(new DamageInfo(_damage, _owner, Team.Enemy, _player.transform.position + Vector3.up, dir));
                }
            }
            SpiderWebPatch.Spawn(_to, _patchRadius, _patchLife, _slow, _material, _player);
        }
    }
}
