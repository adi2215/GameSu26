using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Флюгер над головой персонажа: стрела и крест — отдельные объекты, крутятся независимо.
    /// Вдали от игрока стрела рыщет по ветру (рывки + покачивание), крест медленно вращается в обратную сторону.
    /// Если задана цель — стрела указывает на неё в мировых координатах (всегда или только когда игрок рядом)
    /// (даже если сам персонаж поворачивается к игроку).
    /// </summary>
    public class Weathervane : MonoBehaviour
    {
        [SerializeField] private Transform arrow;
        [SerializeField] private Transform cross;
        [Tooltip("Куда указывает наконечник стрелы в её локальных осях.")]
        [SerializeField] private Vector3 arrowTipAxis = Vector3.right;

        [Header("Ветер")]
        [SerializeField] private float windTurnInterval = 2.6f;
        [SerializeField] private float windTurnRange = 140f;
        [SerializeField] private float windSharpness = 2.2f;
        [SerializeField] private float jitterAmplitude = 9f;
        [SerializeField] private float jitterSpeed = 3.1f;

        [Header("Крест")]
        [SerializeField] private float crossSpeed = -22f;
        [SerializeField] private float crossWobble = 6f;

        [Header("Указание")]
        [Tooltip("Цель, на которую показывает стрела (пусто = только ветер).")]
        [SerializeField] private Transform pointTarget;
        [Tooltip("Показывать на цель всегда. Выключено — только когда игрок ближе pointRadius, иначе ветер.")]
        [SerializeField] private bool alwaysPoint = true;
        [Tooltip("Когда головоломка решена — стрела раскручивается и показывает на nextTarget (врата Стража).")]
        [SerializeField] private Floor02Puzzle switchWhenSolved;
        [SerializeField] private Transform nextTarget;
        [SerializeField] private float switchSpinTurns = 2f;
        [SerializeField] private float switchSpinTime = 1.3f;
        [SerializeField] private Transform player;
        [SerializeField] private float pointRadius = 9f;
        [SerializeField] private float pointSharpness = 5f;

        private float _windYaw;
        private float _targetWindYaw;
        private float _nextGust;
        private float _arrowYaw;
        private float _crossYaw;
        private Quaternion _arrowBase;
        private Quaternion _crossBase;
        private float _tipOffset;
        private float _spinUntil = -1f;
        private float _spinSpeed;
        private float _spinDuration = 1f;

        public Transform PointTarget
        {
            get => pointTarget;
            set => pointTarget = value;
        }

        /// <summary>Временная цель поверх обычной (например, на реплике в диалоге). null — обычная цель.</summary>
        public Transform OverrideTarget { get; set; }

        /// <summary>Эффектно прокрутить стрелу: turns оборотов за time секунд, с замедлением к концу.</summary>
        public void Flourish(float turns, float time)
        {
            _spinSpeed = turns * 360f / Mathf.Max(0.1f, time);
            _spinDuration = Mathf.Max(0.1f, time);
            _spinUntil = Time.time + _spinDuration;
        }

        private void Start()
        {
            if (player == null)
            {
                var p = FindAnyObjectByType<Adilet.TestPlayer>();
                if (p != null)
                    player = p.transform;
            }

            if (arrow != null)
            {
                // ориентация стрелы относительно стоящего персонажа (без его поворота)
                _arrowBase = Quaternion.Inverse(transform.rotation) * arrow.rotation;
                // мировой yaw, при котором наконечник смотрит вдоль +Z
                Vector3 tip = _arrowBase * arrowTipAxis;
                _tipOffset = Mathf.Atan2(tip.x, tip.z) * Mathf.Rad2Deg;
                _arrowYaw = transform.eulerAngles.y;
            }
            if (cross != null)
                _crossBase = cross.localRotation;

            if (switchWhenSolved != null)
            {
                if (switchWhenSolved.IsSolved)
                    SwitchTarget(false);
                else
                    switchWhenSolved.Solved += OnSolved;
            }

            _windYaw = _targetWindYaw = Random.Range(0f, 360f);
            _nextGust = Time.time + Random.Range(0.5f, windTurnInterval);
            _crossYaw = Random.Range(0f, 90f);
        }

        private void OnDestroy()
        {
            if (switchWhenSolved != null)
                switchWhenSolved.Solved -= OnSolved;
        }

        private void OnSolved() => SwitchTarget(true);

        private void SwitchTarget(bool spin)
        {
            if (nextTarget == null)
                return;
            pointTarget = nextTarget;
            if (spin)
                Flourish(switchSpinTurns, switchSpinTime); // новость: стрела прокручивается и замирает на новой цели
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            // --- ветер: периодические порывы меняют направление
            if (Time.time >= _nextGust)
            {
                _targetWindYaw += Random.Range(-windTurnRange, windTurnRange) * 0.5f;
                _nextGust = Time.time + windTurnInterval * Random.Range(0.6f, 1.4f);
            }
            _windYaw = Mathf.LerpAngle(_windYaw, _targetWindYaw, 1f - Mathf.Exp(-windSharpness * dt));

            if (arrow != null)
            {
                float jitter = (Mathf.PerlinNoise(Time.time * jitterSpeed, 0.37f) - 0.5f) * 2f * jitterAmplitude;
                float desired = _windYaw + jitter;
                float sharp = windSharpness * 2f;

                bool near = alwaysPoint;
                if (!near && player != null)
                {
                    Vector3 toPlayer = player.position - transform.position;
                    toPlayer.y = 0f;
                    near = toPlayer.sqrMagnitude < pointRadius * pointRadius;
                }
                var target = OverrideTarget != null ? OverrideTarget : pointTarget;
                if (OverrideTarget != null)
                    near = true;
                if (target != null)
                {
                    if (near)
                    {
                        Vector3 toTarget = target.position - arrow.position;
                        toTarget.y = 0f;
                        if (toTarget.sqrMagnitude > 0.01f)
                        {
                            desired = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg
                                      + Mathf.Sin(Time.time * 2.3f) * 2.5f;
                            sharp = pointSharpness;
                        }
                    }
                }

                if (Time.time < _spinUntil)
                {
                    // раскрутка с замедлением к концу
                    float left = (_spinUntil - Time.time) / _spinDuration;
                    _arrowYaw += _spinSpeed * Mathf.Lerp(0.35f, 1.6f, left) * dt;
                }
                else
                    _arrowYaw = Mathf.LerpAngle(_arrowYaw, desired, 1f - Mathf.Exp(-sharp * dt));
                // мировой поворот стрелы независимо от поворота персонажа
                Quaternion parentRot = arrow.parent != null ? arrow.parent.rotation : Quaternion.identity;
                Quaternion world = Quaternion.Euler(0f, _arrowYaw - _tipOffset, 0f) * _arrowBase;
                arrow.localRotation = Quaternion.Inverse(parentRot) * world;
            }

            if (cross != null)
            {
                _crossYaw += crossSpeed * dt;
                float tilt = Mathf.Sin(Time.time * 1.7f) * crossWobble;
                cross.localRotation = Quaternion.Euler(0f, _crossYaw, 0f) * _crossBase * Quaternion.Euler(tilt, 0f, 0f);
            }
        }
    }
}
