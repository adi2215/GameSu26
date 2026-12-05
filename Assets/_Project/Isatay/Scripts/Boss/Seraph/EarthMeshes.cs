using System.Collections.Generic;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Процедурные «куски земли» для атак Серафима: грани плоские (как у всей арены, PS1-стиль), две подсетки —
    /// 0: плитка пола (верх), 1: скальная порода (бока и низ). Несколько вариантов каждой формы, кэш на всё время игры.
    ///   • Prism — неровная колонна: низ y = 0, верх y = 1 (чуть сужается, верх сколот);
    ///   • Chunk — кусок парящего острова: верх — плитка (y ≈ 0), под ним скала конусом до y ≈ −1,3;
    /// </summary>
    public static class EarthMeshes
    {
        private const int Variants = 6;
        private static Mesh[] _prisms, _chunks;

        public static Mesh Prism(int seed)
        {
            _prisms ??= new Mesh[Variants];
            int i = Mod(seed, Variants);
            return _prisms[i] != null ? _prisms[i] : _prisms[i] = BuildPrism(1000 + i);
        }

        public static Mesh Chunk(int seed)
        {
            _chunks ??= new Mesh[Variants];
            int i = Mod(seed, Variants);
            return _chunks[i] != null ? _chunks[i] : _chunks[i] = BuildChunk(2000 + i);
        }

        private static int Mod(int a, int n) => ((a % n) + n) % n;

        // =====================================================================

        private static Mesh BuildPrism(int seed)
        {
            var rng = new System.Random(seed);
            int n = 6 + rng.Next(0, 2);
            var b = new Builder(new Vector3(0f, 0.5f, 0f));
            var bottom = new Vector3[n];
            var top = new Vector3[n];
            float phase = (float)rng.NextDouble() * Mathf.PI * 2f;
            float taper = Range(rng, 0.78f, 0.88f);
            for (int k = 0; k < n; k++)
            {
                float a = phase + k * Mathf.PI * 2f / n + Range(rng, -0.12f, 0.12f);
                float r = Range(rng, 0.84f, 1.06f);
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                bottom[k] = dir * r;
                top[k] = dir * r * taper * Range(rng, 0.94f, 1.04f) + Vector3.up * Range(rng, 0.92f, 1f);
            }
            var cap = new Vector3(Range(rng, -0.05f, 0.05f), 0.985f, Range(rng, -0.05f, 0.05f));
            for (int k = 0; k < n; k++)
            {
                int j = (k + 1) % n;
                b.Tri(cap, top[k], top[j], 0);
                b.Quad(bottom[k], bottom[j], top[j], top[k], 1);
                b.Tri(Vector3.zero, bottom[j], bottom[k], 1);
            }
            return b.ToMesh("EarthPrism");
        }

        private static Mesh BuildChunk(int seed)
        {
            var rng = new System.Random(seed);
            const int n = 7;
            var b = new Builder(new Vector3(0f, -0.45f, 0f));
            var rim = new Vector3[n];
            var lip = new Vector3[n];
            var mid = new Vector3[n];
            float phase = (float)rng.NextDouble() * Mathf.PI * 2f;
            for (int k = 0; k < n; k++)
            {
                float a = phase + k * Mathf.PI * 2f / n + Range(rng, -0.1f, 0.1f);
                float r = Range(rng, 0.82f, 1.05f);
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                rim[k] = dir * r + Vector3.up * Range(rng, -0.04f, 0.04f);
                lip[k] = dir * r * Range(rng, 1.0f, 1.08f) + Vector3.down * Range(rng, 0.18f, 0.28f);
                float am = a + Mathf.PI / n;
                mid[k] = new Vector3(Mathf.Cos(am), 0f, Mathf.Sin(am)) * r * Range(rng, 0.6f, 0.75f) +
                         Vector3.down * Range(rng, 0.55f, 0.75f);
            }
            var cap = new Vector3(0f, 0.02f, 0f);
            var tip = new Vector3(Range(rng, -0.15f, 0.15f), -Range(rng, 1.2f, 1.4f), Range(rng, -0.15f, 0.15f));
            for (int k = 0; k < n; k++)
            {
                int j = (k + 1) % n;
                b.Tri(cap, rim[j], rim[k], 0);
                b.Quad(rim[k], rim[j], lip[j], lip[k], 1);
                b.Tri(lip[k], lip[j], mid[k], 1);
                b.Tri(mid[k], lip[j], mid[j], 1);
                b.Tri(mid[k], mid[j], tip, 1);
            }
            return b.ToMesh("EarthChunk");
        }

        private static float Range(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        /// <summary>Сборщик плоско-гранёной сетки: нормали наружу (от опорной точки), UV — проекцией.</summary>
        private class Builder
        {
            private readonly Vector3 _inside;
            private readonly List<Vector3> _vertices = new();
            private readonly List<Vector3> _normals = new();
            private readonly List<Vector2> _uvs = new();
            private readonly List<int> _top = new();
            private readonly List<int> _side = new();

            public Builder(Vector3 inside) => _inside = inside;

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int sub)
            {
                Tri(a, b, c, sub);
                Tri(a, c, d, sub);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c, int sub)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-10f)
                    return;
                normal.Normalize();
                // Наружу: от опорной точки внутри формы
                if (Vector3.Dot(normal, (a + b + c) / 3f - _inside) < 0f)
                {
                    (b, c) = (c, b);
                    normal = -normal;
                }
                int start = _vertices.Count;
                foreach (var v in new[] { a, b, c })
                {
                    _vertices.Add(v);
                    _normals.Add(normal);
                    // Верх — проекция сверху (плитка); бока — по самой «плоской» оси
                    Vector2 uv = Mathf.Abs(normal.y) > 0.6f
                        ? new Vector2(v.x, v.z) * 0.5f
                        : Mathf.Abs(normal.x) > Mathf.Abs(normal.z) ? new Vector2(v.z, v.y) * 0.6f : new Vector2(v.x, v.y) * 0.6f;
                    _uvs.Add(uv);
                }
                var list = sub == 0 ? _top : _side;
                list.Add(start);
                list.Add(start + 1);
                list.Add(start + 2);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(_top, 0);
                mesh.SetTriangles(_side, 1);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
