using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Руины на первом этаже из кита Исатая (Isatay/Art/Props/Ruins/Models/SM_RuinsKit.fbx: колонны, обелиск,
    /// каменное кольцо, обломки арок, зиккурат, плиты, камни). Файлы Исатая не меняем — только берём меши
    /// и красим материалами этажа (у кита нет развёртки: материалы PS1 с мировыми UV).
    ///   • дорога к Башне — разрушенная колоннада по краям (героиня выбегает между колонн);
    ///   • площадь — два обелиска у начала площади с парящими огоньками, каменное кольцо-портал (запад),
    ///     зиккурат с парящим кристаллом (восток), упавшая капитель, плиты, камни;
    ///   • зал входа и зал кристаллов — обломки колонн и камни у стен (центр свободен для обучения);
    ///   • зал Стража — обломанные колонны и камни по краю (вход и выход свободны);
    ///   • небо — парящие обломки у дороги, перевёрнутый обелиск в прологе, руины вокруг шахты лифта.
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string RuinsKitPath = "Assets/_Project/Isatay/Art/Props/Ruins/Models/SM_RuinsKit.fbx";

        private static Dictionary<string, (Mesh Mesh, Material[] Materials)> _ruinsKit;

        /// <summary>Меши кита и материалы этажа под них. false — кита нет (не сделан git pull).</summary>
        private static bool LoadRuinsKit(WhiteMaterials w)
        {
            _ruinsKit = new Dictionary<string, (Mesh, Material[])>();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RuinsKitPath);
            if (model == null)
            {
                Debug.LogWarning($"[Adilet] Нет кита руин Исатая ({RuinsKitPath}) — этаж 1 соберётся без руин. Сделай git pull.");
                return false;
            }

            Material Map(Material source)
            {
                string n = source != null ? source.name : "";
                if (n.Contains("RU_Tile")) return w.Floor;
                if (n.Contains("RU_Broken")) return w.Chunk;
                return w.Pillar;
            }

            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                    continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                var source = renderer != null ? renderer.sharedMaterials : new Material[0];
                int count = Mathf.Max(1, Mathf.Max(source.Length, filter.sharedMesh.subMeshCount));
                var materials = new Material[count];
                for (int i = 0; i < count; i++)
                    materials[i] = Map(i < source.Length ? source[i] : null);
                _ruinsKit[filter.gameObject.name] = (filter.sharedMesh, materials);
            }
            return _ruinsKit.Count > 0;
        }

        /// <summary>
        /// Поставить деталь кита (kind без «Ruins_»: Column, ColumnBroken, Capital, Obelisk, Ring, Ziggurat, ArchPiece_A…).
        /// position — мировые координаты, yaw — поворот вокруг вертикали, tilt — наклон (x, z), collider — меш-коллайдер.
        /// </summary>
        private static GameObject Ruin(string kind, Transform parent, Vector3 position, float yaw, float scale = 1f,
            bool collider = true, Vector2 tilt = default, bool isStatic = true)
        {
            if (_ruinsKit == null || !_ruinsKit.TryGetValue("Ruins_" + kind, out var part))
            {
                Debug.LogWarning("[Adilet] В ките руин нет Ruins_" + kind);
                return null;
            }

            var go = new GameObject("Ruins_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(tilt.x, yaw, tilt.y));
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = part.Materials;
            if (collider)
                go.AddComponent<MeshCollider>().sharedMesh = part.Mesh;
            if (isStatic)
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        /// <summary>Парящий светящийся ромб (огонёк над обелиском, кристалл над зиккуратом, сердце кольца).</summary>
        private static void FloatingGem(Transform parent, Vector3 position, Vector3 size, Material material, float spin)
        {
            var pivot = new GameObject("GemPivot");
            pivot.transform.SetParent(parent, false);
            pivot.transform.position = position;
            var gem = CreateBlock(PrimitiveType.Cube, "Gem", pivot.transform, Vector3.zero, size, material, false);
            gem.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            AddFloating(pivot, 0.2f, 0.9f, new Vector3(0f, spin, 0f));
        }

        private static void BuildFloor01Ruins(WhiteMaterials w)
        {
            if (!LoadRuinsKit(w))
                return;

            // Свой генератор: остальной мир этажа (глыбы, корни) остаётся прежним
            var rng = new System.Random(202);
            var root = new GameObject("Ruins").transform;

            BuildCausewayRuins(root, rng);
            BuildPlazaRuins(root, w, rng);
            BuildInteriorRuins(root);
            BuildBossHallRuins(root, rng);
            BuildFloatingRuins(root, rng);
        }

        // --- Дорога к Башне (z −162…−86, |x| < 4.5): колоннада по краям, середина 6 м свободна
        private static void BuildCausewayRuins(Transform root, System.Random rng)
        {
            var road = new GameObject("CausewayColonnade").transform;
            road.SetParent(root, false);

            float[] rows = { -158f, -150f, -142f, -134f, -126f, -118f, -110f, -102f, -94f };
            //            Целая (C), обломанная (B) или пусто (-) — слева и справа по-разному, чтобы не было «забора»
            const string left = "CBC-BCBCB";
            const string right = "BCB--BCBC"; // справа у z −126 — призрак-проводник, там пусто
            for (int i = 0; i < rows.Length; i++)
            {
                PlaceColumn(road, left[i], new Vector3(-3.75f, 0f, rows[i]), rng);
                PlaceColumn(road, right[i], new Vector3(3.75f, 0f, rows[i]), rng);
            }

            // Упавшие капители и камни у пустых мест
            Ruin("Capital", road, new Vector3(-3.4f, 0f, -134.5f), 70f, 0.75f);
            Ruin("Rock_C", road, new Vector3(-3.9f, 0f, -131.8f), 20f, 0.7f, false);
            Ruin("Capital", road, new Vector3(3.5f, 0f, -134f), 200f, 0.7f);
            Ruin("Rock_A", road, new Vector3(3.9f, 0f, -120.6f), 80f, 0.8f, false);
            Ruin("Rock_B", road, new Vector3(-4f, 0f, -104.5f), 10f, 0.9f, false);
        }

        private static void PlaceColumn(Transform parent, char kind, Vector3 position, System.Random rng)
        {
            float yaw = Range(rng, 0f, 360f);
            switch (kind)
            {
                case 'C':
                    Ruin("Column", parent, position, yaw, 0.75f, true,
                        new Vector2(Range(rng, -2.5f, 2.5f), Range(rng, -2.5f, 2.5f)));
                    break;
                case 'B':
                    Ruin("ColumnBroken", parent, position, yaw, 0.8f);
                    if (rng.NextDouble() < 0.6)
                        Ruin(rng.NextDouble() < 0.5 ? "Rock_A" : "Rock_B", parent,
                            position + new Vector3(Range(rng, -0.6f, 0.6f), 0f, Range(rng, 1f, 1.6f)), Range(rng, 0f, 360f), 0.8f, false);
                    break;
            }
        }

        // --- Площадь (|x| < 18, z −86…−60)
        private static void BuildPlazaRuins(Transform root, WhiteMaterials w, System.Random rng)
        {
            var plaza = new GameObject("PlazaRuins").transform;
            plaza.SetParent(root, false);

            // Обелиски-«ворота» в начале площади, над каждым — парящий огонёк
            foreach (float side in new[] { -1f, 1f })
            {
                var position = new Vector3(side * 7.5f, 0f, -84f);
                Ruin("Obelisk", plaza, position, 45f, 0.85f);
                FloatingGem(plaza, position + Vector3.up * 7.6f, Vector3.one * 0.55f, w.Glow, 40f * side);
                Ruin("Rock_C", plaza, position + new Vector3(side * 1.7f, 0f, 1.1f), Range(rng, 0f, 360f), 0.8f, false);
            }

            // Запад: каменное кольцо-портал, чуть завалившееся, в середине парит голубой кристалл
            var ring = Ruin("Ring", plaza, new Vector3(-12.5f, 0f, -76.5f), 70f, 1f, true, new Vector2(4f, -5f));
            if (ring != null)
                FloatingGem(plaza, ring.transform.TransformPoint(new Vector3(0f, 2.65f, 0f)), new Vector3(0.55f, 0.9f, 0.55f),
                    w.Crystal, 50f);
            Ruin("ArchPiece_A", plaza, new Vector3(-15.2f, 0f, -81.5f), 115f, 0.85f);
            Ruin("Rock_A", plaza, new Vector3(-10f, 0f, -80.2f), 40f, 0.8f, false);

            // Восток: зиккурат, над ним парит кристалл
            Ruin("Ziggurat", plaza, new Vector3(12.5f, 0f, -78.5f), 15f, 0.8f);
            FloatingGem(plaza, new Vector3(12.5f, 2.7f, -78.5f), new Vector3(0.6f, 1f, 0.6f), w.Crystal, -45f);
            Ruin("ColumnBroken", plaza, new Vector3(16.2f, 0f, -73.5f), 200f, 0.8f);

            // У статуй — упавшая капитель и обломки; утопленные плиты пола
            Ruin("Capital", plaza, new Vector3(-9.5f, 0f, -67.5f), 35f, 0.8f);
            Ruin("Rock_B", plaza, new Vector3(-8.4f, 0f, -65.8f), 0f, 1f, false);
            Ruin("Rock_C", plaza, new Vector3(10.3f, 0f, -66.2f), 120f, 0.75f, false);
            Ruin("FloorSlab", plaza, new Vector3(-10.5f, -0.22f, -71.5f), 20f, 0.9f, false);
            Ruin("FloorSlab", plaza, new Vector3(13.8f, -0.22f, -84f), 65f, 0.85f, false);
        }

        // --- Зал входа (|x| < 8, z −60…−31) и зал кристаллов (|x| < 11, z −31…−9): только у стен
        private static void BuildInteriorRuins(Transform root)
        {
            var hall = new GameObject("HallRuins").transform;
            hall.SetParent(root, false);

            Ruin("ColumnBroken", hall, new Vector3(-6.6f, 0f, -52f), 30f, 0.7f);
            Ruin("Rock_C", hall, new Vector3(-6.9f, 0f, -49.8f), 80f, 0.7f, false);
            Ruin("Capital", hall, new Vector3(6.6f, 0f, -45f), 120f, 0.7f);
            Ruin("ColumnBroken", hall, new Vector3(6.7f, 0f, -35.5f), 250f, 0.65f);
            Ruin("Rock_A", hall, new Vector3(-6.8f, 0f, -37f), 10f, 0.8f, false);

            // Углы зала кристаллов
            Ruin("ColumnBroken", hall, new Vector3(-9.2f, 0f, -29.2f), 140f, 0.8f);
            Ruin("Rock_B", hall, new Vector3(-7.7f, 0f, -29.6f), 0f, 0.9f, false);
            Ruin("Column", hall, new Vector3(9.2f, 0f, -29.2f), 20f, 0.7f, true, new Vector2(2f, -1.5f));
            Ruin("ArchPiece_B", hall, new Vector3(-9.2f, 0f, -10.8f), 45f, 0.8f);
            Ruin("ColumnBroken", hall, new Vector3(9.2f, 0f, -10.8f), 300f, 0.8f);
            Ruin("Rock_A", hall, new Vector3(7.6f, 0f, -11.2f), 60f, 0.8f, false);
        }

        // --- Зал Стража (центр (0, 0, 33), радиус 21): по краю, вход (180°) и выход (0°) свободны
        private static void BuildBossHallRuins(Transform root, System.Random rng)
        {
            var hall = new GameObject("BossHallRuins").transform;
            hall.SetParent(root, false);

            float[] columns = { 50f, 95f, 140f, 220f, 265f, 310f };
            foreach (float a in columns)
            {
                Vector3 p = BossHallCenter + Dir(a * Mathf.Deg2Rad) * 19.4f;
                Ruin("ColumnBroken", hall, p, a + 90f, 0.75f);
            }

            float[] rocks = { 72f, 118f, 242f, 288f };
            for (int i = 0; i < rocks.Length; i++)
            {
                Vector3 p = BossHallCenter + Dir(rocks[i] * Mathf.Deg2Rad) * 19.8f;
                Ruin(i % 2 == 0 ? "Rock_C" : "Rock_A", hall, p, Range(rng, 0f, 360f), 0.8f, false);
            }
        }

        // --- Парящие руины в небе
        private static void BuildFloatingRuins(Transform root, System.Random rng)
        {
            var sky = new GameObject("FloatingRuins").transform;
            sky.SetParent(root, false);
            string[] kinds = { "ColumnBroken", "Column", "Capital", "ArchPiece_A", "ArchPiece_B", "ColumnBroken" };

            // Вдоль дороги, в бездне по бокам — видно при выбеге к Башне
            for (int i = 0; i < 10; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                float size = Range(rng, 1.2f, 2.4f);
                var position = new Vector3(side * Range(rng, 13f, 32f), Range(rng, -14f, 9f), Range(rng, -155f, -92f));
                position = KeepClearOfWalkways(position, size * 3f);
                FloatingRuin(sky, kinds[i % kinds.Length], position, size, rng);
            }

            // Пролог: перевёрнутый обелиск в стороне от Башни (огромное кольцо убрано — закрывало заголовок «Пролог»)
            var giantObelisk = Ruin("Obelisk", sky, new Vector3(48f, 118f, -175f), 20f, 4f, false, new Vector2(192f, 8f), false);
            if (giantObelisk != null)
                AddFloating(giantObelisk, 1.5f, 0.08f, new Vector3(0f, -2f, 0f));

            // Вокруг шахты лифта (не ближе 48 м — там летает камера)
            (string Kind, Vector3 Position, float Size)[] liftSky =
            {
                ("Ring", new Vector3(-82f, 88f, 92f), 5f),
                ("Column", new Vector3(74f, 66f, 38f), 3f),
                ("ColumnBroken", new Vector3(88f, 96f, 104f), 3.5f),
                ("Obelisk", new Vector3(-70f, 112f, 30f), 3f),
                ("ArchPiece_A", new Vector3(66f, 116f, 120f), 4f),
                ("Ziggurat", new Vector3(-90f, 58f, 128f), 3f),
            };
            foreach (var (kind, position, size) in liftSky)
                FloatingRuin(sky, kind, KeepClearOfLift(position, size * 4f), size, rng);
        }

        private static void FloatingRuin(Transform parent, string kind, Vector3 position, float size, System.Random rng)
        {
            var piece = Ruin(kind, parent, position, Range(rng, 0f, 360f), size, false,
                new Vector2(Range(rng, -35f, 35f), Range(rng, -35f, 35f)), false);
            if (piece != null)
                AddFloating(piece, Range(rng, 0.6f, 1.4f), Range(rng, 0.08f, 0.22f),
                    new Vector3(Range(rng, -2f, 2f), Range(rng, -5f, 5f), Range(rng, -2f, 2f)));
        }
    }
}
