using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Кит руин (ArtSource/Isatay/Ruins_Kit/Scripts/BuildRuinsKit.py → SM_RuinsKit.fbx): колонны, обелиск,
    /// кольцо, обломки арок, зиккурат, мостик-лестница, плиты, камни. Материалы — те же M_F1_*, что у этажа
    /// (мировые UV, поэтому кит без развёртки).
    /// </summary>
    public static partial class IsatayFloor02Builder
    {
        private const string RuinsModelPath = "Assets/_Project/Isatay/Art/Props/Ruins/Models/SM_RuinsKit.fbx";

        private static Dictionary<string, (Mesh Mesh, Material[] Materials)> _ruins;

        /// <summary>Загрузить меши кита и подменить его материалы (RU_Stone/RU_Tile/RU_Broken) на материалы этажа.</summary>
        private static void LoadRuins(Mats m)
        {
            _ruins = new Dictionary<string, (Mesh, Material[])>();
            if (AssetImporter.GetAtPath(RuinsModelPath) is ModelImporter importer)
            {
                bool dirty = importer.animationType != ModelImporterAnimationType.None || importer.importAnimation
                             || importer.importCameras || importer.importLights;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                if (dirty)
                    importer.SaveAndReimport();
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RuinsModelPath);
            if (model == null)
            {
                Debug.LogError("[Isatay] Нет " + RuinsModelPath + " — запусти BuildRuinsKit.py в Blender.");
                return;
            }

            Material Map(Material source)
            {
                string n = source != null ? source.name : "";
                if (n.Contains("RU_Tile")) return m.Floor;
                if (n.Contains("RU_Broken")) return m.Chunk;
                return m.Pillar;
            }

            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = filter.GetComponent<MeshRenderer>();
                var source = r != null ? r.sharedMaterials : new Material[0];
                var mats = new Material[source.Length];
                for (int i = 0; i < source.Length; i++)
                    mats[i] = Map(source[i]);
                _ruins[filter.gameObject.name] = (filter.sharedMesh, mats);
            }
        }

        /// <summary>
        /// Поставить деталь кита. yaw — поворот вокруг вертикали, tilt — наклон (x, z) в градусах.
        /// collider — меш-коллайдер (упирается героиня и снаряды).
        /// </summary>
        private static GameObject Ruin(string kind, Transform parent, Vector3 localPosition, float yaw, float scale = 1f,
            bool collider = true, Vector2 tilt = default)
        {
            if (_ruins == null || !_ruins.TryGetValue("Ruins_" + kind, out var part))
            {
                Debug.LogWarning("[Isatay] В ките руин нет Ruins_" + kind);
                return null;
            }
            var go = new GameObject("Ruins_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(tilt.x, yaw, tilt.y);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = part.Materials;
            if (collider)
                go.AddComponent<MeshCollider>().sharedMesh = part.Mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                                       StaticEditorFlags.OccludeeStatic);
            return go;
        }

        /// <summary>Не загораживает ли точка (в координатах платформы) вход с моста.</summary>
        private static bool BlocksLink(Pad pad, Vector3 local, float clearance)
        {
            int index = System.Array.IndexOf(Pads, pad);
            var dirs = new List<Vector3>();
            foreach (var (a, b, width) in Links)
            {
                if (a != index && b != index)
                    continue;
                Vector3 other = Pads[a == index ? b : a].Center - pad.Center;
                other.y = 0f;
                dirs.Add(other.normalized);
            }
            // Центральная платформа: ещё мост от Врат (+Z)
            if (index == CenterPad)
                dirs.Add(Vector3.forward);

            Vector3 flat = new(local.x, 0f, local.z);
            foreach (var d in dirs)
            {
                float along = Vector3.Dot(flat, d);
                if (along <= 0f)
                    continue;
                float side = (flat - d * along).magnitude;
                if (side < 2.5f + clearance)
                    return true;
            }
            return false;
        }

        // =====================================================================
        // Наборы руин для платформ
        // =====================================================================

        /// <summary>Центральная платформа: колоннада по кругу и пара разрушенных уголков.</summary>
        private static void RuinsCenter(Transform root, Pad pad)
        {
            float r = pad.Radius;
            for (int i = 0; i < 12; i++)
            {
                float a = i * 30f + 15f;
                Vector3 p = Dir(a * Mathf.Deg2Rad) * (r - 2.2f);
                if (BlocksLink(pad, p, 1.2f))
                    continue;
                bool broken = i % 3 == 1;
                Ruin(broken ? "ColumnBroken" : "Column", root, p, a + 17f * i, 0.85f);
                if (broken)
                    Ruin("Capital", root, p + Dir((a + 70f) * Mathf.Deg2Rad) * 1.8f, a * 3f, 0.8f);
            }
            // Плиты пола у колонн — утоплены, видна только кромка
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f + 40f;
                Vector3 p = Dir(a * Mathf.Deg2Rad) * (r - 6.5f) + Vector3.down * 0.22f;
                if (BlocksLink(pad, p, 1.5f))
                    continue;
                Ruin("FloorSlab", root, p, a * 2f, 1f, false);
            }
            // Мостик-лестница и обелиск по диагоналям
            Vector3 stair = Dir(225f * Mathf.Deg2Rad) * (r - 5.5f);
            if (!BlocksLink(pad, stair, 3f))
                Ruin("StairBridge", root, stair, 225f + 90f, 0.9f);
            Vector3 ob = Dir(135f * Mathf.Deg2Rad) * (r - 5f);
            if (!BlocksLink(pad, ob, 1.5f))
            {
                Ruin("Obelisk", root, ob, 20f, 0.8f);
                Ruin("Rock_C", root, ob + new Vector3(1.8f, 0f, 1.2f), 70f, 0.8f);
            }
            Vector3 arch = Dir(315f * Mathf.Deg2Rad) * (r - 4.5f);
            if (!BlocksLink(pad, arch, 2f))
            {
                Ruin("ArchPiece_A", root, arch, 140f, 1f);
                Ruin("Rock_A", root, arch + new Vector3(-1.4f, 0f, 1f), 0f, 0.8f);
            }
            Vector3 arch2 = Dir(45f * Mathf.Deg2Rad) * (r - 4.5f);
            if (!BlocksLink(pad, arch2, 2f))
            {
                Ruin("ArchPiece_B", root, arch2, 30f, 1f);
                Ruin("Rock_B", root, arch2 + new Vector3(1.2f, 0f, -0.8f), 0f, 1f);
            }
        }

        /// <summary>Запад: круг колонн — целых и обломанных — вокруг рун.</summary>
        private static void RuinsStoneCircle(Transform root, Pad pad)
        {
            float r = pad.Radius;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + 22.5f;
                Vector3 p = Dir(a * Mathf.Deg2Rad) * (r - 1.8f);
                if (BlocksLink(pad, p, 0.8f))
                    continue;
                bool broken = i % 2 == 1;
                Ruin(broken ? "ColumnBroken" : "Column", root, p, a, broken ? 0.9f : 0.8f, true,
                    broken ? default : new Vector2(i % 4 == 0 ? 3f : -2f, 0f));
            }
            Ruin("Rock_B", root, Dir(200f * Mathf.Deg2Rad) * 3.6f, 30f, 0.8f);
        }

        /// <summary>Северо-запад: обелиск на ступенчатом основании.</summary>
        private static void RuinsObelisk(Transform root, Pad pad, Mats m)
        {
            Ruin("Obelisk", root, Vector3.zero, 45f, 1f);
            var tip = CreateBlock(PrimitiveType.Cube, "Tip", root, new Vector3(0f, 8.6f, 0f), Vector3.one * 0.6f, m.Lantern, false);
            tip.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            AddFloating(tip, 0.2f, 0.8f, new Vector3(0f, 40f, 0f));
            Ruin("Rock_A", root, new Vector3(2.4f, 0f, 1.6f), 20f, 0.7f);
            Ruin("Rock_B", root, new Vector3(-2.2f, 0f, 2.2f), 80f, 0.8f);
        }

        /// <summary>Восток: зиккурат, над ним парит кристалл.</summary>
        private static void RuinsCrystal(Transform root, Pad pad, Mats m)
        {
            Ruin("Ziggurat", root, Vector3.zero, 15f, 0.85f);
            var pivot = new GameObject("CrystalPivot");
            pivot.transform.SetParent(root, false);
            pivot.transform.localPosition = new Vector3(0f, 1.35f + 1.4f, 0f);
            var crystal = CreateBlock(PrimitiveType.Cube, "Crystal", pivot.transform, Vector3.zero, new Vector3(0.6f, 1f, 0.6f), m.Crystal, false);
            crystal.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            AddFloating(pivot, 0.15f, 1.1f, new Vector3(0f, 50f, 0f));
            RuneRing(root, 3.6f, 12, 0.6f, m);
            foreach (float a in new[] { 60f, 160f, 290f })
            {
                Vector3 p = Dir(a * Mathf.Deg2Rad) * (pad.Radius - 1.6f);
                if (!BlocksLink(pad, p, 0.8f))
                    Ruin("ColumnBroken", root, p, a, 0.8f);
            }
        }

        /// <summary>Юго-запад: опрокинутое каменное кольцо-врата, обломки арки и камни.</summary>
        private static void RuinsMonolith(Transform root, Pad pad, Mats m)
        {
            var ring = Ruin("Ring", root, new Vector3(-0.6f, 0f, -0.8f), 35f, 0.9f, true, new Vector2(6f, -5f));
            if (ring != null)
            {
                var glow = CreateBlock(PrimitiveType.Cube, "Crack", ring.transform, new Vector3(0f, 0.9f, 0f), new Vector3(0.1f, 0.5f, 0.9f), m.Glow, false);
                glow.transform.localRotation = Quaternion.Euler(0f, 0f, 12f);
            }
            Ruin("ArchPiece_A", root, new Vector3(2f, 0f, 1.2f), -30f, 0.8f, true, new Vector2(0f, 0f));
            Ruin("Rock_C", root, new Vector3(-1.6f, 0f, 2.8f), 10f, 0.8f);
            Ruin("Rock_A", root, new Vector3(-2.6f, 0f, 1.2f), 50f, 0.6f);
        }

        /// <summary>Юго-восток: колонна, обломки, упавшая капитель, плита.</summary>
        private static void RuinsSouthEast(Transform root, Pad pad)
        {
            float r = pad.Radius;
            float[] angles = { 200f, 270f, 340f };
            string[] kinds = { "Column", "ColumnBroken", "ColumnBroken" };
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = Dir(angles[i] * Mathf.Deg2Rad) * (r - 1.6f);
                if (!BlocksLink(pad, p, 0.8f))
                    Ruin(kinds[i], root, p, angles[i] * 2f, i == 0 ? 0.75f : 0.85f);
            }
            Ruin("Capital", root, new Vector3(1f, 0f, -0.6f), 62f, 0.8f);
            Ruin("FloorSlab", root, new Vector3(-0.8f, -0.22f, 0.6f), 20f, 0.9f, false);
            Ruin("Rock_C", root, new Vector3(1.8f, 0f, 1.6f), 0f, 0.7f);
        }

        /// <summary>Логово: по краю — обломанные колонны с фонарями, между ними обломки арок и камни.</summary>
        private static void RuinsArena(Transform root, Pad pad, Mats m)
        {
            float r = pad.Radius;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + 22.5f;
                if (Mathf.Abs(Mathf.DeltaAngle(a, 0f)) < 30f)
                    continue; // проход с моста свободен
                Vector3 p = Dir(a * Mathf.Deg2Rad) * (r - 1.4f);
                Ruin("ColumnBroken", root, p, a, 0.8f);
                CreateBlock(PrimitiveType.Cube, "Lamp_" + i, root, p + Vector3.up * 2.55f, Vector3.one * 0.35f, m.Lantern, false)
                    .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
                // Между колоннами — завалы (по краю, не в центре боя)
                float between = (a + 22.5f) * Mathf.Deg2Rad;
                Vector3 q = Dir(between) * (r - 1.2f);
                if (Mathf.Abs(Mathf.DeltaAngle(a + 22.5f, 0f)) < 35f)
                    continue;
                Ruin(i % 2 == 0 ? "Rock_C" : "ArchPiece_B", root, q, a + 90f, 0.7f);
            }
        }
    }
}
