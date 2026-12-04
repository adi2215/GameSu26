using System.Collections.Generic;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Липкая сеть на полу (остаётся от паутинного сгустка): героиня в ней вязнет — бежит медленнее.
    /// Плоская паутина из спиц и колец, плавно появляется и истлевает.
    /// </summary>
    public class SpiderWebPatch : MonoBehaviour
    {
        private const int MaxPatches = 14;
        private static readonly List<SpiderWebPatch> Patches = new();

        private TestPlayer _player;
        private WebbedPlayer _webbed;
        private float _radius, _life, _age, _slow;

        public static SpiderWebPatch Spawn(Vector3 position, float radius, float life, float slow, Material material, TestPlayer player)
        {
            // Слишком много сетей — старая истлевает сразу
            if (Patches.Count >= MaxPatches && Patches[0] != null)
                Patches[0]._age = Mathf.Max(Patches[0]._age, Patches[0]._life - 0.4f);

            var go = new GameObject("WebPatch");
            go.transform.SetPositionAndRotation(position + Vector3.up * 0.03f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.AddComponent<MeshFilter>().sharedMesh = WebMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var patch = go.AddComponent<SpiderWebPatch>();
            patch._radius = radius;
            patch._life = life;
            patch._slow = slow;
            patch._player = player;
            go.transform.localScale = Vector3.zero;
            return patch;
        }

        /// <summary>Убрать все сети (сброс арены, победа).</summary>
        public static void ClearAll()
        {
            if (Patches.Count == 0)
                return;
            foreach (var p in Patches.ToArray())
                if (p != null)
                    Destroy(p.gameObject);
            Patches.Clear();
        }

        private void OnEnable() => Patches.Add(this);
        private void OnDisable() => Patches.Remove(this);

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= _life)
            {
                Destroy(gameObject);
                return;
            }
            float grow = Mathf.Clamp01(_age / 0.2f);
            float fade = Mathf.Clamp01((_life - _age) / 0.8f);
            float s = _radius * (1f - (1f - grow) * (1f - grow)) * Mathf.Lerp(0.7f, 1f, fade);
            transform.localScale = new Vector3(s, 1f, s);

            if (_player == null || _player.IsDead || fade <= 0.3f)
                return;
            Vector3 d = _player.transform.position - transform.position;
            if (Mathf.Abs(d.y) > 1.2f)
                return;
            d.y = 0f;
            if (d.sqrMagnitude > _radius * _radius)
                return;
            _webbed ??= WebbedPlayer.For(_player);
            _webbed.Slow(_slow);
        }

        // Плоская паутина радиуса 1: спицы и кольца тонкими полосками
        private static Mesh _mesh;
        private static Mesh WebMesh
        {
            get
            {
                if (_mesh != null)
                    return _mesh;
                var v = new List<Vector3>();
                var t = new List<int>();
                const int spokes = 11;
                const float w = 0.035f;
                var rng = new System.Random(7);
                void Strip(Vector3 a, Vector3 b, float width)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized) * width;
                    int i = v.Count;
                    v.Add(a - side); v.Add(a + side); v.Add(b - side); v.Add(b + side);
                    t.Add(i); t.Add(i + 2); t.Add(i + 1);
                    t.Add(i + 1); t.Add(i + 2); t.Add(i + 3);
                }
                var ends = new Vector3[spokes];
                for (int k = 0; k < spokes; k++)
                {
                    float a = (k + (float)rng.NextDouble() * 0.35f) / spokes * Mathf.PI * 2f;
                    float len = 0.85f + (float)rng.NextDouble() * 0.15f;
                    ends[k] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * len;
                    Strip(Vector3.zero, ends[k], w);
                }
                foreach (float ring in new[] { 0.22f, 0.42f, 0.62f, 0.82f })
                    for (int k = 0; k < spokes; k++)
                    {
                        Vector3 a = ends[k] * ring, b = ends[(k + 1) % spokes] * ring;
                        Vector3 mid = (a + b) * 0.5f * 0.93f;   // нить провисает к центру
                        Strip(a, mid, w * 0.8f);
                        Strip(mid, b, w * 0.8f);
                    }
                _mesh = new Mesh { name = "SpiderWebPatch", hideFlags = HideFlags.HideAndDontSave };
                _mesh.SetVertices(v);
                _mesh.SetTriangles(t, 0);
                var normals = new Vector3[v.Count];
                for (int k = 0; k < normals.Length; k++)
                    normals[k] = Vector3.up;
                _mesh.normals = normals;
                _mesh.RecalculateBounds();
                return _mesh;
            }
        }
    }
}
