using System;
using System.Collections.Generic;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Зона удара. Выключена по умолчанию; атака включает её на короткое окно.
    /// За одно включение бьёт каждую цель только один раз и не бьёт свою сторону.
    /// Повесь на дочерний объект с коллайдером (Box/Sphere/Capsule).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [RequireComponent(typeof(Rigidbody))]
    public class Hitbox : MonoBehaviour
    {
        [SerializeField] private Team ownerTeam = Team.Neutral;
        [SerializeField, Min(0f)] private float damage = 10f;

        [Tooltip("Кто наносит удар. Если пусто — корень иерархии.")]
        [SerializeField] private GameObject owner;

        public event Action<IDamageable, DamageInfo> Hit;

        public bool IsActive { get; private set; }

        private Collider _collider;
        private readonly HashSet<IDamageable> _alreadyHit = new();

        private void Reset()
        {
            // Настройки по умолчанию при добавлении компонента
            GetComponent<Collider>().isTrigger = true;
            var rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        private void Awake()
        {
            _collider = GetComponent<Collider>();
            _collider.isTrigger = true;

            // Кинематический Rigidbody гарантирует, что триггер сработает
            // и против CharacterController, и против обычных коллайдеров.
            var rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            if (owner == null)
                owner = transform.root.gameObject;

            Deactivate();
        }

        /// <summary>Включить хитбокс. Можно задать урон этой конкретной атаки.</summary>
        public void Activate(float? damageOverride = null)
        {
            if (damageOverride.HasValue)
                damage = damageOverride.Value;

            _alreadyHit.Clear();
            IsActive = true;
            _collider.enabled = true;
        }

        public void Deactivate()
        {
            IsActive = false;
            _collider.enabled = false;
            _alreadyHit.Clear();
        }

        public void SetTeam(Team team) => ownerTeam = team;

        private void OnTriggerEnter(Collider other) => TryHit(other);

        // Stay нужен на случай, если цель уже стояла внутри в момент включения
        private void OnTriggerStay(Collider other) => TryHit(other);

        private void TryHit(Collider other)
        {
            if (!IsActive)
                return;

            // Бьём только по «телу» (обычным коллайдерам), а не по чужим зонам удара
            if (other.isTrigger)
                return;

            var target = other.GetComponentInParent<IDamageable>();
            if (target == null || !target.IsAlive)
                return;

            // Не бить себя и свою сторону
            if (other.transform.root.gameObject == owner || target.Team == ownerTeam)
                return;

            if (!_alreadyHit.Add(target))
                return;

            Vector3 from = owner.transform.position;
            Vector3 hitPoint = other.bounds.ClosestPoint(transform.position);
            Vector3 direction = other.transform.position - from;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : owner.transform.forward;

            var info = new DamageInfo(damage, owner, ownerTeam, hitPoint, direction);
            target.TakeDamage(info);
            Hit?.Invoke(target, info);
        }

        private void OnDrawGizmos()
        {
            if (_collider == null)
                _collider = GetComponent<Collider>();
            if (_collider == null)
                return;

            Gizmos.color = IsActive ? new Color(1f, 0.2f, 0.2f, 0.5f) : new Color(1f, 0.6f, 0.2f, 0.15f);
            Gizmos.matrix = transform.localToWorldMatrix;

            switch (_collider)
            {
                case BoxCollider box:
                    Gizmos.DrawCube(box.center, box.size);
                    break;
                case SphereCollider sphere:
                    Gizmos.DrawSphere(sphere.center, sphere.radius);
                    break;
                default:
                    Gizmos.matrix = Matrix4x4.identity;
                    Gizmos.DrawCube(_collider.bounds.center, _collider.bounds.size);
                    break;
            }
        }
    }
}
