using Adilet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Tools → Isatay → Build Floor 02 (Platform): второй этаж — бесшовное продолжение этажа 1 Адилета.
    ///
    /// Этаж 1 кончается площадкой на крыше нижнего яруса Башни (y = 100.3, z ≈ 54) и Вратами этажа II,
    /// за которыми — второй ярус (радиус 50). Этот этаж стоит в ТЕХ ЖЕ мировых координатах:
    /// герой выходит из Врат в северной стене яруса (z = 50) на мост, мост ведёт на одну большую
    /// платформу над бездной внутри Башни, от неё развилки мостов к другим платформам (IsatayFloor02Layout.cs).
    ///
    /// Всё как на этаже 1: те же материалы (M_F1_*), туман, свет, профиль пост-обработки, игрок TestPlayer,
    /// камера TopDownCamera, HUD, ScreenFx, падение в бездну. Файлы Адилета не меняются:
    /// материалы берутся только для чтения, профили копируются в Isatay/Settings.
    /// Сцена пересоздаётся целиком — правки делай здесь, а не в сцене.
    /// </summary>
    public static partial class IsatayFloor02Builder
    {
        private const string Root = "Assets/_Project/Isatay";
        private const string SettingsFolder = Root + "/Settings";
        private const string ProfilePath = SettingsFolder + "/Isatay_Floor02Profile.asset";
        private const string HitProfilePath = SettingsFolder + "/Isatay_Floor02HitProfile.asset";

        private const string MaterialsFolder = Root + "/Art/Materials/Floor02";
        private const string AdiletRoot = "Assets/_Project/Adilet";
        private const string AdiletMaterials = AdiletRoot + "/Art/Materials/";
        private const string AdiletFloorProfile = AdiletRoot + "/Settings/Adilet_Floor01Profile.asset";
        private const string AdiletSprites = AdiletRoot + "/Art/Sprites";
        private const string VelaPrefabPath = Root + "/Prefabs/Vela.prefab";
        private const float VelaScale = 1.6f;   // как у Адилета (VelaHeroBuilder)
        private const string AdiletHitProfile = AdiletRoot + "/Settings/Adilet_HitFlashProfile.asset";

        // Координаты продолжают этаж 1 (центр Башни в 0,0,0)
        private const float FloorY = 100.3f;            // высота прибытия лифта
        private const float TierRadius = 50f;            // второй ярус Башни (Tier_1 у Адилета)
        private const float GateZ = 50.5f;               // Врата в северной стене яруса
        private const float BridgeHalfWidth = 4f;
        private const float BridgeSouthZ = 39.6f;         // край платформы при |x| = 4
        private static readonly Vector3 PlatformCenter = new(0f, FloorY, 22f);
        private const float PlatformRadius = 18f;
        private static readonly Vector3 SpawnPoint = new(0f, FloorY, 46.5f);
        private static readonly Color Fog = new(0.8f, 0.82f, 0.86f);

        private struct Mats
        {
            public Material Floor, FloorDark, Wall, Pillar, Accent, Chunk, Glow, DoorLeaf, DoorLight, Lantern, GateGlow, GateLantern, BossDoor;
            public Material Player, PlayerGlow, BlobShadow, TrailSlash, TrailDash;
            public Material Speck, GlowParticle, Smoke, DustPuff;
            public Material FxGlow, FxOverlay, Ghost, Crystal, GlowRed;
        }

        [MenuItem("Tools/Isatay/Build Floor 02 (Platform)", false, 20)]
        public static void BuildFloor02()
        {
            if (UniversalRenderPipeline.asset == null)
            {
                Debug.LogError("[Isatay] URP не активен.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (!LoadMaterials(out var m))
                return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var rng = new System.Random(202);

            SetupAtmosphere();
            BuildTierWall(m);
            var portal = BuildGate(m, out var portalLight);
            BuildBridge(m);
            var checkpoints = BuildPlatforms(m);
            var puzzleTarget = BuildPuzzleAndBossGate(checkpoints, m);
            BuildAbyss(m, rng);
            BuildParticles(m);
            BuildImpactVfx(m);

            var spawn = CreateMarker("Spawn_Floor02", null, SpawnPoint, Quaternion.Euler(0f, 180f, 0f));
            var player = BuildPlayer(spawn.position, spawn.rotation, m, out var topDown);

            DressAsVela(player, m);
            BuildGhosts(m);
            BuildFlyuger(puzzleTarget, player.transform);
            BuildSpiderBoss(m, player);

            // Системы — как на этаже 1: HUD «под эффекты», портрет героини, музыка
            var hud = new GameObject("GameHud");
            var hudComponent = hud.AddComponent<GameHud>();
            SetObject(hudComponent, "uiStylizeShader", Shader.Find("Hidden/Adilet/UiStylize"));
            var portrait = hud.AddComponent<HeroPortrait>();
            SetObjectArray(portrait, "frames", LoadPortraitFrames());

            var music = new GameObject("Music");
            music.AddComponent<AudioSource>();
            var musicPlayer = music.AddComponent<MusicPlayer>();
            SetFloat(musicPlayer, "fadeInTime", 1.5f); // музыка этажа 1 оборвалась на белом — быстро возвращаем
            var fx = new GameObject("ScreenFx");
            fx.AddComponent<Volume>();
            fx.AddComponent<ScreenFx>();
            new GameObject("UpgradeCardsUI").AddComponent<UpgradeCardsUI>(); // панель ОЗ и взятых даров

            // Игровой HUD Адилета (ОЗ, души, дары, полоса босса) — экземпляр префаба, см. BuildGameplayHudPrefab
            PrefabUtility.InstantiatePrefab(BuildGameplayHudPrefab());

            // Дар душ: собранные души → по Tab выбор из трёх карточек (набор даров Адилета)
            var soulGifts = new GameObject("SoulGifts").AddComponent<SoulGifts>();
            SetObjectArray(soulGifts, "upgradePool", LoadAdiletUpgrades());

            var respawn = new GameObject("FallRespawn").AddComponent<FallRespawn>();
            SetObject(respawn, "player", player);
            SetObject(respawn, "defaultCheckpoint", spawn);
            SetFloat(respawn, "killY", FloorY - 15f);

            // Упала — возвращаемся на последнюю платформу, где стояли
            var tracker = new GameObject("Floor02Checkpoints").AddComponent<Floor02Checkpoints>();
            var radii = new float[Pads.Length];
            var centers = new Transform[Pads.Length];
            for (int i = 0; i < Pads.Length; i++)
            {
                radii[i] = Pads[i].Radius;
                centers[i] = checkpoints[i].parent;
            }
            SetObjectArray(tracker, "padCenters", centers);
            SetObjectArray(tracker, "checkpoints", checkpoints);
            SetFloatArray(tracker, "padRadii", radii);

            var arrival = new GameObject("Floor02Arrival").AddComponent<Floor02Arrival>();
            SetObject(arrival, "player", player);
            SetObject(arrival, "gameplayCamera", topDown);
            SetObject(arrival, "portal", portal);
            SetObject(arrival, "portalLight", portalLight);

            SetupPostProcessing();
            MarkCarryRoots(scene); // героиня, камера, HUD, свет — едут лифтом на этаж 3

            EditorSceneManager.SaveScene(scene, Floor02Link.ScenePath);
            Selection.activeGameObject = arrival.gameObject;
            Debug.Log("[Isatay] Этаж 2 собран: " + Floor02Link.ScenePath +
                      ". Играть с начала: Adilet_Floor01 → лифт → Врата этажа II; или сразу Play в этой сцене.");
        }

        // =====================================================================
        // Материалы и атмосфера (как у Адилета, только чтение)
        // =====================================================================

        private static bool LoadMaterials(out Mats m)
        {
            bool ok = true;
            Material Get(string name)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AdiletMaterials + name + ".mat");
                if (mat == null)
                {
                    Debug.LogError($"[Isatay] Нет материала {name} в папке Адилета. Собери этаж 1: Tools/Adilet/Build Floor 01.");
                    ok = false;
                }
                return mat;
            }

            m = new Mats
            {
                Floor = Get("M_F1_Floor"),
                FloorDark = Get("M_F1_FloorDark"),
                Wall = Get("M_F1_Wall"),
                Pillar = Get("M_F1_Pillar"),
                Accent = Get("M_F1_Accent"),
                Chunk = Get("M_F1_Chunk"),
                Glow = Get("M_F1_Glow"),
                DoorLeaf = Get("M_F1_DoorLeaf"),
                DoorLight = Get("M_F1_DoorLight"),
                Lantern = Get("M_F1_Lantern"),
                Player = Get("M_F1_Player"),
                PlayerGlow = Get("M_Player_Glow"),
                BlobShadow = Get("M_BlobShadow"),
                TrailSlash = Get("M_Trail_Slash"),
                TrailDash = Get("M_Trail_Dash"),
                Speck = Get("M_Particle_Speck"),
                GlowParticle = Get("M_Particle_Glow"),
                Smoke = Get("M_F1_Smoke"),
                DustPuff = Get("M_DustPuff"),
                FxGlow = Get("M_FX_Glow"),
                FxOverlay = Get("M_FX_GlowOverlay"),
                Ghost = Get("M_FX_Ghost"),
                Crystal = Get("M_F1_Crystal"),
                GlowRed = Get("M_F1_GlowRed"),
            };
            if (ok)
            {
                // Камера стоит за спиной героя — у Врат она снаружи кольца стен.
                // У Адилета стена растворяется в 11 м от камеры; здесь нужна копия с радиусом побольше.
                // Врата Стража — посреди этажа, камера подходит к ним вплотную: без растворения
                m.BossDoor = FadedCopy(m.DoorLeaf, "M_F2_BossDoor", 0f);
                m.Wall = FadedCopy(m.Wall, "M_F2_Wall", 26f);
                m.DoorLeaf = FadedCopy(m.DoorLeaf, "M_F2_DoorLeaf", 24f);
                // Светящиеся детали Врат тоже у самой камеры
                m.GateGlow = FadedCopy(m.Glow, "M_F2_GateGlow", 24f);
                m.GateLantern = FadedCopy(m.Lantern, "M_F2_GateLantern", 24f);
            }
            return ok;
        }

        private static Material FadedCopy(Material source, string name, float fadeDistance)
        {
            EnsureFolder(MaterialsFolder);
            string path = MaterialsFolder + "/" + name + ".mat";
            CopyAssetKeepGuid(AssetDatabase.GetAssetPath(source), path);
            var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
            copy.SetFloat("_CameraFadeDistance", fadeDistance);
            copy.SetFloat("_CameraFadeRange", 4f);
            EditorUtility.SetDirty(copy);
            return copy;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        private static void SetupAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.007f;
            RenderSettings.fogColor = Fog;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.9f, 0.91f, 0.95f);
            RenderSettings.ambientEquatorColor = new Color(0.68f, 0.7f, 0.75f);
            RenderSettings.ambientGroundColor = new Color(0.4f, 0.41f, 0.45f);

            var camera = Camera.main;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Fog;
            camera.farClipPlane = 1200f;

            var sun = Object.FindAnyObjectByType<Light>();
            if (sun != null)
            {
                sun.color = new Color(1f, 0.97f, 0.93f);
                sun.intensity = 1.15f;
                sun.shadows = LightShadows.None;
                sun.transform.rotation = Quaternion.Euler(50f, -40f, 0f);
            }
        }

        // =====================================================================
        // Геометрия
        // =====================================================================

        /// <summary>Внутренняя стена второго яруса: кольцо радиусом 50, проём под Врата на севере.</summary>
        private static void BuildTierWall(Mats m)
        {
            var root = new GameObject("TierWall").transform;
            const int segments = 64;
            const float bottom = FloorY - 50f, top = FloorY + 60f;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                float degrees = angle * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(degrees, 0f)) < 5f)
                    continue; // проём под Врата

                var segment = CreateBlock(PrimitiveType.Cube, "Wall_" + i, root,
                    Dir(angle) * (TierRadius + 1.5f) + Vector3.up * ((top + bottom) * 0.5f),
                    new Vector3(5.3f, top - bottom, 3f), m.Wall, false);
                segment.transform.rotation = Quaternion.Euler(0f, degrees, 0f);

                if (i % 4 == 0) // светящиеся щели-окна по стене
                {
                    var slit = CreateBlock(PrimitiveType.Cube, "Slit", root,
                        Dir(angle) * (TierRadius - 0.05f) + Vector3.up * (FloorY + 8f + (i % 3) * 9f),
                        new Vector3(0.5f, 5f, 0.1f), i % 8 == 0 ? m.Glow : m.Accent, false);
                    slit.transform.rotation = Quaternion.Euler(0f, degrees, 0f);
                }
            }

            // Стена над и под проёмом Врат
            CreateBlock(PrimitiveType.Cube, "GateWall_Top", root, new Vector3(0f, (FloorY + 10.2f + top) * 0.5f, TierRadius + 1.5f),
                new Vector3(9.5f, top - FloorY - 10.2f, 3f), m.Wall, false);
            CreateBlock(PrimitiveType.Cube, "GateWall_Bottom", root, new Vector3(0f, (bottom + FloorY - 1.5f) * 0.5f, TierRadius + 1.5f),
                new Vector3(9.5f, FloorY - 1.5f - bottom, 3f), m.Wall, false);
            CreateBlock(PrimitiveType.Cube, "GateWall_W", root, new Vector3(-4f, FloorY + 4.5f, TierRadius + 1.5f),
                new Vector3(1.5f, 12f, 3f), m.Wall, false);
            CreateBlock(PrimitiveType.Cube, "GateWall_E", root, new Vector3(4f, FloorY + 4.5f, TierRadius + 1.5f),
                new Vector3(1.5f, 12f, 3f), m.Wall, false);

            // Кольцевой карниз — «пол» яруса у стен, уходит в дымку
            for (int i = 0; i < 32; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / 32;
                if (Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, 0f)) < 8f)
                    continue;
                var ledge = CreateBlock(PrimitiveType.Cube, "Ledge_" + i, root,
                    Dir(angle) * (TierRadius - 1.5f) + Vector3.up * (FloorY - 6f),
                    new Vector3(10.2f, 1.2f, 3f), m.FloorDark, false);
                ledge.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }
        }

        /// <summary>Внутренняя сторона Врат этажа II: те же тёмные пилоны и белое сияние, что снаружи.</summary>
        private static Transform BuildGate(Mats m, out Transform portalLight)
        {
            var root = new GameObject("Gate_Floor02").transform;
            float y = FloorY;
            float face = GateZ - 0.62f;

            CreateBlock(PrimitiveType.Cube, "Pylon_W", root, new Vector3(-2.6f, y + 4.5f, GateZ), new Vector3(1.2f, 9f, 1.2f), m.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Pylon_E", root, new Vector3(2.6f, y + 4.5f, GateZ), new Vector3(1.2f, 9f, 1.2f), m.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Lintel", root, new Vector3(0f, y + 9.6f, GateZ), new Vector3(6.6f, 1.2f, 1.4f), m.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Trim_W", root, new Vector3(-1.95f, y + 4.5f, face), new Vector3(0.12f, 9f, 0.08f), m.GateGlow, false);
            CreateBlock(PrimitiveType.Cube, "Trim_E", root, new Vector3(1.95f, y + 4.5f, face), new Vector3(0.12f, 9f, 0.08f), m.GateGlow, false);
            CreateBlock(PrimitiveType.Cube, "Trim_T", root, new Vector3(0f, y + 8.95f, face - 0.1f), new Vector3(4f, 0.12f, 0.08f), m.GateGlow, false);
            var radiance = CreateBlock(PrimitiveType.Cube, "Radiance", root, new Vector3(0f, y + 4.45f, GateZ), new Vector3(4f, 8.9f, 0.1f), m.DoorLight, false);

            // Фонари у Врат
            CreateBlock(PrimitiveType.Cube, "Lantern_W", root, new Vector3(-3.6f, y + 1.2f, GateZ - 1.6f), Vector3.one * 0.4f, m.GateLantern, false);
            CreateBlock(PrimitiveType.Cube, "Lantern_E", root, new Vector3(3.6f, y + 1.2f, GateZ - 1.6f), Vector3.one * 0.4f, m.GateLantern, false);

            // Назад во Врата не пройти
            AddInvisibleWall(root, "Block_Gate", new Vector3(0f, y + 1.5f, GateZ - 0.3f), new Vector3(BridgeHalfWidth * 2f, 3f, 0.3f));

            portalLight = radiance.transform;
            return CreateMarker("PortalCenter", root, new Vector3(0f, y + 3f, GateZ), Quaternion.identity);
        }

        /// <summary>Мост от Врат к платформе.</summary>
        private static void BuildBridge(Mats m)
        {
            var root = new GameObject("Bridge").transform;
            float length = GateZ - BridgeSouthZ;
            float midZ = (GateZ + BridgeSouthZ) * 0.5f;

            // На 2 см ниже платформы: на стыке нет совпадающих плоскостей (z-fighting / полосы SSAO)
            CreateBlock(PrimitiveType.Cube, "Deck", root, new Vector3(0f, FloorY - 0.77f, midZ),
                new Vector3(BridgeHalfWidth * 2f, 1.5f, length), m.Floor, true);
            CreateBlock(PrimitiveType.Cube, "Edge_W", root, new Vector3(-BridgeHalfWidth - 0.2f, FloorY - 0.9f, midZ),
                new Vector3(0.4f, 1.6f, length), m.FloorDark, false);
            CreateBlock(PrimitiveType.Cube, "Edge_E", root, new Vector3(BridgeHalfWidth + 0.2f, FloorY - 0.9f, midZ),
                new Vector3(0.4f, 1.6f, length), m.FloorDark, false);
            CreateBlock(PrimitiveType.Cube, "GlowLine_W", root, new Vector3(-BridgeHalfWidth + 0.3f, FloorY + 0.02f, midZ),
                new Vector3(0.1f, 0.04f, length - 1f), m.Glow, false);
            CreateBlock(PrimitiveType.Cube, "GlowLine_E", root, new Vector3(BridgeHalfWidth - 0.3f, FloorY + 0.02f, midZ),
                new Vector3(0.1f, 0.04f, length - 1f), m.Glow, false);

            // Опоры уходят в бездну
            foreach (float x in new[] { -BridgeHalfWidth + 0.6f, BridgeHalfWidth - 0.6f })
                CreateBlock(PrimitiveType.Cube, "Strut", root, new Vector3(x, FloorY - 21.5f, midZ), new Vector3(0.8f, 40f, 0.8f), m.Pillar, false);
        }

        /// <summary>Бездна внутри Башни под платформой и парящие глыбы — фон, как на этаже 1.</summary>
        private static void BuildAbyss(Mats m, System.Random rng)
        {
            var root = new GameObject("Abyss").transform;

            for (int i = 0; i < 40; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                float radius = Range(rng, 8f, TierRadius - 6f);
                Vector3 position = Dir(angle) * radius + Vector3.up * (FloorY + Range(rng, -55f, -10f));
                float size = Range(rng, 2f, 8f);
                if (IsNearWalkway(position, size))
                    continue;
                CreateChunk(root, "Chunk_" + i, position, size, m, rng);
            }

            // Глыбы выше платформы, у стен — масштаб яруса
            for (int i = 0; i < 12; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                if (Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, 0f)) < 30f)
                    angle += Mathf.PI; // не загораживать Врата и камеру за спиной героя
                Vector3 position = Dir(angle) * Range(rng, 32f, TierRadius - 5f) + Vector3.up * (FloorY + Range(rng, 8f, 45f));
                float size = Range(rng, 3f, 7f);
                if (IsNearWalkway(position, size))
                    continue;
                CreateChunk(root, "HighChunk_" + i, position, size, m, rng);
            }

            // Колонны из бездны
            for (int i = 0; i < 10; i++)
            {
                float angle = (i + Range(rng, 0f, 0.5f)) * Mathf.PI * 2f / 10f;
                float height = Range(rng, 30f, 60f);
                float top = FloorY + Range(rng, -16f, -5f);
                float width = Range(rng, 3f, 6f);
                Vector3 columnTop = Dir(angle) * Range(rng, 26f, TierRadius - 6f) + Vector3.up * top;
                if (IsNearWalkway(columnTop, width))
                    continue;
                var column = CreateBlock(PrimitiveType.Cube, "AbyssColumn_" + i, root,
                    columnTop + Vector3.down * (height * 0.5f),
                    new Vector3(width, height, width), m.Pillar, false);
                column.transform.rotation = Quaternion.Euler(0f, Range(rng, 0f, 90f), 0f);
            }

            // Белое кольцо в глубине
            var ring = new GameObject("AbyssRing").transform;
            ring.SetParent(root, false);
            ring.SetPositionAndRotation(new Vector3(0f, FloorY - 24f, 15f), Quaternion.Euler(5f, 0f, -4f));
            AddFloating(ring.gameObject, 0.8f, 0.12f, new Vector3(0f, 1.5f, 0f));
            for (int i = 0; i < 44; i++)
            {
                if (rng.NextDouble() < 0.15)
                    continue;
                float angle = i * Mathf.PI * 2f / 44f;
                var segment = CreateBlock(PrimitiveType.Cube, "Segment_" + i, ring, Dir(angle) * 32f,
                    new Vector3(4f, 1.2f, 2f), rng.NextDouble() < 0.08 ? m.Glow : m.Chunk, false);
                segment.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
            }
        }

        private static void CreateChunk(Transform parent, string name, Vector3 position, float size, Mats m, System.Random rng)
        {
            var chunk = new GameObject(name).transform;
            chunk.SetParent(parent, false);
            chunk.position = position;
            chunk.rotation = Quaternion.Euler(Range(rng, -12f, 12f), Range(rng, 0f, 360f), Range(rng, -12f, 12f));
            AddFloating(chunk.gameObject, Range(rng, 0.4f, 1.4f), Range(rng, 0.1f, 0.3f),
                new Vector3(Range(rng, -3f, 3f), Range(rng, -6f, 6f), Range(rng, -3f, 3f)));

            CreateBlock(PrimitiveType.Cube, "Core", chunk, Vector3.zero, Vector3.one * size, m.Chunk, false);
            int bits = rng.Next(2, 5);
            for (int b = 0; b < bits; b++)
            {
                var offset = new Vector3(Range(rng, -0.6f, 0.6f), Range(rng, -0.6f, 0.6f), Range(rng, -0.6f, 0.6f)) * size;
                CreateBlock(PrimitiveType.Cube, "Bit", chunk, offset, Vector3.one * (size * Range(rng, 0.25f, 0.6f)), m.Chunk, false);
            }

            double roll = rng.NextDouble();
            if (roll < 0.3)
                CreateBlock(PrimitiveType.Cube, "Slit", chunk, new Vector3(0f, 0f, size * 0.5f + 0.02f),
                    new Vector3(size * 0.15f, size * 0.6f, 0.1f), m.Accent, false);
            else if (roll < 0.42)
                CreateBlock(PrimitiveType.Cube, "GlowLine", chunk, new Vector3(0f, size * 0.5f + 0.02f, 0f),
                    new Vector3(size * 0.8f, 0.1f, 0.12f), m.Glow, false);
        }

        // =====================================================================
        // Частицы (значения — как на этаже 1)
        // =====================================================================

        private static void BuildParticles(Mats m, float baseY = FloorY)
        {
            var root = new GameObject("Atmosphere").transform;
            var specks = CreateParticles("Dust_Specks", root, new Vector3(0f, baseY - 5f, 25f), m.Speck, true);
            ConfigureAmbient(specks, new Vector3(100f, 50f, 100f), 80f, new Vector2(12f, 20f), new Vector2(0.05f, 0.3f),
                new Vector2(0.04f, 0.2f), new Color(0.6f, 0.6f, 0.65f), new Color(0.3f, 0.3f, 0.35f), 0f, 2000, 0.5f);

            var motes = CreateParticles("Glow_Motes", root, new Vector3(0f, baseY + 2f, 25f), m.GlowParticle, true);
            ConfigureAmbient(motes, new Vector3(50f, 10f, 60f), 25f, new Vector2(8f, 14f), new Vector2(0.1f, 0.4f),
                new Vector2(0.04f, 0.1f), new Color(0.7f, 0.85f, 1f), Color.white, -0.03f, 400, 0.6f);

            var abyss = CreateParticles("Smoke_Abyss", root, new Vector3(0f, baseY - 30f, 0f), m.Smoke, false);
            ConfigureSmoke(abyss, new Vector3(100f, 12f, 100f), 5f, new Vector2(25f, 40f), new Vector2(25f, 45f),
                new Color(1f, 1f, 1f, 0.25f), new Color(0.95f, 0.96f, 1f, 0.4f), 220);

            var low = CreateParticles("Smoke_Low", root, new Vector3(0f, baseY - 10f, 0f), m.Smoke, false);
            ConfigureSmoke(low, new Vector3(95f, 6f, 95f), 4f, new Vector2(20f, 30f), new Vector2(14f, 24f),
                new Color(1f, 1f, 1f, 0.18f), new Color(0.95f, 0.96f, 1f, 0.28f), 160);
        }

        private static void BuildImpactVfx(Mats m)
        {
            var root = new GameObject("ImpactVfx");

            var sparks = CreateParticles("Sparks", root.transform, Vector3.zero, m.GlowParticle, true);
            {
                var main = sparks.main;
                main.startSpeed = 0f;
                main.startLifetime = 0.4f;
                main.startSize = 0.1f;
                main.gravityModifier = 1.6f;
                main.maxParticles = 800;
                main.startRotation3D = true;
                main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var emission = sparks.emission;
                emission.rateOverTime = 0f;
                var shape = sparks.shape;
                shape.enabled = false;
                var size = sparks.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));
                var limit = sparks.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.drag = 1.5f;
            }

            var dust = CreateParticles("DustPuffs", root.transform, Vector3.zero, m.DustPuff, false);
            {
                var main = dust.main;
                main.startSpeed = 0f;
                main.startLifetime = 1f;
                main.startSize = 1f;
                main.gravityModifier = -0.05f;
                main.maxParticles = 400;
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var emission = dust.emission;
                emission.rateOverTime = 0f;
                var shape = dust.shape;
                shape.enabled = false;
                var size = dust.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.5f)));
                var color = dust.colorOverLifetime;
                color.enabled = true;
                color.color = new ParticleSystem.MinMaxGradient(FadeGradient(0.05f, 0.4f));
                var limit = dust.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.drag = 2f;
            }

            var vfx = root.AddComponent<ImpactVfx>();
            SetObject(vfx, "sparks", sparks);
            SetObject(vfx, "dust", dust);
        }

        private static ParticleSystem CreateParticles(string name, Transform parent, Vector3 localPosition, Material material, bool meshCubes)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (meshCubes)
            {
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.sortMode = ParticleSystemSortMode.Distance;
            }

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            return ps;
        }

        private static void ConfigureAmbient(ParticleSystem ps, Vector3 box, float rate, Vector2 lifetime, Vector2 speed,
            Vector2 size, Color colorA, Color colorB, float gravity, int maxParticles, float noiseStrength)
        {
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
            main.gravityModifier = gravity;
            main.maxParticles = maxParticles;
            main.prewarm = true;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = box;
            shape.randomDirectionAmount = 1f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0f), new Keyframe(0.15f, 1f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0f)));

            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.separateAxes = true;
            rotation.x = new ParticleSystem.MinMaxCurve(-1f, 1f);
            rotation.y = new ParticleSystem.MinMaxCurve(-1f, 1f);
            rotation.z = new ParticleSystem.MinMaxCurve(-1f, 1f);

            var noise = ps.noise;
            noise.enabled = noiseStrength > 0f;
            noise.strength = noiseStrength;
            noise.frequency = 0.15f;
            noise.scrollSpeed = 0.05f;
            noise.quality = ParticleSystemNoiseQuality.Medium;
        }

        private static void ConfigureSmoke(ParticleSystem ps, Vector3 box, float rate, Vector2 lifetime, Vector2 size,
            Color colorA, Color colorB, int maxParticles)
        {
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.maxParticles = maxParticles;
            main.prewarm = true;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = box;
            shape.randomDirectionAmount = 1f;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(FadeGradient(0.2f, 0.7f));

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(1f, 1.25f)));

            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        }

        private static Gradient FadeGradient(float fadeInEnd, float fadeOutStart)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeInEnd),
                    new GradientAlphaKey(1f, fadeOutStart), new GradientAlphaKey(0f, 1f)
                });
            return gradient;
        }

        // =====================================================================
        // Игрок и камера — тот же TestPlayer, что на этаже 1
        // =====================================================================

        private static TestPlayer BuildPlayer(Vector3 position, Quaternion rotation, Mats m, out TopDownCamera topDown, float yaw = 180f)
        {
            var root = new GameObject("TestPlayer");
            root.transform.SetPositionAndRotation(position, rotation);

            var controller = root.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 1f, 0f);
            controller.height = 2f;
            controller.radius = 0.4f;

            var health = root.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Player);
            SetFloat(health, "maxHealth", 100f);

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            CreateBlock(PrimitiveType.Capsule, "Body", visual, new Vector3(0f, 0.6f, 0f), new Vector3(0.7f, 0.6f, 0.7f), m.Player, false);
            CreateBlock(PrimitiveType.Sphere, "Head", visual, new Vector3(0f, 1.5f, 0f), new Vector3(0.95f, 0.95f, 0.95f), m.Player, false);
            CreateBlock(PrimitiveType.Cube, "Visor", visual, new Vector3(0f, 1.5f, 0.44f), new Vector3(0.6f, 0.16f, 0.12f), m.PlayerGlow, false);

            var shadow = CreateBlock(PrimitiveType.Quad, "BlobShadow", root.transform, new Vector3(0f, 0.025f, 0f),
                new Vector3(1.4f, 1.4f, 1f), m.BlobShadow, false);
            shadow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var shadowRenderer = shadow.GetComponent<Renderer>();
            shadowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            shadowRenderer.receiveShadows = false;

            var hitboxGo = new GameObject("Hitbox");
            hitboxGo.transform.SetParent(root.transform, false);
            hitboxGo.transform.localPosition = new Vector3(0f, 1f, 1f);
            var box = hitboxGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(2.4f, 1.4f, 1.8f);
            var rb = hitboxGo.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var hitbox = hitboxGo.AddComponent<Hitbox>();
            SetEnum(hitbox, "ownerTeam", (int)Team.Player);

            var slashPivot = new GameObject("SlashPivot").transform;
            slashPivot.SetParent(root.transform, false);
            slashPivot.localPosition = new Vector3(0f, 1f, 0f);
            var slashTip = new GameObject("SlashTip").transform;
            slashTip.SetParent(slashPivot, false);
            slashTip.localPosition = new Vector3(0f, 0f, 1.5f);
            var slashTrail = CreateTrail(slashTip.gameObject, m.TrailSlash, 0.18f, 0.55f);

            var dashGo = new GameObject("DashTrail");
            dashGo.transform.SetParent(root.transform, false);
            dashGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            var dashTrail = CreateTrail(dashGo, m.TrailDash, 0.25f, 0.9f);

            var player = root.AddComponent<TestPlayer>();
            SetObject(player, "hitbox", hitbox);
            SetObject(player, "visual", visual);
            SetObject(player, "slashPivot", slashPivot);
            SetObject(player, "slashTrail", slashTrail);
            SetObject(player, "dashTrail", dashTrail);
            SetObject(player, "projectileMaterial", m.PlayerGlow);
            SetObject(player, "projectileTrailMaterial", m.TrailDash);

            // Камера: как после лифта на этаже 1 — смотрит на юг (поворот 180°)
            var camera = Camera.main;
            topDown = camera.gameObject.AddComponent<TopDownCamera>();
            const float pitch = 40f, distance = 18f;
            SetObject(topDown, "target", root.transform);
            SetFloat(topDown, "yaw", yaw);
            SetFloat(topDown, "pitch", pitch);
            SetFloat(topDown, "distance", distance);

            var cameraRotation = Quaternion.Euler(pitch, yaw, 0f);
            camera.transform.SetPositionAndRotation(position + Vector3.up - cameraRotation * Vector3.forward * distance, cameraRotation);
            camera.fieldOfView = 35f;
            return player;
        }

        /// <summary>
        /// Вела вместо капсулы — так же, как на этаже 1 (Adilet VelaHeroBuilder.DressAsVela):
        /// префаб в Visual (×1.6), VelaAnimator выключен (анимациями управляет TestPlayer), дуло для пуль, супер-атака на Q.
        /// </summary>
        private static void DressAsVela(TestPlayer player, Mats m)
        {
            var laser = player.gameObject.AddComponent<VelaSuperLaser>();
            SetObject(laser, "glowMaterial", m.FxGlow);
            SetObject(laser, "overlayMaterial", m.FxOverlay);
            // Ульта — как на этаже 1: по Q, с перезарядкой (полоску рисует сам лазер)

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VelaPrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning("[Isatay] Нет " + VelaPrefabPath + " — герой остаётся капсулой. Сначала Tools → Isatay → Setup Vela Character.");
                return;
            }

            var visual = player.transform.Find("Visual");
            for (int i = visual.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(visual.GetChild(i).gameObject);

            var vela = (GameObject)PrefabUtility.InstantiatePrefab(prefab, visual);
            vela.name = "Vela";
            var controller = player.GetComponent<CharacterController>();
            vela.transform.localPosition = new Vector3(0f, -controller.skinWidth, 0f);
            vela.transform.localRotation = Quaternion.identity;
            vela.transform.localScale = Vector3.one * VelaScale;

            var driver = vela.GetComponent<VelaAnimator>();
            if (driver != null)
                driver.enabled = false;

            var animator = vela.GetComponent<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            Transform muzzle = null;
            foreach (var t in vela.GetComponentsInChildren<Transform>(true))
                if (t.name == "Muzzle")
                    muzzle = t;

            SetObject(player, "animator", animator);
            SetObject(player, "muzzle", muzzle);

            var blob = player.transform.Find("BlobShadow");
            if (blob != null)
                blob.localScale = new Vector3(1.8f, 1.8f, 1f);
        }

        private const string GameplayHudPrefabPath = Root + "/Prefabs/UI/GameplayHud_Floor02.prefab";
        private const string AdiletUpgradesFolder = AdiletRoot + "/Data/Upgrades";

        /// <summary>
        /// Префаб HUD этажа 2: только компонент Adilet.GameplayHud и имя босса. Пересобирается при каждой сборке
        /// этажа из свежего компонента — поэтому код и значения по умолчанию у Адилета подтягиваются сами.
        /// Игрок и босс не заданы — HUD находит их сам (героиню и босса в бою).
        /// </summary>
        private static GameObject BuildGameplayHudPrefab()
        {
            EnsureFolder(Root + "/Prefabs/UI");
            var go = new GameObject("GameplayHud");
            var hud = go.AddComponent<GameplayHud>();
            SetString(hud, "bossName", "АРАХНИД-ИНКУБАТОР");
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, GameplayHudPrefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// <summary>Дары Адилета (Data/Upgrades) — только чтение.</summary>
        private static Object[] LoadAdiletUpgrades()
        {
            var list = new System.Collections.Generic.List<Object>();
            foreach (string guid in AssetDatabase.FindAssets("t:PlayerUpgrade", new[] { AdiletUpgradesFolder }))
            {
                var up = AssetDatabase.LoadAssetAtPath<PlayerUpgrade>(AssetDatabase.GUIDToAssetPath(guid));
                if (up != null)
                    list.Add(up);
            }
            if (list.Count == 0)
                Debug.LogWarning("[Isatay] Нет даров в " + AdiletUpgradesFolder + " — собери этаж 1 (Адилет), чтобы они появились.");
            return list.ToArray();
        }

        /// <summary>Кадры портрета героини (Адилет, Art/Sprites/Vela_Idle_*) — только чтение.</summary>
        private static Object[] LoadPortraitFrames()
        {
            if (!AssetDatabase.IsValidFolder(AdiletSprites))
                return new Object[0];
            var paths = new System.Collections.Generic.List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { AdiletSprites }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileName(path).StartsWith("Vela_Idle_", System.StringComparison.Ordinal) && !paths.Contains(path))
                    paths.Add(path);
            }
            paths.Sort(System.StringComparer.Ordinal);
            var frames = new System.Collections.Generic.List<Object>();
            foreach (string path in paths)
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture != null)
                    frames.Add(texture);
            }
            if (frames.Count == 0)
                Debug.LogWarning("[Isatay] Не нашёл кадры портрета Vela_Idle_* у Адилета — окошко будет без портрета.");
            return frames.ToArray();
        }

        /// <summary>Души Башни на платформе — как наверху у Врат на этаже 1.</summary>
        private static void BuildGhosts(Mats m)
        {
            var root = new GameObject("Ghosts").transform;
            // Души стоят кучками — как на этаже 1 (Adilet.SoulPickup): подошла героиня — души тянутся к ней,
            // вселяются и копятся в SoulBank; за 4 души — дар по Tab (SoulGifts). Не возрождаются.
            var tints = new[] { new Color(1f, 1f, 1f, 0.93f), new Color(0.98f, 0.98f, 1f, 0.93f), new Color(1f, 0.99f, 0.97f, 0.93f) };
            int index = 0;
            void Spawn(string name, Vector3 anchor)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.transform.position = anchor;
                var ghost = go.AddComponent<Ghost>();
                SetObject(ghost, "bodyMaterial", m.Ghost);
                SetObject(ghost, "scrapMaterial", null);
                SetObject(ghost, "shadowMaterial", m.BlobShadow);
                SetFloat(ghost, "size", 0.7f);
                SetColor(ghost, "tint", tints[index++ % tints.Length]);
                SetFloat(ghost, "wanderRadius", 0.45f);              // держатся кучкой
                SetVector2(ghost, "heightRange", new Vector2(1.4f, 2.9f));
                SetFloat(ghost, "curiosityRadius", 0f);              // не разлетаются навстречу — их тянет магнит SoulPickup
                go.AddComponent<SoulPickup>();
            }

            void Cluster(string name, Vector3 center, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = (i * 360f / count + 17f * index) * Mathf.Deg2Rad;
                    float r = count > 1 ? 1.1f + 0.25f * (i % 2) : 0f;
                    Spawn($"{name}_{i}", center + Dir(angle) * r);
                }
            }

            Cluster("Souls_Bridge", new Vector3(-1.2f, FloorY, 40f), 3); // в 6.5 м от точки прибытия
            Cluster("Souls_Center_W", PlatformCenter + new Vector3(-9f, 0f, 5f), 5);
            Cluster("Souls_Center_E", PlatformCenter + new Vector3(9f, 0f, -6f), 4);
            // Кучка на каждой дальней платформе — манят свернуть в развилку
            foreach (var pad in Pads)
            {
                if (pad.Decor == Decor.Fork || pad.Decor == Decor.CentralRunes || pad.Decor == Decor.Arena)
                    continue;
                if (pad.Decor == Decor.Puzzle)
                    Cluster("Souls_" + pad.Name, pad.Center + new Vector3(9.5f, 0f, 0f), 4); // сбоку от доски
                else
                    Cluster("Souls_" + pad.Name, pad.Center + new Vector3(1.5f, 0f, 1.5f), pad.Radius < 5f ? 3 : 4);
            }
        }

        private static TrailRenderer CreateTrail(GameObject go, Material material, float time, float width)
        {
            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = material;
            trail.time = time;
            trail.minVertexDistance = 0.05f;
            trail.widthMultiplier = width;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;

            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = gradient;
            return trail;
        }

        // =====================================================================
        // Пост-обработка: копии профилей этажа 1 (Адилет пересоздаёт свои ассеты при сборке)
        // =====================================================================

        private static void SetupPostProcessing(string volumeName = "Global Volume (Floor 02)")
        {
            var profile = CopyProfile(AdiletFloorProfile, ProfilePath);
            var hit = CopyProfile(AdiletHitProfile, HitProfilePath);

            var global = new GameObject(volumeName).AddComponent<Volume>();
            global.isGlobal = true;
            global.priority = 0f;
            global.sharedProfile = profile;

            var flash = new GameObject("Hit Flash Volume").AddComponent<Volume>();
            flash.isGlobal = true;
            flash.priority = 10f;
            flash.weight = 0f;
            flash.sharedProfile = hit;
            flash.gameObject.AddComponent<HitFlashVolume>();

            var data = Camera.main.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            EditorUtility.SetDirty(data);
        }

        private static VolumeProfile CopyProfile(string source, string destination)
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(source) == null)
            {
                Debug.LogWarning($"[Isatay] Нет профиля {source} — беру прошлую копию, если есть.");
                return AssetDatabase.LoadAssetAtPath<VolumeProfile>(destination);
            }

            CopyAssetKeepGuid(source, destination);
            return AssetDatabase.LoadAssetAtPath<VolumeProfile>(destination);
        }

        /// <summary>
        /// Копия ассета, у которой GUID не меняется между пересборками (иначе каждый раз меняются .meta и ссылки в git):
        /// в первый раз — CopyAsset, дальше — перезапись содержимого файла и переимпорт.
        /// </summary>
        private static void CopyAssetKeepGuid(string source, string destination)
        {
            if (AssetDatabase.LoadMainAssetAtPath(destination) == null)
            {
                AssetDatabase.CopyAsset(source, destination);
                return;
            }

            string projectRoot = System.IO.Directory.GetParent(Application.dataPath).FullName;
            System.IO.File.Copy(System.IO.Path.Combine(projectRoot, source), System.IO.Path.Combine(projectRoot, destination), true);
            AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceUpdate);
        }

        // =====================================================================
        // Помощники
        // =====================================================================

        private static GameObject CreateBlock(PrimitiveType type, string objectName, Transform parent,
            Vector3 localPosition, Vector3 localScale, Material material, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = objectName;
            var collider = go.GetComponent<Collider>();
            if (!keepCollider)
                Object.DestroyImmediate(collider);
            else if (type == PrimitiveType.Cylinder)
            {
                // У цилиндра-примитива капсульный коллайдер: для плоской плиты нужен меш
                Object.DestroyImmediate(collider);
                go.AddComponent<MeshCollider>();
            }

            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            if (material != null)
                go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        private static Transform CreateMarker(string markerName, Transform parent, Vector3 position, Quaternion rotation)
        {
            var go = new GameObject(markerName);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            return go.transform;
        }

        private static void AddInvisibleWall(Transform parent, string name, Vector3 position, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<BoxCollider>().size = size;
        }

        private static void AddFloating(GameObject go, float bobHeight, float bobSpeed, Vector3 rotationSpeed)
        {
            var floating = go.AddComponent<FloatingObject>();
            var so = new SerializedObject(floating);
            so.FindProperty("bobHeight").floatValue = bobHeight;
            so.FindProperty("bobSpeed").floatValue = bobSpeed;
            so.FindProperty("rotationSpeed").vector3Value = rotationSpeed;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Vector3 Dir(float angleRadians) => new(Mathf.Sin(angleRadians), 0f, Mathf.Cos(angleRadians));

        private static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        private static void SetEnum(Object target, string field, int index)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).enumValueIndex = index;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(Object target, string field, bool value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetVector2(Object target, string field, Vector2 value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).vector2Value = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetColor(Object target, string field, Color value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).colorValue = value;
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

        private static void SetFloatArray(Object target, string field, float[] values)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).floatValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObject(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
