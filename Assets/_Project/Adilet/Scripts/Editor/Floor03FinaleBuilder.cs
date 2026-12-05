using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Tools → Adilet → Build Floor 03 Finale (Angel + Ending) — собирает префаб финала
    /// Assets/_Project/Adilet/Resources/Adilet/Floor03Finale.prefab. Сцену этажа 3 Исатая не открывает и не меняет:
    /// префаб сам появляется в ней при загрузке (Floor03Finale) и на время игры прячет его заглушку логова и северную панель стены.
    /// Всё в мировых координатах этажа 3 (пол яруса — y 175; стена — апофема 48, y 161…217; северные врата — z ≈ 26):
    ///   • мост от врат через проём в северной стене (наша панель с проёмом вместо его) наружу;
    ///   • круглая парящая арена Серафима под открытым небом, как в прото-сцене (центр (0, 175, 95), радиус 22), Серафим (AngelBoss);
    ///   • круг-лифт (опустится с неба после победы и полетит вверх к Башне);
    ///   • верхняя часть Башни над ярусом (y 205…345, апофема 36) с венцом и шпилем, на северной стороне — балкон (y 262)
    ///     и огромная дверь внутрь (створки открываются внутрь, за ними коридор и свет); появляется после победы;
    ///   • тело Башни ниже яруса и шпили над ярусом — только для финального общего плана; финальный экран (EndingScreen).
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string FinaleResourcesFolder = Root + "/Resources/Adilet";
        private const string FinalePrefabPath = FinaleResourcesFolder + "/Floor03Finale.prefab";

        private const float F3Y = 175f;                                  // пол этажа 3 (Isatay.Floor03Link.FloorY)
        private const float F3WallApothem = 48f;                         // стена яруса Исатая (Tier3)
        private const float F3WallBottom = F3Y - 14f, F3WallTop = F3Y + 42f;
        private const float F3DoorwayHalf = 5f, F3DoorwayHeight = 12f;   // проём в северной стене
        private static readonly Vector3 F3Arena = new(0f, F3Y, 95f);     // арена под открытым небом, к северу от Башни
        private const float F3ArenaRadius = 22f;
        private const float F3KeepApothem = 34.5f;                       // верхняя часть Башни (середина стены)
        private const float F3KeepBottom = 205f, F3KeepTop = 345f;
        private const float F3BalconyY = 262f;
        private static readonly Vector3 F3LiftTop = new(0f, F3BalconyY, 55.5f);
        private const float F3LiftRadius = 3.3f;                         // круг лифта — как у Исатая на этажах 2 и 3
        private const float F3LiftApproach = 0.9f;                       // к этой доле подъёма круг над причалом, дальше — вертикально (Floor03Finale.approachAt)
        private const float F3DockInner = F3LiftRadius + 0.08f, F3DockOuter = 6.6f;

        /// <summary>Путь круга-лифта от арены к причалу, в конце — вертикально вверх (как Floor03Finale.RidePath).</summary>
        private static Vector3 LiftPath(float t)
        {
            float across = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / F3LiftApproach));
            Vector3 flat = Vector3.Lerp(F3Arena, F3LiftTop, across);
            flat.y = Mathf.Lerp(F3Arena.y, F3LiftTop.y, t);
            return flat;
        }

        private static float DistanceToLiftPath(Vector3 p)
        {
            float best = float.MaxValue;
            Vector3 previous = LiftPath(0f);
            for (int i = 1; i <= 24; i++)
            {
                Vector3 next = LiftPath(i / 24f);
                best = Mathf.Min(best, DistanceToSegment(p, previous, next));
                previous = next;
            }
            return best;
        }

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
            var rng = new System.Random(303303);

            // Собираем во временной сцене, чтобы не трогать открытую
            var previous = SceneManager.GetActiveScene();
            var temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            try
            {
                var root = new GameObject("Floor03Finale");
                var finale = root.AddComponent<Floor03Finale>();
                var ending = root.AddComponent<EndingScreen>();

                var wallPieces = BuildNorthPassage(root.transform, w, gold, kit);
                var angel = BuildOutdoorArena(root.transform, w, m, fx, gold, body, kit, rng);
                var car = BuildFinaleLift(root.transform, w, gold, out var carFloor);
                BuildFloorSky(root.transform, w, gold, kit, rng);
                var upper = BuildUpperKeep(root.transform, w, gold, out var refs);
                var shell = BuildTowerShell(root.transform, w, gold, kit, rng);

                SetObject(finale, "boss", angel);
                SetObjectArray(finale, "matchWallMaterial", System.Array.ConvertAll(wallPieces, r => (Object)r));
                SetObject(finale, "liftCar", car);
                SetObject(finale, "liftFloor", carFloor);
                SetVector3(finale, "liftBottom", F3Arena + Vector3.up * 0.04f);
                SetVector3(finale, "liftTop", F3LiftTop);
                SetVector3(finale, "descendFrom", F3Arena + Vector3.up * 130f);
                SetObject(finale, "walkPoint", refs.Walk);
                SetObject(finale, "standPoint", refs.Stand);
                SetObject(finale, "enterPoint", refs.Enter);
                SetObject(finale, "leftHinge", refs.LeftHinge);
                SetObject(finale, "rightHinge", refs.RightHinge);
                SetFloat(finale, "leftOpenAngle", 100f);
                SetFloat(finale, "rightOpenAngle", -100f);
                SetObject(finale, "doorLight", refs.DoorLight);
                SetObject(finale, "lightSpill", refs.Spill);
                SetObject(finale, "doorCenter", refs.DoorCenter);
                SetObject(finale, "crownTop", refs.CrownTop);
                SetObject(finale, "upperTower", upper);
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

        private struct KeepRefs
        {
            public Transform Walk, Stand, Enter, LeftHinge, RightHinge, Spill, DoorCenter, CrownTop;
            public GameObject DoorLight;
        }

        /// <summary>Невидимая стенка-перила (BoxCollider) от a до b, высота 3 м.</summary>
        private static void Rail(Transform parent, Vector3 a, Vector3 b)
        {
            var go = new GameObject("Rail");
            go.transform.SetParent(parent, false);
            go.transform.position = (a + b) * 0.5f + Vector3.up * 1.5f;
            go.transform.rotation = Quaternion.LookRotation((b - a).normalized);
            go.AddComponent<BoxCollider>().size = new Vector3(0.4f, 3f, (b - a).magnitude);
        }

        // =====================================================================
        // Мост и проём в северной стене
        // =====================================================================

        /// <summary>
        /// Мост от северных врат Исатая (z ≈ 26) через проём в стене наружу к арене; наша северная панель с проёмом
        /// (Исатаева панель Wall_0 на время игры прячется, материал наши куски берут у неё). Возвращает куски панели.
        /// </summary>
        private static Renderer[] BuildNorthPassage(Transform parent, WhiteMaterials w, Material gold, bool kit)
        {
            var root = new GameObject("NorthPassage").transform;
            root.SetParent(parent, false);
            float arenaEdge = F3Arena.z - F3ArenaRadius;
            const float bridgeStart = 26.5f, width = 8f;
            float bridgeEnd = arenaEdge + 1f;

            // Мост (на сантиметр ниже пола Исатая — без мерцания на стыке)
            CreateBlock(PrimitiveType.Cube, "Bridge", root, new Vector3(0f, F3Y - 0.51f, (bridgeStart + bridgeEnd) * 0.5f),
                new Vector3(width, 1f, bridgeEnd - bridgeStart), w.Floor, true);
            CreateBlock(PrimitiveType.Cube, "BridgeUnder", root, new Vector3(0f, F3Y - 1.6f, (bridgeStart + bridgeEnd) * 0.5f),
                new Vector3(width - 2f, 1.2f, bridgeEnd - bridgeStart), w.FloorDark, false);
            foreach (float x in new[] { -width * 0.5f + 0.25f, width * 0.5f - 0.25f })
                CreateBlock(PrimitiveType.Cube, "Edge", root, new Vector3(x, F3Y + 0.05f, (bridgeStart + bridgeEnd) * 0.5f),
                    new Vector3(0.12f, 0.1f, bridgeEnd - bridgeStart - 1f), w.Glow, false);

            // Колонны с огоньками внутри яруса и снаружи
            foreach (float z in new[] { 31f, 37f, 43f, 57f, 63f, 69f })
            foreach (float x in new[] { -3.2f, 3.2f })
            {
                var p = new Vector3(x, F3Y, z);
                if (kit)
                    Ruin(z % 12f < 6f ? "ColumnBroken" : "Column", root, p, z * 11f, 0.55f);
                else
                    CreateBlock(PrimitiveType.Cube, "Pillar", root, p + Vector3.up * 1.4f, new Vector3(0.8f, 2.8f, 0.8f), w.Pillar, true);
                var lamp = CreateBlock(PrimitiveType.Cube, "Lamp", root, p + Vector3.up * 3.4f, Vector3.one * 0.3f, w.Lantern, false);
                lamp.transform.rotation = Quaternion.Euler(45f, 0f, 45f);
            }
            // Опоры моста снаружи
            foreach (float z in new[] { 58f, 66f })
                CreateBlock(PrimitiveType.Cube, "Support", root, new Vector3(0f, F3Y - 9f, z), new Vector3(3f, 16f, 3f), w.Pillar, false);

            // Порог в проёме — на всю ширину проёма
            float wallInner = F3WallApothem, wallOuter = F3WallApothem + 3f;
            CreateBlock(PrimitiveType.Cube, "Threshold", root, new Vector3(0f, F3Y - 0.51f, (wallInner + wallOuter) * 0.5f),
                new Vector3(F3DoorwayHalf * 2f, 1f, wallOuter - wallInner + 0.4f), w.Floor, true);

            // Перила (невидимые): вдоль моста и поперёк у стены, чтобы не уйти с моста мимо проёма
            foreach (float sign in new[] { -1f, 1f })
            {
                float x = sign * (width * 0.5f + 0.2f);
                Rail(root, new Vector3(x, F3Y, bridgeStart + 0.5f), new Vector3(x, F3Y, wallInner - 0.2f));
                Rail(root, new Vector3(sign * (width * 0.5f), F3Y, wallInner - 0.2f), new Vector3(sign * (F3DoorwayHalf + 0.6f), F3Y, wallInner - 0.2f));
                Rail(root, new Vector3(x, F3Y, wallOuter + 0.2f), new Vector3(x, F3Y, bridgeEnd - 0.5f));
                Rail(root, new Vector3(sign * (width * 0.5f), F3Y, wallOuter + 0.2f), new Vector3(sign * (F3DoorwayHalf + 0.6f), F3Y, wallOuter + 0.2f));
            }

            // Северная панель стены с проёмом: те же размеры, что у панели Исатая (апофема 48 + 1,5, толщина 3)
            float panelWidth = 2f * F3WallApothem * Mathf.Tan(22.5f * Mathf.Deg2Rad) + 0.5f;
            float panelZ = F3WallApothem + 1.5f;
            float half = panelWidth * 0.5f;
            float sideWidth = half - F3DoorwayHalf;
            float doorTop = F3Y + F3DoorwayHeight;
            var wall = new GameObject("NorthWallWithDoorway").transform;
            wall.SetParent(root, false);
            var pieces = new[]
            {
                CreateBlock(PrimitiveType.Cube, "Side_W", wall, new Vector3(-(F3DoorwayHalf + sideWidth * 0.5f), (F3WallBottom + F3WallTop) * 0.5f, panelZ),
                    new Vector3(sideWidth, F3WallTop - F3WallBottom, 3f), w.Wall, true),
                CreateBlock(PrimitiveType.Cube, "Side_E", wall, new Vector3(F3DoorwayHalf + sideWidth * 0.5f, (F3WallBottom + F3WallTop) * 0.5f, panelZ),
                    new Vector3(sideWidth, F3WallTop - F3WallBottom, 3f), w.Wall, true),
                CreateBlock(PrimitiveType.Cube, "Above", wall, new Vector3(0f, (doorTop + F3WallTop) * 0.5f, panelZ),
                    new Vector3(F3DoorwayHalf * 2f, F3WallTop - doorTop, 3f), w.Wall, true),
                CreateBlock(PrimitiveType.Cube, "Below", wall, new Vector3(0f, (F3WallBottom + F3Y - 1.1f) * 0.5f, panelZ),
                    new Vector3(F3DoorwayHalf * 2f, F3Y - 1.1f - F3WallBottom, 3f), w.Wall, true),
            };
            // Обрамление проёма снаружи: пилоны, перемычка, светящаяся рамка, золотой ромб
            float outer = wallOuter + 0.7f;
            CreateBlock(PrimitiveType.Cube, "Pylon_W", wall, new Vector3(-(F3DoorwayHalf + 1.3f), F3Y + 7.5f, outer), new Vector3(2.4f, 15f, 1.4f), w.Pillar, true);
            CreateBlock(PrimitiveType.Cube, "Pylon_E", wall, new Vector3(F3DoorwayHalf + 1.3f, F3Y + 7.5f, outer), new Vector3(2.4f, 15f, 1.4f), w.Pillar, true);
            CreateBlock(PrimitiveType.Cube, "Lintel", wall, new Vector3(0f, F3Y + 14f, outer), new Vector3(F3DoorwayHalf * 2f + 5f, 2.2f, 1.4f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cube, "Glow_W", wall, new Vector3(-F3DoorwayHalf + 0.09f, F3Y + 6f, wallOuter + 0.1f), new Vector3(0.16f, 12f, 0.16f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Glow_E", wall, new Vector3(F3DoorwayHalf - 0.09f, F3Y + 6f, wallOuter + 0.1f), new Vector3(0.16f, 12f, 0.16f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Glow_T", wall, new Vector3(0f, F3Y + F3DoorwayHeight - 0.09f, wallOuter + 0.1f), new Vector3(F3DoorwayHalf * 2f, 0.16f, 0.16f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Emblem", wall, new Vector3(0f, F3Y + 14f, outer + 0.75f), new Vector3(1.4f, 1.4f, 0.2f), gold, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var renderers = new Renderer[pieces.Length];
            for (int i = 0; i < pieces.Length; i++)
                renderers[i] = pieces[i].GetComponent<Renderer>();
            return renderers;
        }

        // =====================================================================
        // Арена под открытым небом
        // =====================================================================

        private static AngelBoss BuildOutdoorArena(Transform parent, WhiteMaterials w, Materials m, FxMaterials fx, Material gold, Material body,
            bool kit, System.Random rng)
        {
            var root = new GameObject("SeraphArena").transform;
            root.SetParent(parent, false);
            root.position = F3Arena;
            BuildRoundArena(root, F3ArenaRadius, w, rng, kit, 12f);
            BuildArenaLiftPad(root, w, gold);

            // Барьер света на входе: закрывается, когда начался бой
            float edge = F3Arena.z - F3ArenaRadius;
            var barrier = new GameObject("EntryBarrier");
            barrier.transform.SetParent(root, false);
            barrier.transform.position = new Vector3(0f, F3Y, edge + 0.6f);
            var barrierCollider = barrier.AddComponent<BoxCollider>();
            barrierCollider.center = new Vector3(0f, 2.5f, 0f);
            barrierCollider.size = new Vector3(10.4f, 5f, 0.6f);
            for (int i = 0; i < 8; i++)
                CreateBlock(PrimitiveType.Cube, "Bar_" + i, barrier.transform, new Vector3((i - 3.5f) * 1.3f, 1.7f + (i % 2) * 0.3f, 0f),
                    new Vector3(0.1f, 3.4f, 0.1f), gold, false);
            CreateBlock(PrimitiveType.Cube, "Band", barrier.transform, new Vector3(0f, 0.6f, 0f), new Vector3(9.8f, 0.1f, 0.1f), gold, false);
            barrier.SetActive(false);

            var spawn = CreateMarker("PlayerRespawn", root, new Vector3(0f, F3Y, edge + 3.5f), Quaternion.identity);

            // Серафим — как в прото-сцене
            var angelGo = new GameObject("Seraph");
            angelGo.transform.SetParent(root, false);
            angelGo.transform.position = F3Arena;
            var health = angelGo.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", 500f);
            var capsule = angelGo.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 3.4f, 0f);
            capsule.height = 6.8f;
            capsule.radius = 1.9f;
            var angel = angelGo.AddComponent<AngelBoss>();
            SetObject(angel, "playerSpawn", spawn);
            SetFloat(angel, "arenaRadius", F3ArenaRadius - 2f);
            SetFloat(angel, "startDistance", F3ArenaRadius - 3f);
            SetFloat(angel, "startDelay", 1f);
            SetObject(angel, "entryBarrier", barrier);
            SetString(angel, "subtitle", "Страж вершины");
            SetString(angel, "startHint", "Уклоняйся от крестов: бег или рывок (Space)");
            SetString(angel, "victoryTitle", "СЕРАФИМ ПОВЕРЖЕН");
            SetString(angel, "victorySubtitle", "Путь наверх открыт");
            SetBool(angel, "debugKeys", false);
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

        /// <summary>
        /// Круг-лифт как на этажах Исатая (тёмный диск, светлая вставка, кольцо рун, светящийся обод) — и проработанный:
        /// золотой обод, четыре фонаря-ромба на стойках, низ из двух ступеней со светящимся кольцом (виден в облёте камеры).
        /// Опора — верх диска.
        /// </summary>
        private static Transform BuildFinaleLift(Transform parent, WhiteMaterials w, Material gold, out Collider floorCollider)
        {
            var car = new GameObject("SkyLift").transform;
            car.SetParent(parent, false);
            car.position = F3LiftTop;
            const float radius = F3LiftRadius;

            // Верх
            CreateBlock(PrimitiveType.Cylinder, "Disc", car, new Vector3(0f, -0.13f, 0f), new Vector3(radius * 2f, 0.15f, radius * 2f), w.FloorDark, false);
            CreateBlock(PrimitiveType.Cylinder, "Inlay", car, new Vector3(0f, 0.025f, 0f), new Vector3(radius * 1.5f, 0.005f, radius * 1.5f), w.Floor, false);
            CreateBlock(PrimitiveType.Cylinder, "Center", car, new Vector3(0f, 0.032f, 0f), new Vector3(1.3f, 0.006f, 1.3f), w.FloorDark, false);
            CreateBlock(PrimitiveType.Cube, "CenterGem", car, new Vector3(0f, 0.045f, 0f), new Vector3(0.5f, 0.04f, 0.5f), gold, false)
                .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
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
                var rune = CreateBlock(PrimitiveType.Cube, "Rune_" + i, car, Dir(a) * 1.8f + Vector3.up * 0.03f, new Vector3(0.1f, 0.05f, 0.6f), w.Glow, false);
                rune.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                var tick = CreateBlock(PrimitiveType.Cube, "Tick_" + i, car, Dir(a + Mathf.PI / 8f) * 2.5f + Vector3.up * 0.03f, new Vector3(0.3f, 0.04f, 0.08f), w.Glow, false);
                tick.transform.localRotation = Quaternion.Euler(0f, (a + Mathf.PI / 8f) * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 0.5f;
                Vector3 p = Dir(a) * (radius - 0.45f);
                CreateBlock(PrimitiveType.Cube, "LampPost_" + i, car, p + Vector3.up * 0.3f, new Vector3(0.16f, 0.6f, 0.16f), w.Pillar, false);
                CreateBlock(PrimitiveType.Cube, "Lamp_" + i, car, p + Vector3.up * 0.75f, Vector3.one * 0.3f, w.Lantern, false)
                    .transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            }

            // Низ: две ступени и светящееся кольцо (неглубоко — на арене прячется в полу)
            CreateBlock(PrimitiveType.Cylinder, "Under_1", car, new Vector3(0f, -0.38f, 0f), new Vector3(radius * 1.75f, 0.14f, radius * 1.75f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cylinder, "Under_2", car, new Vector3(0f, -0.72f, 0f), new Vector3(radius * 1.15f, 0.2f, radius * 1.15f), w.FloorDark, false);
            for (int i = 0; i < 20; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 20f;
                var glow = CreateBlock(PrimitiveType.Cube, "UnderGlow_" + i, car, Dir(a) * (radius * 0.875f + 0.06f) + Vector3.down * 0.4f,
                    new Vector3(0.6f, 0.05f, 0.08f), w.Glow, false);
                glow.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }

            // Пол лифта — квадрат, вписанный в круг (углы не торчат за край)
            var collider = car.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -0.15f, 0f);
            collider.size = new Vector3(radius * 1.4f, 0.3f, radius * 1.4f);
            floorCollider = collider;
            return car;
        }

        /// <summary>Площадка лифта на арене: кольцо тёмных плит и светящийся пунктир вокруг места, куда опустится круг.</summary>
        private static void BuildArenaLiftPad(Transform parent, WhiteMaterials w, Material gold)
        {
            var pad = new GameObject("LiftPad").transform;
            pad.SetParent(parent, false);
            pad.position = F3Arena;
            const int segments = 24;
            for (int i = 0; i < segments; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / segments;
                const float inner = F3DockInner, outer = 5.2f;
                var plate = CreateBlock(PrimitiveType.Cube, "Plate_" + i, pad, Dir(a) * ((inner + outer) * 0.5f) + Vector3.up * 0.012f,
                    new Vector3(2f * Mathf.PI * outer / segments * 1.02f, 0.024f, outer - inner), w.FloorDark, false);
                plate.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                var glow = CreateBlock(PrimitiveType.Cube, "Glow_" + i, pad, Dir(a) * 4.9f + Vector3.up * 0.03f, new Vector3(0.85f, 0.03f, 0.1f), w.Glow, false);
                glow.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                CreateBlock(PrimitiveType.Cube, "Mark_" + i, pad, Dir(a) * 5.7f + Vector3.up * 0.02f, new Vector3(0.45f, 0.03f, 0.45f), gold, false)
                    .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            }
        }

        /// <summary>
        /// Причал лифта у балкона, как на этажах Исатая: кольцо плит вокруг круга (круг въезжает в него снизу),
        /// светящийся пунктир, тёмный бортик, парапет с фонарями по внешнему краю (кроме стороны балкона),
        /// кронштейны и две косые опоры к стене Башни.
        /// </summary>
        private static void BuildBalconyDock(Transform root, WhiteMaterials w, Material gold, float outerFace)
        {
            var dock = new GameObject("LiftDock").transform;
            dock.SetParent(root, false);
            dock.position = F3LiftTop;

            const int segments = 20;
            for (int i = 0; i < segments; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / segments;
                var seg = CreateBlock(PrimitiveType.Cube, "Dock_" + i, dock, Dir(a) * ((F3DockInner + F3DockOuter) * 0.5f) + Vector3.down * 0.75f,
                    new Vector3(2f * Mathf.PI * F3DockOuter / segments * 1.05f, 1.5f, F3DockOuter - F3DockInner), w.Floor, true);
                seg.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                var fascia = CreateBlock(PrimitiveType.Cube, "Fascia_" + i, dock, Dir(a) * (F3DockOuter + 0.15f) + Vector3.down * 0.95f,
                    new Vector3(2f * Mathf.PI * (F3DockOuter + 0.15f) / segments * 1.05f, 1.7f, 0.4f), w.FloorDark, false);
                fascia.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 24; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 24f;
                var glow = CreateBlock(PrimitiveType.Cube, "DockGlow_" + i, dock, Dir(a) * 6.3f + Vector3.up * 0.02f, new Vector3(0.9f, 0.04f, 0.1f), w.Glow, false);
                glow.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 12; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 12f;
                var inner = CreateBlock(PrimitiveType.Cube, "InnerEdge_" + i, dock, Dir(a) * (F3DockInner + 0.12f) + Vector3.up * 0.02f,
                    new Vector3(1.5f, 0.04f, 0.08f), gold, false);
                inner.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }

            // Парапет по внешнему краю — со всех сторон, кроме балкона (юг, ±55°)
            const int railSegments = 16;
            for (int i = 0; i < railSegments; i++)
            {
                float deg = Mathf.Lerp(-125f, 125f, (i + 0.5f) / railSegments);
                float a = deg * Mathf.Deg2Rad;
                float length = 2f * Mathf.PI * 6.45f * (250f / 360f) / railSegments * 1.06f;
                var rail = CreateBlock(PrimitiveType.Cube, "Parapet_" + i, dock, Dir(a) * 6.45f + Vector3.up * 0.55f,
                    new Vector3(length, 1.1f, 0.35f), w.Pillar, true);
                rail.transform.localRotation = Quaternion.Euler(0f, deg, 0f);
                var cap = CreateBlock(PrimitiveType.Cube, "ParapetGlow_" + i, dock, Dir(a) * 6.45f + Vector3.up * 1.12f,
                    new Vector3(length, 0.05f, 0.12f), w.Glow, false);
                cap.transform.localRotation = Quaternion.Euler(0f, deg, 0f);
            }
            foreach (float deg in new[] { -125f, -62f, 62f, 125f }) // на севере столба нет — там камера за спиной Велы
            {
                Vector3 p = Dir(deg * Mathf.Deg2Rad) * 6.45f;
                CreateBlock(PrimitiveType.Cube, "Post", dock, p + Vector3.up * 1.4f, new Vector3(0.7f, 2.8f, 0.7f), w.Pillar, true)
                    .transform.localRotation = Quaternion.Euler(0f, deg, 0f);
                CreateBlock(PrimitiveType.Cube, "Lamp", dock, p + Vector3.up * 3.15f, Vector3.one * 0.45f, w.Lantern, false)
                    .transform.localRotation = Quaternion.Euler(45f, deg, 45f);
            }

            // Снизу: кронштейны под кольцом и две косые опоры к стене Башни
            for (int i = 0; i < 10; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 10f;
                var corbel = CreateBlock(PrimitiveType.Cube, "Corbel_" + i, dock, Dir(a) * 5.4f + Vector3.down * 2.1f,
                    new Vector3(0.8f, 1.4f, 1.6f), w.Pillar, false);
                corbel.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            foreach (float x in new[] { -4.6f, 4.6f })
            {
                Vector3 top = F3LiftTop + new Vector3(x, -1.6f, 0f);
                Vector3 bottom = new(x * 0.8f, F3LiftTop.y - 16f, outerFace + 0.5f);
                var strut = CreateBlock(PrimitiveType.Cube, "Strut", root, (top + bottom) * 0.5f, new Vector3(0.9f, 0.9f, (top - bottom).magnitude), w.Pillar, false);
                strut.transform.rotation = Quaternion.LookRotation(top - bottom);
            }

            // Короткие парапеты по северному краю балкона — от причала до угловых столбов
            float balconyEnd = F3LiftTop.z - 3.4f;
            foreach (float sign in new[] { -1f, 1f })
            {
                CreateBlock(PrimitiveType.Cube, "BalconyNorth", root, new Vector3(sign * 7.1f, F3BalconyY + 0.55f, balconyEnd - 0.2f),
                    new Vector3(3.6f, 1.1f, 0.35f), w.Pillar, true);
                CreateBlock(PrimitiveType.Cube, "BalconyNorthGlow", root, new Vector3(sign * 7.1f, F3BalconyY + 1.12f, balconyEnd - 0.2f),
                    new Vector3(3.6f, 0.05f, 0.12f), w.Glow, false);
            }
        }

        // =====================================================================
        // Верхняя часть Башни: балкон и дверь
        // =====================================================================

        private static GameObject BuildUpperKeep(Transform parent, WhiteMaterials w, Material gold, out KeepRefs refs)
        {
            refs = new KeepRefs();
            var root = new GameObject("UpperTower").transform;
            root.SetParent(parent, false);

            float a0 = F3KeepApothem, outerFace = a0 + 1.5f, innerFace = a0 - 1.5f;
            float panelWidth = 2f * outerFace * Mathf.Tan(22.5f * Mathf.Deg2Rad) + 0.5f;
            float height = F3KeepTop - F3KeepBottom, middle = (F3KeepTop + F3KeepBottom) * 0.5f;
            const float doorHalf = 6f, doorHeight = 20f;
            float doorBottom = F3BalconyY, doorTop = F3BalconyY + doorHeight;

            // Семь сплошных стен и северная — с проёмом под дверь
            for (int i = 1; i < 8; i++)
            {
                float a = i * 45f;
                var panel = CreateBlock(PrimitiveType.Cube, "Wall_" + i, root, Dir(a * Mathf.Deg2Rad) * a0 + Vector3.up * middle,
                    new Vector3(panelWidth, height, 3f), w.Wall, false);
                panel.transform.rotation = Quaternion.Euler(0f, a, 0f);
            }
            float half = panelWidth * 0.5f, side = half - doorHalf;
            CreateBlock(PrimitiveType.Cube, "North_W", root, new Vector3(-(doorHalf + side * 0.5f), middle, a0), new Vector3(side, height, 3f), w.Wall, true);
            CreateBlock(PrimitiveType.Cube, "North_E", root, new Vector3(doorHalf + side * 0.5f, middle, a0), new Vector3(side, height, 3f), w.Wall, true);
            CreateBlock(PrimitiveType.Cube, "North_Above", root, new Vector3(0f, (doorTop + F3KeepTop) * 0.5f, a0),
                new Vector3(doorHalf * 2f, F3KeepTop - doorTop, 3f), w.Wall, false);
            CreateBlock(PrimitiveType.Cube, "North_Below", root, new Vector3(0f, (F3KeepBottom + doorBottom - 0.1f) * 0.5f, a0),
                new Vector3(doorHalf * 2f, doorBottom - 0.1f - F3KeepBottom, 3f), w.Wall, false);

            // Пилястры по углам, карнизы, крыша, венец со шпилями, центральный шпиль
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + 22.5f;
                Vector3 corner = Dir(a * Mathf.Deg2Rad) * (outerFace / Mathf.Cos(22.5f * Mathf.Deg2Rad));
                CreateBlock(PrimitiveType.Cube, "Pilaster_" + i, root, corner + Vector3.up * middle, new Vector3(3.6f, height, 3.6f), w.Pillar, false)
                    .transform.rotation = Quaternion.Euler(0f, a, 0f);
                CreateBlock(PrimitiveType.Cube, "Spire_" + i, root, corner + Vector3.up * (F3KeepTop + 14f), new Vector3(2.6f, 28f, 2.6f), w.Pillar, false)
                    .transform.rotation = Quaternion.Euler(0f, a, 0f);
                CreateBlock(PrimitiveType.Cube, "SpireLight_" + i, root, corner + Vector3.up * (F3KeepTop + 29f), Vector3.one * 1.6f, gold, false)
                    .transform.rotation = Quaternion.Euler(45f, 0f, 45f);
            }
            foreach (float y in new[] { 232f, 300f, F3KeepTop })
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f;
                    if (i == 0 && y > doorBottom - 1f && y < doorTop + 1f)
                        continue;
                    var band = CreateBlock(PrimitiveType.Cube, "Band", root, Dir(a * Mathf.Deg2Rad) * (outerFace + 0.8f) + Vector3.up * y,
                        new Vector3(panelWidth + 1.6f, 2.2f, 1.8f), w.Pillar, false);
                    band.transform.rotation = Quaternion.Euler(0f, a, 0f);
                }
            }
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                var roof = CreateBlock(PrimitiveType.Cube, "Roof_" + i, root, Dir(a * Mathf.Deg2Rad) * (outerFace * 0.5f) + Vector3.up * (F3KeepTop + 1f),
                    new Vector3(panelWidth, 2f, outerFace), w.FloorDark, false);
                roof.transform.rotation = Quaternion.Euler(0f, a, 0f);
            }
            CreateBlock(PrimitiveType.Cube, "CentralSpire", root, new Vector3(0f, F3KeepTop + 22f, 0f), new Vector3(5f, 42f, 5f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cube, "CentralLight", root, new Vector3(0f, F3KeepTop + 45f, 0f), Vector3.one * 3.4f, gold, false)
                .transform.rotation = Quaternion.Euler(45f, 0f, 45f);
            // Светящиеся щели-окна
            for (int i = 1; i < 8; i++)
            {
                float a = i * 45f;
                foreach (float y in new[] { 250f, 285f, 322f })
                {
                    var slit = CreateBlock(PrimitiveType.Cube, "Slit", root, Dir(a * Mathf.Deg2Rad) * (outerFace + 0.05f) + Vector3.up * y,
                        new Vector3(1f, 14f, 0.15f), w.Glow, false);
                    slit.transform.rotation = Quaternion.Euler(0f, a, 0f);
                }
            }

            // Балкон на севере (y 262): плита, парапеты с огоньками, кронштейны, мостик к лифту
            float balconyStart = outerFace, balconyEnd = F3LiftTop.z - 3.4f;
            float balconyDepth = balconyEnd - balconyStart, balconyZ = (balconyStart + balconyEnd) * 0.5f;
            CreateBlock(PrimitiveType.Cube, "Balcony", root, new Vector3(0f, F3BalconyY - 0.4f, balconyZ), new Vector3(18f, 0.8f, balconyDepth), w.Floor, true);
            CreateBlock(PrimitiveType.Cube, "BalconyEdge", root, new Vector3(0f, F3BalconyY - 0.9f, balconyZ - 0.25f), new Vector3(19f, 0.6f, balconyDepth + 0.5f), w.FloorDark, false);
            foreach (float x in new[] { -8.7f, 8.7f })
            {
                CreateBlock(PrimitiveType.Cube, "Parapet", root, new Vector3(x, F3BalconyY + 0.6f, balconyZ), new Vector3(0.6f, 1.2f, balconyDepth), w.Pillar, true);
                foreach (float z in new[] { balconyStart + 2f, balconyEnd - 1f })
                {
                    CreateBlock(PrimitiveType.Cube, "Post", root, new Vector3(x, F3BalconyY + 1.6f, z), new Vector3(0.9f, 3.2f, 0.9f), w.Pillar, true);
                    CreateBlock(PrimitiveType.Cube, "Lamp", root, new Vector3(x, F3BalconyY + 3.6f, z), Vector3.one * 0.4f, w.Lantern, false)
                        .transform.rotation = Quaternion.Euler(45f, 0f, 45f);
                }
            }
            foreach (float x in new[] { -6f, 0f, 6f })
            {
                var corbel = CreateBlock(PrimitiveType.Cube, "Corbel", root, new Vector3(x, F3BalconyY - 4.5f, balconyStart + 3f), new Vector3(1.6f, 9f, 1.6f), w.Pillar, false);
                corbel.transform.rotation = Quaternion.Euler(-30f, 0f, 0f);
            }
            // Белая дорожка от лифта к двери (и дальше по коридору — в свет)
            var whitePath = PS1("M_F3_WhitePath", new Color(0.97f, 0.97f, 1f), w.Floor.GetTexture("_BaseMap") as Texture2D, 0.25f, 0f,
                new Color(0.42f, 0.42f, 0.46f), snap: 0f);
            CreateBlock(PrimitiveType.Cube, "WhitePath", root, new Vector3(0f, F3BalconyY + 0.005f, (outerFace + balconyEnd - 0.1f) * 0.5f),
                new Vector3(6f, 0.02f, balconyEnd - 0.1f - outerFace), whitePath, false);
            foreach (float x in new[] { -3.05f, 3.05f })
                CreateBlock(PrimitiveType.Cube, "WhitePathEdge", root, new Vector3(x, F3BalconyY + 0.02f, (outerFace + balconyEnd - 0.1f) * 0.5f),
                    new Vector3(0.1f, 0.04f, balconyEnd - 0.1f - outerFace), w.Glow, false);
            BuildBalconyDock(root, w, gold, outerFace);

            // За дверью — коридор внутрь Башни: пол, стены, потолок; в конце — свет
            const float corridorHalf = 7.8f, corridorEnd = 22f;
            float corridorLength = innerFace - corridorEnd;
            float corridorZ = (innerFace + corridorEnd) * 0.5f;
            CreateBlock(PrimitiveType.Cube, "InnerFloor", root, new Vector3(0f, F3BalconyY - 0.25f, (corridorEnd + outerFace + 0.2f) * 0.5f),
                new Vector3(corridorHalf * 2f, 0.5f, outerFace + 0.2f - corridorEnd), whitePath, true);
            foreach (float sign in new[] { -1f, 1f })
                CreateBlock(PrimitiveType.Cube, "Corridor_" + (sign < 0f ? "W" : "E"), root, new Vector3(sign * (corridorHalf + 0.3f), F3BalconyY + doorHeight * 0.5f, corridorZ),
                    new Vector3(0.6f, doorHeight, corridorLength), w.Wall, true);
            CreateBlock(PrimitiveType.Cube, "Corridor_Top", root, new Vector3(0f, doorTop + 0.3f, corridorZ),
                new Vector3(corridorHalf * 2f + 1.2f, 0.6f, corridorLength), w.Wall, false);

            // Портал снаружи: пилоны, перемычка, светящаяся рамка проёма, золотой крест над дверью
            var portal = new GameObject("Portal").transform;
            portal.SetParent(root, false);
            portal.position = new Vector3(0f, F3BalconyY, outerFace);
            CreateBlock(PrimitiveType.Cube, "Pylon_W", portal, new Vector3(-(doorHalf + 1.4f), 12f, 1f), new Vector3(2.6f, 24f, 2.4f), w.Pillar, true);
            CreateBlock(PrimitiveType.Cube, "Pylon_E", portal, new Vector3(doorHalf + 1.4f, 12f, 1f), new Vector3(2.6f, 24f, 2.4f), w.Pillar, true);
            CreateBlock(PrimitiveType.Cube, "Lintel", portal, new Vector3(0f, 25.5f, 1f), new Vector3(doorHalf * 2f + 6f, 3f, 2.4f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cube, "Frame_W", portal, new Vector3(-doorHalf - 0.05f, doorHeight * 0.5f, 0.1f), new Vector3(0.25f, doorHeight, 0.25f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Frame_E", portal, new Vector3(doorHalf + 0.05f, doorHeight * 0.5f, 0.1f), new Vector3(0.25f, doorHeight, 0.25f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Frame_T", portal, new Vector3(0f, doorHeight + 0.1f, 0.1f), new Vector3(doorHalf * 2f + 0.3f, 0.25f, 0.25f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "CrossV", portal, new Vector3(0f, 32f, 1f), new Vector3(1.2f, 10f, 1.2f), gold, false);
            CreateBlock(PrimitiveType.Cube, "CrossH", portal, new Vector3(0f, 33.5f, 1f), new Vector3(6f, 1.2f, 1.2f), gold, false);

            // Створки — за толщей стены, открываются внутрь Башни (от героини), не задевая стен коридора
            float hingeZ = innerFace - 0.7f;
            var door = new GameObject("GreatDoor").transform;
            door.SetParent(root, false);
            door.position = new Vector3(0f, F3BalconyY, hingeZ);
            var leftHinge = new GameObject("LeftHinge").transform;
            leftHinge.SetParent(door, false);
            leftHinge.localPosition = new Vector3(-doorHalf, 0f, 0f);
            GreatDoorLeaf(leftHinge, doorHalf * 0.5f, 1f, 1f, doorHeight, w, gold);
            var rightHinge = new GameObject("RightHinge").transform;
            rightHinge.SetParent(door, false);
            rightHinge.localPosition = new Vector3(doorHalf, 0f, 0f);
            GreatDoorLeaf(rightHinge, -doorHalf * 0.5f, -1f, 1f, doorHeight, w, gold);

            // Свет в конце коридора (Вела уходит в него и исчезает) и свет, разливающийся по полу до края балкона
            var doorLight = CreateBlock(PrimitiveType.Cube, "DoorLight", root, new Vector3(0f, F3BalconyY + doorHeight * 0.5f, corridorEnd + 0.4f),
                new Vector3(corridorHalf * 2f, doorHeight, 0.3f), w.DoorLight, false);
            var spill = new GameObject("LightSpill").transform;
            spill.SetParent(root, false);
            // Свет растекается от самого источника в конце коридора — по коридору и балкону
            spill.position = new Vector3(0f, F3BalconyY + 0.03f, corridorEnd + 0.6f);
            spill.localScale = new Vector3(doorHalf * 2f, 0.06f, balconyEnd - corridorEnd - 2.6f);
            CreateBlock(PrimitiveType.Cube, "Light", spill, new Vector3(0f, 0f, 0.5f), Vector3.one, w.DoorLight, false);

            refs.Walk = CreateMarker("WalkPoint", root, new Vector3(0f, F3BalconyY, outerFace + 8.5f), Quaternion.identity);
            refs.Stand = CreateMarker("StandPoint", root, new Vector3(0f, F3BalconyY, outerFace + 2.2f), Quaternion.identity);
            refs.Enter = CreateMarker("EnterPoint", root, new Vector3(0f, F3BalconyY, corridorEnd + 3f), Quaternion.identity);
            refs.DoorCenter = CreateMarker("DoorCenter", root, new Vector3(0f, F3BalconyY + doorHeight * 0.5f, outerFace), Quaternion.identity);
            refs.CrownTop = CreateMarker("CrownTop", root, new Vector3(0f, F3KeepTop + 2f, 0f), Quaternion.identity);
            refs.LeftHinge = leftHinge;
            refs.RightHinge = rightHinge;
            refs.DoorLight = doorLight;
            refs.Spill = spill;
            root.gameObject.SetActive(false); // включится после победы над Серафимом
            return root.gameObject;
        }

        /// <summary>Створка: тёмная плита, светящийся шов, полосы, золотой ромб — на лицевой стороне (faceSign: +1 — к +Z).</summary>
        private static void GreatDoorLeaf(Transform hinge, float offsetX, float seamSide, float faceSign, float height, WhiteMaterials w, Material gold)
        {
            var leaf = new GameObject("Leaf").transform;
            leaf.SetParent(hinge, false);
            leaf.localPosition = new Vector3(offsetX, 0f, 0f);
            float width = Mathf.Abs(offsetX) * 2f;
            float face = 0.65f * faceSign;
            CreateBlock(PrimitiveType.Cube, "Slab", leaf, new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, 1.2f), w.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Seam", leaf, new Vector3((width * 0.5f - 0.15f) * seamSide, height * 0.5f, face), new Vector3(0.2f, height - 1f, 0.1f), w.Glow, false);
            for (int i = 1; i <= 3; i++)
                CreateBlock(PrimitiveType.Cube, "Band_" + i, leaf, new Vector3(0f, i * height / 4f, face), new Vector3(width - 0.8f, 0.18f, 0.1f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Emblem", leaf, new Vector3(width * 0.27f * seamSide, height * 0.5f, face + 0.03f * faceSign), new Vector3(1.3f, 1.3f, 0.12f), gold, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        // =====================================================================
        // Башня издалека (только для финального плана)
        // =====================================================================

        /// <summary>
        /// Тело Башни ниже яруса этажа 3 (стена Исатая — апофема 48, y 161…217) и шпили по углам яруса.
        /// Выключено: включается в финальном плане (во время игры могло бы задеть этаж 2 при подъёме).
        /// </summary>
        private static GameObject BuildTowerShell(Transform parent, WhiteMaterials w, Material gold, bool kit, System.Random rng)
        {
            var shell = new GameObject("TowerShell");
            shell.transform.SetParent(parent, false);
            var root = shell.transform;
            const float apothem = 52.5f, bottom = -600f, top = F3WallBottom;
            float width = 2f * (apothem + 1.5f) * Mathf.Tan(22.5f * Mathf.Deg2Rad) + 0.5f;

            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                Vector3 dir = Dir(a * Mathf.Deg2Rad);
                var panel = CreateBlock(PrimitiveType.Cube, "Body_" + i, root, dir * apothem + Vector3.up * ((top + bottom) * 0.5f),
                    new Vector3(width, top - bottom, 3f), w.Wall, false);
                panel.transform.rotation = Quaternion.Euler(0f, a, 0f);
                // Светящиеся щели-окна
                foreach (float y in new[] { 120f, 40f, -60f, -180f, -320f })
                {
                    var slit = CreateBlock(PrimitiveType.Cube, "Slit", root, dir * (apothem + 1.6f) + Vector3.up * y,
                        new Vector3(1.2f, 26f, 0.2f), w.Glow, false);
                    slit.transform.rotation = Quaternion.Euler(0f, a, 0f);
                }
            }
            // Карнизы-кольца
            foreach (float y in new[] { top, 80f, -20f, -130f, -260f, -420f })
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
            // Шпили по углам яруса
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + 22.5f;
                Vector3 corner = Dir(a * Mathf.Deg2Rad) * (apothem / Mathf.Cos(22.5f * Mathf.Deg2Rad));
                CreateBlock(PrimitiveType.Cube, "Spire", root, corner + Vector3.up * (F3WallTop + 11f), new Vector3(3f, 22f, 3f), w.Pillar, false)
                    .transform.rotation = Quaternion.Euler(0f, a, 0f);
                CreateBlock(PrimitiveType.Cube, "SpireLight", root, corner + Vector3.up * (F3WallTop + 23f), Vector3.one * 1.6f, gold, false)
                    .transform.rotation = Quaternion.Euler(45f, 0f, 45f);
            }
            BuildVistaDebris(root, w, gold, kit, rng);
            shell.SetActive(false);
            return shell;
        }

        // =====================================================================
        // Летающее вокруг: этаж 3 и общий план
        // =====================================================================

        // Путь камеры в финале (как в Floor03Finale.PullBack): от балкона к vistaPosition по дуге +120 м
        private static readonly Vector3 PullStart = new(0f, 265f, 48f);
        private static readonly Vector3 PullVista = new(-330f, 340f, 1080f);
        private static readonly Vector3 VistaLook = new(0f, 215f, 0f);

        private static Vector3 PullPath(float e) =>
            Vector3.Lerp(PullStart, PullVista, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 120f);

        /// <summary>Высота камеры на пути отлёта, когда она на горизонтальном расстоянии radius от оси Башни.</summary>
        private static float PullHeightAt(float radius)
        {
            float start = new Vector2(PullStart.x, PullStart.z).magnitude, end = new Vector2(PullVista.x, PullVista.z).magnitude;
            return PullPath(Mathf.Clamp01((radius - start) / (end - start))).y;
        }

        private static float DistanceToPullPath(Vector3 p, float until)
        {
            float best = float.MaxValue;
            Vector3 previous = PullPath(0f);
            for (int i = 1; i <= 40; i++)
            {
                Vector3 next = PullPath(until * i / 40f);
                best = Mathf.Min(best, DistanceToSegment(p, previous, next));
                previous = next;
            }
            return best;
        }

        private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>
        /// Летающее вокруг этажа 3 во время игры, как на этаже 1: глыбы, руины кита Исатая, золотые огни, крутящиеся кольца.
        /// Висят и покачиваются на месте. Не ближе к ярусу, чем видит игровая камера; не у моста и арены (кроме глыб под ней),
        /// не на пути лифта (там облетает камера) и не на пути отлёта камеры в финале.
        /// </summary>
        private static void BuildFloorSky(Transform parent, WhiteMaterials w, Material gold, bool kit, System.Random rng)
        {
            var root = new GameObject("Floor03Sky").transform;
            root.SetParent(parent, false);
            string[] kinds = { "ColumnBroken", "Column", "ArchPiece_A", "Capital", "Obelisk", "ArchPiece_B", "Ziggurat" };
            Vector2 arenaXZ = new(F3Arena.x, F3Arena.z);

            const int chunkCount = 110, ruinCount = 22, lightCount = 18;
            int chunks = 0, ruins = 0, lights = 0;
            for (int attempt = 0; attempt < 4000 && chunks + ruins + lights < chunkCount + ruinCount + lightCount; attempt++)
            {
                float azimuth = Range(rng, 0f, Mathf.PI * 2f);
                float radius = Mathf.Lerp(66f, 330f, Mathf.Pow((float)rng.NextDouble(), 0.8f));
                float y = Range(rng, 40f, 340f);
                float size = Mathf.Lerp(3f, 11f, (radius - 66f) / 264f) * Range(rng, 0.7f, 1.3f);
                Vector3 p = Dir(azimuth) * radius + Vector3.up * y;

                if (radius < 64f + size * 1.5f)
                    continue; // стена яруса
                if (radius < 115f + size && y > 150f - size && y < 295f + size)
                    continue; // рядом с ярусом — там игровая камера
                if ((new Vector2(p.x, p.z) - arenaXZ).magnitude < F3ArenaRadius + 30f + size && y > 120f)
                    continue; // арена и камера над ней (под ареной — можно)
                if (DistanceToLiftPath(p) < 46f + size)
                    continue; // лифт: камера облетает на 30 м
                if (DistanceToPullPath(p, 0.4f) < 55f + size)
                    continue; // отлёт камеры в финале

                if (chunks < chunkCount)
                {
                    CreateWhiteChunk(root, "Chunk_" + chunks, p, size, w, rng);
                    chunks++;
                }
                else if (ruins < ruinCount)
                {
                    if (kit)
                        FloatingRuin(root, kinds[ruins % kinds.Length], p, size * Range(rng, 0.3f, 0.45f), rng);
                    else
                        CreateWhiteChunk(root, "Chunk_R" + ruins, p, size, w, rng);
                    ruins++;
                }
                else
                {
                    GoldLight(root, "GoldLight_" + lights, p, size * Range(rng, 0.25f, 0.4f), gold, rng);
                    lights++;
                }
            }

            // Кольца: под ареной и несколько в стороне (крутятся, как на этаже 1)
            CreateWhiteRing(root, "Ring_UnderArena", F3Arena + Vector3.down * 26f, 38f, new Vector3(8f, 0f, -5f), 52,
                new Vector3(4f, 1.2f, 2f), new Vector3(0f, 2f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_West", new Vector3(-165f, 235f, -40f), 30f, new Vector3(62f, 30f, 0f), 44,
                new Vector3(4f, 1.4f, 2f), new Vector3(0f, 3f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_East", new Vector3(175f, 205f, 70f), 24f, new Vector3(74f, -20f, 0f), 38,
                new Vector3(3.5f, 1.2f, 2f), new Vector3(0f, -3.5f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_South", new Vector3(25f, 265f, -200f), 36f, new Vector3(20f, 0f, 12f), 52,
                new Vector3(4.5f, 1.4f, 2.2f), new Vector3(0f, 2.4f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_Low", new Vector3(-40f, 95f, 160f), 55f, new Vector3(-10f, 0f, 6f), 64,
                new Vector3(5f, 1.6f, 2.5f), new Vector3(0f, -1.6f, 0f), w, rng);
        }

        private static void GoldLight(Transform parent, string name, Vector3 position, float size, Material gold, System.Random rng)
        {
            var light = CreateBlock(PrimitiveType.Cube, name, parent, position, Vector3.one * size, gold, false);
            light.transform.localRotation = Quaternion.Euler(45f, Range(rng, 0f, 90f), 45f);
            AddFloating(light, size * Range(rng, 0.3f, 0.7f), Range(rng, 0.15f, 0.35f), new Vector3(0f, Range(rng, 20f, 45f), 0f));
        }

        /// <summary>
        /// Летающее вокруг Башни для общего плана (только в финале): ближний пояс (88…270 м от оси), средний (300…950 м)
        /// и дальний (950…1600 м — заполняет края кадра и даль за Башней) —
        /// глыбы, руины, золотые огни; шесть «каруселей» медленно кружат вокруг оси Башни в разные стороны; кольца — нимб над
        /// венцом и два огромных внизу. Пустых мест в кадре нет, всё движется. Камера при отлёте ни во что не влетает:
        /// на её стороне (с запасом на поворот каруселей за время отлёта) на высоте её пути ничего нет.
        /// </summary>
        private static void BuildVistaDebris(Transform shell, WhiteMaterials w, Material gold, bool kit, System.Random rng)
        {
            var root = new GameObject("VistaDebris").transform;
            root.SetParent(shell, false);
            float[] speeds = { 1.6f, -1.1f, 0.7f, 1.0f, -0.6f, 0.4f };
            var orbits = new Transform[speeds.Length];
            for (int i = 0; i < speeds.Length; i++)
            {
                orbits[i] = new GameObject("Orbit_" + i).transform;
                orbits[i].SetParent(root, false);
                AddFloating(orbits[i].gameObject, 0f, 0f, new Vector3(0f, speeds[i], 0f));
            }
            string[] kinds = { "ColumnBroken", "Column", "ArchPiece_A", "Capital", "Obelisk", "ArchPiece_B", "Ziggurat" };

            // Ближний пояс — карусели 0…2, средний и дальний (до края кадра и за Башней, в дымке) — 3…5
            Scatter(88f, 270f, -280f, 480f, 8f, 24f, 64, 16, 16, 0);
            Scatter(300f, 950f, -420f, 820f, 14f, 46f, 150, 30, 30, 3);
            Scatter(950f, 1600f, -600f, 1000f, 35f, 80f, 110, 20, 20, 3);

            void Scatter(float rMin, float rMax, float yMin, float yMax, float sMin, float sMax, int chunkCount, int ruinCount, int lightCount, int firstOrbit)
            {
                int chunks = 0, ruins = 0, lights = 0;
                for (int attempt = 0; attempt < 6000 && chunks + ruins + lights < chunkCount + ruinCount + lightCount; attempt++)
                {
                    float azimuth = Range(rng, -180f, 180f);
                    float radius = Mathf.Lerp(rMin, rMax, Mathf.Sqrt((float)rng.NextDouble()));
                    float y = Range(rng, yMin, yMax);
                    float size = Mathf.Lerp(sMin, sMax, (radius - rMin) / (rMax - rMin)) * Range(rng, 0.7f, 1.3f);
                    if (!VistaSlotFree(azimuth, radius, y, size))
                        continue;
                    var orbit = orbits[firstOrbit + rng.Next(3)];
                    Vector3 p = Dir(azimuth * Mathf.Deg2Rad) * radius + Vector3.up * y;

                    if (chunks < chunkCount)
                    {
                        CreateWhiteChunk(orbit, "Chunk_" + chunks, p, size, w, rng);
                        chunks++;
                    }
                    else if (ruins < ruinCount)
                    {
                        if (kit)
                            FloatingRuin(orbit, kinds[ruins % kinds.Length], p, size * Range(rng, 0.35f, 0.5f), rng);
                        else
                            CreateWhiteChunk(orbit, "Chunk_R" + ruins, p, size, w, rng);
                        ruins++;
                    }
                    else
                    {
                        GoldLight(orbit, "GoldLight_" + lights, p, size * Range(rng, 0.25f, 0.4f), gold, rng);
                        lights++;
                    }
                }
            }

            // Нимб над венцом и два огромных кольца внизу (ниже пути камеры)
            CreateWhiteRing(root, "Halo_High", new Vector3(0f, 430f, 0f), 120f, new Vector3(7f, 0f, -5f), 72,
                new Vector3(10f, 3f, 5f), new Vector3(0f, 2.2f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_Low", new Vector3(0f, 40f, 0f), 205f, new Vector3(-6f, 0f, 9f), 110,
                new Vector3(11f, 3.5f, 6f), new Vector3(0f, -1.6f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_Wide", new Vector3(0f, 110f, 0f), 430f, new Vector3(8f, 0f, -6f), 150,
                new Vector3(22f, 7f, 11f), new Vector3(0f, 0.8f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_Deep", new Vector3(0f, -160f, 0f), 660f, new Vector3(-5f, 0f, 7f), 180,
                new Vector3(30f, 9f, 14f), new Vector3(0f, -0.5f, 0f), w, rng);
        }

        private static bool VistaSlotFree(float azimuth, float radius, float y, float size)
        {
            float reach = size * 1.3f;
            // Путь камеры (азимут −17°…0°, высота PullHeightAt): запас на поворот каруселей за 18 с отлёта (до ~29°) и на размер
            float spread = 29f + 8f + Mathf.Atan2(reach, radius) * Mathf.Rad2Deg;
            if (azimuth > -17f - spread && azimuth < spread && Mathf.Abs(y - PullHeightAt(radius)) < 60f + reach && radius < 1200f)
                return false;
            // Арена, мост и путь лифта (до y 262)
            if (radius < 150f && y - reach < 270f && y + reach > 100f)
                return false;
            // Верх Башни и шпили
            if (radius < 70f + reach)
                return false;
            // Там висят глыбы этажа (Floor03Sky) — карусели проходили бы сквозь них
            if (radius < 345f + reach && y + reach > 30f && y - reach < 350f)
                return false;
            // Круг, по которому камера медленно облетает Башню на общем плане
            float vistaRadius = new Vector2(PullVista.x, PullVista.z).magnitude;
            if (new Vector2(radius - vistaRadius, y - PullVista.y).magnitude < 250f + reach)
                return false;
            // Прямо перед камерой на общем плане — не загораживать Башню
            Vector3 p = Dir(azimuth * Mathf.Deg2Rad) * radius + Vector3.up * y;
            if (DistanceToSegment(p, PullVista, VistaLook) < 80f + reach && radius > 300f)
                return false;
            // Кольца
            if (Mathf.Abs(radius - 205f) < 24f + reach && y - reach < 100f && y + reach > -20f)
                return false;
            if (Mathf.Abs(radius - 120f) < 24f + reach && y + reach > 385f)
                return false;
            if (Mathf.Abs(radius - 430f) < 30f + reach && Mathf.Abs(y - 110f) < 90f + reach)
                return false;
            if (Mathf.Abs(radius - 660f) < 40f + reach && Mathf.Abs(y + 160f) < 120f + reach)
                return false;
            return true;
        }
    }
}
