using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Кусок желе после взрыва слизня: летит, кувыркается, пружинисто отскакивает,
    /// потом «тает» — расплывается лужицей и исчезает.
    /// Создаётся из кода: JellyChunk.Spawn(...).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class JellyChunk : MonoBehaviour
    {
        private const float MeltDuration = 0.9f;
        private const float KillY = -40f;

        private static readonly int WobbleId = Shader.PropertyToID("_WobbleAmount");
        private static PhysicsMaterial _bouncy;
        private static float _nextSplashTime;

        private Rigidbody _body;
        private Renderer _renderer;
        private MaterialPropertyBlock _block;
        private Color _color;
        private Vector3 _baseScale;
        private float _life;
        private float _melt = -1f;
        private bool _flatMelt;
        private float _squash;
        private float _wobble = 1.5f;

        /// <summary>Создать кусок желе с начальной скоростью. ignore — коллайдеры, сквозь которые он пролетает.</summary>
        public static JellyChunk Spawn(Vector3 position, Vector3 velocity, float size, Mesh mesh, Material material,
            Color color, float lifetime, params Collider[] ignore)
        {
            var go = new GameObject("JellyChunk");
            go.transform.SetPositionAndRotation(position, Random.rotationUniform);
            go.transform.localScale = Vector3.one * size;

            go.AddComponent<MeshFilter>().sharedMesh = mesh != null ? mesh : Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var collider = go.AddComponent<BoxCollider>();
            collider.size = Vector3.one * 0.9f;
            collider.sharedMaterial = Bouncy;
            if (ignore != null)
            {
                foreach (var other in ignore)
                    if (other != null)
                        Physics.IgnoreCollision(collider, other);
            }

            var body = go.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(0.05f, size * size * size * 2f);
            body.linearDamping = 0.15f;
            body.angularDamping = 0.6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.linearVelocity = velocity;
            body.angularVelocity = Random.insideUnitSphere * 14f;

            var chunk = go.AddComponent<JellyChunk>();
            chunk._color = color;
            chunk._life = lifetime;
            return chunk;
        }

        private static PhysicsMaterial Bouncy
        {
            get
            {
                if (_bouncy == null)
                {
                    _bouncy = new PhysicsMaterial("Jelly")
                    {
                        bounciness = 0.45f,
                        dynamicFriction = 0.6f,
                        staticFriction = 0.7f,
                        bounceCombine = PhysicsMaterialCombine.Maximum,
                    };
                }
                return _bouncy;
            }
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _renderer = GetComponent<Renderer>();
            _block = new MaterialPropertyBlock();
        }

        private void Start()
        {
            _baseScale = transform.localScale;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (transform.position.y < KillY)
            {
                Destroy(gameObject);
                return;
            }

            if (_melt < 0f)
            {
                _life -= dt;
                if (_life <= 0f)
                    BeginMelt();
            }

            if (_melt >= 0f)
            {
                _melt += dt / MeltDuration;
                float k = Mathf.Clamp01(_melt);
                if (_flatMelt)
                {
                    // Растекается лужицей и уходит в пол
                    transform.localScale = Vector3.Scale(_baseScale, new Vector3(1f + 0.8f * k, Mathf.Lerp(1f, 0.04f, k), 1f + 0.8f * k));
                    transform.position += Vector3.down * (0.25f * dt);
                }
                else
                {
                    transform.localScale = _baseScale * (1f - k);
                }

                if (k >= 1f)
                {
                    ImpactVfx.Dust(transform.position, 0.3f, 2);
                    Destroy(gameObject);
                    return;
                }
            }
            else if (_squash > 0f)
            {
                // Пружинистый отскок: сплющился — расправился
                float s = Mathf.Sin(_squash * Mathf.PI) * 0.35f;
                transform.localScale = Vector3.Scale(_baseScale, new Vector3(1f + s, 1f - s, 1f + s));
                _squash = Mathf.Max(0f, _squash - dt * 5f);
            }

            _wobble = Mathf.MoveTowards(_wobble, 0.4f, dt * 0.8f);
            _renderer.GetPropertyBlock(_block);
            _block.SetFloat(WobbleId, _wobble);
            _renderer.SetPropertyBlock(_block);
        }

        private void BeginMelt()
        {
            _melt = 0f;
            _baseScale = transform.localScale;

            // На полу — растекается, в воздухе — просто тает
            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out var hit, 1.5f,
                    ~0, QueryTriggerInteraction.Ignore) && hit.collider.gameObject != gameObject)
            {
                _flatMelt = true;
                _body.isKinematic = true;
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                transform.position = hit.point + Vector3.up * (_baseScale.y * 0.45f);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            float speed = collision.relativeVelocity.magnitude;
            if (speed < 3f || _melt >= 0f)
                return;

            _squash = 1f;
            _wobble = Mathf.Max(_wobble, 1.2f);

            // Брызги — не чаще пары раз за кадр на все куски
            if (Time.time >= _nextSplashTime && collision.contactCount > 0)
            {
                _nextSplashTime = Time.time + 0.03f;
                var contact = collision.GetContact(0);
                ImpactVfx.Hit(contact.point, contact.normal, _color, Mathf.Clamp(Mathf.RoundToInt(speed * 0.4f), 2, 6));
            }
        }
    }
}
