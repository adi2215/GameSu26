using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Камера сверху-сбоку по диагонали (вид «с угла», как в изометрии) со свободным управлением:
    ///   СКМ (зажать колесо) + мышь влево/вправо — вращать камеру по кругу вокруг игрока
    ///   Alt + СКМ + мышь — сдвигать камеру
    ///   Z / X — повернуть на 45°, колесо — зум, C — вернуть как было (E занята взаимодействием)
    ///   Геймпад: правый стик — вращать, нажатие правого стика — сброс
    /// Камера плавно следует за целью и немного заглядывает вперёд по движению и к курсору.
    /// Тряска: TopDownCamera.Shake(0..1).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TopDownCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;

        [Header("Угол и дистанция по умолчанию")]
        [SerializeField, Range(10f, 89f)] private float pitch = 40f;
        [Tooltip("45 = камера сверху-слева-сзади, смотрит по диагонали.")]
        [SerializeField] private float yaw = 45f;
        [SerializeField] private float distance = 18f;
        [SerializeField] private float minDistance = 8f;
        [SerializeField] private float maxDistance = 32f;
        [SerializeField] private float zoomStep = 2f;
        [SerializeField] private float fieldOfView = 35f;

        [Header("Свободное управление")]
        [SerializeField] private float orbitSensitivity = 0.25f;   // градусов на пиксель мыши
        [Tooltip("Разрешить мышью/стиком менять и наклон (вверх-вниз). Выключено — только по кругу.")]
        [SerializeField] private bool allowPitchControl;
        [SerializeField] private float stickOrbitSpeed = 120f;     // градусов в секунду
        [SerializeField] private float minPitch = 15f;
        [SerializeField] private float maxPitch = 80f;
        [SerializeField] private float panSensitivity = 0.0025f;   // доля дистанции на пиксель мыши
        [SerializeField] private float maxPanDistance = 30f;

        [Header("Поворот (Z / X)")]
        [SerializeField] private float rotationStep = 45f;
        [SerializeField] private float rotationSharpness = 10f;

        [Header("Следование")]
        [SerializeField] private float followSharpness = 7f;
        [SerializeField] private float lookAheadDistance = 2.5f;
        [SerializeField] private float mouseLookAhead = 2.5f;

        [Header("Тряска")]
        [SerializeField] private float shakeFrequency = 25f;
        [SerializeField] private float maxShakeOffset = 0.5f;
        [SerializeField] private float maxShakeAngle = 1.5f;
        [SerializeField] private float traumaDecay = 1.8f;

        private static TopDownCamera _instance;

        private Camera _camera;
        private InputAction _dragButton, _panModifier, _mouseDelta, _stick, _rotateLeft, _rotateRight, _zoom, _reset;

        private float _defaultYaw, _defaultPitch, _defaultDistance;
        private float _targetYaw, _currentYaw;
        private float _targetPitch, _currentPitch;
        private float _currentDistance;
        private Vector3 _panOffset;

        private Vector3 _focus;
        private Vector3 _lastTargetPosition;
        private Vector3 _smoothedVelocity;
        private float _trauma;
        private bool _cursorLockedByDrag;

        public Transform Target => target;

        /// <summary>Добавить тряску камере (0..1, складывается).</summary>
        public static void Shake(float amount)
        {
            if (_instance != null)
                _instance._trauma = Mathf.Clamp01(_instance._trauma + amount);
        }

        public void SetTarget(Transform newTarget, bool snap = true)
        {
            target = newTarget;
            if (snap && target != null)
            {
                _focus = target.position;
                _lastTargetPosition = target.position;
            }
        }

        /// <summary>Сразу поставить камеру за целью (после телепорта или катсцены).</summary>
        public void SnapToTarget()
        {
            if (target == null)
                return;
            _focus = target.position + _panOffset;
            _lastTargetPosition = target.position;
            _smoothedVelocity = Vector3.zero;
            _currentYaw = _targetYaw;
            _currentPitch = _targetPitch;
            _currentDistance = distance;
            if (_camera != null)
                _camera.fieldOfView = fieldOfView;
        }

        /// <summary>Вернуть угол, зум и сдвиг к значениям по умолчанию.</summary>
        public void ResetView()
        {
            _targetYaw = _defaultYaw;
            _targetPitch = _defaultPitch;
            distance = _defaultDistance;
            _panOffset = Vector3.zero;
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.fieldOfView = fieldOfView;

            _dragButton = TestInput.CreateButton("CameraDrag", "<Mouse>/middleButton");
            _panModifier = TestInput.CreateButton("CameraPanModifier", "<Keyboard>/leftAlt", "<Keyboard>/rightAlt");
            _mouseDelta = TestInput.CreateValue("MouseDelta", "Vector2", "<Mouse>/delta");
            _stick = TestInput.CreateValue("StickOrbit", "Vector2", "<Gamepad>/rightStick");
            _rotateLeft = TestInput.CreateButton("RotateLeft", "<Keyboard>/z", "<Gamepad>/leftShoulder");
            _rotateRight = TestInput.CreateButton("RotateRight", "<Keyboard>/x");
            _zoom = TestInput.CreateValue("Zoom", "Axis", "<Mouse>/scroll/y");
            _reset = TestInput.CreateButton("ResetView", "<Keyboard>/c", "<Gamepad>/rightStickPress");

            _defaultYaw = _targetYaw = _currentYaw = yaw;
            _defaultPitch = _targetPitch = _currentPitch = pitch;
            _defaultDistance = _currentDistance = distance;

            if (target != null)
                SetTarget(target);
        }

        private void OnEnable()
        {
            _instance = this;
            foreach (var action in AllActions())
                action.Enable();
        }

        private void OnDisable()
        {
            if (_instance == this)
                _instance = null;
            foreach (var action in AllActions())
                action.Disable();
            ReleaseCursor();
        }

        private void OnDestroy()
        {
            foreach (var action in AllActions())
                action?.Dispose();
        }

        private InputAction[] AllActions() => new[]
        {
            _dragButton, _panModifier, _mouseDelta, _stick, _rotateLeft, _rotateRight, _zoom, _reset
        };

        private void LateUpdate()
        {
            if (target == null)
                return;

            float dt = Time.deltaTime;
            float unscaledDt = Time.unscaledDeltaTime;

            bool dragging = _dragButton.IsPressed();
            bool panning = dragging && _panModifier.IsPressed();
            bool orbiting = dragging && !panning;
            UpdateCursorLock(orbiting || panning);

            Vector2 mouseDelta = _mouseDelta.ReadValue<Vector2>();

            // Вращение мышью и стиком
            if (orbiting)
            {
                _targetYaw += mouseDelta.x * orbitSensitivity;
                if (allowPitchControl)
                    _targetPitch -= mouseDelta.y * orbitSensitivity;
            }

            Vector2 stick = _stick.ReadValue<Vector2>();
            if (stick.sqrMagnitude > 0.01f)
            {
                _targetYaw += stick.x * stickOrbitSpeed * unscaledDt;
                if (allowPitchControl)
                    _targetPitch -= stick.y * stickOrbitSpeed * 0.5f * unscaledDt;
            }
            _targetPitch = Mathf.Clamp(_targetPitch, minPitch, maxPitch);

            // Сдвиг камеры «за мышью»
            if (panning)
            {
                Quaternion yawOnly = Quaternion.Euler(0f, _currentYaw, 0f);
                Vector3 pan = yawOnly * new Vector3(-mouseDelta.x, 0f, -mouseDelta.y) * (panSensitivity * _currentDistance);
                _panOffset = Vector3.ClampMagnitude(_panOffset + pan, maxPanDistance);
            }

            if (_rotateLeft.WasPressedThisFrame()) _targetYaw += rotationStep;
            if (_rotateRight.WasPressedThisFrame()) _targetYaw -= rotationStep;
            if (_reset.WasPressedThisFrame()) ResetView();

            float scroll = _zoom.ReadValue<float>();
            if (Mathf.Abs(scroll) > 0.01f)
                distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomStep, minDistance, maxDistance);

            float smooth = 1f - Mathf.Exp(-rotationSharpness * unscaledDt);
            _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw, smooth);
            _currentPitch = Mathf.Lerp(_currentPitch, _targetPitch, smooth);
            _currentDistance = Mathf.Lerp(_currentDistance, distance, 1f - Mathf.Exp(-8f * unscaledDt));

            Quaternion yawRotation = Quaternion.Euler(0f, _currentYaw, 0f);

            // Заглядывание вперёд по скорости цели
            Vector3 targetPosition = target.position;
            if (dt > 0.0001f)
            {
                Vector3 velocity = (targetPosition - _lastTargetPosition) / dt;
                velocity.y = 0f;
                _smoothedVelocity = Vector3.Lerp(_smoothedVelocity, velocity, 1f - Mathf.Exp(-4f * dt));
            }
            _lastTargetPosition = targetPosition;
            Vector3 ahead = Vector3.ClampMagnitude(_smoothedVelocity * 0.3f, lookAheadDistance);

            // Небольшое смещение к курсору (не во время вращения/сдвига)
            Vector3 mouseOffset = Vector3.zero;
            var mouse = Mouse.current;
            if (mouse != null && mouseLookAhead > 0f && !orbiting && !panning && Application.isFocused)
            {
                Vector2 screen = mouse.position.ReadValue();
                Vector2 normalized = new Vector2(
                    (screen.x / Mathf.Max(1, Screen.width) - 0.5f) * 2f,
                    (screen.y / Mathf.Max(1, Screen.height) - 0.5f) * 2f);
                normalized = Vector2.ClampMagnitude(normalized, 1f);
                mouseOffset = yawRotation * new Vector3(normalized.x, 0f, normalized.y) * mouseLookAhead;
            }

            Vector3 desiredFocus = targetPosition + ahead + mouseOffset + _panOffset;
            _focus = Vector3.Lerp(_focus, desiredFocus, 1f - Mathf.Exp(-followSharpness * dt));

            Quaternion rotation = Quaternion.Euler(_currentPitch, _currentYaw, 0f);
            Vector3 position = _focus + Vector3.up - rotation * Vector3.forward * _currentDistance;

            // Тряска (работает и во время хит-стопа)
            float shake = _trauma * _trauma;
            Vector3 shakeOffset = Vector3.zero;
            Quaternion shakeRotation = Quaternion.identity;
            if (shake > 0.0001f)
            {
                float t = Time.unscaledTime * shakeFrequency;
                shakeOffset = new Vector3(
                    Mathf.PerlinNoise(t, 0f) - 0.5f,
                    Mathf.PerlinNoise(0f, t) - 0.5f,
                    0f) * (2f * maxShakeOffset * shake);
                shakeRotation = Quaternion.Euler(
                    (Mathf.PerlinNoise(t + 10f, 3f) - 0.5f) * 2f * maxShakeAngle * shake,
                    (Mathf.PerlinNoise(7f, t + 10f) - 0.5f) * 2f * maxShakeAngle * shake,
                    0f);
            }
            _trauma = Mathf.Max(0f, _trauma - traumaDecay * unscaledDt);

            transform.SetPositionAndRotation(position + rotation * shakeOffset, rotation * shakeRotation);
        }

        private void UpdateCursorLock(bool dragging)
        {
            if (dragging && !_cursorLockedByDrag)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                _cursorLockedByDrag = true;
            }
            else if (!dragging && _cursorLockedByDrag)
            {
                ReleaseCursor();
            }
        }

        private void ReleaseCursor()
        {
            if (!_cursorLockedByDrag)
                return;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _cursorLockedByDrag = false;
        }
    }
}
