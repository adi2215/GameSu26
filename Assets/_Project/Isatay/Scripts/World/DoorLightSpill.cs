using System.Collections.Generic;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Свет, который проливается из открытых врат: вместо белой плиты —
    ///   • пятно света на полу: от проёма к площади, гаснет к дальнему краю и мягко по бокам (трапеция, шире к концу);
    ///   • лучи из проёма (god rays) — аддитивные полосы, повёрнутые к камере вокруг своей оси;
    ///   • настоящий прожектор, который подсвечивает пол, стены и героиню.
    /// Всё плавно разгорается, когда объект включают (Adilet.HeavyDoor включает innerLight при открытии).
    /// Вешается на сам объект innerLight; его собственный меш (белая плита) прячется.
    /// Геометрия задаётся в осях врат (source): проём в z = 0, наружу — к −Z.
    /// </summary>
    public class DoorLightSpill : MonoBehaviour
    {
        [Tooltip("Врата: проём в их начале координат, свет идёт к −Z. Пусто — родитель.")]
        [SerializeField] private Transform source;
        [SerializeField] private Material material;
        [SerializeField, ColorUsage(false, true)] private Color color = new(1f, 0.95f, 0.86f, 1f);

        [Header("Пятно на полу")]
        [SerializeField] private float floorHeight = 0.04f;
        [SerializeField] private float startZ = 1.5f;
        [SerializeField] private float endZ = -18f;
        [SerializeField] private float startHalfWidth = 4.7f;
        [SerializeField] private float endHalfWidth = 8.5f;
        [SerializeField] private float floorIntensity = 0.9f;

        [Header("Лучи")]
        [SerializeField] private int rayCount = 7;
        [SerializeField] private float rayIntensity = 0.28f;
        [SerializeField] private Vector2 rayStartHeight = new(3f, 15f);
        [SerializeField] private float rayStartHalfWidth = 4f;
        [SerializeField] private Vector2 rayLength = new(10f, 18f);
        [SerializeField] private int seed = 3;

        [Header("Свет")]
        [SerializeField] private float spotIntensity = 4f;
        [SerializeField] private float spotRange = 32f;
        [SerializeField] private float fillIntensity = 1.5f;
        [SerializeField] private float fadeTime = 1.8f;

        private struct Ray
        {
            public Vector3 Start, End;
            public float StartWidth, EndWidth;
        }

        private readonly List<Ray> _rays = new();
        private Transform _fx;
        private Mesh _raysMesh;
        private Material _floorMat, _rayMat;
        private Light _spot, _fill;
        private float _k;
        private bool _built;

        private void Awake()
        {
            if (source == null)
                source = transform.parent != null ? transform.parent : transform;
            // Старая белая плита — прячем, свет рисуем сами
            if (TryGetComponent<MeshRenderer>(out var renderer))
                renderer.enabled = false;
            Build();
        }

        private void OnEnable() => _k = 0f;

        private void OnDestroy()
        {
            if (_raysMesh != null) Destroy(_raysMesh);
            if (_floorMat != null) Destroy(_floorMat);
            if (_rayMat != null) Destroy(_rayMat);
        }

        private void Build()
        {
            if (_built || material == null)
                return;
            _built = true;

            // Свой корень в осях врат с единичным масштабом (сам объект может быть растянутой плитой)
            _fx = new GameObject("SpillFx").transform;
            _fx.SetParent(transform, false);
            _fx.SetPositionAndRotation(source.position, source.rotation);
            var ls = transform.lossyScale;
            var ps = source.lossyScale;
            _fx.localScale = new Vector3(ps.x / Mathf.Max(ls.x, 1e-4f), ps.y / Mathf.Max(ls.y, 1e-4f), ps.z / Mathf.Max(ls.z, 1e-4f));

            _floorMat = new Material(material) { name = "DoorSpill_Floor" };
            _rayMat = new Material(material) { name = "DoorSpill_Rays" };
            _rayMat.SetFloat("_Falloff", 1.3f);
            _rayMat.SetFloat("_Edge", 1.2f);
            _rayMat.SetFloat("_NearFade", 0.12f);
            _rayMat.SetFloat("_Noise", 0.25f);

            // Пятно на полу — трапеция; u поперёк, v вдоль (0 у проёма)
            var floor = new Mesh { name = "DoorSpill_FloorMesh" };
            const int rows = 6;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int r = 0; r <= rows; r++)
            {
                float v = r / (float)rows;
                float z = Mathf.Lerp(startZ, endZ, v);
                float hw = Mathf.Lerp(startHalfWidth, endHalfWidth, v);
                verts.Add(new Vector3(-hw, floorHeight, z));
                verts.Add(new Vector3(hw, floorHeight, z));
                uvs.Add(new Vector2(0f, v));
                uvs.Add(new Vector2(1f, v));
                if (r > 0)
                {
                    int a = (r - 1) * 2;
                    tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                }
            }
            floor.SetVertices(verts);
            floor.SetUVs(0, uvs);
            floor.SetTriangles(tris, 0);
            floor.RecalculateBounds();
            AddRenderer("Floor", floor, _floorMat);

            // Лучи: из проёма (на разной высоте) вниз-наружу на площадь, расширяются
            var rnd = new System.Random(seed);
            float Range(Vector2 r) => Mathf.Lerp(r.x, r.y, (float)rnd.NextDouble());
            for (int i = 0; i < rayCount; i++)
            {
                float t = rayCount > 1 ? i / (rayCount - 1f) : 0.5f;
                float x = Mathf.Lerp(-rayStartHalfWidth, rayStartHalfWidth, t) + ((float)rnd.NextDouble() - 0.5f) * 1.2f;
                var start = new Vector3(x, Range(rayStartHeight), 0.5f);
                var dir = new Vector3(x * 0.08f, -0.55f, -1f).normalized;
                _rays.Add(new Ray
                {
                    Start = start,
                    End = start + dir * Range(rayLength),
                    StartWidth = 0.5f + (float)rnd.NextDouble() * 1.1f,
                    EndWidth = 2.2f + (float)rnd.NextDouble() * 2.2f,
                });
            }
            _raysMesh = new Mesh { name = "DoorSpill_RaysMesh" };
            _raysMesh.MarkDynamic();
            UpdateRays(null);
            AddRenderer("Rays", _raysMesh, _rayMat);

            // Прожектор из глубины проёма и мягкая подсветка у порога
            _spot = AddLight("Spot", LightType.Spot, new Vector3(0f, 10f, 2.5f), Quaternion.LookRotation(new Vector3(0f, -0.7f, -1f)));
            _spot.range = spotRange;
            _spot.spotAngle = 80f;
            _spot.innerSpotAngle = 40f;
            _fill = AddLight("Fill", LightType.Point, new Vector3(0f, 2.2f, -1.5f), Quaternion.identity);
            _fill.range = 11f;
            Apply();
        }

        private void AddRenderer(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_fx, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private Light AddLight(string name, LightType type, Vector3 local, Quaternion rotation)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_fx, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rotation;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = new Color(color.r, color.g, color.b);
            l.shadows = LightShadows.None;
            return l;
        }

        /// <summary>Лучи — ленты вдоль своей оси, развёрнутые к камере (иначе сверху их видно ребром).</summary>
        private void UpdateRays(Camera cam)
        {
            var verts = new List<Vector3>(_rays.Count * 4);
            var uvs = new List<Vector2>(_rays.Count * 4);
            var tris = new List<int>(_rays.Count * 6);
            Vector3 camLocal = cam != null ? _fx.InverseTransformPoint(cam.transform.position) : new Vector3(0f, 20f, -30f);
            foreach (var ray in _rays)
            {
                Vector3 axis = (ray.End - ray.Start).normalized;
                Vector3 mid = (ray.Start + ray.End) * 0.5f;
                Vector3 toCam = (camLocal - mid).normalized;
                Vector3 side = Vector3.Cross(axis, toCam);
                if (side.sqrMagnitude < 1e-4f)
                    side = Vector3.right;
                side.Normalize();
                int b = verts.Count;
                verts.Add(ray.Start - side * ray.StartWidth * 0.5f);
                verts.Add(ray.Start + side * ray.StartWidth * 0.5f);
                verts.Add(ray.End - side * ray.EndWidth * 0.5f);
                verts.Add(ray.End + side * ray.EndWidth * 0.5f);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(0f, 1f));
                uvs.Add(new Vector2(1f, 1f));
                tris.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 });
            }
            _raysMesh.Clear();
            _raysMesh.SetVertices(verts);
            _raysMesh.SetUVs(0, uvs);
            _raysMesh.SetTriangles(tris, 0);
            _raysMesh.RecalculateBounds();
        }

        private void Update()
        {
            if (!_built)
                return;
            _k = Mathf.MoveTowards(_k, 1f, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
            Apply();
        }

        private void LateUpdate()
        {
            if (_built && Camera.main != null)
                UpdateRays(Camera.main);
        }

        private void Apply()
        {
            float e = Mathf.SmoothStep(0f, 1f, _k);
            // Чуть «дышит», как живой свет из глубины Башни
            float breath = 1f + 0.04f * Mathf.Sin(Time.time * 1.7f) + 0.02f * Mathf.Sin(Time.time * 4.3f);
            _floorMat.SetColor("_Color", color);
            _floorMat.SetFloat("_Intensity", floorIntensity * e * breath);
            _rayMat.SetColor("_Color", color);
            _rayMat.SetFloat("_Intensity", rayIntensity * e * breath);
            _spot.intensity = spotIntensity * e * breath;
            _fill.intensity = fillIntensity * e;
        }
    }
}
