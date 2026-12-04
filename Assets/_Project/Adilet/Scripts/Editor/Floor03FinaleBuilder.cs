using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Tools → Adilet → Build Floor 03 Finale (Angel + Ending) — собирает префаб финала
    /// Assets/_Project/Adilet/Resources/Adilet/Floor03Finale.prefab. Сцену этажа 3 Исатая не открывает и не меняет:
    /// префаб сам появляется в ней при загрузке (Floor03Finale), а заглушку логова Исатая прячет на время игры.
    /// Всё в мировых координатах этажа 3 (пол яруса — y 175, северные врата — z ≈ 26):
    ///   • круглая арена Серафима за северными вратами (центр (0, 175, 37.5), радиус 10; вход с юга, барьер на время боя);
    ///   • Серафим (AngelBoss, 550 ОЗ, арена поменьше: «Линия» из 7 мечей, Великий крест — рукава по 10,5 м);
    ///   • круг-лифт (опустится с неба после победы) и вершина над ярусом (y 262): дорожка с колоннами, огромная дверь
    ///     с золотым крестом, свет за дверью и свет на полу;
    ///   • тело Башни ниже яруса и венец над ним — только для финального общего плана;
    ///   • финальный экран (EndingScreen).
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string FinaleResourcesFolder = Root + "/Resources/Adilet";
        private const string FinalePrefabPath = FinaleResourcesFolder + "/Floor03Finale.prefab";

        private const float F3Y = 175f;                                  // пол этажа 3 (Isatay.Floor03Link.FloorY)
        private static readonly Vector3 F3Arena = new(0f, F3Y, 37.5f);   // за северными вратами, вместо заглушки логова
        private const float F3ArenaRadius = 10f;
        private const float F3SummitY = 262f;
        private static readonly Vector3 F3Summit = new(0f, F3SummitY, 53f);
        private const float F3SummitRadius = 12f;
        private const float F3DoorZ = 61f;

        [MenuItem("Tools/Adilet/Build Floor 03 Finale (Angel + Ending)", false, 3)]
        private static void BuildFloor03Finale()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            EnsureAllFolders();
            EnsureFolder(Root + "/Resources");
            EnsureFolder(FinaleResourcesFolder);

            var m = CreateMaterials();
            var w = CreateWhiteMaterials();
            var fx = CreateFxMaterials();
            var gold = PS1("M_PB_Gold", new Color(0.95f, 0.74f, 0.25f), null, 0.25f, 0f, new Color(1.5f, 1.0f, 0.2f));
            var body = PS1("M_PB_AngelBody", new Color(0.1f, 0.1f, 0.14f), null, 0.25f, 0f, new Color(0.04f, 0.03f, 0.01f));
            bool kit = LoadRuinsKit(w);

            // Собираем во временной сцене, чтобы не трогать открытую
            var previous = SceneManager.GetActiveScene();
            var temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            try
            {
                var root = new GameObject("Floor03Finale");
                var finale = root.AddComponent<Floor03Finale>();
                var ending = root.AddComponent<EndingScreen>();

                var angel = BuildFinaleArena(root.transform, w, m, fx, gold, body, kit);
                var car = BuildFinaleLift(root.transform, w, gold, out var carFloor);
                BuildFinaleSummit(root.transform, w, gold, kit, out var refs);
                var shell = BuildTowerShell(root.transform, w, gold);

                SetObject(finale, "boss", angel);
                SetObject(finale, "liftCar", car);
                SetObject(finale, "liftFloor", carFloor);
                SetVector3(finale, "liftBottom", F3Arena + Vector3.up * 0.04f);
                SetVector3(finale, "liftTop", new Vector3(F3Arena.x, F3SummitY, F3Arena.z));
                SetObject(finale, "walkPoint", refs.Walk);
                SetObject(finale, "standPoint", refs.Stand);
                SetObject(finale, "leftHinge", refs.LeftHinge);
                SetObject(finale, "rightHinge", refs.RightHinge);
                SetObject(finale, "doorLight", refs.DoorLight);
                SetObject(finale, "lightSpill", refs.Spill);
                SetObject(finale, "doorCenter", refs.DoorCenter);
                SetObject(finale, "glowMaterial", fx.Glow);
                SetObject(finale, "towerShell", shell);
                SetObject(finale, "ending", ending);

                PrefabUtility.SaveAsPrefabAsset(root, FinalePrefabPath, out bool saved);
                Debug.Log(saved
                    ? "[Adilet] Финал этажа 3 собран: " + FinalePrefabPath + ". Он сам появится в Isatay_Floor03 — открой этаж 3 и жми Play."
                    : "[Adilet] Не удалось сохранить " + FinalePrefabPath);
            }
            finally
            {
                if (previous.IsValid())
                    SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(temp, true);
            }
        }

        private static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private struct SummitRefs
        {
            public Transform Walk, Stand, LeftHinge, RightHinge, Spill, DoorCenter;
            public GameObject DoorLight;
        }

        // =====================================================================
        // Арена Серафима
        // =====================================================================

        private static AngelBoss BuildFinaleArena(Transform parent, WhiteMaterials w, Materials m, FxMaterials fx, Material gold, Material body, bool kit)
        {
            var root = new GameObject("SeraphArena").transform;
            root.SetParent(parent, false);
            float r = F3ArenaRadius;
            Vector3 c = F3Arena;

            var floor = CreateBlock(PrimitiveType.Cylinder, "Floor", root, c + Vector3.down * 0.5f, new Vector3(r * 2f, 0.5f, r * 2f), w.Floor, false);
            floor.AddComponent<MeshCollider>().sharedMesh = floor.GetComponent<MeshFilter>().sharedMesh;
            CreateBlock(PrimitiveType.Cylinder, "Ledge", root, c + Vector3.down * 1.05f, new Vector3(r * 2f + 1.6f, 0.6f, r * 2f + 1.6f), w.FloorDark, false);
            CreateBlock(PrimitiveType.Cylinder, "Base_0", root, c + Vector3.down * 3.5f, new Vector3(r * 1.7f, 2f, r * 1.7f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cylinder, "Base_1", root, c + Vector3.down * 8f, new Vector3(r * 1.1f, 2.5f, r * 1.1f), w.Chunk, false);
            CreateBlock(PrimitiveType.Cylinder, "Base_2", root, c + Vector3.down * 13f, new Vector3(r * 0.5f, 2.5f, r * 0.5f), w.Chunk, false);
            // Переход от ворот Исатая (их перемычка — z 25.6…27) на арену; на сантиметр ниже — без мерцания
            CreateBlock(PrimitiveType.Cube, "Entry", root, new Vector3(0f, F3Y - 0.51f, 27.6f), new Vector3(6f, 1f, 2.4f), w.Floor, true);

            // Светящийся круг, лучи и крест под Серафимом
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                var dash = CreateBlock(PrimitiveType.Cube, "Ring_" + i, root, c + Dir(a) * 7f + Vector3.up * 0.04f,
                    new Vector3(0.12f, 0.08f, 1.2f), w.Glow, false);
                dash.transform.rotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg + 90f, 0f);
            }
            CreateBlock(PrimitiveType.Cube, "Cross_A", root, c + Vector3.up * 0.04f, new Vector3(0.18f, 0.08f, 7f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Cross_B", root, c + Vector3.up * 0.04f, new Vector3(7f, 0.08f, 0.18f), w.Glow, false);

            // По краю — обломанные колонны с огоньками (вход с юга свободен)
            foreach (float deg in new[] { 40f, 90f, 140f, 220f, 270f, 320f, 0f })
            {
                Vector3 p = c + Dir(deg * Mathf.Deg2Rad) * (r - 0.9f);
                bool whole = deg == 0f;
                if (kit)
                    Ruin(whole ? "Column" : "ColumnBroken", root, p, deg + 90f, whole ? 0.7f : 0.7f);
                else
                    CreateBlock(PrimitiveType.Cube, "Pillar", root, p + Vector3.up * 1.4f, new Vector3(1f, 2.8f, 1f), w.Pillar, true);
                var lamp = CreateBlock(PrimitiveType.Cube, "Lamp", root, p + Vector3.up * (whole ? 4.3f : 2.4f), Vector3.one * 0.32f, w.Lantern, false);
                lamp.transform.rotation = Quaternion.Euler(45f, 0f, 45f);
            }

            // Невидимый бортик (кроме входа с юга)
            const int segments = 40;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 180f)) < 19f)
                    continue;
                var segment = new GameObject("Wall_" + i);
                segment.transform.SetParent(root, false);
                segment.transform.position = c + Dir(a) * (r + 0.3f) + Vector3.up * 2f;
                segment.transform.rotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                segment.AddComponent<BoxCollider>().size = new Vector3(2f, 4f, 0.6f);
            }

            // Барьер света на входе: закрывается, когда начался бой
            var barrier = new GameObject("EntryBarrier");
            barrier.transform.SetParent(root, false);
            barrier.transform.position = new Vector3(0f, F3Y, 27.4f);
            var barrierCollider = barrier.AddComponent<BoxCollider>();
            barrierCollider.center = new Vector3(0f, 2.5f, 0f);
            barrierCollider.size = new Vector3(7.5f, 5f, 0.6f);
            for (int i = 0; i < 6; i++)
                CreateBlock(PrimitiveType.Cube, "Bar_" + i, barrier.transform, new Vector3((i - 2.5f) * 1.25f, 1.7f + (i % 2) * 0.3f, 0f),
                    new Vector3(0.1f, 3.4f, 0.1f), gold, false);
            CreateBlock(PrimitiveType.Cube, "Band", barrier.transform, new Vector3(0f, 0.6f, 0f), new Vector3(7f, 0.1f, 0.1f), gold, false);
            barrier.SetActive(false);

            var spawn = CreateMarker("PlayerRespawn", root, new Vector3(0f, F3Y, 30f), Quaternion.identity);

            // Серафим
            var angelGo = new GameObject("Seraph");
            angelGo.transform.SetParent(root, false);
            angelGo.transform.position = c;
            var health = angelGo.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", 550f);
            var capsule = angelGo.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 3.4f, 0f);
            capsule.height = 6.8f;
            capsule.radius = 1.9f;
            var angel = angelGo.AddComponent<AngelBoss>();
            SetObject(angel, "playerSpawn", spawn);
            SetFloat(angel, "arenaRadius", r - 1.7f);
            SetFloat(angel, "startDistance", 8.5f);
            SetFloat(angel, "startDelay", 0.8f);
            SetObject(angel, "entryBarrier", barrier);
            SetString(angel, "subtitle", "Страж вершины");
            SetString(angel, "startHint", "Уклоняйся от крестов: бег или рывок (Space)");
            SetString(angel, "victoryTitle", "СЕРАФИМ ПОВЕРЖЕН");
            SetString(angel, "victorySubtitle", "Путь наверх открыт");
            SetBool(angel, "debugKeys", false);
            SetInt(angel, "lineCount", 7);
            SetFloat(angel, "lineSpacing", 2.6f);
            SetFloat(angel, "grandArmLength", 10.5f);
            SetObject(angel, "bodyMaterial", body);
            SetObject(angel, "goldMaterial", gold);
            SetObject(angel, "glowMaterial", fx.Glow);
            SetObject(angel, "telegraphOuter", m.TelegraphOuter);
            SetObject(angel, "telegraphFill", m.TelegraphFill);
            CreateBlobShadow(angelGo.transform, 4.5f, m.BlobShadow);
            return angel;
        }

        // =====================================================================
        // Круг-лифт
        // =====================================================================

        /// <summary>Круг-лифт: опора — верх диска; тёмный диск, золотой обод, руны, четыре огонька.</summary>
        private static Transform BuildFinaleLift(Transform parent, WhiteMaterials w, Material gold, out Collider floorCollider)
        {
            var car = new GameObject("SkyLift").transform;
            car.SetParent(parent, false);
            car.position = new Vector3(F3Arena.x, F3SummitY, F3Arena.z);
            const float radius = 3.3f;

            CreateBlock(PrimitiveType.Cylinder, "Disc", car, new Vector3(0f, -0.13f, 0f), new Vector3(radius * 2f, 0.12f, radius * 2f), w.FloorDark, false);
            CreateBlock(PrimitiveType.Cylinder, "Inlay", car, new Vector3(0f, 0.005f, 0f), new Vector3(radius * 1.4f, 0.005f, radius * 1.4f), w.Floor, false);
            CreateBlock(PrimitiveType.Cylinder, "Under", car, new Vector3(0f, -0.6f, 0f), new Vector3(radius * 1.2f, 0.35f, radius * 1.2f), w.Pillar, false);
            for (int i = 0; i < 16; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 16f;
                var segment = CreateBlock(PrimitiveType.Cube, "Rim_" + i, car, Dir(a) * (radius - 0.2f) + Vector3.up * 0.04f,
                    new Vector3(0.75f, 0.06f, 0.12f), gold, false);
                segment.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                var rune = CreateBlock(PrimitiveType.Cube, "Rune_" + i, car, Dir(a) * 1.6f + Vector3.up * 0.03f, new Vector3(0.1f, 0.05f, 0.7f), w.Glow, false);
                rune.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 0.5f;
                var lamp = CreateBlock(PrimitiveType.Cube, "Lamp_" + i, car, Dir(a) * (radius - 0.6f) + Vector3.up * 0.45f, Vector3.one * 0.3f, w.Lantern, false);
                lamp.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            }

            // Пол лифта — стоять на нём у вершины (включается, когда круг опустился)
            var collider = car.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -0.15f, 0f);
            collider.size = new Vector3(radius * 2f, 0.3f, radius * 2f);
            floorCollider = collider;
            return car;
        }

        // =====================================================================
        // Вершина и дверь
        // =====================================================================

        private static void BuildFinaleSummit(Transform parent, WhiteMaterials w, Material gold, bool kit, out SummitRefs refs)
        {
            refs = new SummitRefs();
            var root = new GameObject("Summit").transform;
            root.SetParent(parent, false);
            float r = F3SummitRadius;
            Vector3 c = F3Summit;

            var floor = CreateBlock(PrimitiveType.Cylinder, "Floor", root, c + Vector3.down * 0.5f, new Vector3(r * 2f, 0.5f, r * 2f), w.Floor, false);
            floor.AddComponent<MeshCollider>().sharedMesh = floor.GetComponent<MeshFilter>().sharedMesh;
            CreateBlock(PrimitiveType.Cylinder, "Ledge", root, c + Vector3.down * 1.05f, new Vector3(r * 2f + 1.8f, 0.6f, r * 2f + 1.8f), w.FloorDark, false);
            CreateBlock(PrimitiveType.Cylinder, "Under_0", root, c + Vector3.down * 3.5f, new Vector3(r * 1.7f, 2f, r * 1.7f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cylinder, "Under_1", root, c + Vector3.down * 8f, new Vector3(r * 1.1f, 2.5f, r * 1.1f), w.Chunk, false);
            CreateBlock(PrimitiveType.Cylinder, "Under_2", root, c + Vector3.down * 13.5f, new Vector3(r * 0.5f, 3f, r * 0.5f), w.Chunk, false);
            // Мостик от круга-лифта (он встаёт у южного края) на вершину
            CreateBlock(PrimitiveType.Cube, "Dock", root, new Vector3(0f, F3SummitY - 0.2f, 40.7f), new Vector3(6.6f, 0.4f, 1.8f), w.Floor, true);

            // Дорожка к двери: светлая полоса и колонны с огоньками
            CreateBlock(PrimitiveType.Cube, "PathGlow", root, new Vector3(0f, F3SummitY + 0.04f, 50f), new Vector3(0.14f, 0.08f, 17f), w.Glow, false);
            foreach (float z in new[] { 45.5f, 50.5f, 55.5f })
            foreach (float x in new[] { -4.6f, 4.6f })
            {
                var p = new Vector3(x, F3SummitY, z);
                if (kit)
                    Ruin("Column", root, p, z * 7f, 0.7f);
                else
                    CreateBlock(PrimitiveType.Cube, "Pillar", root, p + Vector3.up * 2f, new Vector3(1f, 4f, 1f), w.Pillar, true);
                var lamp = CreateBlock(PrimitiveType.Cube, "Lamp", root, p + Vector3.up * 4.3f, Vector3.one * 0.35f, w.Lantern, false);
                lamp.transform.rotation = Quaternion.Euler(45f, 0f, 45f);
            }
            for (int i = 0; i < 28; i++)
            {
                float a = i * Mathf.PI * 2f / 28f;
                var dash = CreateBlock(PrimitiveType.Cube, "Ring_" + i, root, c + Dir(a) * 9.6f + Vector3.up * 0.04f,
                    new Vector3(0.12f, 0.08f, 1.4f), w.Glow, false);
                dash.transform.rotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg + 90f, 0f);
            }

            // Огромная дверь: пилоны, перемычка, золотой крест сверху
            var door = new GameObject("GreatDoor").transform;
            door.SetParent(root, false);
            door.position = new Vector3(0f, F3SummitY, F3DoorZ);
            CreateBlock(PrimitiveType.Cube, "Pylon_W", door, new Vector3(-8f, 12f, 0.5f), new Vector3(4f, 24f, 4f), w.Pillar, true);
            CreateBlock(PrimitiveType.Cube, "Pylon_E", door, new Vector3(8f, 12f, 0.5f), new Vector3(4f, 24f, 4f), w.Pillar, true);
            CreateBlock(PrimitiveType.Cube, "Lintel", door, new Vector3(0f, 26f, 0.5f), new Vector3(20f, 4f, 4f), w.Pillar, true);
            CreateBlock(PrimitiveType.Cube, "Frame_W", door, new Vector3(-6.05f, 10f, -1.55f), new Vector3(0.25f, 20f, 0.25f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Frame_E", door, new Vector3(6.05f, 10f, -1.55f), new Vector3(0.25f, 20f, 0.25f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Frame_T", door, new Vector3(0f, 20.1f, -1.55f), new Vector3(12.3f, 0.25f, 0.25f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "CrossV", door, new Vector3(0f, 33f, 0.5f), new Vector3(1.2f, 10f, 1.2f), gold, false);
            CreateBlock(PrimitiveType.Cube, "CrossH", door, new Vector3(0f, 34.5f, 0.5f), new Vector3(6f, 1.2f, 1.2f), gold, false);

            var leftHinge = new GameObject("LeftHinge").transform;
            leftHinge.SetParent(door, false);
            leftHinge.localPosition = new Vector3(-6f, 0f, 0f);
            GreatDoorLeaf(leftHinge, 3f, 1f, w, gold);
            var rightHinge = new GameObject("RightHinge").transform;
            rightHinge.SetParent(door, false);
            rightHinge.localPosition = new Vector3(6f, 0f, 0f);
            GreatDoorLeaf(rightHinge, -3f, -1f, w, gold);

            // Свет за дверью и свет на полу
            var doorLight = CreateBlock(PrimitiveType.Cube, "DoorLight", door, new Vector3(0f, 10f, 1.2f), new Vector3(12f, 20f, 0.2f), w.DoorLight, false);
            var spill = new GameObject("LightSpill").transform;
            spill.SetParent(root, false);
            spill.position = new Vector3(0f, F3SummitY + 0.03f, F3DoorZ - 0.6f);
            spill.localScale = new Vector3(12f, 0.06f, 13f);
            CreateBlock(PrimitiveType.Cube, "Light", spill, new Vector3(0f, 0f, -0.5f), Vector3.one, w.DoorLight, false);

            // Невидимый бортик (кроме мостика от лифта)
            const int segments = 44;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 180f)) < 17f)
                    continue;
                var segment = new GameObject("Wall_" + i);
                segment.transform.SetParent(root, false);
                segment.transform.position = c + Dir(a) * (r + 0.3f) + Vector3.up * 2f;
                segment.transform.rotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                segment.AddComponent<BoxCollider>().size = new Vector3(2.2f, 4f, 0.6f);
            }

            refs.Walk = CreateMarker("WalkPoint", root, new Vector3(0f, F3SummitY, 54.5f), Quaternion.identity);
            refs.Stand = CreateMarker("StandPoint", root, new Vector3(0f, F3SummitY, F3DoorZ - 0.9f), Quaternion.identity);
            refs.DoorCenter = CreateMarker("DoorCenter", root, new Vector3(0f, F3SummitY + 10f, F3DoorZ), Quaternion.identity);
            refs.LeftHinge = leftHinge;
            refs.RightHinge = rightHinge;
            refs.DoorLight = doorLight;
            refs.Spill = spill;
        }

        /// <summary>Створка 6 × 20: тёмная плита, светящийся шов, полосы, золотой ромб.</summary>
        private static void GreatDoorLeaf(Transform hinge, float offsetX, float seamSide, WhiteMaterials w, Material gold)
        {
            var leaf = new GameObject("Leaf").transform;
            leaf.SetParent(hinge, false);
            leaf.localPosition = new Vector3(offsetX, 0f, 0f);
            CreateBlock(PrimitiveType.Cube, "Slab", leaf, new Vector3(0f, 10f, 0f), new Vector3(6f, 20f, 1.2f), w.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Seam", leaf, new Vector3(2.85f * seamSide, 10f, -0.65f), new Vector3(0.2f, 19f, 0.1f), w.Glow, false);
            for (int i = 1; i <= 3; i++)
                CreateBlock(PrimitiveType.Cube, "Band_" + i, leaf, new Vector3(0f, i * 5f, -0.65f), new Vector3(5.2f, 0.18f, 0.1f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Emblem", leaf, new Vector3(1.6f * seamSide, 10f, -0.68f), new Vector3(1.3f, 1.3f, 0.12f), gold, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        // =====================================================================
        // Башня издалека (только для финального плана)
        // =====================================================================

        /// <summary>
        /// Тело Башни ниже яруса этажа 3 (стена Исатая — апофема 48, y 161…217) и венец над ним.
        /// Выключено: включается в финальном плане (во время игры могло бы задеть этаж 2 при подъёме).
        /// </summary>
        private static GameObject BuildTowerShell(Transform parent, WhiteMaterials w, Material gold)
        {
            var shell = new GameObject("TowerShell");
            shell.transform.SetParent(parent, false);
            var root = shell.transform;
            const float apothem = 52.5f, bottom = -240f, top = F3Y - 14f;
            float width = 2f * (apothem + 1.5f) * Mathf.Tan(22.5f * Mathf.Deg2Rad) + 0.5f;

            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                Vector3 dir = Dir(a * Mathf.Deg2Rad);
                var panel = CreateBlock(PrimitiveType.Cube, "Body_" + i, root, dir * apothem + Vector3.up * ((top + bottom) * 0.5f),
                    new Vector3(width, top - bottom, 3f), w.Wall, false);
                panel.transform.rotation = Quaternion.Euler(0f, a, 0f);
                // Светящиеся щели-окна
                foreach (float y in new[] { 120f, 40f, -60f })
                {
                    var slit = CreateBlock(PrimitiveType.Cube, "Slit", root, dir * (apothem + 1.6f) + Vector3.up * y,
                        new Vector3(1.2f, 26f, 0.2f), w.Glow, false);
                    slit.transform.rotation = Quaternion.Euler(0f, a, 0f);
                }
            }
            // Карнизы-кольца
            foreach (float y in new[] { top, 80f, -20f, -130f })
            {
                float bandApothem = apothem + 2.5f;
                float bandWidth = 2f * (bandApothem + 2f) * Mathf.Tan(22.5f * Mathf.Deg2Rad) + 0.5f;
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f;
                    var band = CreateBlock(PrimitiveType.Cube, "Band", root, Dir(a * Mathf.Deg2Rad) * bandApothem + Vector3.up * (y - 1.5f),
                        new Vector3(bandWidth, 3f, 4f), w.Pillar, false);
                    band.transform.rotation = Quaternion.Euler(0f, a, 0f);
                }
            }
            // Венец над ярусом: кольцо и шпили с золотыми огнями по углам
            const float crownY = F3Y + 42f;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                var band = CreateBlock(PrimitiveType.Cube, "Crown", root, Dir(a * Mathf.Deg2Rad) * apothem + Vector3.up * (crownY + 1f),
                    new Vector3(width, 2.5f, 3.2f), w.Pillar, false);
                band.transform.rotation = Quaternion.Euler(0f, a, 0f);
                Vector3 corner = Dir((a + 22.5f) * Mathf.Deg2Rad) * (apothem / Mathf.Cos(22.5f * Mathf.Deg2Rad));
                CreateBlock(PrimitiveType.Cube, "Spire", root, corner + Vector3.up * (crownY + 11f), new Vector3(3f, 22f, 3f), w.Pillar, false)
                    .transform.rotation = Quaternion.Euler(0f, a + 22.5f, 0f);
                CreateBlock(PrimitiveType.Cube, "SpireLight", root, corner + Vector3.up * (crownY + 23f), Vector3.one * 1.6f, gold, false)
                    .transform.rotation = Quaternion.Euler(45f, 0f, 45f);
            }
            shell.SetActive(false);
            return shell;
        }
    }
}
