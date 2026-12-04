using System;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Процедурные ноги паука. Анимаций нет: у каждой ноги есть точка покоя под телом,
    /// ступня стоит на земле, пока тело не уйдёт от неё дальше stepThreshold, — тогда нога
    /// делает шаг дугой на новое место (с упреждением по скорости). Ноги ходят двумя
    /// «четвёрками» вперемешку (L1 R2 L3 R4 / R1 L2 R3 L4), как у настоящих пауков.
    /// Бедро и голень ставятся двухзвенным IK: колено выгнуто вверх и наружу.
    /// Корпус приподнимается/наклоняется по средней высоте ступней и чуть покачивается.
    /// «Земля» — плоскость корня (его up): если корень повернуть боком к стене, паук пойдёт по стене.
    /// Работает в LateUpdate — после того, как BossBrain сдвинул корень.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class SpiderLegs : MonoBehaviour
    {
        [Serializable]
        public class Leg
        {
            public string name;
            public Transform hip;      // точка тазика (дочерняя корпуса)
            public Transform femur;    // меш бедра: pivot в тазике, смотрит вдоль +Z
            public Transform tibia;    // меш голени: pivot в колене, смотрит вдоль +Z
            [Tooltip("Где ступня стоит в покое (локально к корню паука, y = 0).")]
            public Vector3 restLocal;
            public int group;

            [NonSerialized] public Vector3 foot;
            [NonSerialized] public Vector3 stepFrom, stepTo;
            [NonSerialized] public float stepT = -1f;
            [NonSerialized] public Vector3 overridePos;
            [NonSerialized] public float overrideWeight;
            [NonSerialized] public Vector3 shown;  // ступня с учётом подмены (для IK)
            public bool Stepping => stepT >= 0f;
        }

        [SerializeField] private Transform body;
        [SerializeField] private Leg[] legs = Array.Empty<Leg>();
        [SerializeField] private float femurLength = 3.4f;
        [SerializeField] private float tibiaLength = 4.3f;

        [Header("Походка")]
        [SerializeField] private float stepThreshold = 1.5f;
        [SerializeField] private float stepTime = 0.26f;
        [SerializeField] private float stepHeight = 0.9f;
        [Tooltip("Насколько шаг выносит ногу дальше точки покоя (доля скорости, сек).")]
        [SerializeField] private float predict = 0.3f;
        [SerializeField] private float teleportDistance = 10f;
        [Tooltip("С какой высоты над плоскостью корня ищется опора (луч вниз).")]
        [SerializeField] private float probeHeight = 4f;

        [Header("Корпус")]
        [SerializeField] private float bodyHeight = 2.7f;
        [SerializeField] private float bobAmount = 0.12f;
        [SerializeField] private float tiltAmount = 0.6f;
        [SerializeField] private float bodySharpness = 10f;

        [Header("Полёт (прыжок, спуск на нити)")]
        [SerializeField] private float tuckIn = 0.55f;
        [SerializeField] private float tuckLift = 1.6f;

        public Leg[] Legs => legs;
        public Transform Body => body;

        /// <summary>Ноги поджаты к телу (паук в воздухе).</summary>
        public bool Flying { get; set; }

        /// <summary>Тело распласталось (смерть): ноги растопырены, корпус лёг.</summary>
        public float Collapse { get; set; }

        /// <summary>Дополнительный сдвиг и поворот корпуса от атак (локально к корню).</summary>
        public Vector3 BodyOffset { get; set; }
        public Vector3 BodyEuler { get; set; }

        /// <summary>Шаг закончился: позиция ступни (для пыли/тряски).</summary>
        public event Action<Vector3> Planted;

        private Vector3 _lastRoot;
        private Vector3 _velocity;
        private Vector3 _bodyPos;
        private Quaternion _bodyRot = Quaternion.identity;
        private bool _initialized;
        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private float _sinceStep;

        public void SetOverride(int index, Vector3 worldPosition, float weight)
        {
            if (index < 0 || index >= legs.Length)
                return;
            legs[index].overridePos = worldPosition;
            legs[index].overrideWeight = Mathf.Clamp01(weight);
        }

        public void ClearOverrides()
        {
            foreach (var leg in legs)
                leg.overrideWeight = 0f;
        }

        /// <summary>Поставить все ноги в точки покоя (после телепорта/сброса).</summary>
        public void Snap()
        {
            foreach (var leg in legs)
            {
                leg.foot = Ground(transform.TransformPoint(leg.restLocal));
                leg.stepT = -1f;
                leg.shown = leg.foot;
            }
            _lastRoot = transform.position;
            _velocity = Vector3.zero;
            _bodyPos = new Vector3(0f, bodyHeight, 0f);
            _bodyRot = Quaternion.identity;
            _initialized = true;
            Pose(0f);
        }

        private void OnEnable() => _initialized = false;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;
            if (!_initialized || (transform.position - _lastRoot).sqrMagnitude > teleportDistance * teleportDistance)
            {
                Snap();
                return;
            }

            Vector3 v = Vector3.ProjectOnPlane((transform.position - _lastRoot) / dt, transform.up);
            _velocity = Vector3.Lerp(_velocity, v, 1f - Mathf.Exp(-8f * dt));
            _lastRoot = transform.position;

            if (Flying)
                UpdateFlying(dt);
            else
                UpdateWalking(dt);
            Pose(dt);
        }

        private void UpdateWalking(float dt)
        {
            float speed = _velocity.magnitude;
            float time = stepTime * Mathf.Lerp(1f, 0.7f, Mathf.Clamp01(speed / 8f));
            _sinceStep += dt;

            // Какая четвёрка может шагать: та, у которой больше «отставание», и только если другая стоит
            bool group0Stepping = false, group1Stepping = false;
            float lag0 = 0f, lag1 = 0f;
            foreach (var leg in legs)
            {
                if (leg.Stepping)
                {
                    if (leg.group == 0) group0Stepping = true;
                    else group1Stepping = true;
                }
                float lag = Flat(Target(leg) - leg.foot).magnitude;
                if (leg.group == 0) lag0 = Mathf.Max(lag0, lag);
                else lag1 = Mathf.Max(lag1, lag);
            }

            foreach (var leg in legs)
            {
                if (leg.Stepping)
                {
                    leg.stepT += dt / time;
                    float t = Mathf.Clamp01(leg.stepT);
                    float eased = t * t * (3f - 2f * t);
                    // цель подправляется на лету — нога «доводится», если паук повернул
                    leg.stepTo = Vector3.Lerp(leg.stepTo, Ground(Target(leg)), dt * 6f);
                    leg.foot = Vector3.Lerp(leg.stepFrom, leg.stepTo, eased) + transform.up * (Mathf.Sin(t * Mathf.PI) * stepHeight);
                    if (leg.stepT >= 1f)
                    {
                        leg.stepT = -1f;
                        leg.foot = leg.stepTo;
                        Planted?.Invoke(leg.foot);
                    }
                    continue;
                }

                float lagThis = Flat(Target(leg) - leg.foot).magnitude;
                bool otherStepping = leg.group == 0 ? group1Stepping : group0Stepping;
                bool myTurn = leg.group == 0 ? lag0 >= lag1 || group0Stepping : lag1 > lag0 || group1Stepping;
                bool forced = lagThis > stepThreshold * 2.2f; // совсем отстала — шагает вне очереди
                if ((lagThis > stepThreshold && !otherStepping && myTurn) || forced)
                {
                    leg.stepFrom = leg.foot;
                    leg.stepTo = Ground(Target(leg) + _velocity * predict);
                    leg.stepT = 0f;
                    if (leg.group == 0) group0Stepping = true;
                    else group1Stepping = true;
                    _sinceStep = 0f;
                }
            }
        }

        private void UpdateFlying(float dt)
        {
            float k = 1f - Mathf.Exp(-10f * dt);
            foreach (var leg in legs)
            {
                leg.stepT = -1f;
                Vector3 hip = leg.hip.position;
                Vector3 rest = transform.TransformPoint(leg.restLocal);
                Vector3 restAtHip = rest + transform.up * Vector3.Dot(hip - rest, transform.up);
                Vector3 tucked = Vector3.Lerp(hip, restAtHip, tuckIn) - transform.up * tuckLift;
                leg.foot = Vector3.Lerp(leg.foot, tucked, k);
            }
        }

        /// <summary>Точка покоя ноги в мире (на высоте корня; при смерти — дальше и шире).</summary>
        private Vector3 Target(Leg leg)
        {
            Vector3 local = leg.restLocal;
            if (Collapse > 0f)
                local = Vector3.Scale(local, new Vector3(1f + 0.35f * Collapse, 1f, 1f + 0.25f * Collapse));
            return transform.TransformPoint(local);
        }

        /// <summary>Опора под точкой: луч вдоль -up корня (пол, а на стене — стена).</summary>
        private Vector3 Ground(Vector3 p)
        {
            Vector3 up = transform.up;
            Vector3 point = p - up * Vector3.Dot(p - transform.position, up);   // на плоскости корня
            Vector3 origin = point + up * probeHeight;
            int count = Physics.RaycastNonAlloc(origin, -up, _hits, probeHeight + 5f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var c = _hits[i].collider;
                // Не опора: сам паук, персонажи и паучата (по ним не ходят)
                if (c.transform.IsChildOf(transform) || c is CharacterController || c.GetComponentInParent<Spiderling>() != null)
                    continue;
                if (_hits[i].distance < best)
                {
                    best = _hits[i].distance;
                    point = _hits[i].point;
                }
            }
            return point;
        }

        private void Pose(float dt)
        {
            // --- Корпус: средняя высота ступней, наклон по разнице перед/зад и лево/право
            float avg = 0f, front = 0f, back = 0f, left = 0f, right = 0f;
            int nf = 0, nb = 0, nl = 0, nr = 0;
            Vector3 rootPos = transform.position, rootUp = transform.up;
            foreach (var leg in legs)
            {
                float h = Vector3.Dot((leg.Stepping ? leg.stepTo : leg.foot) - rootPos, rootUp);
                avg += h;
                if (leg.restLocal.z > 0f) { front += h; nf++; } else { back += h; nb++; }
                if (leg.restLocal.x < 0f) { left += h; nl++; } else { right += h; nr++; }
            }
            if (legs.Length > 0)
                avg /= legs.Length;
            float pitch = nf > 0 && nb > 0 ? Mathf.Atan2(back / nb - front / nf, 8f) * Mathf.Rad2Deg : 0f;
            float roll = nl > 0 && nr > 0 ? Mathf.Atan2(right / nr - left / nl, 8f) * Mathf.Rad2Deg : 0f;

            float bob = 0f;
            if (!Flying)
            {
                float speed = Mathf.Clamp01(_velocity.magnitude / 4f);
                bob = Mathf.Sin(Time.time * 9f) * bobAmount * speed + Mathf.Sin(Time.time * 1.3f) * 0.06f;
            }
            float height = Mathf.Lerp(bodyHeight, 0.9f, Collapse) + avg * 0.8f + bob;
            Vector3 targetPos = new Vector3(0f, height, 0f) + BodyOffset;
            // В ходьбе корпус чуть наклоняется вперёд по скорости
            Vector3 localVel = transform.InverseTransformDirection(_velocity);
            Quaternion targetRot = Quaternion.Euler(pitch * tiltAmount + localVel.z * 1.2f + BodyEuler.x,
                BodyEuler.y, -roll * tiltAmount - localVel.x * 1.5f + BodyEuler.z);

            float k = dt > 0f ? 1f - Mathf.Exp(-bodySharpness * dt) : 1f;
            _bodyPos = Vector3.Lerp(_bodyPos, targetPos, k);
            _bodyRot = Quaternion.Slerp(_bodyRot, targetRot, k);
            if (body != null)
            {
                body.localPosition = _bodyPos;
                body.localRotation = _bodyRot;
            }

            // --- IK каждой ноги
            foreach (var leg in legs)
            {
                leg.shown = Vector3.Lerp(leg.foot, leg.overridePos, leg.overrideWeight);
                Solve(leg);
            }
        }

        private void Solve(Leg leg)
        {
            if (leg.hip == null || leg.femur == null || leg.tibia == null)
                return;
            Vector3 hip = leg.hip.position;
            Vector3 toFoot = leg.shown - hip;
            float a = femurLength, b = tibiaLength;
            float d = Mathf.Clamp(toFoot.magnitude, Mathf.Abs(a - b) + 0.05f, (a + b) * 0.999f);
            Vector3 dir = toFoot.sqrMagnitude > 1e-6f ? toFoot.normalized : transform.forward;

            // Колено — вверх и наружу от центра тела
            Vector3 outward = Flat(hip - body.position);
            Vector3 up = transform.up;
            outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : transform.right;
            Vector3 pole = up * 1f + outward * 0.35f;
            pole = (pole - dir * Vector3.Dot(pole, dir)).normalized;
            if (pole.sqrMagnitude < 1e-4f)
                pole = up;

            float along = (a * a - b * b + d * d) / (2f * d);
            float h = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 knee = hip + dir * along + pole * h;
            Vector3 foot = hip + dir * d;

            leg.femur.SetPositionAndRotation(hip, Quaternion.LookRotation(knee - hip, pole));
            Vector3 lower = foot - knee;
            Vector3 lowerUp = (pole - lower.normalized * Vector3.Dot(pole, lower.normalized)) + outward * 0.2f;
            leg.tibia.SetPositionAndRotation(knee, Quaternion.LookRotation(lower, lowerUp));
        }

        private Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v, transform.up);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            foreach (var leg in legs)
                Gizmos.DrawWireSphere(transform.TransformPoint(leg.restLocal), 0.3f);
        }
    }
}
