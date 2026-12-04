using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>Один удар «крестового дождя»: куда, какой формы зона, когда.</summary>
    public struct CrossStrike
    {
        /// <summary>Точка удара на полу.</summary>
        public Vector3 Target;
        /// <summary>Поворот креста на полу (градусы).</summary>
        public float Yaw;
        /// <summary>Сколько секунд от взлёта меча до удара (всё это время на полу горит метка).</summary>
        public float Telegraph;
        /// <summary>Радиус круга в центре креста.</summary>
        public float Radius;
        /// <summary>Длина рукава от центра.</summary>
        public float ArmLength;
        /// <summary>Полуширина рукава.</summary>
        public float ArmWidth;
        public float Damage;
        /// <summary>Масштаб меча и взрыва.</summary>
        public float Size;
        /// <summary>Задержка перед взлётом.</summary>
        public float Delay;
        /// <summary>Большой крест: импакт-кадры, сильная тряска.</summary>
        public bool Grand;
    }

    /// <summary>
    /// Жёлтый крестовый меч прото-ангела (создаётся кодом):
    ///   1) вылетает из макушки ангела дугой вверх (золотой след);
    ///   2) висит остриём вниз над целью, медленно вращаясь и поблёскивая; на полу — метка-крест (контур тёмно-золотой,
    ///      заливка растёт от центра к концам рукавов; перед самым ударом вспыхивает);
    ///   3) срывается вниз и вонзается в пол — взрыв-крест света до неба (CrossBlast, как в «Евангелионе»), кольцо-волна,
    ///      пыль, тряска; урон тем, кто в кресте (круг + два рукава). Рывок с неуязвимостью спасает;
    ///   4) торчит из пола, тускнеет и уходит вниз.
    /// Всё в игровом времени: хит-стоп и пауза его замораживают.
    /// </summary>
    public class CrossSword : MonoBehaviour
    {
        private enum Phase { Waiting, Rising, Hovering, Falling, Stuck, Sinking }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowColorId = Shader.PropertyToID("_Color");
        private static int _serial;

        private const float SkyHeight = 22f;
        /// <summary>Меч крупнее базовой модели (~6,6 м вместо ~5 м).</summary>
        private const float SwordScale = 1.3f;
        private const float RiseTime = 0.4f;
        private const float FallTime = 0.16f;
        private const float StuckTime = 1.1f;
        private const float SinkTime = 0.45f;

        private AngelBoss _boss;
        private CrossStrike _strike;
        private Phase _phase = Phase.Waiting;
        private float _time, _phaseTime;
        private Vector3 _launch, _sky, _hoverEnd;
        private float _spin;

        private Transform _sword;
        private TrailRenderer _trail;
        private Transform _marker;
        private Renderer _outerDisc, _outerArmA, _outerArmB, _fillDisc, _fillArmA, _fillArmB;
        private MaterialPropertyBlock _block;
        private float _lift;

        private static readonly Color OuterColor = new(0.42f, 0.26f, 0.02f);
        private static readonly Color FillColor = new(2.6f, 1.75f, 0.25f);
        private static readonly Color FlashColor = new(4f, 3.6f, 2.2f);

        public bool Done => _phase == Phase.Sinking && _phaseTime >= SinkTime;

        public static CrossSword Launch(AngelBoss boss, CrossStrike strike)
        {
            var go = new GameObject("CrossSword");
            var sword = go.AddComponent<CrossSword>();
            sword.Setup(boss, strike);
            return sword;
        }

        private void Setup(AngelBoss boss, CrossStrike strike)
        {
            _boss = boss;
            _strike = strike;
            _strike.Size = Mathf.Max(0.3f, strike.Size);
            _strike.Telegraph = Mathf.Max(RiseTime + FallTime + 0.2f, strike.Telegraph);
            _block = new MaterialPropertyBlock();
            // Метки соседних мечей чуть на разной высоте — не мерцают там, где кресты пересекаются
            _lift = (_serial++ % 12) * 0.002f;
            _spin = Random.Range(0f, 360f);

            BuildSword();
            BuildMarker();
            _sword.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
        }

        // =====================================================================
        // Кадр
        // =====================================================================

        private void Update()
        {
            float dt = Time.deltaTime;
            _time += dt;
            _phaseTime += dt;

            switch (_phase)
            {
                case Phase.Waiting:
                    if (_time >= _strike.Delay)
                        BeginRise();
                    break;

                case Phase.Rising:
                {
                    float u = Mathf.Clamp01(_phaseTime / RiseTime);
                    float e = 1f - (1f - u) * (1f - u);
                    // Дуга: из макушки ангела вверх и к точке над целью
                    Vector3 control = Vector3.Lerp(_launch, _sky, 0.5f) + Vector3.up * 9f * _strike.Size;
                    Vector3 a = Vector3.Lerp(_launch, control, e);
                    Vector3 b = Vector3.Lerp(control, _sky, e);
                    Vector3 position = Vector3.Lerp(a, b, e);
                    Vector3 velocity = b - a;
                    // Летит остриём вперёд, к концу дуги разворачивается остриём вниз
                    Quaternion along = velocity.sqrMagnitude > 0.0001f
                        ? Quaternion.FromToRotation(Vector3.down, velocity.normalized)
                        : Quaternion.identity;
                    _sword.SetPositionAndRotation(position, Quaternion.Slerp(along, HoverRotation(), e * e));
                    if (u >= 1f)
                    {
                        _phase = Phase.Hovering;
                        _phaseTime = 0f;
                        _trail.emitting = false;
                        GlowFx.Star(_sword.position, 1.4f * _strike.Size, new Color(3f, 2.2f, 0.6f), 0.25f);
                    }
                    break;
                }

                case Phase.Hovering:
                {
                    float hoverTime = _strike.Telegraph - RiseTime - FallTime;
                    float u = Mathf.Clamp01(_phaseTime / Mathf.Max(0.01f, hoverTime));
                    _spin += dt * Mathf.Lerp(90f, 540f, u * u);
                    _sword.SetPositionAndRotation(Vector3.Lerp(_sky, _hoverEnd, u), HoverRotation());
                    if (u >= 1f)
                    {
                        _phase = Phase.Falling;
                        _phaseTime = 0f;
                        _trail.Clear();
                        _trail.emitting = true;
                    }
                    break;
                }

                case Phase.Falling:
                {
                    float u = Mathf.Clamp01(_phaseTime / FallTime);
                    _sword.SetPositionAndRotation(Vector3.Lerp(_hoverEnd, StuckPosition, u * u), HoverRotation());
                    if (u >= 1f)
                        Impact();
                    break;
                }

                case Phase.Stuck:
                    if (_phaseTime >= StuckTime)
                    {
                        _phase = Phase.Sinking;
                        _phaseTime = 0f;
                    }
                    break;

                case Phase.Sinking:
                {
                    float u = Mathf.Clamp01(_phaseTime / SinkTime);
                    _sword.position = StuckPosition + Vector3.down * (u * u * 4f * _strike.Size);
                    _sword.localScale = Vector3.one * _strike.Size * SwordScale * (1f - 0.6f * u);
                    if (u >= 1f)
                        Destroy(gameObject);
                    break;
                }
            }

            UpdateMarker();
        }

        private void BeginRise()
        {
            _phase = Phase.Rising;
            _phaseTime = 0f;
            _launch = _boss != null ? _boss.LaunchPoint : _strike.Target + Vector3.up * 8f;
            _sky = _strike.Target + Vector3.up * SkyHeight * Mathf.Lerp(1f, 1.3f, _strike.Size - 1f);
            _hoverEnd = _sky + Vector3.down * 3f;
            _sword.gameObject.SetActive(true);
            _sword.position = _launch;
            _marker.gameObject.SetActive(true);
            _trail.Clear();
            _trail.emitting = true;
            GlowFx.Star(_launch, 1.2f * _strike.Size, new Color(3f, 2.2f, 0.6f), 0.18f);
        }

        /// <summary>Остриё — в пол, чуть утоплено.</summary>
        private Vector3 StuckPosition => _strike.Target + Vector3.down * 0.8f * _strike.Size * SwordScale;

        private Quaternion HoverRotation() => Quaternion.Euler(0f, _spin, 0f);

        // =====================================================================
        // Удар
        // =====================================================================

        private void Impact()
        {
            _phase = Phase.Stuck;
            _phaseTime = 0f;
            _trail.emitting = false;
            _sword.SetPositionAndRotation(StuckPosition, HoverRotation());
            _marker.gameObject.SetActive(false);

            Vector3 point = _strike.Target;
            float size = _strike.Size;
            var glow = _boss != null ? _boss.GlowMaterial : null;

            // Крест света до неба + вспышка у основания + волна по полу
            CrossBlast.Spawn(point, size, new Color(4f, 3.1f, 1.4f, 1f), new Color(2.4f, 1.0f, 0.22f, 1f), glow, _strike.Grand ? 1.7f : 1.15f);
            GlowFx.Orb(point + Vector3.up * 0.6f, 4f * size, new Color(3.5f, 2.6f, 0.9f), 0.35f);
            GlowFx.Ring(point + Vector3.up * 0.08f, Vector3.up, 0.6f * size, (_strike.Radius + _strike.ArmLength * 0.6f) * 1.1f,
                new Color(2.6f, 1.8f, 0.4f), 0.45f, default, true);
            GlowFx.Star(point + Vector3.up * 1.2f, 3.2f * size, new Color(4f, 3.4f, 1.8f), 0.22f, true);
            ImpactVfx.Ring(point, _strike.Radius + 0.5f, 0.8f);
            ImpactVfx.Hit(point + Vector3.up * 0.3f, Vector3.up, new Color(1f, 0.82f, 0.3f), 16);

            float distance = _boss != null && _boss.Player != null
                ? Vector3.Distance(_boss.Player.transform.position, point)
                : 10f;
            float near = Mathf.Clamp01(1f - distance / 26f);
            TopDownCamera.Shake((_strike.Grand ? 1.1f : 0.35f) * Mathf.Lerp(0.5f, 1f, near));
            ScreenFx.Pulse(radial: (_strike.Grand ? 0.14f : 0.05f) * near, split: (_strike.Grand ? 10f : 4f) * near,
                chromatic: 0.6f * near, white: _strike.Grand ? 0.35f : 0.08f * near, duration: _strike.Grand ? 0.5f : 0.3f,
                worldCenter: point + Vector3.up * 4f);
            if (_strike.Grand)
                ScreenFx.ImpactFrames(3, 0.05f, true, 0.8f, point + Vector3.up * 3f);

            if (_boss != null)
                _boss.ApplyCrossDamage(_strike);
        }

        /// <summary>Попадает ли точка (на полу) в крест: круг в центре или один из рукавов. extra — запас (радиус героини).</summary>
        public static bool Contains(in CrossStrike strike, Vector3 position, float extra)
        {
            Vector3 local = Quaternion.Euler(0f, -strike.Yaw, 0f) * (position - strike.Target);
            float x = Mathf.Abs(local.x), z = Mathf.Abs(local.z);
            if (new Vector2(local.x, local.z).magnitude <= strike.Radius + extra)
                return true;
            float length = strike.ArmLength + extra, width = strike.ArmWidth + extra;
            return (x <= length && z <= width) || (z <= length && x <= width);
        }

        // =====================================================================
        // Метка на полу
        // =====================================================================

        private void UpdateMarker()
        {
            if (_marker == null || !_marker.gameObject.activeSelf)
                return;

            float elapsed = _time - _strike.Delay;
            float p = Mathf.Clamp01(elapsed / _strike.Telegraph);
            float grow = 1f - (1f - p) * (1f - p);
            float r = _strike.Radius, length = _strike.ArmLength, width = _strike.ArmWidth;

            _fillDisc.transform.localScale = new Vector3(2f * r * Mathf.Max(0.05f, grow), 0.01f, 2f * r * Mathf.Max(0.05f, grow));
            _fillArmA.transform.localScale = new Vector3(2f * length * Mathf.Max(0.02f, grow), 0.02f, 2f * width * 0.8f);
            _fillArmB.transform.localScale = new Vector3(2f * width * 0.8f, 0.02f, 2f * length * Mathf.Max(0.02f, grow));

            // Последние 15% — заливка мигает белым: «сейчас ударит»
            Color fill = FillColor;
            if (p > 0.85f)
                fill = Color.Lerp(FillColor, FlashColor, 0.5f + 0.5f * Mathf.Sin(_time * 40f));
            SetBase(_fillDisc, fill);
            SetBase(_fillArmA, fill);
            SetBase(_fillArmB, fill);
            // Контур проявляется за первую пятую
            Color outer = OuterColor * Mathf.Clamp01(p * 5f);
            SetBase(_outerDisc, outer);
            SetBase(_outerArmA, outer);
            SetBase(_outerArmB, outer);
        }

        private void SetBase(Renderer target, Color color)
        {
            _block.Clear();
            _block.SetColor(BaseColorId, color);
            target.SetPropertyBlock(_block);
        }

        private void BuildMarker()
        {
            _marker = new GameObject("CrossMarker").transform;
            _marker.SetParent(transform, false);
            _marker.SetPositionAndRotation(_strike.Target, Quaternion.Euler(0f, _strike.Yaw, 0f));

            var outerMat = _boss != null ? _boss.TelegraphOuterMaterial : null;
            var fillMat = _boss != null ? _boss.TelegraphFillMaterial : null;
            const float border = 0.22f;
            float r = _strike.Radius, length = _strike.ArmLength, width = _strike.ArmWidth;

            _outerDisc = MarkerPart(PrimitiveType.Cylinder, "OuterDisc", outerMat, 0.03f,
                new Vector3(2f * (r + border), 0.01f, 2f * (r + border)));
            _outerArmA = MarkerPart(PrimitiveType.Cube, "OuterArmA", outerMat, 0.03f,
                new Vector3(2f * (length + border), 0.02f, 2f * (width + border)));
            _outerArmB = MarkerPart(PrimitiveType.Cube, "OuterArmB", outerMat, 0.03f,
                new Vector3(2f * (width + border), 0.02f, 2f * (length + border)));
            _fillDisc = MarkerPart(PrimitiveType.Cylinder, "FillDisc", fillMat, 0.05f, Vector3.one * 0.1f);
            _fillArmA = MarkerPart(PrimitiveType.Cube, "FillArmA", fillMat, 0.05f, Vector3.one * 0.1f);
            _fillArmB = MarkerPart(PrimitiveType.Cube, "FillArmB", fillMat, 0.05f, Vector3.one * 0.1f);
        }

        private Renderer MarkerPart(PrimitiveType type, string partName, Material material, float height, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = partName;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_marker, false);
            go.transform.localPosition = Vector3.up * (height + _lift);
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (material != null)
                renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        // =====================================================================
        // Меч
        // =====================================================================

        /// <summary>Меч остриём в ноль, рукоять вверх (+Y): клинок, горящий дол, широкая крестовина, рукоять, навершие.</summary>
        private void BuildSword()
        {
            _sword = new GameObject("Sword").transform;
            _sword.SetParent(transform, false);
            _sword.localScale = Vector3.one * _strike.Size * SwordScale;

            var gold = _boss != null ? _boss.GoldMaterial : null;
            var glow = _boss != null ? _boss.GlowMaterial : null;

            Block(PrimitiveType.Cube, "Tip", new Vector3(0f, 0.32f, 0f), new Vector3(0.26f, 0.26f, 0.09f), gold, 45f);
            Block(PrimitiveType.Cube, "Blade", new Vector3(0f, 2.05f, 0f), new Vector3(0.36f, 3.4f, 0.1f), gold, 0f);
            var fuller = Block(PrimitiveType.Cube, "Fuller", new Vector3(0f, 2.1f, 0f), new Vector3(0.09f, 3.1f, 0.14f), glow, 0f);
            Block(PrimitiveType.Cube, "Guard", new Vector3(0f, 3.85f, 0f), new Vector3(2f, 0.26f, 0.26f), gold, 0f);
            Block(PrimitiveType.Cube, "GuardEnd_L", new Vector3(-1.05f, 3.85f, 0f), new Vector3(0.32f, 0.32f, 0.3f), gold, 45f);
            Block(PrimitiveType.Cube, "GuardEnd_R", new Vector3(1.05f, 3.85f, 0f), new Vector3(0.32f, 0.32f, 0.3f), gold, 45f);
            Block(PrimitiveType.Cube, "Grip", new Vector3(0f, 4.45f, 0f), new Vector3(0.16f, 0.95f, 0.16f), gold, 0f);
            Block(PrimitiveType.Cube, "Pommel", new Vector3(0f, 5.05f, 0f), new Vector3(0.34f, 0.34f, 0.34f), gold, 45f);

            // Дол клинка горит золотом (аддитивный Glow)
            if (fuller != null && glow != null)
            {
                _block.Clear();
                _block.SetColor(GlowColorId, new Color(2.4f, 1.7f, 0.4f, 1f));
                fuller.SetPropertyBlock(_block);
            }

            // Золотой след в полёте
            var trailGo = new GameObject("Trail");
            trailGo.transform.SetParent(_sword, false);
            trailGo.transform.localPosition = new Vector3(0f, 2f, 0f);
            _trail = trailGo.AddComponent<TrailRenderer>();
            _trail.time = 0.22f;
            _trail.widthMultiplier = 0.9f * _strike.Size * SwordScale;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            _trail.minVertexDistance = 0.2f;
            _trail.shadowCastingMode = ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            if (glow != null)
                _trail.sharedMaterial = glow;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            _trail.colorGradient = gradient;
            _trail.emitting = false;
        }

        private Renderer Block(PrimitiveType type, string partName, Vector3 position, Vector3 scale, Material material, float roll)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = partName;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_sword, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, roll);
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (material != null)
                renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }
    }
}
