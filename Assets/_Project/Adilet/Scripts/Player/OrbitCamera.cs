using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Орбитальная камера от третьего лица: мышь/правый стик вращают,
    /// колесо приближает, камера не проходит сквозь стены.
    /// Esc освобождает курсор, клик по окну игры снова его захватывает.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 pivotOffset = new(0f, 1.5f, 0f);

        [Header("Дистанция")]
        [SerializeField] private float distance = 6f;
        [SerializeField] private float minDistance = 2f;
        [SerializeField] private float maxDistance = 12f;
        [SerializeField] private float zoomStep = 1f;

        [Header("Вращение")]
        [SerializeField] private float mouseSensitivity = 0.15f; // градусов на пиксель
        [SerializeField] private float stickSpeed = 160f;         // градусов в секунду
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 75f;
        [SerializeField] private bool invertY;

        [Header("Сглаживание и коллизии")]
        [SerializeField] private float followSharpness = 20f;
        [SerializeField] private LayerMask collisionMask = ~0;
        [SerializeField] private float collisionRadius = 0.25f;

        [SerializeField] private bool lockCursor = true;

        private InputAction _lookMouse, _lookStick, _zoom;
        private float _yaw;
        private float _pitch = 15f;
        private float _currentDistance;
        private Vector3 _pivot;

        public Transform Target => target;

        public void SetTarget(Transform newTarget, bool snap = true)
        {
            target = newTarget;
            if (snap && target != null)
                _pivot = target.position + pivotOffset;
        }

        private void Awake()
        {
            _lookMouse = TestInput.CreateValue("LookMouse", "Vector2", "<Mouse>/delta");
            _lookStick = TestInput.CreateValue("LookStick", "Vector2", "<Gamepad>/rightStick");
            _zoom = TestInput.CreateValue("Zoom", "Axis", "<Mouse>/scroll/y");

            _yaw = transform.eulerAngles.y;
            _currentDistance = distance;
            if (target != null)
                _pivot = target.position + pivotOffset;
        }

        private void OnEnable()
        {
            _lookMouse.Enable();
            _lookStick.Enable();
            _zoom.Enable();
            if (lockCursor)
                SetCursorLocked(true);
        }

        private void OnDisable()
        {
            _lookMouse.Disable();
            _lookStick.Disable();
            _zoom.Disable();
            SetCursorLocked(false);
        }

        private void OnDestroy()
        {
            _lookMouse?.Dispose();
            _lookStick?.Dispose();
            _zoom?.Dispose();
        }

        private void LateUpdate()
        {
            HandleCursor();

            if (target == null)
                return;

            float dt = Time.deltaTime;

            // Вращение
            Vector2 look = Vector2.zero;
            if (!lockCursor || Cursor.lockState == CursorLockMode.Locked)
                look += _lookMouse.ReadValue<Vector2>() * mouseSensitivity;
            look += _lookStick.ReadValue<Vector2>() * (stickSpeed * dt);

            _yaw += look.x;
            _pitch += invertY ? look.y : -look.y;
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);

            // Зум колесом (знак, а не величина: на разных системах шаг колеса разный)
            float scroll = _zoom.ReadValue<float>();
            if (Mathf.Abs(scroll) > 0.01f)
                distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomStep, minDistance, maxDistance);

            // Следование за целью
            Vector3 desiredPivot = target.position + pivotOffset;
            _pivot = Vector3.Lerp(_pivot, desiredPivot, 1f - Mathf.Exp(-followSharpness * dt));

            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 back = rotation * Vector3.back;

            // Не даём камере уйти в стену
            float allowed = distance;
            if (Physics.SphereCast(_pivot, collisionRadius, back, out RaycastHit hit, distance,
                    collisionMask, QueryTriggerInteraction.Ignore))
            {
                allowed = Mathf.Max(0.3f, hit.distance);
            }

            // К стене прижимаемся сразу, отходим от неё плавно
            _currentDistance = allowed < _currentDistance
                ? allowed
                : Mathf.Lerp(_currentDistance, allowed, 1f - Mathf.Exp(-8f * dt));

            transform.SetPositionAndRotation(_pivot + back * _currentDistance, rotation);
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
    }
}
