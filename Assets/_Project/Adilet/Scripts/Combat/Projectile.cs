using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Снаряд без физики: каждый кадр проверяет путь SphereCast'ом и бьёт первое IDamageable
    /// чужой стороны. Подходит и для выстрелов игрока, и для плевков босса.
    /// Создаётся из кода: Projectile.Spawn(...).
    /// </summary>
    public class Projectile : MonoBehaviour
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private Transform _ownerRoot;
        private GameObject _owner;
        private Team _team;
        private Vector3 _velocity;
        private float _damage;
        private float _radius;
        private float _life;
        private Color _impactColor;
        private Vector3 _spin;

        public static Projectile Spawn(Vector3 position, Vector3 velocity, GameObject owner, Team team, float damage,
            float radius, float lifetime, Material material, Material trailMaterial, Color impactColor, Vector3 size,
            Mesh mesh = null, bool spin = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Projectile";
            Destroy(go.GetComponent<Collider>());

            go.transform.SetPositionAndRotation(position,
                velocity.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(velocity) : Quaternion.identity);
            go.transform.localScale = size;

            if (mesh != null)
                go.GetComponent<MeshFilter>().sharedMesh = mesh;

            var renderer = go.GetComponent<Renderer>();
            if (material != null)
                renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            if (trailMaterial != null)
            {
                var trail = go.AddComponent<TrailRenderer>();
                trail.sharedMaterial = trailMaterial;
                trail.time = 0.12f;
                trail.widthMultiplier = Mathf.Max(size.x, size.y) * 0.9f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                trail.colorGradient = gradient;
            }

            var projectile = go.AddComponent<Projectile>();
            projectile._owner = owner;
            projectile._ownerRoot = owner != null ? owner.transform.root : null;
            projectile._team = team;
            projectile._velocity = velocity;
            projectile._damage = damage;
            projectile._radius = radius;
            projectile._life = lifetime;
            projectile._impactColor = impactColor;
            projectile._spin = spin ? Random.onUnitSphere * 360f : Vector3.zero;
            return projectile;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Vector3 step = _velocity * dt;
            float distance = step.magnitude;

            if (distance > 0.0001f)
            {
                Vector3 direction = step / distance;
                int count = Physics.SphereCastNonAlloc(transform.position, _radius, direction, Hits, distance,
                    ~0, QueryTriggerInteraction.Ignore);

                float best = float.MaxValue;
                int bestIndex = -1;
                for (int i = 0; i < count; i++)
                {
                    var hit = Hits[i];
                    if (_ownerRoot != null && hit.collider.transform.root == _ownerRoot)
                        continue;
                    if (hit.distance < best)
                    {
                        best = hit.distance;
                        bestIndex = i;
                    }
                }

                if (bestIndex >= 0)
                {
                    Impact(Hits[bestIndex], direction);
                    return;
                }
            }

            transform.position += step;
            if (_spin != Vector3.zero)
                transform.Rotate(_spin * dt, Space.Self);

            _life -= dt;
            if (_life <= 0f)
            {
                ImpactVfx.Hit(transform.position, Vector3.up, _impactColor, 4);
                Destroy(gameObject);
            }
        }

        private void Impact(RaycastHit hit, Vector3 direction)
        {
            Vector3 point = hit.point == Vector3.zero ? transform.position : hit.point;

            var target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null && target.IsAlive && target.Team != _team)
                target.TakeDamage(new DamageInfo(_damage, _owner, _team, point, direction));

            ImpactVfx.Hit(point, -direction, _impactColor, 10);
            Destroy(gameObject);
        }
    }
}
