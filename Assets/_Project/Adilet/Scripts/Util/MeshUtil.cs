using System.Collections.Generic;
using UnityEngine;

namespace Adilet
{
    /// <summary>Генерация простых мешей из кода.</summary>
    public static class MeshUtil
    {
        /// <summary>
        /// Куб 1x1x1 со скруглёнными рёбрами и подразбиением граней —
        /// нужен для желе: у обычного куба слишком мало вершин, чтобы колыхаться.
        /// </summary>
        public static Mesh CreateRoundedCube(int subdivisions = 10, float roundness = 0.15f)
        {
            subdivisions = Mathf.Max(1, subdivisions);
            roundness = Mathf.Clamp(roundness, 0f, 0.49f);

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

            foreach (var faceNormal in faces)
            {
                Vector3 axisA = new(faceNormal.y, faceNormal.z, faceNormal.x);
                Vector3 axisB = Vector3.Cross(faceNormal, axisA);
                int start = vertices.Count;

                for (int y = 0; y <= subdivisions; y++)
                for (int x = 0; x <= subdivisions; x++)
                {
                    var f = new Vector2(x, y) / subdivisions;
                    Vector3 point = faceNormal * 0.5f + (f.x - 0.5f) * axisA + (f.y - 0.5f) * axisB;

                    float limit = 0.5f - roundness;
                    var inner = new Vector3(
                        Mathf.Clamp(point.x, -limit, limit),
                        Mathf.Clamp(point.y, -limit, limit),
                        Mathf.Clamp(point.z, -limit, limit));
                    Vector3 offset = point - inner;
                    Vector3 normal = offset.sqrMagnitude > 1e-8f ? offset.normalized : faceNormal;

                    vertices.Add(inner + normal * roundness);
                    normals.Add(normal);
                    uvs.Add(f);
                }

                int row = subdivisions + 1;
                for (int y = 0; y < subdivisions; y++)
                for (int x = 0; x < subdivisions; x++)
                {
                    int i = start + y * row + x;
                    AddTriangle(vertices, normals, triangles, i, i + row, i + 1);
                    AddTriangle(vertices, normals, triangles, i + 1, i + row, i + row + 1);
                }
            }

            var mesh = new Mesh { name = $"RoundedCube_{subdivisions}" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // Добавляет треугольник так, чтобы он смотрел наружу (по направлению нормалей вершин)
        private static void AddTriangle(List<Vector3> v, List<Vector3> n, List<int> triangles, int a, int b, int c)
        {
            Vector3 faceNormal = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(faceNormal, n[a] + n[b] + n[c]) < 0f)
                (b, c) = (c, b);

            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }
    }
}
