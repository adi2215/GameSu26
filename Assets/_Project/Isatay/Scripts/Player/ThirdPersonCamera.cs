using UnityEngine;
using UnityEngine.InputSystem;

namespace Isatay
{
    /// <summary>
    /// Камера от третьего лица: вращается мышью / правым стиком (Player/Look),
    /// колесо мыши приближает, не проходит сквозь стены.
    /// Esc освобождает курсор, клик снова захватывает.
    /// </summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 pivotOffset = new(0f, 1.6f, 0f);

        [Header("Дистанция")]
        [SerializeField] private float distance = 5f;
        [SerializeField] private float minDistance = 1.5f;
        [SerializeField] private float maxDistance = 10f;
        [SerializeField] private float zoomStep = 0.5f;

        [Header("Вращение")]
        [Tooltip("Градусов на пиксель движения мыши.")]
        [SerializeField] private float mouseSensitivity = 0.12f;
        [Tooltip("Градусов в секунду при полном отклонении стика.")]
        [SerializeField] private float stickSpeed = 180f;
        [SerializeField] private float minPitch = -30f;
        [SerializeField] private float maxPitch = 70f;
        [SerializeField] private bool invertY;

        [Header("Сглаживание и коллизии")]
        [SerializeField] private float followSharpness = 15f;
        [SerializeField] private LayerMask collisionMask = ~0;
        [SerializeField] private float collisionRadius = 0.2f;

        [SerializeField] private bool lockCursor = true;

        private InputAction _look;
        private float _yaw;
        private float _pitch = 15f;
        private float _currentDistance;
        private Vector3 _pivot;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private void Awake()
        {
            _look = InputSystem.actions != null ? InputSystem.actions.FindAction("Player/Look") : null;
            _currentDistance = distance;

            Vector3 euler = transform.eulerAngles;
            _yaw = euler.y;
        }

        private void OnEnable()
        {
            _look?.Enable();
            if (lockCursor)
                SetCursorLocked(true);
        }

        private void OnDisable()
        {
            SetCursorLocked(false);
        }

        private void Start()
        {
            if (target != null)
            {
                _yaw = target.eulerAngles.y;
                _pivot = target.position + pivotOffset;
            }
        }

        private void Update()
        {
            HandleCursor();
        }

        private void LateUpdate()
        {
            if (target == null)
                return;

            float dt = Time.deltaTime;
            bool cursorFree = lockCursor && Cursor.lockState != CursorLockMode.Locked;

            if (!cursorFree)
                ReadLook(dt);

            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomStep, minDistance, maxDistance);
            }

            Vector3 desiredPivot = target.position + pivotOffset;
            _pivot = Vector3.Lerp(_pivot, desiredPivot, 1f - Mathf.Exp(-followSharpness * dt));

            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 back = rotation * Vector3.back;

            // Не даём камере уйти за стену
            float wanted = distance;
            int count = Physics.SphereCastNonAlloc(_pivot, collisionRadius, back, _hits, distance,
                collisionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                // Сам персонаж камеру не заслоняет
                if (_hits[i].transform.IsChildOf(target))
                    continue;
                wanted = Mathf.Min(wanted, Mathf.Max(0.3f, _hits[i].distance));
            }

            // Приближаемся сразу, отъезжаем плавно
            _currentDistance = wanted < _currentDistance
                ? wanted
                : Mathf.Lerp(_currentDistance, wanted, 1f - Mathf.Exp(-6f * dt));

            transform.SetPositionAndRotation(_pivot + back * _currentDistance, rotation);
        }

        private void ReadLook(float dt)
        {
            if (_look == null)
                return;

            Vector2 value = _look.ReadValue<Vector2>();
            bool fromPointer = _look.activeControl?.device is Pointer;

            // Мышь даёт смещение в пикселях за кадр, стик — значение -1..1
            Vector2 delta = fromPointer ? value * mouseSensitivity : value * (stickSpeed * dt);

            _yaw += delta.x;
            _pitch += invertY ? delta.y : -delta.y;
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
        }

        private void HandleCursor()
        {
            if (!lockCursor)
                return;

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                SetCursorLocked(false);
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
                SetCursorLocked(true);
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            if (target != null)
                _pivot = target.position + pivotOffset;
        }
    }
}
