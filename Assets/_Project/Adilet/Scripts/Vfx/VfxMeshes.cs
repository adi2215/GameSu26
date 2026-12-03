using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Процедурные меши для светящихся эффектов (создаются один раз при первом обращении).
    /// Яркость задаётся альфой цвета вершин — шейдер Adilet/Glow умножает на неё.
    ///   Star4  — четырёхконечная аниме-звезда в плоскости XY (лучи ±X, ±Y длиной 1)
    ///   Ring   — кольцо в плоскости XY, радиус 1, мягкие края
    ///   Disc   — мягкое пятно: яркий центр, прозрачный край
    ///   Beam   — труба вдоль +Z от 0 до 1, радиус 1, конец гаснет
    ///   Sphere — встроенная сфера (радиус 0.5)
    /// </summary>
    public static class VfxMeshes
    {
        private static Mesh _star, _ring, _ringThick, _disc, _beam, _sphere;

        public static Mesh Star4 => _star != null ? _star : _star = BuildStar(0.1f);
        public static Mesh Ring => _ring != null ? _ring : _ring = BuildRing(0.82f, 48, "VfxRing");
        public static Mesh RingThick => _ringThick != null ? _ringThick : _ringThick = BuildRing(0.45f, 48, "VfxRingThick");
        public static Mesh Disc => _disc != null ? _disc : _disc = BuildDisc(32);
        public static Mesh Beam => _beam != null ? _beam : _beam = BuildBeam(20);
        public static Mesh Sphere => _sphere != null ? _sphere : _sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

        private static Mesh BuildStar(float inner)
        {
            var vertices = new Vector3[9];
            var colors = new Color[9];
            var uvs = new Vector2[9];
            vertices[0] = Vector3.zero;
            colors[0] = Color.white;
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                bool tip = i % 2 == 0;
                float radius = tip ? 1f : inner;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
                colors[i + 1] = new Color(1f, 1f, 1f, tip ? 0f : 0.55f);
                uvs[i + 1] = new Vector2(0.5f + vertices[i + 1].x * 0.5f, 0.5f + vertices[i + 1].y * 0.5f);
            }

            var triangles = new int[24];
            for (int i = 0; i < 8; i++)
            {
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = 1 + (i + 1) % 8;
                triangles[i * 3 + 2] = 1 + i;
            }

            return Finish("VfxStar4", vertices, colors, uvs, triangles, Vector3.back);
        }

        private static Mesh BuildRing(float innerRatio, int segments, string name)
        {
            // Три окружности: внутренняя (прозрачная), средняя (яркая), внешняя (прозрачная)
            float[] radii = { innerRatio, (innerRatio + 1f) * 0.5f, 1f };
            float[] alphas = { 0f, 1f, 0f };
            int ringCount = radii.Length;
            var vertices = new Vector3[segments * ringCount];
            var colors = new Color[vertices.Length];
            var uvs = new Vector2[vertices.Length];

            for (int s = 0; s < segments; s++)
            {
                float angle = s * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                for (int r = 0; r < ringCount; r++)
                {
                    int index = s * ringCount + r;
                    vertices[index] = dir * radii[r];
                    colors[index] = new Color(1f, 1f, 1f, alphas[r]);
                    uvs[index] = new Vector2(s / (float)segments, r / (float)(ringCount - 1));
                }
            }

            var triangles = new int[segments * (ringCount - 1) * 6];
            int t = 0;
            for (int s = 0; s < segments; s++)
            {
                int next = (s + 1) % segments;
                for (int r = 0; r < ringCount - 1; r++)
                {
                    int a = s * ringCount + r, b = s * ringCount + r + 1;
                    int c = next * ringCount + r, d = next * ringCount + r + 1;
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }

            return Finish(name, vertices, colors, uvs, triangles, Vector3.back);
        }

        private static Mesh BuildDisc(int segments)
        {
            var vertices = new Vector3[segments + 1];
            var colors = new Color[segments + 1];
            var uvs = new Vector2[segments + 1];
            vertices[0] = Vector3.zero;
            colors[0] = Color.white;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                colors[i + 1] = new Color(1f, 1f, 1f, 0f);
                uvs[i + 1] = new Vector2(0.5f + vertices[i + 1].x * 0.5f, 0.5f + vertices[i + 1].y * 0.5f);
            }

            var triangles = new int[segments * 3];
            for (int i = 0; i < segments; i++)
            {
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = 1 + (i + 1) % segments;
                triangles[i * 3 + 2] = 1 + i;
            }

            return Finish("VfxDisc", vertices, colors, uvs, triangles, Vector3.back);
        }

        private static Mesh BuildBeam(int segments)
        {
            // Кольца вдоль луча: у дула чуть тусклее, в конце гаснет
            float[] zs = { 0f, 0.03f, 0.97f, 1f };
            float[] alphas = { 0.6f, 1f, 1f, 0f };
            int rings = zs.Length;
            int columns = segments + 1; // шов для UV
            var vertices = new Vector3[columns * rings];
            var normals = new Vector3[vertices.Length];
            var colors = new Color[vertices.Length];
            var uvs = new Vector2[vertices.Length];

            for (int s = 0; s < columns; s++)
            {
                float angle = s * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                for (int r = 0; r < rings; r++)
                {
                    int index = s * rings + r;
                    vertices[index] = dir + Vector3.forward * zs[r];
                    normals[index] = dir;
                    colors[index] = new Color(1f, 1f, 1f, alphas[r]);
                    uvs[index] = new Vector2(s / (float)segments, zs[r]);
                }
            }

            var triangles = new int[segments * (rings - 1) * 6];
            int t = 0;
            for (int s = 0; s < segments; s++)
            {
                for (int r = 0; r < rings - 1; r++)
                {
                    int a = s * rings + r, b = s * rings + r + 1;
                    int c = (s + 1) * rings + r, d = (s + 1) * rings + r + 1;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = c;
                    triangles[t++] = b; triangles[t++] = d; triangles[t++] = c;
                }
            }

            var mesh = new Mesh { name = "VfxBeam" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            mesh.hideFlags = HideFlags.HideAndDontSave;
            return mesh;
        }

        private static Mesh Finish(string name, Vector3[] vertices, Color[] colors, Vector2[] uvs, int[] triangles, Vector3 normal)
        {
            var normals = new Vector3[vertices.Length];
            for (int i = 0; i < normals.Length; i++)
                normals[i] = normal;

            var mesh = new Mesh { name = name };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            mesh.hideFlags = HideFlags.HideAndDontSave;
            return mesh;
        }
    }
}
