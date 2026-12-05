using System;
using System.Collections.Generic;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Паучонок из выводка Инкубатора. Падает с матери на пол арены, бежит к героине и кусает с прыжка:
    /// встаёт на дыбы под красным кольцом (телеграф), затем бросок вперёд. Хрупкий: два выстрела.
    /// Пока жив — кормит мать (SpiderBrood тянет к нему светящуюся нить и лечит паука).
    /// Ходят процедурные ноги (SpiderLegs), сам корень скользит по полу без физики.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class Spiderling : MonoBehaviour
    {
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly List<Spiderling> Active = new();

        [SerializeField] private SpiderLegs legs;

        [Header("Движение")]
        [SerializeField] private float moveSpeed = 5.2f;
        [SerializeField] private float turnSpeed = 600f;
        [SerializeField] private float separation = 1.3f;

        [Header("Укус")]
        [SerializeField] private float biteRange = 2.2f;
        [SerializeField] private float windupTime = 0.45f;
        [SerializeField] private float lungeTime = 0.2f;
        [SerializeField] private float lungeDistance = 2.2f;
        [SerializeField] private float biteReach = 1.3f;
        [SerializeField] private float biteDamage = 8f;
        [SerializeField] private float recoverTime = 0.8f;

        [Header("Реакция на удар")]
        [SerializeField] private float knockback = 2.5f;
        [SerializeField] private float staggerTime = 0.3f;

        public event Action<Spiderling> Died;
        public bool IsAlive => !_dead && _health != null && _health.IsAlive;
        /// <summary>Точка, к которой тянется нить матери.</summary>
        public Vector3 TetherPoint => legs != null && legs.Body != null ? legs.Body.position : transform.position + Vector3.up * 0.4f;

        private enum State { Falling, Landed, Chase, Windup, Lunge, Recover }

        private Health _health;
        private TestPlayer _player;
        private Health _playerHealth;
        private State _state;
        private float _timer;
        private bool _dead, _bitten;
        private Vector3 _fallFrom, _fallTo;
        private float _fallTime;
        private Vector3 _center;
        private float _radius, _floorY;
        private Vector3 _lungeDir, _push;
        private float _flash;
        private readonly List<(Renderer r, int index)> _flashSlots = new();
        private MaterialPropertyBlock _block;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && (mats[i].name.Contains("Chitin") || mats[i].name.Contains("Bone")))
                        _flashSlots.Add((r, i));
            }
        }

        private void OnEnable()
        {
            Active.Add(this);
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
        }

        private void OnDisable()
        {
            Active.Remove(this);
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
        }

        /// <summary>Сброшен с матери: летит дугой из from в to (на пол), потом охотится на героиню внутри круга арены.</summary>
        public void Drop(Vector3 from, Vector3 to, float time, TestPlayer player, Vector3 arenaCenter, float arenaRadius)
        {
            _player = player;
            _playerHealth = player != null ? player.GetComponent<Health>() : null;
            _center = arenaCenter;
            _radius = arenaRadius;
            _floorY = to.y;
            _fallFrom = from;
            _fallTo = to;
            _fallTime = Mathf.Max(0.1f, time);
            _timer = 0f;
            _state = State.Falling;
            transform.position = from;
            Vector3 look = to - from;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(look);
            if (legs != null)
                legs.Flying = true;

            // Героиня не застревает в паучатах (удары — триггеры, их это не касается)
            if (player != null)
            {
                var mine = GetComponentsInChildren<Collider>(true);
                foreach (var theirs in player.GetComponentsInChildren<Collider>(true))
                    if (!theirs.isTrigger)
                        foreach (var c in mine)
                            if (!c.isTrigger)
                                Physics.IgnoreCollision(c, theirs);
            }
        }

        private void Update()
        {
            if (_dead)
                return;
            float dt = Time.deltaTime;
            _timer += dt;
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 7f);
            UpdateFlash();

            Vector3 euler = Vector3.zero, offset = Vector3.zero;
            Vector3 move = Vector3.zero;

            switch (_state)
            {
                case State.Falling:
                {
                    float t = Mathf.Clamp01(_timer / _fallTime);
                    transform.position = Vector3.Lerp(_fallFrom, _fallTo, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 1.5f);
                    transform.Rotate(0f, 360f * dt, 0f, Space.World);
                    if (t >= 1f)
                    {
                        transform.position = _fallTo;
                        if (legs != null)
                        {
                            legs.Flying = false;
                            legs.Snap();
                        }
                        ImpactVfx.Dust(_fallTo, 0.8f, 6);
                        Enter(State.Landed);
                    }
                    break;
                }
                case State.Landed:
                    // Шипит на героиню, приподнявшись
                    FaceTarget(dt, 2f);
                    euler.x = -15f * Mathf.Sin(Mathf.Clamp01(_timer / 0.5f) * Mathf.PI);
                    if (_timer > 0.5f)
                        Enter(State.Chase);
                    break;

                case State.Chase:
                {
                    if (!TargetAlive())
                        break;
                    Vector3 to = Flat(_player.transform.position - transform.position);
                    float d = to.magnitude;
                    FaceTarget(dt, 1f);
                    if (d <= biteRange)
                    {
                        Enter(State.Windup);
                        GameAudio.Play(Sfx.SpiderHiss, transform.position, 0.45f, 1.7f);
                        GlowFx.Ring(transform.position + Vector3.up * 0.05f, Vector3.up, 0.2f, biteReach + 0.6f,
                            new Color(1f, 0.2f, 0.15f) * 1.6f, windupTime);
                        break;
                    }
                    move = transform.forward * moveSpeed;
                    break;
                }
                case State.Windup:
                {
                    // Встаёт на дыбы — бросок вот-вот
                    float k = Mathf.Clamp01(_timer / windupTime);
                    FaceTarget(dt, 0.6f);
                    euler.x = -32f * k;
                    offset = new Vector3(0f, 0.15f * k, -0.2f * k) + UnityEngine.Random.insideUnitSphere * (0.02f * k);
                    if (k >= 1f)
                    {
                        _lungeDir = transform.forward;
                        _bitten = false;
                        Enter(State.Lunge);
                    }
                    break;
                }
                case State.Lunge:
                {
                    float k = Mathf.Clamp01(_timer / lungeTime);
                    euler.x = 18f;
                    move = _lungeDir * (lungeDistance / lungeTime);
                    if (!_bitten && k > 0.35f)
                        TryBite();
                    if (k >= 1f)
                        Enter(State.Recover);
                    break;
                }
                case State.Recover:
                    if (_timer >= recoverTime)
                        Enter(State.Chase);
                    break;
            }

            if (_state != State.Falling)
            {
                move += Separation() * 3f + _push;
                _push = Vector3.MoveTowards(_push, Vector3.zero, 14f * dt);
                Vector3 p = transform.position + move * dt;
                // Внутри арены, на полу
                Vector3 fromCenter = Flat(p - _center);
                if (fromCenter.magnitude > _radius)
                    p = _center + fromCenter.normalized * _radius;
                p.y = _floorY;
                transform.position = p;
            }

            if (legs != null)
            {
                legs.BodyEuler = Vector3.Lerp(legs.BodyEuler, euler, 1f - Mathf.Exp(-18f * dt));
                legs.BodyOffset = Vector3.Lerp(legs.BodyOffset, offset, 1f - Mathf.Exp(-18f * dt));
            }
        }

        private void Enter(State state)
        {
            _state = state;
            _timer = 0f;
        }

        private bool TargetAlive() => _player != null && (_playerHealth == null || _playerHealth.IsAlive);

        private void FaceTarget(float dt, float speedScale)
        {
            if (_player == null)
                return;
            Vector3 to = Flat(_player.transform.position - transform.position);
            if (to.sqrMagnitude < 0.01f)
                return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * speedScale * dt);
        }

        private void TryBite()
        {
            if (!TargetAlive() || _playerHealth == null)
                return;
            Vector3 mouth = transform.position + transform.forward * 0.6f;
            Vector3 to = Flat(_player.transform.position - mouth);
            if (to.magnitude > biteReach)
                return;
            _bitten = true;
            Vector3 dir = to.sqrMagnitude > 0.001f ? to.normalized : transform.forward;
            _playerHealth.TakeDamage(new DamageInfo(biteDamage, gameObject, Team.Enemy, _player.transform.position + Vector3.up, dir));
            ImpactVfx.Hit(_player.transform.position + Vector3.up, dir, new Color(1f, 0.3f, 0.25f), 8);
        }

        private Vector3 Separation()
        {
            Vector3 push = Vector3.zero;
            foreach (var other in Active)
            {
                if (other == this || other._dead)
                    continue;
                Vector3 d = Flat(transform.position - other.transform.position);
                float m = d.magnitude;
                if (m < separation && m > 0.001f)
                    push += d / m * (separation - m);
            }
            return push;
        }

        private void OnDamaged(DamageInfo info)
        {
            _flash = 1f;
            Vector3 dir = Flat(info.Direction);
            if (dir.sqrMagnitude < 0.001f)
                dir = -transform.forward;
            _push = dir.normalized * knockback;
            ImpactVfx.Hit(TetherPoint, dir, new Color(0.9f, 0.95f, 0.85f), 6);
            if (_state == State.Windup || _state == State.Chase)
            {
                Enter(State.Recover);
                _timer = recoverTime - staggerTime;
            }
        }

        private void OnDied()
        {
            if (_dead)
                return;
            _dead = true;
            Vector3 p = TetherPoint;
            ImpactVfx.Hit(p, Vector3.up, new Color(1f, 0.35f, 0.2f), 14);
            ImpactVfx.Dust(transform.position, 0.8f, 8);
            GameAudio.Play(Sfx.SlimeHop, p, 0.55f, 1.5f);
            GlowFx.Star(p, 1.2f, new Color(1f, 0.45f, 0.25f) * 2f, 0.25f);
            Died?.Invoke(this);
            Destroy(gameObject);
        }

        /// <summary>Убрать без эффектов (сброс арены, смерть матери).</summary>
        public void Despawn(bool withPuff)
        {
            if (_dead)
                return;
            _dead = true;
            if (withPuff)
                ImpactVfx.Hit(TetherPoint, Vector3.up, new Color(1f, 0.35f, 0.2f), 8);
            Died?.Invoke(this);
            Destroy(gameObject);
        }

        private void UpdateFlash()
        {
            Color c = Color.white * (_flash * 0.9f);
            foreach (var (r, index) in _flashSlots)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(_block, index);
                _block.SetColor(EmissionId, c);
                r.SetPropertyBlock(_block, index);
            }
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
