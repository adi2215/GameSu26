using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// При импорте гранёных моделей персонажей пишет в UV4 (канал 3) сглаженные нормали —
    /// по ним шейдер Isatay/Outline Hull выдавливает контур без разрывов на рёбрах
    /// (у flat shading нормали в одной точке разные для каждой грани).
    /// Работает для моделей в папках из <see cref="Folders"/>.
    /// </summary>
    internal class IsatayOutlineNormals : AssetPostprocessor
    {
        static readonly string[] Folders =
        {
            "Assets/_Project/Isatay/Art/Characters/Keeper/",
        };

        void OnPostprocessModel(GameObject root)
        {
            bool match = false;
            foreach (var f in Folders)
                match |= assetPath.StartsWith(f);
            if (!match)
                return;

            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null)
                    WriteSmoothNormals(filter.sharedMesh);
        }

        internal static void WriteSmoothNormals(Mesh mesh)
        {
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            if (normals == null || normals.Length != vertices.Length)
            {
                mesh.RecalculateNormals();
                normals = mesh.normals;
            }

            // Усредняем нормали всех вершин, стоящих в одной точке (с допуском)
            var sum = new Dictionary<Vector3Int, Vector3>();
            Vector3Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
            for (int i = 0; i < vertices.Length; i++)
            {
                var k = Key(vertices[i]);
                sum.TryGetValue(k, out var s);
                sum[k] = s + normals[i];
            }

            var smooth = new List<Vector3>(vertices.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                var n = sum[Key(vertices[i])];
                smooth.Add(n.sqrMagnitude > 1e-8f ? n.normalized : normals[i]);
            }
            mesh.SetUVs(3, smooth);
        }
    }
}
