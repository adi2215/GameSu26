using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Tools → Adilet → Build Floor 01: собирает первый этаж целиком.
    /// Пролог (общий план башни) → белый переход → площадь у врат с Хранителем →
    /// тяжёлые врата → обучение в белой мегаструктуре (ходьба, рывок, удар, выстрел) →
    /// зал Стража, где с неба падает Слизень → после победы мост на север к лифту (Floor01LiftBuilder.cs).
    /// Раскладка: башня в центре (0,0,0), врата на юге (z = -60), путь идёт на север, лифт снаружи на z = 66.
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string Floor01ScenePath = ScenesFolder + "/Adilet_Floor01.unity";
        private const string Floor01DataFolder = Root + "/Data/Floor01";
        private const string Floor01ProfilePath = SettingsFolder + "/Adilet_Floor01Profile.asset";
        private const string MeshesFolder = Root + "/Art/Meshes";
        private const string JellyShader = "Adilet/Jelly";

        private const float TowerRadius = 60f;
        private const float DoorZ = -60f;
        private static readonly Vector3 BossHallCenter = new(0f, 0f, 33f);
        private const float BossHallRadius = 21f;
        private static readonly Color Floor01Fog = new(0.8f, 0.82f, 0.86f);

        private struct WhiteMaterials
        {
            public Material Floor, FloorDark, Wall, Pillar, Accent, Chunk, Glow, GlowWarm;
            public Material DoorLeaf, DoorLight, Robe, RobeDark, Lantern, Crystal, Pedestal, Core;
            public Material PlayerDark, Jelly, JellyBlob, Smoke;
        }

        private struct InteriorRefs
        {
            public Transform HallCheckpoint, BossCheckpoint, PlayerSpawn, BossSpawn;
            public Gate EntryGate, ExitGate;
        }

        // =====================================================================
        // Меню
        // =====================================================================

        [MenuItem("Tools/Adilet/Build Floor 01 (Intro → Tutorial → Slime)", false, 0)]
        private static void BuildFloor01()
        {
            if (UniversalRenderPipeline.asset == null)
            {
                Debug.LogError("[Adilet] URP не активен. Проверь Project Settings → Graphics.");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Floor01ScenePath) != null &&
                !EditorUtility.DisplayDialog("Adilet", "Сцена Adilet_Floor01 будет пересоздана. Продолжить?",
                    "Пересоздать", "Отмена"))
                return;

            EnsureAllFolders();
            EnsureFolder(Floor01DataFolder);
            EnsureFolder(MeshesFolder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var rng = new System.Random(101);

            var m = CreateMaterials();
            var w = CreateWhiteMaterials();
            var roundedCube = GetOrCreateRoundedCube();

            SetupWhiteAtmosphere();
            var lookTarget = BuildTower(w, rng);
            BuildFloatingWhiteWorld(w, rng);
            BuildExterior(w, m, rng, out var arrival, out var npc);
            var interior = BuildInterior(w, m, rng);
            BuildWhiteParticles(m, w);
            BuildImpactVfx(m);

            // Игрок тёмный, чтобы читался на белом
            var playerMaterials = m;
            playerMaterials.Player = w.PlayerDark;
            var player = BuildTestPlayer(arrival.position, arrival.rotation, playerMaterials);

            // Системы
            var hud = new GameObject("GameHud");
            var hudComponent = hud.AddComponent<GameHud>();
            // Интерфейс «под эффекты»: ссылка на шейдер, чтобы он попал в сборку игры
            SetObject(hudComponent, "uiStylizeShader", Shader.Find("Hidden/Adilet/UiStylize"));
            BuildHeroPortrait(hud); // мини-окошко героини с анимированным портретом
            var fxGo = new GameObject("ScreenFx");
            fxGo.AddComponent<Volume>();
            fxGo.AddComponent<ScreenFx>();

            var respawn = new GameObject("FallRespawn").AddComponent<FallRespawn>();
            SetObject(respawn, "player", player);
            SetObject(respawn, "defaultCheckpoint", arrival);

            // Пролог
            var vista = new GameObject("Vista").transform;
            var vistaStart = CreateMarker("VistaStart", vista, new Vector3(-80f, 35f, -380f), Quaternion.identity);
            var vistaEnd = CreateMarker("VistaEnd", vista, new Vector3(-50f, 26f, -300f), Quaternion.identity);
            BuildVistaChunks(w, rng, vistaEnd.position);

            var intro = new GameObject("IntroDirector").AddComponent<IntroDirector>();
            SetObject(intro, "player", player);
            SetObject(intro, "gameplayCamera", Camera.main.GetComponent<TopDownCamera>());
            SetObject(intro, "vistaStart", vistaStart);
            SetObject(intro, "vistaEnd", vistaEnd);
            SetObject(intro, "lookTarget", lookTarget);
            SetObject(intro, "arrivalPoint", arrival);
            SetFloat(intro, "vistaFogDensity", 0.0026f);

            // Босс и бой
            var attacks = CreateSlimeAttacks();
            var boss = BuildSlime(interior.BossSpawn.position, interior.BossSpawn.rotation, w, m, roundedCube, attacks, player.transform);

            var arenaGo = new GameObject("BossArena");
            var arena = arenaGo.AddComponent<BossArena>();
            SetObject(arena, "boss", boss);
            SetObject(arena, "player", player);
            SetObject(arena, "playerSpawn", interior.PlayerSpawn);
            SetObject(arena, "bossSpawn", interior.BossSpawn);
            SetBool(arena, "autoStart", false);
            SetBool(arena, "showDebugPanel", false);
            SetBool(arena, "showOverlay", false); // полосу босса рисует GameplayHud
            SetString(arena, "bossTitle", "СЛИЗЕНЬ");

            var dropShadow = CreateBlock(PrimitiveType.Quad, "DropShadow", null, interior.BossSpawn.position + Vector3.up * 0.03f,
                new Vector3(1f, 1f, 1f), m.BlobShadow, false);
            dropShadow.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            var encounterGo = new GameObject("BossEncounter");
            encounterGo.transform.position = BossHallCenter + new Vector3(0f, 1.5f, -16f);
            encounterGo.AddComponent<BoxCollider>().size = new Vector3(16f, 5f, 4f);
            var encounter = encounterGo.AddComponent<BossEncounter>();
            SetObject(encounter, "arena", arena);
            SetObject(encounter, "boss", boss);
            SetObject(encounter, "player", player);
            SetObject(encounter, "entryGate", interior.EntryGate);
            SetObject(encounter, "exitGate", interior.ExitGate);
            SetObject(encounter, "dropShadow", dropShadow.transform);

            // Обучение супер-атаке: до него Q не работает; в бою — замедление и «НАЖМИ Q»
            var superTutorial = encounterGo.AddComponent<SuperTutorial>();
            SetObject(superTutorial, "player", player);
            SetObject(superTutorial, "boss", boss);

            boss.gameObject.SetActive(false); // появится с неба

            // Лифт наверх, карточки прокачки, вид во время подъёма, врата второго этажа
            var upgrades = CreateUpgrades();
            var lift = BuildLift(w, m, upgrades, player);
            BuildLiftVista(w, m);
            SetObject(encounter, "lift", lift.Lift);
            new GameObject("UpgradeCardsUI").AddComponent<UpgradeCardsUI>();

            // Игровой HUD: портрет, ОЗ, души, иконки даров, полоса босса
            var gameplayHud = new GameObject("GameplayHud").AddComponent<GameplayHud>();
            SetObject(gameplayHud, "player", player);
            SetObject(gameplayHud, "boss", boss);
            SetString(gameplayHud, "bossName", "СЛИЗЕНЬ");
            // Портрет в HUD — Vela_Neutral (если нет — первый кадр idle)
            var neutral = LoadPortraitFrames(PortraitFolder, "Vela_Neutral");
            var portraitFrames = neutral.Length > 0 ? neutral : LoadPortraitFrames(PortraitFolder, VelaPortraitPrefix);
            if (portraitFrames.Length > 0)
                SetObject(gameplayHud, "portrait", portraitFrames[0]);

            // Дар душ: собранные призраки → по Tab выбор из трёх карточек (тот же набор, что в лифте)
            var soulGifts = new GameObject("SoulGifts").AddComponent<SoulGifts>();
            SetObjectArray(soulGifts, "upgradePool", upgrades);

            // Души Башни (призраки), главное меню и музыка
            var ghostTemplate = BuildGhosts(m, BossHallCenter, LiftTopHeight);
            SetObject(lift.Lift, "ghostTemplate", ghostTemplate);
            BuildMainMenu(intro);

            SetupFloor01PostProcessing();

            EditorSceneManager.SaveScene(scene, Floor01ScenePath);
            Selection.activeGameObject = intro.gameObject;

            Debug.Log("[Adilet] Этаж 1 собран: Adilet_Floor01. Жми Play. " +
                      "Чтобы пропускать пролог при разработке — сними галочку Play Intro у IntroDirector.");
        }

        // =====================================================================
        // Материалы и меши
        // =====================================================================

        private static WhiteMaterials CreateWhiteMaterials()
        {
            var tiles = GetOrCreateTexture("T_StoneTiles", 64, StoneTilesShade);
            var bricks = GetOrCreateTexture("T_Bricks", 64, BricksShade);
            var rock = GetOrCreateTexture("T_Rock", 32, RockShade);
            var panel = GetOrCreateTexture("T_Panel", 32, PanelShade);

            return new WhiteMaterials
            {
                Floor = PS1("M_F1_Floor", new Color(0.62f, 0.63f, 0.66f), tiles, 0.25f, 0f, snap: 0f),
                FloorDark = PS1("M_F1_FloorDark", new Color(0.36f, 0.37f, 0.4f), tiles, 0.25f, 0f, snap: 0f),
                Wall = Faded(PS1("M_F1_Wall", new Color(0.6f, 0.6f, 0.63f), bricks, 0.15f, 0f, snap: 0f), 11f),
                Pillar = Faded(PS1("M_F1_Pillar", new Color(0.66f, 0.66f, 0.69f), bricks, 0.3f, 0f, snap: 0f), 11f),
                Accent = PS1("M_F1_Accent", new Color(0.08f, 0.08f, 0.1f), null, 0.25f, 0f),
                Chunk = PS1("M_F1_Chunk", new Color(0.55f, 0.56f, 0.6f), rock, 0.3f, 0f),
                Glow = PS1("M_F1_Glow", Color.black, null, 0.25f, 0f, new Color(1.8f, 2f, 2.4f)),
                GlowWarm = PS1("M_F1_GlowRed", Color.black, null, 0.25f, 0f, new Color(2.6f, 0.2f, 0.25f)),
                DoorLeaf = Faded(PS1("M_F1_DoorLeaf", new Color(0.18f, 0.18f, 0.21f), panel, 0.25f, 0f, snap: 0f), 11f),
                DoorLight = PS1("M_F1_DoorLight", Color.black, null, 0.25f, 0f, new Color(2.2f, 2.2f, 2.3f)),
                Robe = PS1("M_F1_Robe", new Color(0.3f, 0.3f, 0.34f), null, 0.25f, 0f),
                RobeDark = PS1("M_F1_RobeDark", new Color(0.06f, 0.06f, 0.08f), null, 0.25f, 0f),
                Lantern = PS1("M_F1_Lantern", Color.black, null, 0.25f, 0f, new Color(3f, 2.2f, 1.2f)),
                Crystal = PS1("M_F1_Crystal", new Color(0.7f, 0.8f, 0.9f), null, 0.25f, 0f, new Color(0.4f, 1.2f, 1.8f)),
                Pedestal = PS1("M_F1_Pedestal", new Color(0.4f, 0.4f, 0.44f), bricks, 0.4f, 0f, snap: 0f),
                Core = PS1("M_F1_SlimeCore", new Color(0.05f, 0.05f, 0.07f), null, 0.25f, 0f),
                PlayerDark = PS1("M_F1_Player", new Color(0.16f, 0.16f, 0.2f), null, 0.25f, 0f),
                Jelly = JellyMat("M_F1_Jelly", new Color(0.55f, 0.92f, 1f, 0.42f), 0.3f),
                JellyBlob = JellyMat("M_F1_JellyBlob", new Color(0.55f, 0.92f, 1f, 0.6f), 0.7f),
                Smoke = Soft("M_F1_Smoke", new Color(0.93f, 0.94f, 0.97f), false, false, 1.2f, 0.6f),
            };
        }

        private static Material Faded(Material material, float distance)
        {
            material.SetFloat("_CameraFadeDistance", distance);
            material.SetFloat("_CameraFadeRange", 3f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material JellyMat(string name, Color color, float wobble) =>
            GetMaterial(name, JellyShader, mat =>
            {
                mat.SetColor("_BaseColor", color);
                mat.SetColor("_InnerColor", new Color(color.r * 0.4f, color.g * 0.55f, color.b * 0.6f, 0.5f));
                mat.SetColor("_RimColor", new Color(1.2f, 1.9f, 2.2f, 1f));
                mat.SetFloat("_WobbleAmount", wobble);
                mat.SetFloat("_SnapResolution", 270f);
                mat.renderQueue = 3000;
            });

        private static Mesh GetOrCreateRoundedCube()
        {
            string path = MeshesFolder + "/RoundedCube.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
                return mesh;

            mesh = MeshUtil.CreateRoundedCube(10, 0.15f);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // =====================================================================
        // Атмосфера
        // =====================================================================

        private static void SetupWhiteAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.007f;
            RenderSettings.fogColor = Floor01Fog;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.9f, 0.91f, 0.95f);
            RenderSettings.ambientEquatorColor = new Color(0.68f, 0.7f, 0.75f);
            RenderSettings.ambientGroundColor = new Color(0.4f, 0.41f, 0.45f);

            var camera = Camera.main;
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Floor01Fog;
                camera.farClipPlane = 1200f;
            }

            var sun = Object.FindAnyObjectByType<Light>();
            if (sun != null)
            {
                sun.color = new Color(1f, 0.97f, 0.93f);
                sun.intensity = 1.15f;
                sun.shadows = LightShadows.None; // PS1: тени — пятна под персонажами
                sun.transform.rotation = Quaternion.Euler(50f, -40f, 0f);
            }
        }

        // =====================================================================
        // Башня
        // =====================================================================

        private static Transform BuildTower(WhiteMaterials w, System.Random rng)
        {
            var root = new GameObject("Tower").transform;

            // Основание: кольцо стен с проёмом под врата
            var wall = new GameObject("BaseWall").transform;
            wall.SetParent(root, false);
            const int segments = 72;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                float degrees = angle * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(degrees, 180f)) < 6.5f || Mathf.Abs(Mathf.DeltaAngle(degrees, 0f)) < 6.5f)
                    continue; // проёмы: врата на юге, выход к лифту на севере

                var segment = CreateBlock(PrimitiveType.Cube, "Wall_" + i, wall, Dir(angle) * TowerRadius + Vector3.up * 23f,
                    new Vector3(5.4f, 46f, 3f), w.Wall, true);
                segment.transform.rotation = Quaternion.Euler(0f, degrees, 0f);

                if (i % 6 == 0)
                    CreateBlock(PrimitiveType.Cube, "Slit", segment.transform, new Vector3(0f, 0.1f, 0.51f),
                        new Vector3(0.15f, 0.3f, 0.05f), w.Accent, false);
            }

            // Пилоны и перемычка над вратами
            CreateBlock(PrimitiveType.Cube, "DoorPylon_L", root, new Vector3(-7.5f, 22f, DoorZ), new Vector3(4f, 44f, 5f), w.Wall, true);
            CreateBlock(PrimitiveType.Cube, "DoorPylon_R", root, new Vector3(7.5f, 22f, DoorZ), new Vector3(4f, 44f, 5f), w.Wall, true);
            CreateBlock(PrimitiveType.Cube, "DoorLintel", root, new Vector3(0f, 37f, DoorZ), new Vector3(19f, 8f, 5f), w.Wall, true);
            CreateBlock(PrimitiveType.Cube, "DoorFrame_L", root, new Vector3(-5.3f, 14f, DoorZ - 2.6f), new Vector3(0.3f, 28f, 0.3f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "DoorFrame_R", root, new Vector3(5.3f, 14f, DoorZ - 2.6f), new Vector3(0.3f, 28f, 0.3f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "DoorFrame_T", root, new Vector3(0f, 28.2f, DoorZ - 2.6f), new Vector3(10.9f, 0.3f, 0.3f), w.Glow, false);

            // Проём к лифту на севере: тонкие пилоны и перемычка (лифт ездит снаружи, за ними)
            CreateBlock(PrimitiveType.Cube, "LiftPylon_L", root, new Vector3(-7.6f, 23f, 59.75f), new Vector3(4f, 46f, 2.5f), w.Wall, true);
            CreateBlock(PrimitiveType.Cube, "LiftPylon_R", root, new Vector3(7.6f, 23f, 59.75f), new Vector3(4f, 46f, 2.5f), w.Wall, true);
            CreateBlock(PrimitiveType.Cube, "LiftLintel", root, new Vector3(0f, 43f, 59.75f), new Vector3(19f, 6f, 2.5f), w.Wall, true);

            // Ярусы, сужающиеся к небу
            float[] radii = { 56f, 50f, 43f, 36f, 28f, 19f, 8f };
            float[] tops = { 100f, 160f, 215f, 265f, 310f, 350f, 410f };
            float bottom = 46f;
            for (int t = 0; t < radii.Length; t++)
            {
                float r = radii[t];
                float height = tops[t] - bottom;
                var tier = CreateBlock(PrimitiveType.Cylinder, "Tier_" + t, root,
                    new Vector3(0f, bottom + height * 0.5f, 0f), new Vector3(r * 2f, height * 0.5f, r * 2f), w.Wall, false);
                CreateBlock(PrimitiveType.Cylinder, "Ledge_" + t, root, new Vector3(0f, bottom + 0.8f, 0f),
                    new Vector3(r * 2f + 5f, 0.8f, r * 2f + 5f), w.FloorDark, false);

                for (int s = 0; s < 16; s++)
                {
                    float angle = (s + Range(rng, 0f, 0.6f)) * Mathf.PI * 2f / 16f;
                    var slit = CreateBlock(PrimitiveType.Cube, "Window", tier.transform.parent,
                        Dir(angle) * (r + 0.1f) + Vector3.up * Range(rng, bottom + 4f, tops[t] - 4f),
                        new Vector3(1f, Range(rng, 3f, 9f), 0.4f), w.Accent, false);
                    slit.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
                }

                bottom = tops[t];
            }

            // Кольца вокруг башни
            CreateWhiteRing(root, "Ring_Low", new Vector3(0f, 120f, 0f), 80f, new Vector3(8f, 0f, 4f), 60, new Vector3(6f, 2f, 3f), new Vector3(0f, 1.5f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_Mid", new Vector3(0f, 200f, 0f), 68f, new Vector3(-6f, 0f, 10f), 52, new Vector3(5f, 1.6f, 2.6f), new Vector3(0f, -1f, 0f), w, rng);
            CreateWhiteRing(root, "Ring_High", new Vector3(0f, 290f, 0f), 52f, new Vector3(5f, 0f, -7f), 44, new Vector3(4f, 1.4f, 2.2f), new Vector3(0f, 2f, 0f), w, rng);

            // Парящие глыбы вокруг башни
            var chunks = new GameObject("TowerChunks").transform;
            chunks.SetParent(root, false);
            for (int i = 0; i < 70; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                Vector3 position = Dir(angle) * Range(rng, 70f, 170f) + Vector3.up * Range(rng, -60f, 260f);
                float size = Range(rng, 3f, 16f);
                CreateWhiteChunk(chunks, "Chunk_" + i, KeepClearOfLift(position, size), size, w, rng);
            }

            return CreateMarker("TowerLookTarget", root, new Vector3(0f, 150f, 0f), Quaternion.identity);
        }

        /// <summary>
        /// Отодвинуть глыбу вбок от дороги и площади перед Башней: она не должна врезаться в пол
        /// и висеть между камерой и героем (дорога |x| &lt; 4.5, z −140…−86; площадь |x| &lt; 18, z −86…−60).
        /// </summary>
        private static Vector3 KeepClearOfWalkways(Vector3 position, float size)
        {
            float margin = size * 0.9f + 2f;
            bool overRoad = Mathf.Abs(position.x) < 4.5f + margin && position.z > -162f - margin && position.z < -86f + margin;
            bool overPlaza = Mathf.Abs(position.x) < 18f + margin && position.z > -86f - margin && position.z < -60f + margin;
            bool inBand = position.y > -margin - 2f && position.y < 30f + margin;
            if (!(overRoad || overPlaza) || !inBand)
                return position;

            float clearX = (overPlaza ? 18f : 4.5f) + margin + 2f;
            float side = position.x >= 0f ? 1f : -1f;
            position.x = side * Mathf.Max(Mathf.Abs(position.x), clearX);
            return position;
        }

        /// <summary>Отодвинуть глыбу от шахты лифта и от мест, где во время подъёма стоит камера.</summary>
        private static Vector3 KeepClearOfLift(Vector3 position, float size)
        {
            if (position.y > 135f)
                return position;

            var offset = new Vector2(position.x, position.z - LiftZ);
            float clear = 48f + size;
            float length = offset.magnitude;
            if (length >= clear)
                return position;

            Vector2 direction = length > 0.01f ? offset / length : Vector2.right;
            return new Vector3(direction.x * clear, position.y, LiftZ + direction.y * clear);
        }

        private static void BuildVistaChunks(WhiteMaterials w, System.Random rng, Vector3 vistaPoint)
        {
            // Обломки между камерой пролога и башней — для глубины и параллакса
            var root = new GameObject("VistaChunks").transform;
            for (int i = 0; i < 16; i++)
            {
                Vector3 along = Vector3.Lerp(vistaPoint, Vector3.zero, Range(rng, 0.2f, 0.7f));
                Vector3 position = along + new Vector3(Range(rng, -60f, 60f), Range(rng, -30f, 80f), Range(rng, -20f, 20f));
                float size = Range(rng, 3f, 12f);
                CreateWhiteChunk(root, "VistaChunk_" + i, KeepClearOfWalkways(position, size), size, w, rng);
            }
        }

        private static void BuildFloatingWhiteWorld(WhiteMaterials w, System.Random rng)
        {
            // Внутри башни: глыбы в бездне под дорожками и у стен
            var root = new GameObject("InteriorMegastructure").transform;
            for (int i = 0; i < 55; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                float radius = Range(rng, 14f, TowerRadius - 6f);
                Vector3 position = Dir(angle) * radius + Vector3.up * Range(rng, -55f, -7f);
                CreateWhiteChunk(root, "Chunk_" + i, position, Range(rng, 2f, 9f), w, rng);
            }

            // Колонны, растущие из бездны
            for (int i = 0; i < 12; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                float radius = Range(rng, 30f, TowerRadius - 5f);
                float height = Range(rng, 30f, 70f);
                float top = Range(rng, -18f, -4f);
                var column = CreateBlock(PrimitiveType.Cube, "AbyssColumn_" + i, root,
                    Dir(angle) * radius + Vector3.up * (top - height * 0.5f),
                    new Vector3(Range(rng, 3f, 7f), height, Range(rng, 3f, 7f)), w.Pillar, false);
                column.transform.rotation = Quaternion.Euler(0f, Range(rng, 0f, 90f), 0f);
            }

            // Белые кольца в глубине
            CreateWhiteRing(root, "AbyssRing", new Vector3(0f, -26f, 0f), 42f, new Vector3(6f, 0f, -4f), 52,
                new Vector3(4f, 1.2f, 2f), new Vector3(0f, 1.5f, 0f), w, rng);
        }

        private static void CreateWhiteRing(Transform parent, string name, Vector3 center, float radius, Vector3 tilt,
            int segments, Vector3 segmentSize, Vector3 spin, WhiteMaterials w, System.Random rng)
        {
            var ring = new GameObject(name).transform;
            ring.SetParent(parent, false);
            ring.SetPositionAndRotation(center, Quaternion.Euler(tilt));
            AddFloating(ring.gameObject, 0.8f, 0.12f, spin);

            for (int i = 0; i < segments; i++)
            {
                if (rng.NextDouble() < 0.15)
                    continue;

                float angle = i * Mathf.PI * 2f / segments;
                var segment = CreateBlock(PrimitiveType.Cube, "Segment_" + i, ring, Dir(angle) * radius, segmentSize,
                    rng.NextDouble() < 0.06 ? w.Glow : w.Chunk, false);
                segment.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
            }
        }

        private static void CreateWhiteChunk(Transform parent, string name, Vector3 position, float size,
            WhiteMaterials w, System.Random rng)
        {
            var chunk = new GameObject(name).transform;
            chunk.SetParent(parent, false);
            chunk.position = position;
            chunk.rotation = Quaternion.Euler(Range(rng, -12f, 12f), Range(rng, 0f, 360f), Range(rng, -12f, 12f));
            AddFloating(chunk.gameObject, Range(rng, 0.4f, 1.4f), Range(rng, 0.1f, 0.3f),
                new Vector3(Range(rng, -3f, 3f), Range(rng, -6f, 6f), Range(rng, -3f, 3f)));

            CreateBlock(PrimitiveType.Cube, "Core", chunk, Vector3.zero, Vector3.one * size, w.Chunk, false);
            int bits = rng.Next(2, 5);
            for (int b = 0; b < bits; b++)
            {
                var offset = new Vector3(Range(rng, -0.6f, 0.6f), Range(rng, -0.6f, 0.6f), Range(rng, -0.6f, 0.6f)) * size;
                CreateBlock(PrimitiveType.Cube, "Bit", chunk, offset, Vector3.one * (size * Range(rng, 0.25f, 0.6f)), w.Chunk, false);
            }

            double roll = rng.NextDouble();
            if (roll < 0.3)
                CreateBlock(PrimitiveType.Cube, "Slit", chunk, new Vector3(0f, 0f, size * 0.5f + 0.02f),
                    new Vector3(size * 0.15f, size * 0.6f, 0.1f), w.Accent, false);
            else if (roll < 0.42)
                CreateBlock(PrimitiveType.Cube, "GlowLine", chunk, new Vector3(0f, size * 0.5f + 0.02f, 0f),
                    new Vector3(size * 0.8f, 0.1f, 0.12f), w.Glow, false);
        }

        // =====================================================================
        // Снаружи: дорога, площадь, Хранитель, врата
        // =====================================================================

        private static void BuildExterior(WhiteMaterials w, Materials m, System.Random rng, out Transform arrival, out Npc npc)
        {
            var root = new GameObject("Exterior").transform;

            // Дорога над бездной и площадь перед вратами
            // Полы собраны из кусков встык: никаких плоскостей друг на друге — иначе мерцание
            // Мост длиннее назад: героиня выбегает по нему к Башне (IntroDirector.runInDistance)
            BuildSplitFloor(root, "Causeway", new Vector3(0f, 0f, -124f), new Vector2(9f, 76f), w.Floor, w.Glow);
            BuildSplitFloor(root, "Plaza", new Vector3(0f, 0f, -73f), new Vector2(36f, 26f), w.Floor, w.Glow);

            // «Корни» под дорогой и площадью
            for (int i = 0; i < 36; i++)
            {
                bool plaza = i % 3 == 0;
                Vector3 center = plaza
                    ? new Vector3(Range(rng, -16f, 16f), 0f, Range(rng, -84f, -62f))
                    : new Vector3(Range(rng, -3.5f, 3.5f), 0f, Range(rng, -158f, -88f));
                float length = Range(rng, 3f, 14f);
                var rock = CreateBlock(PrimitiveType.Cube, "Root_" + i, root, center + Vector3.up * (-1f - length * 0.5f),
                    new Vector3(Range(rng, 1.5f, 4f), length, Range(rng, 1.5f, 4f)), w.Chunk, false);
                rock.transform.rotation = Quaternion.Euler(Range(rng, -6f, 6f), Range(rng, 0f, 360f), Range(rng, -6f, 6f));
            }

            // Глыбы вдоль дороги
            for (int i = 0; i < 20; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 position = new Vector3(side * Range(rng, 10f, 40f), Range(rng, -25f, 6f), Range(rng, -150f, -70f));
                float size = Range(rng, 1.5f, 6f);
                CreateWhiteChunk(root, "RoadChunk_" + i, KeepClearOfWalkways(position, size), size, w, rng);
            }

            // Каменные стражи по бокам врат
            BuildStatue(root, new Vector3(-14f, 0f, -66f), w);
            BuildStatue(root, new Vector3(14f, 0f, -66f), w);

            arrival = CreateMarker("ArrivalPoint", root, new Vector3(0f, 0f, -130f), Quaternion.identity);

            npc = BuildKeeper(root, new Vector3(5.5f, 0f, -76f), Quaternion.Euler(0f, 200f, 0f), w, m);
            BuildDoor(root, npc, w);
        }

        private static void BuildStatue(Transform parent, Vector3 position, WhiteMaterials w)
        {
            var statue = new GameObject("Statue").transform;
            statue.SetParent(parent, false);
            statue.position = position;
            CreateBlock(PrimitiveType.Cube, "Pedestal", statue, new Vector3(0f, 1.5f, 0f), new Vector3(5f, 3f, 5f), w.Pillar, true);
            CreateBlock(PrimitiveType.Cube, "Robe", statue, new Vector3(0f, 10f, 0f), new Vector3(3.6f, 14f, 3f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cube, "Shoulders", statue, new Vector3(0f, 16.5f, 0f), new Vector3(5.5f, 2.5f, 3.2f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cube, "Head", statue, new Vector3(0f, 19f, 0f), new Vector3(2.4f, 2.6f, 2.4f), w.Pillar, false);
            CreateBlock(PrimitiveType.Cube, "Visor", statue, new Vector3(0f, 19.2f, -1.22f), new Vector3(1.6f, 0.25f, 0.1f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Sword", statue, new Vector3(0f, 9f, -1.7f), new Vector3(0.5f, 13f, 0.3f), w.FloorDark, false);
        }

        private static Npc BuildKeeper(Transform parent, Vector3 position, Quaternion rotation, WhiteMaterials w, Materials m)
        {
            var root = new GameObject("Keeper");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, rotation);

            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 1.5f, 0f);
            collider.height = 3f;
            collider.radius = 0.55f;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            CreateBlock(PrimitiveType.Capsule, "Robe", visual, new Vector3(0f, 1.5f, 0f), new Vector3(1.1f, 1.5f, 1.1f), w.Robe, false);
            CreateBlock(PrimitiveType.Sphere, "Hood", visual, new Vector3(0f, 2.85f, 0f), new Vector3(1f, 1.05f, 1f), w.Robe, false);
            CreateBlock(PrimitiveType.Cube, "Face", visual, new Vector3(0f, 2.8f, 0.45f), new Vector3(0.6f, 0.5f, 0.12f), w.RobeDark, false);
            CreateBlock(PrimitiveType.Cube, "Staff", visual, new Vector3(0.75f, 1.8f, 0.2f), new Vector3(0.12f, 3.6f, 0.12f), w.RobeDark, false);
            CreateBlock(PrimitiveType.Cube, "Lantern", visual, new Vector3(0.75f, 3.7f, 0.2f), new Vector3(0.35f, 0.45f, 0.35f), w.Lantern, false);
            CreateBlobShadow(root.transform, 1.6f, m.BlobShadow);

            var npc = root.AddComponent<Npc>();
            SetString(npc, "speakerName", "Хранитель");
            SetStringArray(npc, "lines", new[]
            {
                "А... ещё один. Давно никто не приходил к Вратам.",
                "Перед тобой Башня. Говорят, её строили, чтобы дотянуться до неба. И небо ответило.",
                "Каждый этаж — целый мир. Огромный, белый, пустой... и у каждого есть свой Страж.",
                "Внутри тебя научат держать удар, уходить рывком и стрелять. Без этого наверху не выжить.",
                "Врата тяжёлые, но откроются тому, кто решился. Иди, путник. Я буду ждать здесь."
            });
            SetStringArray(npc, "repeatLines", new[] { "Врата ждут. Ступай." });
            SetObject(npc, "visual", visual);
            return npc;
        }

        private static void BuildDoor(Transform parent, Npc npc, WhiteMaterials w)
        {
            var root = new GameObject("TowerDoor").transform;
            root.SetParent(parent, false);
            root.position = new Vector3(0f, 0f, DoorZ);

            var leftHinge = new GameObject("LeftHinge").transform;
            leftHinge.SetParent(root, false);
            leftHinge.localPosition = new Vector3(-5f, 0f, 0f);
            BuildDoorLeaf(leftHinge, 2.5f, 1f, w);

            var rightHinge = new GameObject("RightHinge").transform;
            rightHinge.SetParent(root, false);
            rightHinge.localPosition = new Vector3(5f, 0f, 0f);
            BuildDoorLeaf(rightHinge, -2.5f, -1f, w);

            // Свет, который «проливается» на площадь, когда врата открываются
            var spill = CreateBlock(PrimitiveType.Cube, "LightSpill", root, new Vector3(0f, 0.04f, -7f), new Vector3(10f, 0.06f, 14f), w.DoorLight, false);

            var door = root.gameObject.AddComponent<HeavyDoor>();
            SetObject(door, "leftHinge", leftHinge);
            SetObject(door, "rightHinge", rightHinge);
            SetObject(door, "requiredNpc", npc);
            SetObject(door, "innerLight", spill);
            SetFloat(door, "radius", 8f);
        }

        private static void BuildDoorLeaf(Transform hinge, float offsetX, float seamSide, WhiteMaterials w)
        {
            var leaf = new GameObject("Leaf").transform;
            leaf.SetParent(hinge, false);
            leaf.localPosition = new Vector3(offsetX, 0f, 0f);

            CreateBlock(PrimitiveType.Cube, "Slab", leaf, new Vector3(0f, 14f, 0f), new Vector3(5f, 28f, 1.2f), w.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Seam", leaf, new Vector3(2.35f * seamSide, 14f, -0.65f), new Vector3(0.2f, 26f, 0.1f), w.Glow, false);
            for (int i = 1; i <= 3; i++)
                CreateBlock(PrimitiveType.Cube, "Band_" + i, leaf, new Vector3(0f, i * 7f, -0.65f), new Vector3(4.2f, 0.2f, 0.1f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Emblem", leaf, new Vector3(1.4f * seamSide, 14f, -0.68f), new Vector3(1.2f, 1.2f, 0.1f), w.Glow, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        // =====================================================================
        // Внутри: обучение и зал Стража
        // =====================================================================

        private static InteriorRefs BuildInterior(WhiteMaterials w, Materials m, System.Random rng)
        {
            var refs = new InteriorRefs();
            var root = new GameObject("Interior").transform;

            // --- Длинный зал входа (z -60 .. -30)
            BuildSplitFloor(root, "Hall", new Vector3(0f, 0f, -45.5f), new Vector2(16f, 29f), w.Floor, w.Glow);
            for (int i = 0; i < 4; i++)
            {
                float z = -56f + i * 7f;
                foreach (float x in new[] { -10.5f, 10.5f })
                {
                    CreateBlock(PrimitiveType.Cube, "HallPillar", root, new Vector3(x, -9f, z), new Vector3(2.6f, 82f, 2.6f), w.Pillar, false);
                    CreateBlock(PrimitiveType.Cube, "HallCapital", root, new Vector3(x, 32.5f, z), new Vector3(3.6f, 1.5f, 3.6f), w.Pillar, false);
                }
            }

            refs.HallCheckpoint = CreateMarker("Checkpoint_Hall", root, new Vector3(0f, 0f, -56f), Quaternion.identity);
            CreateZone(root, "Zone_Move", new Vector3(0f, 1.5f, -55f), new Vector3(16f, 4f, 6f),
                "Зажми колесо мыши — осмотреться,  C — вернуть камеру", refs.HallCheckpoint);
            CreateZone(root, "Zone_Dash", new Vector3(0f, 1.5f, -42f), new Vector3(16f, 4f, 5f),
                "SPACE — рывок. Во время рывка ты неуязвим — так уходят от атак", null);

            // --- Зал кристаллов (z -31 .. -9)
            CreateBlock(PrimitiveType.Cube, "Melee_Floor", root, new Vector3(0f, -0.5f, -20f), new Vector3(22f, 1f, 22f), w.Floor, true);
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI * 2f / 12f;
                var mark = CreateBlock(PrimitiveType.Cube, "MeleeMark_" + i, root, new Vector3(0f, 0.04f, -20f) + Dir(angle) * 7f,
                    new Vector3(0.12f, 0.08f, 1.6f), w.Glow, false);
                mark.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
            }
            var meleeCheckpoint = CreateMarker("Checkpoint_Melee", root, new Vector3(0f, 0f, -29f), Quaternion.identity);
            CreateZone(root, "Zone_Attack", new Vector3(0f, 1.5f, -29f), new Vector3(22f, 4f, 4f),
                "ЛКМ — удар в сторону курсора. Разбей кристаллы", meleeCheckpoint);

            var crystals = new[]
            {
                BuildTarget(root, "Crystal_1", new Vector3(-5f, 0f, -21f), w.Crystal, w, 30f),
                BuildTarget(root, "Crystal_2", new Vector3(5f, 0f, -23f), w.Crystal, w, 30f),
                BuildTarget(root, "Crystal_3", new Vector3(0f, 0f, -15f), w.Crystal, w, 30f),
            };

            var meleeGate = BuildGate(root, "Gate_Melee", new Vector3(0f, 3f, -8.6f), w);
            var meleeGateLogic = root.gameObject.AddComponent<TargetGate>();
            SetObjectArray(meleeGateLogic, "targets", crystals);
            SetObject(meleeGateLogic, "gate", meleeGate);
            SetString(meleeGateLogic, "clearedHint", "Путь открыт. Дальше — мост");

            // --- Мост и мишени для стрельбы (z -9 .. 11)
            // Мост на 2 см ниже: его конец уходит под пол зала Стража без мерцания
            BuildSplitFloor(root, "Bridge", new Vector3(0f, 0f, 1.8f), new Vector2(4.5f, 21.6f), w.Floor, w.Glow, -0.02f);
            var bridgeCheckpoint = CreateMarker("Checkpoint_Bridge", root, new Vector3(0f, 0f, -6f), Quaternion.identity);
            CreateZone(root, "Zone_Shoot", new Vector3(0f, 1.5f, -6f), new Vector3(4.5f, 4f, 4f),
                "ПКМ — выстрел в сторону курсора. Сбей красные кристаллы у врат Стража", bridgeCheckpoint);

            // Красные кристаллы — по бокам у самых врат Стража, на площадках рядом с мостом (проход свободен)
            Vector3[] spots = { new(-5.2f, 0f, 9.2f), new(5.2f, 0f, 9.2f) };
            var shootTargets = new Health[spots.Length];
            for (int i = 0; i < spots.Length; i++)
            {
                CreateBlock(PrimitiveType.Cube, "TargetPlatform_" + i, root, spots[i] + Vector3.down * 0.3f, new Vector3(3f, 0.6f, 3f), w.Pedestal, true);
                CreateWhiteChunk(root, "TargetRoot_" + i, spots[i] + Vector3.down * 4f, 2.5f, w, rng);
                shootTargets[i] = BuildTarget(root, "ShootTarget_" + i, spots[i], w.GlowWarm, w, 20f);
            }

            refs.EntryGate = BuildGate(root, "Gate_Bridge", new Vector3(0f, 3f, 11.4f), w);
            var bridgeGateLogic = new GameObject("BridgeGateLogic").AddComponent<TargetGate>();
            bridgeGateLogic.transform.SetParent(root, false);
            SetObjectArray(bridgeGateLogic, "targets", shootTargets);
            SetObject(bridgeGateLogic, "gate", refs.EntryGate);
            SetString(bridgeGateLogic, "clearedHint", "Путь открыт. Впереди — зал Стража");

            // --- Зал Стража (круг радиусом 21 вокруг z = 33)
            var hall = new GameObject("BossHall").transform;
            hall.SetParent(root, false);
            hall.position = BossHallCenter;

            var hallFloor = CreateBlock(PrimitiveType.Cylinder, "Floor", hall, new Vector3(0f, -0.5f, 0f),
                new Vector3(BossHallRadius * 2f, 0.5f, BossHallRadius * 2f), w.Floor, false);
            hallFloor.AddComponent<MeshCollider>().sharedMesh = hallFloor.GetComponent<MeshFilter>().sharedMesh;

            for (int i = 0; i < 24; i++)
            {
                float angle = i * Mathf.PI * 2f / 24f;
                var line = CreateBlock(PrimitiveType.Cube, "GlowRing_" + i, hall, Dir(angle) * 15f + Vector3.up * 0.04f,
                    new Vector3(0.12f, 0.08f, 3.4f), w.Glow, false);
                line.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
            }

            // Колонны вокруг зала и невидимый бортик (проёмы под входом и выходом)
            for (int i = 0; i < 12; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / 12f;
                // Колонны у входа (мост) и выхода (к лифту) не ставим: они закрывали обзор и кристаллы
                float degrees = angle * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(degrees, 180f)) < 20f || Mathf.Abs(Mathf.DeltaAngle(degrees, 0f)) < 20f)
                    continue;
                CreateBlock(PrimitiveType.Cube, "HallColumn_" + i, hall, Dir(angle) * (BossHallRadius + 4f) + Vector3.up * -10f,
                    new Vector3(3f, 80f, 3f), w.Pillar, false);
            }

            const int wallSegments = 44;
            for (int i = 0; i < wallSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / wallSegments;
                float degrees = angle * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(degrees, 180f)) < 8f || Mathf.Abs(Mathf.DeltaAngle(degrees, 0f)) < 8f)
                    continue;

                var segment = new GameObject("Wall_" + i);
                segment.transform.SetParent(hall, false);
                segment.transform.localPosition = Dir(angle) * (BossHallRadius + 0.3f) + Vector3.up * 2f;
                segment.transform.localRotation = Quaternion.Euler(0f, degrees, 0f);
                segment.AddComponent<BoxCollider>().size = new Vector3(3.4f, 4f, 0.6f);
            }

            refs.BossCheckpoint = CreateMarker("Checkpoint_Boss", root, BossHallCenter + new Vector3(0f, 0f, -17f), Quaternion.identity);
            CreateZone(root, "Zone_BossHall", BossHallCenter + new Vector3(0f, 1.5f, -19.5f), new Vector3(4.5f, 4f, 3f), "", refs.BossCheckpoint);

            refs.PlayerSpawn = CreateMarker("PlayerSpawn", root, BossHallCenter + new Vector3(0f, 0f, -16f), Quaternion.identity);
            refs.BossSpawn = CreateMarker("BossSpawn", root, BossHallCenter + new Vector3(0f, 0f, 4f), Quaternion.Euler(0f, 180f, 0f));

            // Выход наверх (откроется после победы): мост через проём в стене к лифту (z 53 → 62)
            refs.ExitGate = BuildGate(root, "Gate_Exit", BossHallCenter + new Vector3(0f, 3f, BossHallRadius + 0.2f), w);
            BuildSplitFloor(root, "ExitBridge", new Vector3(0f, 0f, 57.5f), new Vector2(6f, 9f), w.Floor, w.Glow, -0.02f);
            CreateBlock(PrimitiveType.Cube, "ExitRail_W", root, new Vector3(-3.15f, 0f, 58f), new Vector3(0.3f, 2f, 8f), w.Pedestal, true);
            CreateBlock(PrimitiveType.Cube, "ExitRail_E", root, new Vector3(3.15f, 0f, 58f), new Vector3(0.3f, 2f, 8f), w.Pedestal, true);

            return refs;
        }

        /// <summary>Пол из двух половин и светящейся полосы между ними — всё встык, верх на высоте topY.</summary>
        private static void BuildSplitFloor(Transform parent, string name, Vector3 center, Vector2 size,
            Material floor, Material glow, float topY = 0f)
        {
            const float glowWidth = 0.16f;
            float half = (size.x - glowWidth) * 0.5f;
            float y = topY - 0.5f;
            float offset = (glowWidth + half) * 0.5f;

            CreateBlock(PrimitiveType.Cube, name + "_L", parent, new Vector3(center.x - offset, y, center.z), new Vector3(half, 1f, size.y), floor, true);
            CreateBlock(PrimitiveType.Cube, name + "_R", parent, new Vector3(center.x + offset, y, center.z), new Vector3(half, 1f, size.y), floor, true);
            CreateBlock(PrimitiveType.Cube, name + "_Glow", parent, new Vector3(center.x, y, center.z), new Vector3(glowWidth, 1f, size.y), glow, true);
        }

        private static void CreateZone(Transform parent, string name, Vector3 center, Vector3 size, string hint, Transform checkpoint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.AddComponent<BoxCollider>().size = size;
            var zone = go.AddComponent<TutorialZone>();
            SetString(zone, "hint", hint);
            if (checkpoint != null)
                SetObject(zone, "checkpoint", checkpoint);
        }

        private static Health BuildTarget(Transform parent, string name, Vector3 position, Material crystal, WhiteMaterials w, float hp)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.4f, 0f);
            box.size = new Vector3(1.3f, 2.6f, 1.3f);

            CreateBlock(PrimitiveType.Cube, "Pedestal", root.transform, new Vector3(0f, 0.25f, 0f), new Vector3(1.4f, 0.5f, 1.4f), w.Pedestal, false);

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            visual.localPosition = new Vector3(0f, 1.6f, 0f);
            var gem = CreateBlock(PrimitiveType.Cube, "Gem", visual, Vector3.zero, new Vector3(0.9f, 1.6f, 0.9f), crystal, false);
            gem.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);

            var health = root.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", hp);

            var target = root.AddComponent<BreakableTarget>();
            SetObject(target, "visual", visual);
            return health;
        }

        private static Gate BuildGate(Transform parent, string name, Vector3 position, WhiteMaterials w)
        {
            var gate = CreateBlock(PrimitiveType.Cube, name, parent, position, new Vector3(6.5f, 6f, 1f), w.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Glow", gate.transform, new Vector3(0f, 0f, -0.52f), new Vector3(0.9f, 0.04f, 0.05f), w.Glow, false);
            var component = gate.AddComponent<Gate>();
            SetVector3(component, "openOffset", new Vector3(0f, -6.6f, 0f));
            return component;
        }

        // =====================================================================
        // Слизень
        // =====================================================================

        private static BossAttack[] CreateSlimeAttacks()
        {
            string folder = Floor01DataFolder + "/";

            var jump = GetOrCreateAsset<JumpSlamAttack>(folder + "Slime_Jump.asset", a =>
            {
                a.minRange = 3f; a.maxRange = 16f; a.cooldown = 3.4f; a.weight = 1.2f;
                a.telegraphTime = 1.3f; a.activeTime = 0.12f; a.recoveryTime = 1.3f;
                a.damage = 18f; a.shape = AttackShape.Circle; a.radius = 3.4f; a.forwardOffset = 0f;
                a.trackTargetDuringTelegraph = true; a.telegraphTurnSpeed = 220f;
                a.trackPortion = 0.5f; a.jumpStart = 0.55f; a.jumpHeight = 8f; a.maxJumpDistance = 16f;
            });

            var swallow = GetOrCreateAsset<SwallowAttack>(folder + "Slime_Swallow.asset", a =>
            {
                a.minRange = 0f; a.maxRange = 12f; a.cooldown = 9f; a.weight = 1.4f;
                a.telegraphTime = 1.6f; a.activeTime = 0.15f; a.recoveryTime = 1.5f;
                a.damage = 0f; a.shape = AttackShape.Circle; a.radius = 3.2f; a.forwardOffset = 0f;
                a.trackTargetDuringTelegraph = true; a.telegraphTurnSpeed = 220f;
                a.trackPortion = 0.6f; a.jumpStart = 0.62f; a.jumpHeight = 6f; a.maxJumpDistance = 12f;
                a.captureRadius = 3f; a.holdTime = 2.4f; a.tickDamage = 5f; a.spitForce = 16f; a.spitUp = 9f;
            });

            var spit = GetOrCreateAsset<SpitAttack>(folder + "Slime_Spit.asset", a =>
            {
                a.minRange = 5f; a.maxRange = 22f; a.cooldown = 5.5f; a.weight = 1f;
                a.telegraphTime = 0.7f; a.activeTime = 0.1f; a.recoveryTime = 1.3f;
                a.damage = 0f; a.shape = AttackShape.Rectangle; a.width = 9f; a.length = 14f; a.forwardOffset = 2.5f;
                a.trackTargetDuringTelegraph = true; a.telegraphTurnSpeed = 200f;
                a.count = 5; a.spreadAngle = 50f; a.projectileSpeed = 13f; a.projectileDamage = 12f; a.projectileSize = 0.8f;
            });

            var quake = GetOrCreateAsset<BossAttack>(folder + "Slime_Quake.asset", a =>
            {
                a.minRange = 0f; a.maxRange = 7f; a.cooldown = 9f; a.weight = 1.2f;
                a.telegraphTime = 1.2f; a.activeTime = 0.2f; a.recoveryTime = 1.5f;
                a.damage = 22f; a.shape = AttackShape.Circle; a.radius = 8f; a.forwardOffset = 0f;
                a.trackTargetDuringTelegraph = false;
            });

            return new BossAttack[] { jump, swallow, spit, quake };
        }

        private static BossBrain BuildSlime(Vector3 position, Quaternion rotation, WhiteMaterials w, Materials m,
            Mesh roundedCube, BossAttack[] attacks, Transform target)
        {
            var root = new GameObject("Boss_Slime");
            root.transform.SetPositionAndRotation(position, rotation);

            var controller = root.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 2.5f, 0f);
            controller.height = 5f;
            controller.radius = 2.4f;

            var health = root.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", 230f);

            // Тело: опора у земли (масштаб = сжатие/растяжение) → прозрачный желейный куб
            var pivot = new GameObject("BodyPivot").transform;
            pivot.SetParent(root.transform, false);

            var jelly = new GameObject("Jelly");
            jelly.transform.SetParent(pivot, false);
            jelly.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            jelly.transform.localScale = Vector3.one * 5f;
            jelly.AddComponent<MeshFilter>().sharedMesh = roundedCube;
            var jellyRenderer = jelly.AddComponent<MeshRenderer>();
            jellyRenderer.sharedMaterial = w.Jelly;
            jellyRenderer.shadowCastingMode = ShadowCastingMode.Off;

            var core = CreateBlock(PrimitiveType.Cube, "Core", pivot, new Vector3(0f, 2.2f, 0f), Vector3.one * 1.4f, w.Core, false);
            CreateBlock(PrimitiveType.Cube, "Nucleus", core.transform, new Vector3(0f, 0f, 0.52f), Vector3.one * 0.35f, w.GlowWarm, false);
            CreateBlock(PrimitiveType.Cube, "Eye_L", pivot, new Vector3(-0.75f, 3.5f, 2.2f), new Vector3(0.38f, 0.6f, 0.12f), w.Core, false);
            CreateBlock(PrimitiveType.Cube, "Eye_R", pivot, new Vector3(0.75f, 3.5f, 2.2f), new Vector3(0.38f, 0.6f, 0.12f), w.Core, false);

            var shadow = CreateBlock(PrimitiveType.Quad, "GroundShadow", root.transform, new Vector3(0f, 0.03f, 0f),
                new Vector3(5.5f, 5.5f, 1f), m.BlobShadow, false);
            shadow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var circleHitbox = CreateHitboxObject<CapsuleCollider>("Hitbox_Circle", root.transform, Team.Enemy);
            var boxHitbox = CreateHitboxObject<BoxCollider>("Hitbox_Box", root.transform, Team.Enemy);

            var brain = root.AddComponent<BossBrain>();
            SetObject(brain, "circleHitbox", circleHitbox);
            SetObject(brain, "boxHitbox", boxHitbox);
            SetObject(brain, "target", target);
            SetFloat(brain, "moveSpeed", 3.2f);
            SetFloat(brain, "stoppingDistance", 3.8f);
            SetFloat(brain, "minTimeBetweenAttacks", 1.6f); // передышка между атаками

            var so = new SerializedObject(brain);
            var phases = so.FindProperty("phases");
            phases.arraySize = 2;
            FillPhase(phases.GetArrayElementAtIndex(0), "Голод", 1f, 1f, 1f, attacks[0], attacks[1], attacks[2]);
            FillPhase(phases.GetArrayElementAtIndex(1), "Бешенство", 0.5f, 1.15f, 1.12f, attacks[0], attacks[1], attacks[2], attacks[3]);
            so.ApplyModifiedPropertiesWithoutUndo();

            var telegraph = root.AddComponent<TelegraphView>();
            SetObject(telegraph, "outerMaterial", m.TelegraphOuter);
            SetObject(telegraph, "fillMaterial", m.TelegraphFill);

            var slime = root.AddComponent<SlimeController>();
            SetObject(slime, "bodyPivot", pivot);
            SetObject(slime, "jellyRenderer", jellyRenderer);
            SetObject(slime, "core", core.transform);
            SetObject(slime, "groundShadow", shadow.transform);
            SetObject(slime, "blobMaterial", w.JellyBlob);
            SetObject(slime, "blobMesh", roundedCube);

            return brain;
        }

        // =====================================================================
        // Частицы и пост-эффекты
        // =====================================================================

        private static void BuildWhiteParticles(Materials m, WhiteMaterials w)
        {
            var root = new GameObject("Atmosphere").transform;

            // Тёмные пылинки на белом (как в DOSMIC)
            var specks = CreateParticles("Dust_Specks", root, new Vector3(0f, -5f, -20f), m.ParticleSpeck, true);
            ConfigureAmbient(specks, new Vector3(120f, 60f, 160f), 90f, new Vector2(12f, 20f), new Vector2(0.05f, 0.3f),
                new Vector2(0.04f, 0.2f), new Color(0.6f, 0.6f, 0.65f), new Color(0.3f, 0.3f, 0.35f), 0f, 2000, 0.5f);

            var motes = CreateParticles("Glow_Motes", root, new Vector3(0f, 2f, -20f), m.ParticleGlow, true);
            ConfigureAmbient(motes, new Vector3(40f, 10f, 120f), 25f, new Vector2(8f, 14f), new Vector2(0.1f, 0.4f),
                new Vector2(0.04f, 0.1f), new Color(0.7f, 0.85f, 1f), Color.white, -0.03f, 400, 0.6f);

            var abyss = CreateParticles("Smoke_Abyss", root, new Vector3(0f, -28f, 0f), w.Smoke, false);
            ConfigureSmoke(abyss, false, new Vector3(160f, 12f, 160f), 0f, 0f, 5f, new Vector2(25f, 40f),
                new Vector2(25f, 45f), new Color(1f, 1f, 1f, 0.25f), new Color(0.95f, 0.96f, 1f, 0.4f), 220);

            var low = CreateParticles("Smoke_Low", root, new Vector3(0f, -9f, -10f), w.Smoke, false);
            ConfigureSmoke(low, false, new Vector3(120f, 6f, 150f), 0f, 0f, 4f, new Vector2(20f, 30f),
                new Vector2(14f, 24f), new Color(1f, 1f, 1f, 0.18f), new Color(0.95f, 0.96f, 1f, 0.28f), 160);

            var outside = CreateParticles("Smoke_Road", root, new Vector3(0f, -10f, -110f), w.Smoke, false);
            ConfigureSmoke(outside, false, new Vector3(90f, 8f, 90f), 0f, 0f, 3f, new Vector2(20f, 30f),
                new Vector2(15f, 30f), new Color(1f, 1f, 1f, 0.25f), new Color(0.95f, 0.96f, 1f, 0.35f), 120);

            var clouds = CreateParticles("Clouds_Vista", root, new Vector3(-30f, 60f, -180f), w.Smoke, false);
            ConfigureSmoke(clouds, false, new Vector3(300f, 60f, 200f), 0f, 0f, 2f, new Vector2(40f, 60f),
                new Vector2(40f, 80f), new Color(1f, 1f, 1f, 0.1f), new Color(0.95f, 0.96f, 1f, 0.18f), 90);
        }

        private static void SetupFloor01PostProcessing()
        {
            var baseProfile = GetProfile(Floor01ProfilePath, FillFloor01Profile, true);
            var hitProfile = GetProfile(HitProfilePath, FillHitProfile, false);

            CreateVolume("Global Volume (Floor 01)", baseProfile, 0f, false);
            CreateVolume("Hit Flash Volume", hitProfile, 10f, true);

            EnablePostProcessing(GetOrCreateMainCamera());
            EnsureRendererFeature();
        }

        private static void FillFloor01Profile(VolumeProfile profile)
        {
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);

            var color = profile.Add<ColorAdjustments>();
            color.contrast.Override(14f);
            color.saturation.Override(-30f);

            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.8f);
            bloom.scatter.Override(0.75f);

            var split = profile.Add<SplitToning>();
            split.shadows.Override(new Color(0.42f, 0.47f, 0.58f));
            split.highlights.Override(new Color(0.6f, 0.58f, 0.55f));
            split.balance.Override(-10f);

            var motionBlur = profile.Add<MotionBlur>();
            motionBlur.mode.Override(MotionBlurMode.CameraOnly);
            motionBlur.quality.Override(MotionBlurQuality.Medium);
            motionBlur.intensity.Override(0.15f);
            motionBlur.clamp.Override(0.04f);

            profile.Add<ChromaticAberration>().intensity.Override(0.1f);

            var vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.25f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(new Color(0.25f, 0.26f, 0.3f));

            var stylized = profile.Add<StylizedPost>();
            stylized.targetHeight.Override(270);
            stylized.pixelSize.Override(4);
            stylized.pixelMask.Override(0f);
            stylized.colorLevels.Override(20);
            stylized.ditherStrength.Override(1.2f);
            stylized.ditherScale.Override(1);
            stylized.toneMode.Override(ToneMode.Crosshatch);
            stylized.toneScale.Override(4f);
            stylized.toneStrength.Override(0.4f);
            stylized.toneThreshold.Override(0.15f);
            stylized.toneEdgeMask.Override(0.2f);
            stylized.toneColor.Override(new Color(0.12f, 0.12f, 0.15f));
            stylized.scanlines.Override(0.1f);
            stylized.rgbSplit.Override(0f); // сплит только вспышками при ударах
        }

        // =====================================================================
        // Помощники
        // =====================================================================

        private static T GetOrCreateAsset<T>(string path, System.Action<T> setup) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            setup(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void SetBool(Object target, string field, bool value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetString(Object target, string field, string value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetVector3(Object target, string field, Vector3 value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).vector3Value = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetStringArray(Object target, string field, string[] values)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).stringValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObjectArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
