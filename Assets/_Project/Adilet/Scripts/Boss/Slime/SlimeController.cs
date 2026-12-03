using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Слизень: желейный куб, который колышется, приседает перед прыжком, вытягивается в полёте
    /// и расплющивается при приземлении. Умеет проглотить игрока (TryCapture), подержать внутри
    /// и выплюнуть с кучей эффектов (радиальный блюр, сплит, моушн-блюр, линза, вспышка, дым).
    /// Работает вместе с BossBrain: логика атак — в JumpSlam/Swallow/Spit, здесь — тело и эффекты.
    /// </summary>
    [RequireComponent(typeof(BossBrain))]
    public class SlimeController : MonoBehaviour
    {
        [Header("Визуал")]
        [Tooltip("Опора тела у земли: её масштаб = сжатие/растяжение желе.")]
        [SerializeField] private Transform bodyPivot;
        [SerializeField] private Renderer jellyRenderer;
        [Tooltip("Тёмное ядро внутри — медленно вращается.")]
        [SerializeField] private Transform core;
        [Tooltip("Тень-пятно: остаётся на земле, пока слизень в прыжке.")]
        [SerializeField] private Transform groundShadow;
        [SerializeField] private Color slimeColor = new(0.6f, 0.95f, 1f);

        [Header("Плевки")]
        [SerializeField] private Material blobMaterial;
        [SerializeField] private Mesh blobMesh;

        [Header("Проглатывание")]
        [Tooltip("Где внутри держать игрока (локально).")]
        [SerializeField] private Vector3 holdOffset = new(0f, 1.6f, 0f);
        [SerializeField] private string struggleHint = "Тебя проглотили! Жми ПРОБЕЛ, чтобы вырваться";

        public Material BlobMaterial => blobMaterial;
        public Mesh BlobMesh => blobMesh;
        public Color SlimeColor => slimeColor;
        public bool IsHolding => _held != null;

        private static readonly int WobbleId = Shader.PropertyToID("_WobbleAmount");

        private BossBrain _boss;
        private Health _health;
        private MaterialPropertyBlock _block;

        private TestPlayer _held;
        private float _holdTimer;
        private float _tickTimer;
        private float _tickDamage;
        private float _spitForce;
        private float _spitUp;

        private Vector3 _baseScale = Vector3.one;
        private Vector3 _currentScale = Vector3.one;
        private Vector3 _scaleVelocity;
        private float _wobble;
        private float _impact;
        private float _groundY;
        private float _roarTimer;

        private void Awake()
        {
            _boss = GetComponent<BossBrain>();
            _health = GetComponent<Health>();
            _block = new MaterialPropertyBlock();
            if (bodyPivot != null)
                _baseScale = bodyPivot.localScale;
            _groundY = transform.position.y;
        }

        private void OnEnable()
        {
            _health.Damaged += OnDamaged;
            _boss.Defeated += OnDefeated;
        }

        private void OnDisable()
        {
            _health.Damaged -= OnDamaged;
            _boss.Defeated -= OnDefeated;
            if (_held != null)
                Spit();
        }

        // =====================================================================
        // Вызовы из атак и сюжета
        // =====================================================================

        public void OnJump()
        {
            _wobble = Mathf.Max(_wobble, 0.6f);
            ImpactVfx.Dust(transform.position, 2f, 10);
        }

        public void OnLanded(float strength)
        {
            _impact = Mathf.Max(_impact, strength);
            _wobble = Mathf.Max(_wobble, strength);
            ScreenFx.Pulse(radial: 0.1f * strength, split: 5f * strength, duration: 0.4f, worldCenter: transform.position);
        }

        public void OnSpit()
        {
            _wobble = Mathf.Max(_wobble, 0.8f);
            _impact = Mathf.Max(_impact, 0.5f);
        }

        /// <summary>Рык при появлении: колыхания и пульсы экрана.</summary>
        public void Roar()
        {
            _roarTimer = 1.6f;
            _wobble = 2f;
        }

        public void TryCapture(float radius, float holdTime, float tickDamage, float spitForce, float spitUp)
        {
            var player = _boss.TargetPlayer;
            if (player == null || player.IsDead || player.IsDashing || player.IsHeld || _held != null)
                return;

            Vector3 delta = player.transform.position - transform.position;
            delta.y = 0f;
            if (delta.magnitude > radius)
                return;

            _held = player;
            _holdTimer = holdTime;
            _tickTimer = 0.5f;
            _tickDamage = tickDamage;
            _spitForce = spitForce;
            _spitUp = spitUp;

            player.Hold(transform, holdOffset);
            _wobble = 1.6f;

            ScreenFx.Pulse(radial: 0.18f, split: 8f, chromatic: 1f, lens: -0.4f, duration: 0.8f,
                worldCenter: transform.position + Vector3.up * 2f);
            TopDownCamera.Shake(0.6f);
            GameHud.ShowHint(struggleHint, holdTime + 0.5f);
        }

        /// <summary>Выплюнуть игрока: он отлетает, под ним дым, экран «взрывается» эффектами.</summary>
        public void Spit()
        {
            if (_held == null)
                return;

            var player = _held;
            _held = null;
            GameHud.ClearHint();

            Vector3 direction = Quaternion.Euler(0f, Random.Range(-70f, 70f), 0f) * transform.forward;
            direction.y = 0f;
            direction.Normalize();

            Vector3 mouth = transform.position + Vector3.up * 1.5f + direction * 2.8f;
            player.Release(mouth);
            if (!player.IsDead)
                player.Launch(direction * _spitForce + Vector3.up * _spitUp, 0.45f);

            ScreenFx.Pulse(radial: 0.28f, split: 14f, chromatic: 1f, motion: 1f, lens: -0.5f, white: 0.15f,
                duration: 0.9f, worldCenter: mouth);
            HitFlashVolume.PulseAll(1f);
            TopDownCamera.Shake(0.8f);
            ImpactVfx.Ring(transform.position, 3f, 0.6f);
            ImpactVfx.Dust(mouth, 1.5f, 16);
            ImpactVfx.Hit(mouth, direction, slimeColor, 30);

            _wobble = 1.8f;
            _impact = 1f;
        }

        // =====================================================================
        // Обновление
        // =====================================================================

        private void Update()
        {
            float dt = Time.deltaTime;

            if (_held != null)
                UpdateHold(dt);

            if (_roarTimer > 0f)
            {
                _roarTimer -= dt;
                if (Mathf.Repeat(_roarTimer, 0.4f) < dt)
                {
                    ScreenFx.Pulse(radial: 0.12f, split: 6f, chromatic: 0.6f, duration: 0.35f, worldCenter: transform.position + Vector3.up * 2f);
                    TopDownCamera.Shake(0.35f);
                }
            }

            UpdateVisual(dt);
        }

        private void UpdateHold(float dt)
        {
            if (_held.ConsumeStruggle())
            {
                _holdTimer -= 0.3f;
                _wobble = Mathf.Max(_wobble, 1f);
                ScreenFx.Pulse(radial: 0.06f, split: 4f, duration: 0.2f, worldCenter: transform.position + Vector3.up * 2f);
            }

            // Внутри — всё немного «плывёт»
            ScreenFx.Pulse(chromatic: 0.6f, lens: -0.2f, duration: 0.25f);

            _holdTimer -= dt;
            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = 0.7f;
                _held.Health.TakeDamage(new DamageInfo(_tickDamage, gameObject, Team.Enemy,
                    _held.transform.position, Vector3.up));
            }

            if (_holdTimer <= 0f || _boss.IsDead || _held.IsDead)
                Spit();
        }

        private void UpdateVisual(float dt)
        {
            if (!_boss.IsFlying)
                _groundY = transform.position.y;

            if (groundShadow != null)
            {
                Vector3 p = transform.position;
                groundShadow.position = new Vector3(p.x, _groundY + 0.03f, p.z);
                float height = Mathf.Max(0f, p.y - _groundY);
                float shrink = Mathf.Clamp01(1f - height / 20f);
                groundShadow.localScale = new Vector3(5.5f * shrink, 5.5f * shrink, 1f);
            }

            if (core != null)
                core.Rotate(new Vector3(13f, 31f, 7f) * dt, Space.Self);

            if (bodyPivot == null)
                return;

            // Целевая форма по состоянию
            Vector3 target;
            float t = Time.time;
            if (_boss.IsDead)
                target = new Vector3(1.5f, 0.15f, 1.5f);
            else if (_boss.IsFlying)
                target = new Vector3(0.85f, 1.3f, 0.85f);
            else if (_boss.CurrentStep == AttackStep.Telegraph)
                target = Vector3.Lerp(Vector3.one, new Vector3(1.22f, 0.68f, 1.22f), _boss.StepProgress);
            else
                target = new Vector3(1f + Mathf.Sin(t * 2f) * 0.03f, 1f - Mathf.Sin(t * 2f) * 0.045f, 1f + Mathf.Sin(t * 2f) * 0.03f);

            // Удар о землю: сплющиться и отпружинить
            if (_impact > 0f)
            {
                float k = _impact;
                target = Vector3.Scale(target, new Vector3(1f + 0.35f * k, 1f - 0.45f * k, 1f + 0.35f * k));
                _impact = Mathf.MoveTowards(_impact, 0f, dt * 4f);
            }

            _currentScale = Vector3.SmoothDamp(_currentScale, target, ref _scaleVelocity, 0.07f, Mathf.Infinity, dt);

            float jiggle = Mathf.Sin(t * 22f) * _wobble * 0.08f;
            var jiggleVector = new Vector3(-jiggle * 0.6f, jiggle, -jiggle * 0.6f);
            bodyPivot.localScale = Vector3.Scale(_baseScale, _currentScale + jiggleVector);

            _wobble = Mathf.MoveTowards(_wobble, 0f, dt * 1.5f);

            if (jellyRenderer != null)
            {
                jellyRenderer.GetPropertyBlock(_block);
                _block.SetFloat(WobbleId, 0.3f + _wobble * 0.8f + (_held != null ? 0.6f : 0f));
                jellyRenderer.SetPropertyBlock(_block);
            }
        }

        private void OnDamaged(DamageInfo info)
        {
            _wobble = Mathf.Max(_wobble, 0.5f);
        }

        private void OnDefeated()
        {
            if (_held != null)
                Spit();

            ScreenFx.Pulse(radial: 0.25f, split: 12f, chromatic: 1f, white: 0.4f, duration: 1.2f, worldCenter: transform.position);
            ImpactVfx.Hit(transform.position + Vector3.up * 2f, Vector3.up, slimeColor, 60);
            ImpactVfx.Ring(transform.position, 6f, 0.8f);
            TopDownCamera.Shake(0.9f);
        }
    }
}
