using System.Collections;
using System.Collections.Generic;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// «Инкубатор» — босс этажа 2. Мозг и бой — Adilet.BossBrain (фазы, атаки, хитбоксы, телеграфы);
    /// этот компонент — тело: позы атак (передние лапы взмывают, паук встаёт на дыбы, брюшко сжимается),
    /// клыки, дыхание брюшка, свечение сот, вспышка от ударов, ярость второй фазы и смерть.
    /// Ходьбу целиком делают процедурные ноги (SpiderLegs). В сотах брюшка — запертые души (CagedSoul):
    /// мечутся, когда паука бьют, и вырываются на свободу, когда он гибнет.
    /// </summary>
    [RequireComponent(typeof(BossBrain))]
    public class SpiderBoss : MonoBehaviour
    {
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private SpiderLegs legs;
        [SerializeField] private Transform thorax;
        [SerializeField] private Transform abdomen;
        [SerializeField] private Transform fangLeft, fangRight;
        [SerializeField] private Transform abdomenCenter;
        [SerializeField] private CagedSoul[] souls = System.Array.Empty<CagedSoul>();

        [Header("Материалы")]
        [Tooltip("Материал сот (свечение душ) — копируется, чтобы пульсировать.")]
        [SerializeField] private Material glassMaterial;
        [SerializeField] private Color glassGlow = new(0.25f, 0.85f, 1f);
        [SerializeField] private float glassIntensity = 1.6f;
        [SerializeField] private Material webMaterial;
        [Tooltip("Ловчая нить (линия).")]
        [SerializeField] private Material threadMaterial;
        [SerializeField] private Material soulBoltMaterial;
        [SerializeField] private Light emberLight;
        [Tooltip("Искры душ, кружащие внутри полого брюшка.")]
        [SerializeField] private ParticleSystem soulMotes;

        [Header("Стена логова (для карабканья)")]
        [Tooltip("Центр арены на уровне пола.")]
        [SerializeField] private Transform arenaCenter;
        [Tooltip("Радиус внутренней поверхности стены.")]
        [SerializeField] private float wallRadius;
        [Tooltip("Направление на проход (врата) от центра, градусы по часовой от +Z.")]
        [SerializeField] private float entranceAngle;
        [Tooltip("Полуширина дуги у прохода (градусы), куда паук не залезает: там врата и камера.")]
        [SerializeField] private float gapHalfAngle = 16f;

        [Header("Позы")]
        [SerializeField] private float poseSharpness = 9f;
        [SerializeField] private float strikeSharpness = 30f;
        [Tooltip("Радиус под корпусом (для паука масштаба 1), откуда героиню выталкивает.")]
        [SerializeField] private float shoveRadius = 2.8f;
        [SerializeField] private float shoveSpeed = 9f;

        [Header("Смерть")]
        [SerializeField] private float collapseTime = 1.4f;
        [SerializeField] private float soulInterval = 0.12f;
        [Tooltip("Сколько душ всего падает на пол за весь бой (на отметках здоровья и при смерти) — их можно собрать. Остальные улетают свободными.")]
        [SerializeField, Min(0)] private int totalSoulPickups = 3;

        public Material WebMaterial => webMaterial;
        public Material ThreadMaterial => threadMaterial != null ? threadMaterial : webMaterial;
        public Material SoulBoltMaterial => soulBoltMaterial;
        public Vector3 MouthPosition => thorax != null ? thorax.TransformPoint(new Vector3(0f, 0.2f, 3.3f)) : transform.position;
        public Vector3 AbdomenCenter => abdomenCenter != null ? abdomenCenter.position : transform.position;
        public bool DeathFinished { get; private set; }
        public IReadOnlyList<CagedSoul> Souls => souls;

        // ---- Стена ----
        /// <summary>Состояние подъёма по стене (заполняет SpiderClimbAttack; ассет атаки общий, поэтому тут).</summary>
        public class ClimbData
        {
            public Vector3 start, wallPosition;
            public Quaternion startRotation, wallRotation;
            public float u, height, moveSign, lastProgress;
            public bool onWall;
        }

        public ClimbData Climb { get; } = new();

        /// <summary>Точки падения сгустков навеса (заполняет SpiderWebMortarAttack).</summary>
        public class MortarData
        {
            public Vector3[] offsets;
            public Vector3 anchor;
            public bool launched;
            public float ringTimer;
        }

        public MortarData Mortar { get; } = new();
        public bool HasWalls => arenaCenter != null && wallRadius > 1f;
        public Vector3 ArenaCenter => arenaCenter != null ? arenaCenter.position : transform.position;
        public float FloorY => ArenaCenter.y;
        public float WallRadius => wallRadius;

        /// <summary>Угол точки по стене, отсчитанный от прохода (0..360, проход исключён).</summary>
        public float WallAngleOf(Vector3 position)
        {
            Vector3 d = position - ArenaCenter;
            float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float u = Mathf.DeltaAngle(entranceAngle, a);
            if (u < 0f)
                u += 360f;
            return Mathf.Clamp(u, gapHalfAngle, 360f - gapHalfAngle);
        }

        /// <summary>Точка на внутренней поверхности стены (inset — отступ внутрь арены).</summary>
        public Vector3 WallPoint(float u, float height, float inset = 0f)
        {
            float a = (entranceAngle + u) * Mathf.Deg2Rad;
            Vector3 dir = new(Mathf.Sin(a), 0f, Mathf.Cos(a));
            return ArenaCenter + dir * (wallRadius - inset) + Vector3.up * height;
        }

        /// <summary>Поворот паука на стене: брюхом к стене, головой вверх и чуть по ходу движения.</summary>
        public Quaternion WallRotation(float u, float moveSign)
        {
            float a = (entranceAngle + u) * Mathf.Deg2Rad;
            Vector3 inward = -new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            Vector3 tangent = new(Mathf.Cos(a), 0f, -Mathf.Sin(a));
            Vector3 forward = Vector3.ProjectOnPlane(Vector3.up + tangent * (moveSign * 0.9f), inward);
            return Quaternion.LookRotation(forward.normalized, inward);
        }

        public void OnWallLanded()
        {
            Climb.onWall = true;
            BeginWallShot();
            if (legs != null)
                legs.Snap();
            ImpactVfx.Dust(transform.position, 2.5f, 12);
            TopDownCamera.Shake(0.4f);
            GameAudio.Play(Sfx.RamImpact, transform.position, 0.7f, 1.15f);
        }

        public void OnWallLeft()
        {
            Climb.onWall = false;
            EndWallShot();
        }

        // Пока паук на стене, игровая камера отходит: в кадре и он, и героиня
        private Transform _wallFocus;
        private int _wallShot;

        private void BeginWallShot()
        {
            if (_player == null || _wallShot != 0)
                return;
            if (_wallFocus == null)
                _wallFocus = new GameObject("SpiderWallFocus").transform;
            _wallFocus.position = Vector3.Lerp(_player.transform.position, transform.position, 0.45f);
            float d = Vector3.Distance(_player.transform.position, transform.position);
            // Круто сверху: камера над стеной логова, и стена не закрывает героиню у врат
            _wallShot = TopDownCamera.PlayShot(pitch: 66f, distance: Mathf.Clamp(12f + d * 0.75f, 22f, 38f),
                focus: _wallFocus, focusOffset: Vector3.up, sharpness: 2.2f);
        }

        private void EndWallShot()
        {
            if (_wallShot == 0)
                return;
            TopDownCamera.ClearShot(2.5f, _wallShot);
            _wallShot = 0;
        }

        private void UpdateWallShot(float dt)
        {
            if (_wallShot == 0 || _wallFocus == null || _player == null)
                return;
            Vector3 mid = Vector3.Lerp(_player.transform.position, transform.position, 0.45f);
            mid.y = Mathf.Min(mid.y, FloorY + 3f);
            _wallFocus.position = Vector3.Lerp(_wallFocus.position, mid, 1f - Mathf.Exp(-3f * dt));
        }

        /// <summary>Плевок паутиной веером в точку (со стены — сверху вниз).</summary>
        public void SpitAt(Vector3 target, int count, float spread, float speed, float damage)
        {
            Vector3 origin = MouthPosition;
            Vector3 dir = (target + Vector3.up * 1f - origin).normalized;
            GameAudio.Play(Sfx.SlimeSpit, origin, 0.9f, 1.2f);
            for (int i = 0; i < count; i++)
            {
                float angle = count > 1 ? Mathf.Lerp(-spread * 0.5f, spread * 0.5f, i / (float)(count - 1)) : 0f;
                Vector3 d = Quaternion.AngleAxis(angle, Vector3.up) * dir;
                Projectile.Spawn(origin, d * speed, gameObject, Team.Enemy, damage, 0.35f, 3f, webMaterial, null,
                    new Color(0.85f, 0.9f, 0.95f), Vector3.one * 0.7f, VfxMeshes.Sphere, true);
            }
            ImpactVfx.Hit(origin, dir, new Color(0.9f, 0.92f, 0.95f), 8);
            _fangOpen = 1f;
        }

        private BossBrain _brain;
        private TestPlayer _player;
        private Health _health;
        private Renderer[] _renderers;
        private readonly List<(Renderer r, int index)> _flashSlots = new();
        private MaterialPropertyBlock _block;
        private Material _glassInstance;
        private float _flash;
        private float _glassBoost;
        private float _fangOpen;
        private float _roar;
        private float _emberBase;
        private bool _dying;
        private int _pickupsGiven;   // сколько душ уже упало на пол в этом бою
        private int _front1L = -1, _front1R = -1, _front2L = -1, _front2R = -1;
        private readonly float[] _weights = new float[8];
        private Vector3 _abdomenBaseScale = Vector3.one;
        private Quaternion _fangBaseL, _fangBaseR;

        // ---------------------------------------------------------------------

        private void Awake()
        {
            _brain = GetComponent<BossBrain>();
            _health = GetComponent<Health>();
            _block = new MaterialPropertyBlock();
            _renderers = GetComponentsInChildren<Renderer>(true);

            // Тело брюшка — свой коллайдер (по нему бьёт героиня); с собственным CharacterController не сталкивается
            var controller = GetComponent<CharacterController>();
            foreach (var c in GetComponentsInChildren<Collider>(true))
                if (c != controller && !c.isTrigger)
                    Physics.IgnoreCollision(controller, c);

            // Вспышка от удара — только по панцирю и кости (не по сотам и глазам)
            foreach (var r in _renderers)
            {
                if (r.GetComponentInParent<CagedSoul>() != null || r.GetComponentInParent<Hitbox>() != null)
                    continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null)
                        continue;
                    if (mats[i] == glassMaterial)
                    {
                        _glassInstance ??= new Material(glassMaterial) { name = glassMaterial.name + " (Spider)" };
                        mats[i] = _glassInstance;
                        r.sharedMaterials = mats;
                        continue;
                    }
                    string n = mats[i].name;
                    if (n.Contains("Bone") || n.Contains("Chitin") || n.Contains("Claw"))
                        _flashSlots.Add((r, i));
                }
            }

            if (legs != null)
            {
                var all = legs.Legs;
                for (int i = 0; i < all.Length; i++)
                {
                    switch (all[i].name)
                    {
                        case "L1": _front1L = i; break;
                        case "R1": _front1R = i; break;
                        case "L2": _front2L = i; break;
                        case "R2": _front2R = i; break;
                    }
                }
                legs.Planted += OnPlanted;
            }
            if (abdomen != null)
                _abdomenBaseScale = abdomen.localScale;
            if (fangLeft != null) _fangBaseL = fangLeft.localRotation;
            if (fangRight != null) _fangBaseR = fangRight.localRotation;
            if (emberLight != null)
                _emberBase = emberLight.intensity;
        }

        private void Start()
        {
            // Паук высокий — героиня пробегает под ним между лап, а он не взбирается ей на голову при выпаде.
            // Удары (Hitbox — триггеры) это не затрагивает.
            var player = FindAnyObjectByType<TestPlayer>();
            if (player == null)
                return;
            _player = player;
            var playerColliders = player.GetComponentsInChildren<Collider>(true);
            foreach (var mine in GetComponentsInChildren<Collider>(true))
            {
                if (mine.isTrigger)
                    continue;
                foreach (var theirs in playerColliders)
                    if (!theirs.isTrigger)
                        Physics.IgnoreCollision(mine, theirs);
            }
        }

        private void OnEnable()
        {
            _health.Damaged += OnDamaged;
            _brain.PhaseChanged += OnPhaseChanged;
            _brain.Defeated += OnDefeated;
        }

        private void OnDisable()
        {
            _health.Damaged -= OnDamaged;
            _brain.PhaseChanged -= OnPhaseChanged;
            _brain.Defeated -= OnDefeated;
        }

        private void OnDestroy()
        {
            EndWallShot();
            if (_wallFocus != null)
                Destroy(_wallFocus.gameObject);
            if (_glassInstance != null)
                Destroy(_glassInstance);
        }

        // ---------------------------------------------------------------------
        // События боя
        // ---------------------------------------------------------------------

        private void OnDamaged(DamageInfo info)
        {
            _flash = 1f;
            if (soulMotes != null)
                soulMotes.Emit(6);
            foreach (var soul in souls)
                if (soul != null && Random.value < 0.6f)
                    soul.Agitate(0.5f);
        }

        private void OnPhaseChanged(int phase)
        {
            Roar(1.6f);
            GameHud.ShowHint("Души в сотах бьются о стенки — Арахнид-инкубатор в ярости!", 3f);
        }

        /// <summary>Встать на дыбы с поднятыми лапами и затрясти брюшком (появление, смена фазы).</summary>
        public void Roar(float duration)
        {
            _roar = duration;
            TopDownCamera.Shake(0.5f);
            GameAudio.Play(Sfx.SpiderHiss, MouthPosition, 1f, 0.85f);
            ScreenFx.Pulse(radial: 0.12f, chromatic: 0.5f, duration: 0.6f, worldCenter: MouthPosition);
            foreach (var soul in souls)
                if (soul != null)
                    soul.Agitate(1f);
        }

        /// <summary>Удар пришёлся (активная фаза атаки).</summary>
        public void OnStrike(SpiderAttack attack)
        {
            switch (attack.pose)
            {
                case SpiderPose.Stab:
                {
                    Vector3 p = transform.position + transform.forward * (attack.forwardOffset + attack.length * 0.6f);
                    ImpactVfx.Dust(p, 1.5f, 8);
                    TopDownCamera.Shake(0.35f);
                    GameAudio.Play(Sfx.RamImpact, p, 0.55f, 1.35f);
                    break;
                }
                case SpiderPose.Slam:
                {
                    Vector3 p = transform.position + transform.forward * attack.forwardOffset;
                    ImpactVfx.Ring(p, attack.radius, 0.6f);
                    ImpactVfx.Dust(p, attack.radius, 24);
                    TopDownCamera.Shake(0.8f);
                    HitFlashVolume.PulseAll(0.4f);
                    GameAudio.Play(Sfx.RamImpact, p, 1f, 0.95f);
                    break;
                }
                case SpiderPose.Leap:
                case SpiderPose.Climb:
                {
                    Vector3 p = transform.position;
                    ImpactVfx.Ring(p, attack.radius, 0.8f);
                    ImpactVfx.Ring(p, attack.radius * 1.6f, 0.3f);
                    ImpactVfx.Dust(p, attack.radius, 30);
                    TopDownCamera.Shake(1f);
                    GameAudio.Play(Sfx.RamImpact, p, 1f, 0.8f);
                    ScreenFx.Pulse(radial: 0.2f, chromatic: 0.6f, white: 0.15f, duration: 0.7f, worldCenter: p);
                    if (legs != null)
                        legs.Snap();
                    break;
                }
                case SpiderPose.Spit:
                    ImpactVfx.Hit(MouthPosition, transform.forward, new Color(0.9f, 0.92f, 0.95f), 10);
                    GameAudio.Play(Sfx.SlimeSpit, MouthPosition, 1f, 1.1f);
                    break;
                case SpiderPose.Burst:
                    _glassBoost = 3f;
                    GameAudio.Play(Sfx.SlimeSpit, AbdomenCenter, 1f, 0.75f);
                    GameAudio.Play(Sfx.GhostWhisper, AbdomenCenter, 0.8f);
                    if (soulMotes != null)
                        soulMotes.Emit(30);
                    GlowFx.Ring(AbdomenCenter, Vector3.up, 1f, 9f, glassGlow * 3f, 0.5f);
                    ScreenFx.Pulse(radial: 0.15f, chromatic: 0.7f, duration: 0.5f, worldCenter: AbdomenCenter);
                    TopDownCamera.Shake(0.4f);
                    foreach (var soul in souls)
                        if (soul != null)
                            soul.Agitate(1f);
                    break;
            }
        }

        /// <summary>
        /// Сбита часть здоровья (BossCheckpoints): из сот по очереди вырывается доля душ (их всего / parts).
        /// pickups из них падают на пол — их можно забрать прямо в бою; остальные улетают свободными.
        /// Одна душа из общего запаса (totalSoulPickups) всегда оставлена на смерть паука.
        /// </summary>
        public void ReleaseSegmentSouls(int parts, int pickups = 1)
        {
            if (_dying)
                return;
            pickups = Mathf.Clamp(pickups, 0, Mathf.Max(0, totalSoulPickups - _pickupsGiven - 1));
            var caged = new List<CagedSoul>();
            foreach (var soul in souls)
                if (soul != null && !soul.IsFree)
                    caged.Add(soul);
            int count = Mathf.Min(caged.Count, Mathf.Max(1, souls.Length / Mathf.Max(1, parts)));
            if (count <= 0)
                return;
            for (int i = caged.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (caged[i], caged[j]) = (caged[j], caged[i]);
            }
            StartCoroutine(SegmentSoulsRoutine(caged.GetRange(0, count), Mathf.Min(pickups, count)));
        }

        private IEnumerator SegmentSoulsRoutine(List<CagedSoul> escaping, int pickups)
        {
            // Всё брюшко вздрагивает и вспыхивает, души в сотах бьются
            Roar(0.7f);
            GlowPulse(2.5f);
            GlowFx.Ring(AbdomenCenter, Vector3.up, 1f, 7f, glassGlow * 2.5f, 0.6f, thick: true);
            if (soulMotes != null)
                soulMotes.Emit(20);
            yield return new WaitForSeconds(0.25f);

            int dropped = 0;
            for (int i = 0; i < escaping.Count; i++)
            {
                if (_dying)
                    yield break;   // добьют в смерти
                var soul = escaping[i];
                // Падающие вперемешку с улетающими: 2-я, 4-я…
                bool drop = dropped < pickups && (i % 2 == 1 || escaping.Count - i <= pickups - dropped);
                if (drop)
                {
                    dropped++;
                    _pickupsGiven++;
                }
                Vector3 home = Vector3.zero;
                if (drop)
                {
                    float a = Random.Range(0f, 360f) * Mathf.Deg2Rad;
                    home = transform.position + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(4.5f, 6.5f);
                    if (HasWalls)
                    {
                        Vector3 d = home - ArenaCenter;
                        d.y = 0f;
                        if (d.magnitude > wallRadius - 3f)
                            home = ArenaCenter + d.normalized * (wallRadius - 3f);
                    }
                    home.y = FloorY + 1.2f;
                }
                soul.Escape(home, 0f, drop, windup: 0.6f, flightTime: drop ? 0.95f : 1.15f);
                _glassBoost = Mathf.Max(_glassBoost, 1.2f);
                yield return new WaitForSeconds(0.22f);
            }
        }

        /// <summary>Вспышка внутренней стенки брюшка (выводок, лечение).</summary>
        public void GlowPulse(float amount)
        {
            _glassBoost = Mathf.Max(_glassBoost, amount);
            if (soulMotes != null)
                soulMotes.Emit(4);
        }

        /// <summary>Выпустил сгустки навеса: брюшко дёрнулось, клыки разошлись.</summary>
        public void OnWebLaunch()
        {
            _fangOpen = 1f;
            _glassBoost = Mathf.Max(_glassBoost, 0.8f);
            ImpactVfx.Hit(MouthPosition, Vector3.up, new Color(0.9f, 0.92f, 0.95f), 10);
            TopDownCamera.Shake(0.2f);
            GameAudio.Play(Sfx.SlimeSpit, MouthPosition, 0.9f, 0.9f);
        }

        public void OnLeapStart()
        {
            ImpactVfx.Dust(transform.position, 4f, 16);
            TopDownCamera.Shake(0.3f);
            GameAudio.Play(Sfx.Dash, transform.position, 1f, 0.65f);
        }

        private void OnPlanted(Vector3 foot)
        {
            if (Random.value < 0.5f)
                ImpactVfx.Dust(foot, 0.5f, 2);
            if (!_dying)
                GameAudio.Play(Sfx.SpiderSkitter, foot, 0.8f);
        }

        private void OnDefeated()
        {
            if (!_dying)
                StartCoroutine(DeathRoutine());
        }

        // ---------------------------------------------------------------------
        // Позы
        // ---------------------------------------------------------------------

        private void Update()
        {
            float dt = Time.deltaTime;
            if (legs == null)
                return;

            legs.Flying = _brain.IsFlying && !Climb.onWall;
            UpdateWallShot(dt);
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 6f);
            _glassBoost = Mathf.MoveTowards(_glassBoost, 0f, dt * 2.5f);
            _roar = Mathf.Max(0f, _roar - dt);

            Vector3 offset = Vector3.zero, euler = Vector3.zero;
            float fang = 0.15f + 0.1f * Mathf.Sin(Time.time * 3.1f);
            float squeeze = 0f;
            for (int i = 0; i < _weights.Length; i++)
                _weights[i] = 0f;
            bool snap = false;

            var attack = _brain.CurrentAttack as SpiderAttack;
            float p = _brain.StepProgress;
            var step = _brain.CurrentStep;
            Vector3 fwd = transform.forward, root = transform.position;
            float s = legs.Body != null ? legs.Body.lossyScale.x : 1f; // позы заданы для паука масштаба 1

            if (_dying)
            {
                // Корпус лёг, лапы растопырены — всё делает Collapse в SpiderLegs
                fang = 0.6f;
            }
            else if (_roar > 0f || _brain.StateName == "PhaseChange")
            {
                // Встал на дыбы: передние лапы вверх, брюшко трясётся
                euler.x = -24f;
                offset = new Vector3(0f, 0.9f, -0.6f);
                fang = 1f;
                RaiseFront(1f, 4.2f * s, 1.6f * s, true);
                offset += Random.insideUnitSphere * 0.08f;
            }
            else if (attack != null && step != AttackStep.None)
            {
                switch (attack.pose)
                {
                    case SpiderPose.Stab:
                        if (step == AttackStep.Telegraph)
                        {
                            float k = Ease(p);
                            euler.x = -12f * k;
                            offset = new Vector3(0f, 0.4f * k, -0.6f * k);
                            fang = Mathf.Lerp(0.2f, 1f, k);
                            SetFront(_front1L, _front1R, root + (fwd * 2.2f + Vector3.up * 4.2f) * s, 1.3f * s, k);
                        }
                        else if (step == AttackStep.Active)
                        {
                            euler.x = 10f;
                            offset = new Vector3(0f, -0.3f, 0.6f);
                            fang = 1f;
                            SetFront(_front1L, _front1R, root + fwd * (attack.forwardOffset + attack.length * 0.75f), 0.8f * s, 1f);
                            snap = true;
                        }
                        else
                        {
                            float k = 1f - p;
                            euler.x = 10f * k;
                            SetFront(_front1L, _front1R, root + fwd * (attack.forwardOffset + attack.length * 0.75f), 0.8f * s, k);
                        }
                        break;

                    case SpiderPose.Slam:
                        if (step == AttackStep.Telegraph)
                        {
                            float k = Ease(p);
                            euler.x = -28f * k;
                            offset = new Vector3(0f, 1.1f * k, -1f * k);
                            fang = k;
                            SetFront(_front1L, _front1R, root + (fwd * 1.8f + Vector3.up * 5.2f) * s, 1.6f * s, k);
                            SetFront(_front2L, _front2R, root + (fwd * 1.2f + Vector3.up * 3.6f) * s, 2.6f * s, k * 0.85f);
                        }
                        else
                        {
                            float k = step == AttackStep.Active ? 1f : 1f - p;
                            euler.x = 14f * k;
                            offset = new Vector3(0f, -0.5f * k, 0.5f * k);
                            Vector3 c = root + fwd * attack.forwardOffset;
                            SetFront(_front1L, _front1R, c + fwd * (0.8f * s), 1.3f * s, k);
                            SetFront(_front2L, _front2R, c - fwd * (0.6f * s), 2.8f * s, k);
                            snap = step == AttackStep.Active;
                        }
                        break;

                    case SpiderPose.Spit:
                    {
                        float k = step == AttackStep.Telegraph ? Ease(p) : step == AttackStep.Active ? 1f : 1f - p;
                        offset = new Vector3(0f, -0.5f * k, -0.3f * k);
                        euler.x = step == AttackStep.Active ? -10f : 6f * k;
                        fang = Mathf.Lerp(0.2f, 1f, k);
                        squeeze = step == AttackStep.Telegraph ? k : -0.6f * k;
                        break;
                    }

                    case SpiderPose.Burst:
                    {
                        float k = step == AttackStep.Telegraph ? Ease(p) : step == AttackStep.Active ? 1f : 1f - p;
                        offset = new Vector3(0f, -0.7f * k, 0f) + Random.insideUnitSphere * (0.06f * k);
                        squeeze = step == AttackStep.Telegraph ? -k : 0.5f * k;
                        _glassBoost = Mathf.Max(_glassBoost, 2.2f * k);
                        fang = 0.6f;
                        break;
                    }

                    case SpiderPose.Climb:
                        if (step == AttackStep.Telegraph && attack is SpiderClimbAttack climb)
                        {
                            bool coiled = p >= climb.crawlEnd && p < climb.pounceStart;
                            offset = coiled ? new Vector3(0f, -0.7f, 0f) : Vector3.zero;
                            fang = coiled ? 1f : 0.45f;
                        }
                        else if (step == AttackStep.Active || step == AttackStep.Recovery)
                        {
                            float k = step == AttackStep.Active ? 1f : 1f - p;
                            offset = new Vector3(0f, -0.9f * k, 0f);
                        }
                        break;

                    case SpiderPose.Leap:
                        if (step == AttackStep.Telegraph && !_brain.IsFlying)
                        {
                            float k = Ease(Mathf.Clamp01(p / 0.6f));
                            offset = new Vector3(0f, -1.1f * k, 0f);
                            euler.x = -6f * k;
                            fang = k;
                        }
                        else if (step == AttackStep.Active || step == AttackStep.Recovery)
                        {
                            float k = step == AttackStep.Active ? 1f : 1f - p;
                            offset = new Vector3(0f, -0.9f * k, 0f);
                        }
                        break;
                }
            }

            offset *= s;

            // Подмена ступней (передние лапы в атаке) — плавно, удар — резко
            float sharp = snap ? strikeSharpness : poseSharpness;
            var all = legs.Legs;
            for (int i = 0; i < all.Length && i < _weights.Length; i++)
            {
                float w = Mathf.Lerp(all[i].overrideWeight, _weights[i], 1f - Mathf.Exp(-sharp * dt));
                if (_weights[i] > 0f)
                    all[i].overridePos = Vector3.Lerp(all[i].overrideWeight > 0.01f ? all[i].overridePos : all[i].foot, _targets[i], 1f - Mathf.Exp(-sharp * dt));
                all[i].overrideWeight = w;
            }

            legs.BodyOffset = Vector3.Lerp(legs.BodyOffset, offset, 1f - Mathf.Exp(-sharp * dt));
            legs.BodyEuler = Vector3.Lerp(legs.BodyEuler, euler, 1f - Mathf.Exp(-sharp * dt));

            // Клыки
            _fangOpen = Mathf.Lerp(_fangOpen, fang, 1f - Mathf.Exp(-12f * dt));
            if (fangLeft != null)
                fangLeft.localRotation = _fangBaseL * Quaternion.Euler(-25f * _fangOpen, 0f, -22f * _fangOpen);
            if (fangRight != null)
                fangRight.localRotation = _fangBaseR * Quaternion.Euler(-25f * _fangOpen, 0f, 22f * _fangOpen);

            // Брюшко дышит; сжимается перед плевком и раздувается перед выбросом душ
            if (abdomen != null)
            {
                float breathe = Mathf.Sin(Time.time * 1.8f) * 0.025f;
                float swell = 1f + breathe - squeeze * 0.08f;
                abdomen.localScale = Vector3.Scale(_abdomenBaseScale, new Vector3(swell, swell * (1f + squeeze * 0.04f), swell));
            }

            ShoveFromUnderBody();
            UpdateMaterials();
        }

        /// <summary>Под брюхом не отсидеться: корпус мягко выталкивает героиню наружу.</summary>
        private void ShoveFromUnderBody()
        {
            if (_player == null || _dying || _brain.IsFlying || !_brain.FightStarted || legs == null || legs.Body == null)
                return;
            float s = legs.Body.lossyScale.x;
            Vector3 center = transform.position + transform.forward * (0.4f * s);
            Vector3 d = _player.transform.position - center;
            float dy = d.y;
            d.y = 0f;
            float radius = shoveRadius * s;
            if (Mathf.Abs(dy) > 3f || d.sqrMagnitude > radius * radius)
                return;
            Vector3 dir = d.sqrMagnitude > 0.01f ? d.normalized : -transform.forward;
            _player.Push(dir * Mathf.Lerp(shoveSpeed, shoveSpeed * 0.4f, d.magnitude / radius));
        }

        private readonly Vector3[] _targets = new Vector3[8];

        private void SetFront(int left, int right, Vector3 center, float halfWidth, float weight)
        {
            Vector3 side = transform.right * halfWidth;
            SetLeg(left, center - side, weight);
            SetLeg(right, center + side, weight);
        }

        private void RaiseFront(float weight, float height, float halfWidth, bool wave)
        {
            Vector3 root = transform.position, fwd = transform.forward;
            float s = legs.Body != null ? legs.Body.lossyScale.x : 1f;
            float w1 = wave ? Mathf.Sin(Time.time * 9f) * 0.5f : 0f;
            SetLeg(_front1L, root + fwd * (2.4f * s) + Vector3.up * (height + w1) - transform.right * halfWidth, weight);
            SetLeg(_front1R, root + fwd * (2.4f * s) + Vector3.up * (height - w1) + transform.right * halfWidth, weight);
            SetLeg(_front2L, root + fwd * (1.4f * s) + Vector3.up * (height * 0.7f - w1) - transform.right * (halfWidth + 1.2f * s), weight * 0.8f);
            SetLeg(_front2R, root + fwd * (1.4f * s) + Vector3.up * (height * 0.7f + w1) + transform.right * (halfWidth + 1.2f * s), weight * 0.8f);
        }

        private void SetLeg(int index, Vector3 position, float weight)
        {
            if (index < 0 || index >= _weights.Length)
                return;
            _targets[index] = position;
            _weights[index] = Mathf.Max(_weights[index], weight);
        }

        private static float Ease(float t) => 1f - (1f - t) * (1f - t);

        private void UpdateMaterials()
        {
            // Вспышка от удара — панцирь светлеет
            Color flash = Color.white * (_flash * 0.9f);
            foreach (var (r, index) in _flashSlots)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(_block, index);
                _block.SetColor(EmissionId, flash);
                r.SetPropertyBlock(_block, index);
            }

            // Соты: тихо пульсируют; к концу боя — ярче (души чуют свободу); после смерти гаснут
            if (_glassInstance != null)
            {
                float hp = _health != null ? _health.Normalized : 1f;
                float free = 0f;
                foreach (var soul in souls)
                    if (soul != null && soul.IsFree)
                        free += 1f;
                float alive = souls.Length > 0 ? 1f - free / souls.Length : 1f;
                float pulse = 1f + 0.25f * Mathf.Sin(Time.time * (2f + 3f * (1f - hp)));
                float intensity = glassIntensity * pulse * Mathf.Lerp(1.6f, 1f, hp) * alive + _glassBoost;
                _glassInstance.SetColor(EmissionId, glassGlow * intensity + Color.white * (_flash * 0.3f));
            }

            if (emberLight != null)
                emberLight.intensity = _dying ? Mathf.MoveTowards(emberLight.intensity, 0f, Time.deltaTime * _emberBase)
                    : _emberBase * (1f + 0.2f * Mathf.Sin(Time.time * 2.4f) + _flash * 0.6f);
        }

        // ---------------------------------------------------------------------
        // Смерть: лапы подкашиваются, корпус ложится, соты лопаются одна за другой
        // ---------------------------------------------------------------------

        private IEnumerator DeathRoutine()
        {
            _dying = true;
            DeathFinished = false;
            if (legs != null)
                legs.ClearOverrides();

            TopDownCamera.Shake(0.7f);
            GameAudio.Play(Sfx.SpiderHiss, MouthPosition, 1f, 0.6f);
            ScreenFx.Pulse(radial: 0.2f, chromatic: 0.8f, white: 0.08f, duration: 1f, worldCenter: AbdomenCenter);
            foreach (var soul in souls)
                if (soul != null)
                    soul.Agitate(1f);

            float t = 0f;
            while (t < collapseTime)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / collapseTime);
                if (legs != null)
                {
                    legs.Collapse = k * k;
                    legs.BodyEuler = new Vector3(Mathf.Sin(k * Mathf.PI) * -14f + k * 6f, 0f, Mathf.Sin(k * 7f) * 4f * (1f - k));
                    legs.BodyOffset = Vector3.zero;
                }
                yield return null;
            }
            ImpactVfx.Ring(transform.position, 7f, 0.4f);
            ImpactVfx.Dust(transform.position, 6f, 30);
            TopDownCamera.Shake(0.9f);
            GameAudio.Play(Sfx.RamImpact, transform.position, 1f, 0.7f);
            yield return new WaitForSeconds(0.5f);

            // Соты лопаются по кругу — сверху вниз, вперемешку
            // Только те, что ещё в сотах (часть вырвалась на отметках здоровья)
            var order = new List<CagedSoul>();
            foreach (var soul in souls)
                if (soul != null && !soul.IsFree)
                    order.Add(soul);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            // Часть душ ослабла: падает на пол вокруг паука, их можно забрать. Перемешаны с улетающими.
            // Столько, чтобы за весь бой на пол упало ровно totalSoulPickups (часть уже упала на отметках)
            int leftBehind = Mathf.Min(Mathf.Max(0, totalSoulPickups - _pickupsGiven), order.Count);
            var fallen = new HashSet<CagedSoul>();
            for (int i = 0; i < leftBehind; i++)
                fallen.Add(order[(i * order.Count) / leftBehind]);
            _pickupsGiven += leftBehind;
            int dropped = 0;
            foreach (var soul in order)
            {
                if (soul == null)
                    continue;
                if (fallen.Contains(soul))
                {
                    float a = (dropped * 360f / Mathf.Max(1, fallen.Count) + Random.Range(-20f, 20f)) * Mathf.Deg2Rad;
                    Vector3 home = transform.position + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(4.5f, 7f);
                    if (HasWalls)
                    {
                        Vector3 d = home - ArenaCenter;
                        d.y = 0f;
                        if (d.magnitude > wallRadius - 3f)
                            home = ArenaCenter + d.normalized * (wallRadius - 3f);
                    }
                    home.y = FloorY + 1.2f;
                    soul.Drop(home, Random.Range(0f, 0.2f));
                    dropped++;
                }
                else
                    soul.Free(Random.Range(0f, 0.3f));
                _glassBoost = 1.5f;
                TopDownCamera.Shake(0.12f);
                yield return new WaitForSeconds(soulInterval);
            }

            if (soulMotes != null)
                soulMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting); // пусто: искры дотлевают
            ScreenFx.Pulse(radial: 0.1f, white: 0.1f, duration: 1f, worldCenter: AbdomenCenter);
            if (dropped > 0)
                GameHud.ShowHint("Ослабшие души остались у паука — подойди и забери их силу.", 4f);
            GlowFx.Ring(AbdomenCenter, Vector3.up, 1f, 12f, glassGlow * 3f, 0.8f);
            yield return new WaitForSeconds(1.6f);
            DeathFinished = true;
        }

        /// <summary>Вернуть всё как было (сброс арены, отладка).</summary>
        public void ResetVisual()
        {
            StopAllCoroutines();
            _dying = false;
            _pickupsGiven = 0;
            DeathFinished = false;
            Climb.onWall = false;
            if (legs != null)
            {
                legs.Collapse = 0f;
                legs.ClearOverrides();
                legs.Snap();
            }
            foreach (var soul in souls)
                if (soul != null)
                    soul.Restore();
            if (emberLight != null)
                emberLight.intensity = _emberBase;
            if (soulMotes != null)
                soulMotes.Play();
        }
    }
}
