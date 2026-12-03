using UnityEngine;
using UnityEngine.InputSystem;

namespace Isatay
{
    /// <summary>
    /// Персонаж от третьего лица: бег относительно камеры, спринт, прыжок, гравитация.
    /// Управление берётся из InputSystem_Actions проекта (карта Player: Move, Jump, Sprint).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Движение")]
        [SerializeField] private float walkSpeed = 5f;
        [SerializeField] private float sprintSpeed = 8f;
        [Tooltip("Как быстро набирается и сбрасывается скорость.")]
        [SerializeField] private float acceleration = 40f;
        [Tooltip("Градусов в секунду.")]
        [SerializeField] private float turnSpeed = 720f;

        [Header("Прыжок и гравитация")]
        [SerializeField] private float jumpHeight = 1.4f;
        [SerializeField] private float gravity = -25f;
        [Tooltip("Прыжок ещё сработает, если сошёл с края недавно.")]
        [SerializeField] private float coyoteTime = 0.12f;
        [Tooltip("Нажатие прыжка чуть раньше приземления запоминается.")]
        [SerializeField] private float jumpBuffer = 0.12f;

        [Header("Ссылки")]
        [Tooltip("Камера, относительно которой идёт движение. Пусто = Camera.main.")]
        [SerializeField] private Transform cameraTransform;

        public Vector3 Velocity => _horizontalVelocity + Vector3.up * _verticalVelocity;
        public bool IsGrounded => _controller.isGrounded;

        /// <summary>Срабатывает в кадр отрыва от земли (для анимации, звука, пыли).</summary>
        public event System.Action Jumped;

        private CharacterController _controller;
        private InputAction _move, _jump, _sprint;

        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _lastGroundedTime = float.NegativeInfinity;
        private float _lastJumpPressedTime = float.NegativeInfinity;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();

            var actions = InputSystem.actions;
            if (actions == null)
            {
                Debug.LogError("[Isatay] Не заданы project-wide Input Actions (Project Settings → Input System Package).", this);
                enabled = false;
                return;
            }

            _move = actions.FindAction("Player/Move", true);
            _jump = actions.FindAction("Player/Jump", true);
            _sprint = actions.FindAction("Player/Sprint", true);
        }

        private void OnEnable()
        {
            _move?.Enable();
            _jump?.Enable();
            _sprint?.Enable();
        }

        private void Start()
        {
            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (_jump.WasPressedThisFrame())
                _lastJumpPressedTime = Time.time;

            UpdateHorizontal(dt);
            UpdateVertical(dt);

            Vector3 motion = (_horizontalVelocity + Vector3.up * _verticalVelocity) * dt;
            _controller.Move(motion);
        }

        private void UpdateHorizontal(float dt)
        {
            Vector2 input = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);

            // Направление относительно камеры, только по горизонтали
            Vector3 forward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
            Vector3 right = cameraTransform != null ? cameraTransform.right : Vector3.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            Vector3 direction = forward * input.y + right * input.x;
            float speed = _sprint.IsPressed() ? sprintSpeed : walkSpeed;
            Vector3 targetVelocity = direction * speed;

            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVelocity, acceleration * dt);

            if (direction.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, Quaternion.LookRotation(direction), turnSpeed * dt);
            }
        }

        private void UpdateVertical(float dt)
        {
            bool grounded = _controller.isGrounded;
            if (grounded)
            {
                _lastGroundedTime = Time.time;
                if (_verticalVelocity < 0f)
                    _verticalVelocity = -2f; // прижимаем к полу, чтобы isGrounded не мигал
            }

            bool canJump = Time.time - _lastGroundedTime <= coyoteTime;
            bool wantsJump = Time.time - _lastJumpPressedTime <= jumpBuffer;
            if (canJump && wantsJump)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _lastGroundedTime = float.NegativeInfinity;
                _lastJumpPressedTime = float.NegativeInfinity;
                Jumped?.Invoke();
            }

            _verticalVelocity += gravity * dt;

            // Ударились головой о потолок
            if ((_controller.collisionFlags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
                _verticalVelocity = 0f;
        }

        /// <summary>Телепорт с обнулением скорости (респаун, загрузка).</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            _controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = true;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
        }
    }
}
