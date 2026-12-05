using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// «Мяч» Серафима (узор 4): гранёный золотой шар с горящим крестом. Серафим бросает его из ядра в героиню,
    /// дальше мяч скачет за ней: после каждого отскока доворачивает к героине (не больше turnLimit°), прыжки всё ниже.
    /// Куда приземлится — горит круг на полу (контур + заливка растёт к касанию, в конце мигает), под мячом — тень.
    /// Попал — урон и мяч лопается. Высоко в прыжке пролетает над головой; рывок (неуязвимость) — сквозь.
    /// У края арены отскакивает обратно внутрь. После последнего отскока лопается сам.
    /// </summary>
    public class AngelBall : MonoBehaviour
    {
        public struct Settings
        {
            public float Radius;
            public float Damage;
            /// <summary>Сколько отскоков после броска.</summary>
            public int Bounces;
            /// <summary>Время броска из ядра до первого касания.</summary>
            public float ThrowTime;
            public float HopTime;
            public float HopHeight;
            /// <summary>Насколько мяч может довернуть к героине за отскок (градусы).</summary>
            public float TurnLimit;
            public float MinHop, MaxHop;
        }

        private static readonly List<AngelBall> Active = new();

        /// <summary>Сколько мячей сейчас скачет.</summary>
        public static int ActiveCount => Active.Count;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowColorId = Shader.PropertyToID("_Color");
        private static readonly Color OuterColor = new(0.42f, 0.26f, 0.02f);
        private static readonly Color FillColor = new(2.6f, 1.75f, 0.25f);
        private static readonly Color FlashColor = new(4f, 3.6f, 2.2f);
        private static readonly Color ShadowColor = new(0.06f, 0.035f, 0.01f);
        private static readonly Color Gold = new(3f, 2.2f, 0.6f);
        private static readonly Color SeamColor = new(3.2f, 2.3f, 0.7f, 1f);
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color BodyColor = new(0.8f, 0.55f, 0.16f, 1f);
        private static readonly Color BodyEmission = new(0.45f, 0.26f, 0.04f, 1f);
        private static Mesh _mesh;
        private static int _serial;

        private AngelBoss _boss;
        private Settings _s;
        private Vector3 _center;
        private float _floorY, _arena;

        private Vector3 _from, _to, _dir;
        private float _hopTime, _hopHeight, _t;
        private int _hop;

        private Transform _ball, _spin, _marker, _shadow;
        private Renderer _ballRenderer, _markerOuter, _markerFill, _shadowRenderer;
        private TrailRenderer _trail;
        private MaterialPropertyBlock _block;
        private float _grow, _squash, _lift;
        private bool _gone;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Active.Clear();

        /// <summary>Бросок: from — откуда вылетает (центр мяча), target — точка на полу.</summary>
        public static AngelBall Throw(AngelBoss boss, Vector3 from, Vector3 target, float arenaRadius, in Settings settings)
        {
            var go = new GameObject("AngelBall");
            var ball = go.AddComponent<AngelBall>();
            ball.Setup(boss, from, target, arenaRadius, settings);
            return ball;
        }

        private void Setup(AngelBoss boss, Vector3 from, Vector3 target, float arenaRadius, in Settings settings)
        {
            _boss = boss;
            _s = settings;
            _center = boss.transform.position;
            _floorY = _center.y;
            _arena = arenaRadius;
            _block = new MaterialPropertyBlock();
            _lift = (_serial++ % 8) * 0.002f;
            Active.Add(this);

            BuildBall();
            BuildMarker();

            target = KeepInside(target);
            _dir = Flat(target - from);
            _dir = _dir.sqrMagnitude > 0.01f ? _dir.normalized : Vector3.forward;
            _ball.position = from;
            BeginHop(from, target, _s.ThrowTime, 2.2f);
            GlowFx.Star(from, 1.8f, Gold, 0.2f);
        }

        private void OnDestroy() => Active.Remove(this);

        /// <summary>Исчезнуть с хлопком (сброс боя, гибель героини).</summary>
        public void Pop()
        {
            if (_gone)
                return;
            _gone = true;
            Vector3 p = _ball.position;
            GlowFx.Orb(p, 2.6f * _s.Radius, new Color(3.5f, 2.6f, 0.9f), 0.3f);
            GlowFx.Star(p, 2.4f, Gold, 0.2f);
            ImpactVfx.Hit(p, Vector3.up, new Color(1f, 0.82f, 0.3f), 10);
            Destroy(gameObject);
        }

        // =====================================================================
        // Полёт
        // =====================================================================

        private void BeginHop(Vector3 fromCenter, Vector3 ground, float time, float height)
        {
            _from = fromCenter;
            _to = ground;
            _hopTime = Mathf.Max(0.1f, time);
            _hopHeight = height;
            _t = 0f;
            _marker.position = new Vector3(ground.x, _floorY + _lift, ground.z);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_gone || dt <= 0f)
                return;

            _t += dt;
            float u = Mathf.Clamp01(_t / _hopTime);
            Vector3 land = _to + Vector3.up * _s.Radius;
            Vector3 position = Vector3.Lerp(_from, land, u) + Vector3.up * (_hopHeight * 4f * u * (1f - u));
            Vector3 step = Flat(position - _ball.position);
            _ball.position = position;
            // Катится по ходу
            if (step.sqrMagnitude > 1e-6f)
                _spin.Rotate(Vector3.Cross(Vector3.up, step.normalized), step.magnitude / _s.Radius * Mathf.Rad2Deg, Space.World);

            // Появление из ядра и сплющивание при отскоке
            _grow = Mathf.MoveTowards(_grow, 1f, dt / 0.2f);
            _squash = Mathf.MoveTowards(_squash, 0f, dt * 6f);
            float size = _s.Radius * (1f - (1f - _grow) * (1f - _grow));
            _ball.localScale = new Vector3(size * (1f + 0.3f * _squash), size * (1f - 0.35f * _squash), size * (1f + 0.3f * _squash));

            UpdateMarker(u, position);

            if (TouchPlayer(position))
                return;
            if (u >= 1f)
                Bounce();
        }

        private bool TouchPlayer(Vector3 position)
        {
            var player = _boss != null ? _boss.Player : null;
            if (player == null || player.IsDead || _grow < 0.6f || player.Health.Invulnerable)
                return false;
            // Героиня — вертикальный отрезок от щиколоток до плеч
            Vector3 feet = player.transform.position;
            Vector3 closest = new(feet.x, Mathf.Clamp(position.y, feet.y + 0.4f, feet.y + 1.4f), feet.z);
            float reach = _s.Radius + 0.4f;
            if ((position - closest).sqrMagnitude > reach * reach)
                return false;

            Vector3 direction = Flat(feet - position);
            direction = direction.sqrMagnitude > 0.01f ? direction.normalized : _dir;
            player.Health.TakeDamage(new DamageInfo(_s.Damage, _boss.gameObject, Team.Enemy, position, direction));
            TopDownCamera.Shake(0.35f);
            Pop();
            return true;
        }

        private void Bounce()
        {
            Vector3 ground = _to;
            _hop++;
            _squash = 1f;

            var player = _boss != null ? _boss.Player : null;
            float distance = player != null ? Vector3.Distance(player.transform.position, ground) : 10f;
            float near = Mathf.Clamp01(1f - distance / 18f);
            GlowFx.Ring(ground + Vector3.up * 0.08f, Vector3.up, 0.4f, _s.Radius + 1.5f, new Color(2.6f, 1.8f, 0.4f), 0.35f, default, true);
            ImpactVfx.Dust(ground, 0.9f, 4);
            ImpactVfx.Hit(ground + Vector3.up * 0.2f, Vector3.up, new Color(1f, 0.82f, 0.3f), 6);
            TopDownCamera.Shake(0.08f + 0.22f * near);

            if (_hop > _s.Bounces)
            {
                Pop();
                return;
            }
            float height = _s.HopHeight * Mathf.Pow(0.85f, _hop - 1);
            BeginHop(ground + Vector3.up * _s.Radius, NextTarget(ground), _s.HopTime, height);
        }

        /// <summary>Куда следующий прыжок: доворот к героине (с упреждением) и отскок от края арены.</summary>
        private Vector3 NextTarget(Vector3 ground)
        {
            Vector3 dir = _dir;
            float length = (_s.MinHop + _s.MaxHop) * 0.5f;
            var player = _boss != null ? _boss.Player : null;
            if (player != null && !player.IsDead)
            {
                Vector3 want = Flat(_boss.PredictPlayer(_s.HopTime * 0.7f) - ground);
                if (want.sqrMagnitude > 0.01f)
                {
                    float angle = Mathf.Clamp(Vector3.SignedAngle(dir, want, Vector3.up), -_s.TurnLimit, _s.TurnLimit);
                    dir = Quaternion.Euler(0f, angle, 0f) * dir;
                    length = Mathf.Clamp(want.magnitude, _s.MinHop, _s.MaxHop);
                }
            }

            Vector3 next = ground + dir * length;
            float max = _arena - _s.Radius - 0.3f;
            Vector3 offset = Flat(next - _center);
            if (offset.magnitude > max)
            {
                // Край арены: отскок внутрь
                dir = Vector3.Reflect(dir, offset.normalized);
                next = ground + dir * length;
                GlowFx.Star(ground + Vector3.up * _s.Radius, 1.4f, Gold, 0.15f);
            }
            next = KeepInside(next);
            Vector3 travel = Flat(next - ground);
            _dir = travel.sqrMagnitude > 0.01f ? travel.normalized : dir;
            return next;
        }

        private Vector3 KeepInside(Vector3 point)
        {
            float max = _arena - _s.Radius - 0.3f;
            Vector3 offset = Flat(point - _center);
            if (offset.magnitude > max)
                offset = offset.normalized * max;
            return new Vector3(_center.x + offset.x, _floorY, _center.z + offset.z);
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        // =====================================================================
        // Метка и тень
        // =====================================================================

        private void UpdateMarker(float p, Vector3 ball)
        {
            float r = _s.Radius + 0.45f;
            float grow = 1f - (1f - p) * (1f - p);
            float d = 2f * r * Mathf.Max(0.05f, grow);
            _markerFill.transform.localScale = new Vector3(d, 0.01f, d);
            Color fill = p > 0.8f ? Color.Lerp(FillColor, FlashColor, 0.5f + 0.5f * Mathf.Sin(Time.time * 40f)) : FillColor;
            SetBase(_markerFill, fill);
            SetBase(_markerOuter, OuterColor * Mathf.Clamp01(p * 5f));

            // Тень: чем выше мяч, тем меньше
            float height = Mathf.Max(0f, ball.y - _floorY - _s.Radius);
            float shadow = 2f * _s.Radius * Mathf.Lerp(0.8f, 0.4f, Mathf.Clamp01(height / 6f)) * _grow;
            _shadow.position = new Vector3(ball.x, _floorY + 0.07f + _lift, ball.z);
            _shadow.localScale = new Vector3(shadow, 0.01f, shadow);
        }

        private void SetBase(Renderer target, Color color)
        {
            _block.Clear();
            _block.SetColor(BaseColorId, color);
            target.SetPropertyBlock(_block);
        }

        private void BuildMarker()
        {
            var outerMat = _boss.TelegraphOuterMaterial;
            var fillMat = _boss.TelegraphFillMaterial;
            _marker = new GameObject("BallMarker").transform;
            _marker.SetParent(transform, false);
            float r = _s.Radius + 0.45f;
            _markerOuter = Part(_marker, outerMat, 0.03f, new Vector3(2f * (r + 0.2f), 0.01f, 2f * (r + 0.2f)));
            _markerFill = Part(_marker, fillMat, 0.05f, Vector3.one * 0.1f);
            _shadowRenderer = Part(transform, outerMat, 0f, Vector3.one * 0.1f);
            _shadow = _shadowRenderer.transform;
            SetBase(_shadowRenderer, ShadowColor);
        }

        private static Renderer Part(Transform parent, Material material, float height, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * height;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (material != null)
                renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        // =====================================================================
        // Мяч
        // =====================================================================

        private void BuildBall()
        {
            _ball = new GameObject("Ball").transform;
            _ball.SetParent(transform, false);
            _ball.localScale = Vector3.zero;
            _spin = new GameObject("Spin").transform;
            _spin.SetParent(_ball, false);
            _spin.localRotation = Random.rotation;

            var body = new GameObject("Body");
            body.transform.SetParent(_spin, false);
            body.AddComponent<MeshFilter>().sharedMesh = BallMesh;
            _ballRenderer = body.AddComponent<MeshRenderer>();
            _ballRenderer.sharedMaterials = new[] { _boss.GoldMaterial, _boss.GlowMaterial };
            _ballRenderer.shadowCastingMode = ShadowCastingMode.Off;
            // Тело — золото потемнее (у материала сильное свечение), чтобы на нём читался горящий крест (Glow, подсетка 1)
            _block.Clear();
            _block.SetColor(BaseColorId, BodyColor);
            _block.SetColor(EmissionColorId, BodyEmission);
            _ballRenderer.SetPropertyBlock(_block, 0);
            _block.Clear();
            _block.SetColor(GlowColorId, SeamColor);
            _ballRenderer.SetPropertyBlock(_block, 1);

            var trailGo = new GameObject("Trail");
            trailGo.transform.SetParent(_ball, false);
            _trail = trailGo.AddComponent<TrailRenderer>();
            _trail.time = 0.25f;
            _trail.widthMultiplier = 1.5f * _s.Radius;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            _trail.minVertexDistance = 0.15f;
            _trail.shadowCastingMode = ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            if (_boss.GlowMaterial != null)
                _trail.sharedMaterial = _boss.GlowMaterial;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) });
            _trail.colorGradient = gradient;
        }

        /// <summary>Гранёный шар радиуса 1 (икосаэдр, разбитый один раз), грани плоские. Подсетка 1 — пояс и меридиан: крест.</summary>
        private static Mesh BallMesh => _mesh != null ? _mesh : _mesh = BuildMesh();

        private static Mesh BuildMesh()
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var corners = new[]
            {
                new Vector3(-1f, t, 0f), new Vector3(1f, t, 0f), new Vector3(-1f, -t, 0f), new Vector3(1f, -t, 0f),
                new Vector3(0f, -1f, t), new Vector3(0f, 1f, t), new Vector3(0f, -1f, -t), new Vector3(0f, 1f, -t),
                new Vector3(t, 0f, -1f), new Vector3(t, 0f, 1f), new Vector3(-t, 0f, -1f), new Vector3(-t, 0f, 1f),
            };
            int[] faces =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var gold = new List<int>();
            var seam = new List<int>();

            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(normal, a + b + c) < 0f)
                {
                    (b, c) = (c, b);
                    normal = -normal;
                }
                Vector3 mid = ((a + b + c) / 3f).normalized;
                var list = Mathf.Abs(mid.y) < 0.24f || Mathf.Abs(mid.x) < 0.24f ? seam : gold;
                int start = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                normals.Add(normal);
                normals.Add(normal);
                normals.Add(normal);
                list.Add(start);
                list.Add(start + 1);
                list.Add(start + 2);
            }

            for (int i = 0; i < faces.Length; i += 3)
            {
                Vector3 a = corners[faces[i]].normalized, b = corners[faces[i + 1]].normalized, c = corners[faces[i + 2]].normalized;
                Vector3 ab = ((a + b) * 0.5f).normalized, bc = ((b + c) * 0.5f).normalized, ca = ((c + a) * 0.5f).normalized;
                Tri(a, ab, ca);
                Tri(b, bc, ab);
                Tri(c, ca, bc);
                Tri(ab, bc, ca);
            }

            var mesh = new Mesh { name = "AngelBall", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, new List<Vector2>(new Vector2[vertices.Count]));
            mesh.subMeshCount = 2;
            mesh.SetTriangles(gold, 0);
            mesh.SetTriangles(seam, 1);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
