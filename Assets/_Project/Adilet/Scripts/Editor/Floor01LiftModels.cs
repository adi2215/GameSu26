using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Модели квадратного лифта этажа 1 вместо голых кубов: меши с фасками и правильной развёрткой
    /// (текстура лежит в метрах и не «плывёт», когда платформа едет), пиксельные текстуры камня, плит,
    /// резной балюстрады и тёмного металла. Меши — Art/Meshes/Lift/*.asset, текстуры — Art/Textures/T_Lift*.png
    /// (генерируются один раз, как остальные текстуры этажа). Материалы — PS1 с развёрткой меша (не мировой).
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string LiftMeshesFolder = MeshesFolder + "/Lift";

        private struct LiftMaterials
        {
            public Material Stone, Plate, Rail, Dark, DarkStone;
        }

        private static LiftMaterials CreateLiftMaterials()
        {
            EnsureFolder(LiftMeshesFolder);
            var blocks = GetOrCreateTexture("T_LiftBlocks", 64, LiftBlocksShade);
            var plate = GetOrCreateTexture("T_LiftTiles", 64, LiftTilesShade);
            var rail = GetOrCreateTexture("T_LiftRail", 32, LiftRailShade);
            var metal = GetOrCreateTexture("T_LiftMetal", 32, LiftMetalShade);
            return new LiftMaterials
            {
                Stone = PS1Mesh("M_F1_LiftStone", new Color(0.8f, 0.81f, 0.85f), blocks),
                Plate = PS1Mesh("M_F1_LiftPlate", new Color(0.74f, 0.75f, 0.79f), plate),
                Rail = PS1Mesh("M_F1_LiftRail", new Color(0.88f, 0.89f, 0.92f), rail),
                Dark = PS1Mesh("M_F1_LiftDark", new Color(0.26f, 0.27f, 0.31f), metal),
                DarkStone = PS1Mesh("M_F1_LiftDarkStone", new Color(0.2f, 0.2f, 0.24f), blocks),
            };
        }

        /// <summary>PS1-материал с развёрткой меша (не мировой): на движущейся платформе текстура не «плывёт».</summary>
        private static Material PS1Mesh(string name, Color color, Texture2D texture)
        {
            var material = PS1(name, color, texture, 1f, 0f, snap: 0f);
            material.SetFloat("_WorldUV", 0f);
            EditorUtility.SetDirty(material);
            return material;
        }

        // =====================================================================
        // Текстуры (оттенки серого, тон — у материала)
        // =====================================================================

        // Тёсаные блоки 32×16 со смещением рядов, светлая фаска сверху-слева, тень снизу-справа, сколы
        private static float LiftBlocksShade(int x, int y)
        {
            int row = y / 16;
            int shifted = x + (row % 2) * 16;
            int bx = shifted / 32, lx = shifted % 32, ly = y % 16;
            if (lx == 0 || ly == 0)
                return 0.36f;
            float v = 0.76f + (Hash(bx, row, 21) - 0.5f) * 0.16f + (Hash(x, y, 22) - 0.5f) * 0.07f;
            if (lx == 1 || ly == 15)
                v += 0.1f;
            if (lx == 31 || ly == 1)
                v -= 0.1f;
            if (Hash(bx, row, 23) > 0.75f && lx > 20 && lx < 26 && ly > 4 && ly < 8 && Hash(x, y, 24) > 0.4f)
                v -= 0.22f; // скол
            return v;
        }

        // Плиты пола 32×32: тёмный шов, светлая фаска сверху-слева, тень снизу-справа, разный тон плит — без узоров
        private static float LiftTilesShade(int x, int y)
        {
            int lx = x % 32, ly = y % 32, tx = x / 32, ty = y / 32;
            if (lx == 0 || ly == 0)
                return 0.32f;
            if (lx == 1 || ly == 31)
                return 0.9f;
            if (lx == 31 || ly == 1)
                return 0.52f;
            return 0.74f + (Hash(tx, ty, 25) - 0.5f) * 0.12f + (Hash(x / 2, y / 2, 26) - 0.5f) * 0.05f;
        }

        // Резной камень перил: продольные бороздки сверху и снизу, поперечные насечки
        private static float LiftRailShade(int x, int y)
        {
            float v = 0.8f + (Hash(x, y, 27) - 0.5f) * 0.06f;
            if (y == 3 || y == 28)
                return 0.5f;
            if (y == 4 || y == 29)
                return 0.95f;
            if (x % 16 == 0 && y > 8 && y < 24)
                return 0.55f;
            if (x % 16 == 1 && y > 8 && y < 24)
                v += 0.08f;
            return v;
        }

        // Тёмный металл: пластины 16×16 с заклёпками и потёртостями
        private static float LiftMetalShade(int x, int y)
        {
            int lx = x % 16, ly = y % 16;
            if (lx == 0 || ly == 0)
                return 0.35f;
            if ((lx == 2 || lx == 13) && (ly == 2 || ly == 13))
                return 0.95f;
            if (lx == 1 || ly == 15)
                return 0.8f;
            return 0.62f + (Hash(x / 2, y / 2, 28) - 0.5f) * 0.12f;
        }

        // =====================================================================
        // Меши
        // =====================================================================

        /// <summary>Брусок с фасками: развёртка в метрах × uvPerMeter (одна плотность текстуры на всех размерах).</summary>
        private static Mesh LiftBox(Vector3 size, float bevel, float uvPerMeter)
        {
            string name = $"LiftBox_{size.x:0.##}x{size.y:0.##}x{size.z:0.##}_b{bevel:0.###}_u{uvPerMeter:0.##}".Replace(',', '.');
            return GetOrCreateMesh(name, () => BuildBeveledBox(size, bevel, uvPerMeter));
        }

        /// <summary>Пирамидка-навершие (основание side × side, высота height).</summary>
        private static Mesh LiftPyramid(float side, float height, float uvPerMeter)
        {
            string name = $"LiftPyramid_{side:0.##}x{height:0.##}".Replace(',', '.');
            return GetOrCreateMesh(name, () =>
            {
                var b = new MeshBuilder();
                float h = side * 0.5f;
                Vector3 apex = new(0f, height, 0f);
                Vector3[] corners = { new(-h, 0f, -h), new(h, 0f, -h), new(h, 0f, h), new(-h, 0f, h) };
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = corners[i], c = corners[(i + 1) % 4];
                    Vector3 n = Vector3.Cross(c - a, apex - a).normalized;
                    if (Vector3.Dot(n, (a + c) * 0.5f) < 0f)
                        n = -n;
                    b.Triangle(a, c, apex, n, new Vector2(0f, 0f), new Vector2(side * uvPerMeter, 0f), new Vector2(h * uvPerMeter, height * uvPerMeter));
                }
                b.Quad(corners[0], corners[1], corners[2], corners[3], Vector3.down, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                return b.ToMesh("LiftPyramid");
            });
        }

        /// <summary>Усечённая пирамида (киль под платформой): верх top × top, низ bottom × bottom.</summary>
        private static Mesh LiftFrustum(float top, float bottom, float height, float uvPerMeter)
        {
            string name = $"LiftFrustum_{top:0.##}_{bottom:0.##}_{height:0.##}".Replace(',', '.');
            return GetOrCreateMesh(name, () =>
            {
                var b = new MeshBuilder();
                float t = top * 0.5f, d = bottom * 0.5f;
                Vector3[] up = { new(-t, 0f, -t), new(t, 0f, -t), new(t, 0f, t), new(-t, 0f, t) };
                Vector3[] low = { new(-d, -height, -d), new(d, -height, -d), new(d, -height, d), new(-d, -height, d) };
                float slant = Mathf.Sqrt(height * height + (t - d) * (t - d));
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    Vector3 n = Vector3.Cross(up[j] - up[i], low[i] - up[i]).normalized;
                    if (Vector3.Dot(n, (up[i] + up[j]) * 0.5f) < 0f)
                        n = -n;
                    b.Quad(up[i], up[j], low[j], low[i], n,
                        new Vector2(0f, slant * uvPerMeter), new Vector2(top * uvPerMeter, slant * uvPerMeter),
                        new Vector2((t + d) * uvPerMeter, 0f), new Vector2((t - d) * uvPerMeter, 0f));
                }
                b.Quad(low[0], low[1], low[2], low[3], Vector3.down, Vector2.zero, new Vector2(bottom * uvPerMeter, 0f),
                    new Vector2(bottom * uvPerMeter, bottom * uvPerMeter), new Vector2(0f, bottom * uvPerMeter));
                return b.ToMesh("LiftFrustum");
            });
        }

        /// <summary>
        /// Балюстрада длиной length вдоль локальной X: цоколь, поручень и балясины — одним мешем. Высота 1.1, начало координат — пол.
        /// </summary>
        private static Mesh LiftBalustrade(float length, float uvPerMeter)
        {
            string name = $"LiftBalustrade_{length:0.##}".Replace(',', '.');
            return GetOrCreateMesh(name, () =>
            {
                var parts = new List<CombineInstance>();
                void Add(Mesh mesh, Vector3 position) =>
                    parts.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.Translate(position) });

                var plinth = BuildBeveledBox(new Vector3(length, 0.2f, 0.36f), 0.04f, uvPerMeter);
                var rail = BuildBeveledBox(new Vector3(length, 0.14f, 0.3f), 0.04f, uvPerMeter);
                var baluster = BuildBeveledBox(new Vector3(0.14f, 0.76f, 0.14f), 0.03f, uvPerMeter);
                Add(plinth, new Vector3(0f, 0.1f, 0f));
                Add(rail, new Vector3(0f, 1.03f, 0f));
                int count = Mathf.Max(2, Mathf.RoundToInt(length / 0.55f));
                for (int i = 0; i < count; i++)
                    Add(baluster, new Vector3(-length * 0.5f + (i + 0.5f) * length / count, 0.58f, 0f));

                var mesh = new Mesh { name = "LiftBalustrade" };
                mesh.CombineMeshes(parts.ToArray(), true, true);
                mesh.RecalculateBounds();
                Object.DestroyImmediate(plinth);
                Object.DestroyImmediate(rail);
                Object.DestroyImmediate(baluster);
                return mesh;
            });
        }

        private static Mesh GetOrCreateMesh(string name, System.Func<Mesh> create)
        {
            EnsureFolder(LiftMeshesFolder);
            string path = $"{LiftMeshesFolder}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
                return mesh;
            mesh = create();
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>Объект-модель: меш, материал и (по желанию) BoxCollider по габаритам.</summary>
        private static GameObject LiftModel(string name, Transform parent, Vector3 localPosition, Mesh mesh, Material material,
            Vector3 colliderSize = default, Vector3 colliderCenter = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (colliderSize != Vector3.zero)
            {
                var box = go.AddComponent<BoxCollider>();
                box.size = colliderSize;
                box.center = colliderCenter;
            }
            return go;
        }

        // =====================================================================
        // Брусок с фасками
        // =====================================================================

        private static Mesh BuildBeveledBox(Vector3 size, float bevel, float uvPerMeter)
        {
            var b = new MeshBuilder();
            Vector3 h = size * 0.5f;
            bevel = Mathf.Clamp(bevel, 0f, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.9f);
            Vector3 i = h - Vector3.one * bevel;
            float s = uvPerMeter;

            // Грани
            b.Quad(new(h.x, -i.y, -i.z), new(h.x, -i.y, i.z), new(h.x, i.y, i.z), new(h.x, i.y, -i.z), Vector3.right,
                new(-i.z * s, -i.y * s), new(i.z * s, -i.y * s), new(i.z * s, i.y * s), new(-i.z * s, i.y * s));
            b.Quad(new(-h.x, -i.y, i.z), new(-h.x, -i.y, -i.z), new(-h.x, i.y, -i.z), new(-h.x, i.y, i.z), Vector3.left,
                new(-i.z * s, -i.y * s), new(i.z * s, -i.y * s), new(i.z * s, i.y * s), new(-i.z * s, i.y * s));
            b.Quad(new(-i.x, h.y, -i.z), new(i.x, h.y, -i.z), new(i.x, h.y, i.z), new(-i.x, h.y, i.z), Vector3.up,
                new(-i.x * s, -i.z * s), new(i.x * s, -i.z * s), new(i.x * s, i.z * s), new(-i.x * s, i.z * s));
            b.Quad(new(-i.x, -h.y, i.z), new(i.x, -h.y, i.z), new(i.x, -h.y, -i.z), new(-i.x, -h.y, -i.z), Vector3.down,
                new(-i.x * s, -i.z * s), new(i.x * s, -i.z * s), new(i.x * s, i.z * s), new(-i.x * s, i.z * s));
            b.Quad(new(i.x, -i.y, h.z), new(-i.x, -i.y, h.z), new(-i.x, i.y, h.z), new(i.x, i.y, h.z), Vector3.forward,
                new(-i.x * s, -i.y * s), new(i.x * s, -i.y * s), new(i.x * s, i.y * s), new(-i.x * s, i.y * s));
            b.Quad(new(-i.x, -i.y, -h.z), new(i.x, -i.y, -h.z), new(i.x, i.y, -h.z), new(-i.x, i.y, -h.z), Vector3.back,
                new(-i.x * s, -i.y * s), new(i.x * s, -i.y * s), new(i.x * s, i.y * s), new(-i.x * s, i.y * s));

            if (bevel > 0.0001f)
            {
                float bw = bevel * 1.4142f * s;
                // Рёбра вдоль Z (между ±X и ±Y)
                foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                    b.Quad(new(sx * h.x, sy * i.y, -i.z), new(sx * h.x, sy * i.y, i.z), new(sx * i.x, sy * h.y, i.z), new(sx * i.x, sy * h.y, -i.z),
                        new Vector3(sx, sy, 0f).normalized, new(-i.z * s, 0f), new(i.z * s, 0f), new(i.z * s, bw), new(-i.z * s, bw));
                // Рёбра вдоль X (между ±Y и ±Z)
                foreach (float sy in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    b.Quad(new(-i.x, sy * h.y, sz * i.z), new(i.x, sy * h.y, sz * i.z), new(i.x, sy * i.y, sz * h.z), new(-i.x, sy * i.y, sz * h.z),
                        new Vector3(0f, sy, sz).normalized, new(-i.x * s, 0f), new(i.x * s, 0f), new(i.x * s, bw), new(-i.x * s, bw));
                // Рёбра вдоль Y (между ±X и ±Z)
                foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    b.Quad(new(sx * h.x, -i.y, sz * i.z), new(sx * h.x, i.y, sz * i.z), new(sx * i.x, i.y, sz * h.z), new(sx * i.x, -i.y, sz * h.z),
                        new Vector3(sx, 0f, sz).normalized, new(-i.y * s, 0f), new(i.y * s, 0f), new(i.y * s, bw), new(-i.y * s, bw));
                // Углы
                foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    b.Triangle(new(sx * h.x, sy * i.y, sz * i.z), new(sx * i.x, sy * h.y, sz * i.z), new(sx * i.x, sy * i.y, sz * h.z),
                        new Vector3(sx, sy, sz).normalized, Vector2.zero, new(bw, 0f), new(0f, bw));
            }
            return b.ToMesh("LiftBox");
        }

        /// <summary>Сборщик меша с плоскими гранями: сам разворачивает треугольники наружу (по заданной нормали).</summary>
        private class MeshBuilder
        {
            private readonly List<Vector3> _vertices = new();
            private readonly List<Vector3> _normals = new();
            private readonly List<Vector2> _uvs = new();
            private readonly List<int> _triangles = new();

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f)
                {
                    (b, c) = (c, b);
                    (ub, uc) = (uc, ub);
                }
                int start = _vertices.Count;
                _vertices.Add(a); _vertices.Add(b); _vertices.Add(c);
                _normals.Add(normal); _normals.Add(normal); _normals.Add(normal);
                _uvs.Add(ua); _uvs.Add(ub); _uvs.Add(uc);
                _triangles.Add(start); _triangles.Add(start + 1); _triangles.Add(start + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                Triangle(a, b, c, normal, ua, ub, uc);
                Triangle(a, c, d, normal, ua, uc, ud);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            }
        }
    }
}
