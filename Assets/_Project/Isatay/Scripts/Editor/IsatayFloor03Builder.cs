using Adilet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Этаж 3 — «Кольца света» (Tools → Isatay → Build Floor 03 (Rings)) и лифт к нему с этажа 2.
    /// Тот же мир и материалы, что у этажа 2 (и общие хелперы сборщика), но другая архитектура:
    /// не круглые платформы с мостами-лучами, а восьмиугольная галерея-кольцо вокруг приподнятого святилища,
    /// ступенчатые основания, колоннады из кита руин, восьмигранная стена яруса.
    ///
    ///                 [Логово (скоро) — FloorExit]
    ///                         │
    ///            ╱╲    ┌──[С: врата]──┐    ╱╲        ← северная сторона отрезана от кольца:
    ///           тупик  ·  мост света  ·  тупик          туда ведёт только мост из света
    ///      [З: ниша ▼]═║   [СВЯТИЛИЩЕ] ║═[В: ниша ▲]
    ///                  ╲ пандус   пандус ╱
    ///                   └──[Ю: причал лифта]──┘
    ///
    /// Головоломка — «Путь света» (LightMirrorPuzzle): поворачивать зеркала, чтобы луч дошёл до кристалла-приёмника,
    /// тогда складывается мост из света к северной стороне.
    /// Бесшовный подъём: сцена стоит в том же мире выше этажа 2 (Floor03Link.FloorY), причал — точно над кругом
    /// лифта в логове Инкубатора (Floor02Lift). Свои героиня/камера/HUD — в выключенном корне Standalone (Floor03Boot).
    /// </summary>
    public static partial class IsatayFloor02Builder
    {
        private const float Y3 = Floor03Link.FloorY;
        private const float Tier3 = 48f;          // апофема восьмигранной стены яруса
        private const float Ring3 = 23f;          // апофема галереи-кольца (середина дорожки)
        private const float RingWidth3 = 8f;
        private const float Sanctum3 = 11f;       // апофема святилища
        private const float SanctumRise = 3f;
        private const float LiftCarRadius = 3.3f;

        /// <summary>Центр круга лифта (= центр логова Инкубатора на этаже 2), без высоты.</summary>
        private static Vector3 LiftXZ => new(Pads[BossArenaPad].Offset.x, 0f, Pads[BossArenaPad].Offset.z);

        /// <summary>Корневые объекты, которые едут на следующий этаж (и которые этаж 3 держит в Standalone).</summary>
        private static readonly string[] CarryRoots =
        {
            "TestPlayer", "Main Camera", "Directional Light", "GameHud", "GameplayHud", "UpgradeCardsUI", "SoulGifts",
            "Music", "ScreenFx", "ImpactVfx", "Hit Flash Volume",
        };

        // =====================================================================
        // Лифт этажа 2 и перенос
        // =====================================================================

        /// <summary>Круг лифта: тёмный диск с рунами и светящимся ободом (одинаковый на этаже 2 и на причале этажа 3).</summary>
        private static GameObject BuildLiftCar(string name, Vector3 top, Mats m, out GameObject lights)
        {
            var car = new GameObject(name);
            car.transform.position = top;
            CreateBlock(PrimitiveType.Cylinder, "Disc", car.transform, new Vector3(0f, -0.13f, 0f),
                new Vector3(LiftCarRadius * 2f, 0.15f, LiftCarRadius * 2f), m.FloorDark, true);
            CreateBlock(PrimitiveType.Cylinder, "Inlay", car.transform, new Vector3(0f, 0.025f, 0f),
                new Vector3(LiftCarRadius * 1.5f, 0.005f, LiftCarRadius * 1.5f), m.Floor, false);
            lights = new GameObject("Lights");
            lights.transform.SetParent(car.transform, false);
            RuneRing(lights.transform, LiftCarRadius * 0.55f, 8, 0.6f, m);
            for (int i = 0; i < 16; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 16f;
                var seg = CreateBlock(PrimitiveType.Cube, "Rim_" + i, lights.transform, Dir(a) * (LiftCarRadius - 0.2f) + Vector3.up * 0.04f,
                    new Vector3(0.7f, 0.04f, 0.1f), m.Glow, false);
                seg.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            return car;
        }

        /// <summary>Этаж 2: круг лифта в центре логова, спит до победы над Инкубатором.</summary>
        private static void BuildFloor02Lift(Transform parent, Vector3 arenaCenter, SpiderEncounter encounter, Mats m)
        {
            var car = BuildLiftCar("LiftCar", arenaCenter + Vector3.up * 0.03f, m, out var lights);
            car.transform.SetParent(parent, true);
            var rb = car.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var liftGo = new GameObject("Floor02Lift");
            liftGo.transform.SetParent(parent, false);
            liftGo.transform.position = arenaCenter;
            var lift = liftGo.AddComponent<Floor02Lift>();
            SetObject(lift, "car", car.transform);
            SetObjectArray(lift, "sleepingLights", new Object[] { lights });
            SetObject(lift, "encounter", encounter);
            SetFloat(lift, "radius", LiftCarRadius - 0.5f);
        }

        /// <summary>Пометить корневые объекты, которые лифт перевезёт на этаж 3.</summary>
        private static void MarkCarryRoots(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (System.Array.IndexOf(CarryRoots, root.name) >= 0 || root.name.StartsWith("Global Volume"))
                    if (root.GetComponent<CarryToNextFloor>() == null)
                        root.AddComponent<CarryToNextFloor>();

            // Лифт запоминает «родные» корни этажа — всё прочее (созданное в игре) он перевезёт наверх
            var names = System.Array.ConvertAll(scene.GetRootGameObjects(), r => r.name);
            foreach (var root in scene.GetRootGameObjects())
                foreach (var lift in root.GetComponentsInChildren<Floor02Lift>(true))
                {
                    lift.SetLevelRoots(names);
                    EditorUtility.SetDirty(lift);
                }
        }

        // =====================================================================
        // Этаж 3
        // =====================================================================

        [MenuItem("Tools/Isatay/Build Floor 03 (Rings)", false, 21)]
        public static void BuildFloor03()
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
            var rng = new System.Random(303);
            SetupAtmosphere();
            LoadRuins(m);

            var world = new GameObject("Floor03").transform;
            BuildOctagonWall3(world, m);
            var pads = BuildGallery3(world, m, out var dockDisc);
            var puzzle = BuildSanctum3(world, m);
            BuildNorthGate3(world, m);
            BuildAbyss3(world, m, rng);
            BuildParticles(m, Y3);
            BuildImpactVfx(m);
            BuildGhosts3(m);

            var spawn = CreateMarker("Spawn_Floor03", null, new Vector3(LiftXZ.x, Y3, LiftXZ.z), Quaternion.identity);
            var player = BuildPlayer(spawn.position, spawn.rotation, m, out _, 0f);
            DressAsVela(player, m);

            var hud = new GameObject("GameHud");
            SetObject(hud.AddComponent<GameHud>(), "uiStylizeShader", Shader.Find("Hidden/Adilet/UiStylize"));
            SetObjectArray(hud.AddComponent<HeroPortrait>(), "frames", LoadPortraitFrames());
            var music = new GameObject("Music");
            music.AddComponent<AudioSource>();
            SetFloat(music.AddComponent<MusicPlayer>(), "fadeInTime", 1.5f);
            var fx = new GameObject("ScreenFx");
            fx.AddComponent<UnityEngine.Rendering.Volume>();
            fx.AddComponent<ScreenFx>();
            new GameObject("UpgradeCardsUI").AddComponent<UpgradeCardsUI>();
            PrefabUtility.InstantiatePrefab(BuildGameplayHudPrefab());
            SetObjectArray(new GameObject("SoulGifts").AddComponent<SoulGifts>(), "upgradePool", LoadAdiletUpgrades());
            SetupPostProcessing("Global Volume (Floor 03)");

            // Падение — на последнюю площадку, где стояли (героиню FallRespawn найдёт сам: она может приехать лифтом)
            var respawn = new GameObject("FallRespawn").AddComponent<FallRespawn>();
            SetObject(respawn, "defaultCheckpoint", spawn);
            SetFloat(respawn, "killY", Y3 - 15f);
            var tracker = new GameObject("Floor03Checkpoints").AddComponent<Floor02Checkpoints>();
            var centers = new Transform[pads.Count];
            var radii = new float[pads.Count];
            var points = new Transform[pads.Count];
            for (int i = 0; i < pads.Count; i++)
            {
                centers[i] = pads[i].Center;
                radii[i] = pads[i].Radius;
                points[i] = pads[i].Checkpoint;
            }
            SetObjectArray(tracker, "padCenters", centers);
            SetFloatArray(tracker, "padRadii", radii);
            SetObjectArray(tracker, "checkpoints", points);

            // Всё «своё» (героиня, камера, свет, HUD) — в выключенный корень: включится, только если сцену открыли сами
            var standalone = new GameObject("Standalone");
            foreach (var root in scene.GetRootGameObjects())
                if (root != standalone && (System.Array.IndexOf(CarryRoots, root.name) >= 0 || root.name.StartsWith("Global Volume")))
                    root.transform.SetParent(standalone.transform, true);
            standalone.SetActive(false);

            var boot = new GameObject("Floor03Boot").AddComponent<Floor03Boot>();
            SetObject(boot, "standalone", standalone);
            SetObject(boot, "dockDisc", dockDisc);
            SetFloat(boot, "arrivalYaw", 0f);

            EnsureFolder(Root + "/Scenes");
            EditorSceneManager.SaveScene(scene, Floor03Link.ScenePath);
            Selection.activeGameObject = boot.gameObject;
            Debug.Log("[Isatay] Этаж 3 собран: " + Floor03Link.ScenePath + " (головоломка: " + (puzzle != null) + ")");
        }

        private struct Pad3
        {
            public Transform Center;
            public float Radius;
            public Transform Checkpoint;
        }

        private static Transform Marker3(string name, Transform parent, Vector3 position) =>
            CreateMarker(name, parent, position, Quaternion.identity);

        /// <summary>
        /// Восьмиугольная площадка (апофема apothem) + ступенчатое основание вниз.
        /// Пол — восемь клиньев от центра к граням: каждый ровно в ширину грани, поэтому вместе они дают
        /// точный восьмиугольник без выступов (две повёрнутые квадратные плиты дали бы звезду с лучами по диагоналям).
        /// </summary>
        private static Transform OctaPad(Transform parent, string name, Vector3 center, float apothem, Mats m, bool stepped = true)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.position = center;
            float tan = Mathf.Tan(22.5f * Mathf.Deg2Rad);
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                Vector3 dir = Dir(a * Mathf.Deg2Rad);
                var rotation = Quaternion.Euler(0f, a, 0f);
                var deck = CreateBlock(PrimitiveType.Cube, "Deck_" + i, root, dir * (apothem * 0.5f) + Vector3.down * 0.75f,
                    new Vector3(2f * apothem * tan, 1.5f, apothem), m.Floor, true);
                deck.transform.localRotation = rotation;
                float trimApothem = apothem + 0.4f;
                var trim = CreateBlock(PrimitiveType.Cube, "Trim_" + i, root, dir * (trimApothem * 0.5f) + Vector3.down * 1.7f,
                    new Vector3(2f * trimApothem * tan, 0.5f, trimApothem), m.FloorDark, false);
                trim.transform.localRotation = rotation;
            }
            float side = apothem * 2f;
            if (stepped)
            {
                // Перевёрнутый зиккурат под площадкой — архитектура этажа 3
                float y = -1.95f;
                for (int i = 0; i < 4; i++)
                {
                    float s = side * (0.68f - i * 0.14f); // углы квадрата не выходят за восьмиугольник
                    float h = 1.4f + i * 0.6f;
                    var step = CreateBlock(PrimitiveType.Cube, "Step_" + i, root, new Vector3(0f, y - h * 0.5f, 0f), new Vector3(s, h, s), m.Pillar, false);
                    step.transform.localRotation = Quaternion.Euler(0f, 22.5f * (i % 2), 0f);
                    y -= h;
                }
            }
            return root;
        }

        /// <summary>Стена яруса: восемь граней с пилястрами и светящимися щелями-окнами.</summary>
        private static void BuildOctagonWall3(Transform parent, Mats m)
        {
            var root = new GameObject("TierWall").transform;
            root.SetParent(parent, false);
            const float bottom = Y3 - 14f, top = Y3 + 42f;
            float width = 2f * Tier3 * Mathf.Tan(22.5f * Mathf.Deg2Rad);
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                var panel = CreateBlock(PrimitiveType.Cube, "Wall_" + i, root, Dir(a * Mathf.Deg2Rad) * (Tier3 + 1.5f) + Vector3.up * ((top + bottom) * 0.5f),
                    new Vector3(width + 0.5f, top - bottom, 3f), m.Wall, false);
                panel.transform.rotation = Quaternion.Euler(0f, a, 0f);
                for (int k = -1; k <= 1; k++)
                {
                    var slit = CreateBlock(PrimitiveType.Cube, "Slit", panel.transform, new Vector3(k * 0.28f, 0.12f + 0.06f * (k & 1), -0.51f),
                        new Vector3(0.012f, 0.32f, 0.02f), m.Glow, false);
                }
                float va = (a + 22.5f) * Mathf.Deg2Rad;
                var pilaster = CreateBlock(PrimitiveType.Cube, "Pilaster_" + i, root, Dir(va) * (Tier3 / Mathf.Cos(22.5f * Mathf.Deg2Rad)) + Vector3.up * ((top + bottom) * 0.5f),
                    new Vector3(4.5f, top - bottom, 4.5f), m.Pillar, false);
                pilaster.transform.rotation = Quaternion.Euler(0f, a + 22.5f, 0f);
            }
            // Карниз — обрыв стены сверху
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                var cornice = CreateBlock(PrimitiveType.Cube, "Cornice_" + i, root, Dir(a * Mathf.Deg2Rad) * (Tier3 - 0.5f) + Vector3.up * (Y3 + 14f),
                    new Vector3(width, 1.2f, 2f), m.FloorDark, false);
                cornice.transform.rotation = Quaternion.Euler(0f, a, 0f);
            }
        }

        /// <summary>
        /// Галерея-кольцо (восемь прямых сторон и угловые площадки), причал лифта на юге, ниши востока и запада.
        /// Северная сторона отрезана: угловых площадок на северо-востоке и северо-западе нет.
        /// </summary>
        private static System.Collections.Generic.List<Pad3> BuildGallery3(Transform parent, Mats m, out GameObject dockDisc)
        {
            var pads = new System.Collections.Generic.List<Pad3>();
            var root = new GameObject("Gallery").transform;
            root.SetParent(parent, false);
            root.position = new Vector3(0f, Y3, 0f);
            float sideLength = 2f * Ring3 * Mathf.Tan(22.5f * Mathf.Deg2Rad);

            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                Vector3 dir = Dir(a * Mathf.Deg2Rad);
                var rotation = Quaternion.Euler(0f, a, 0f);
                if (i == 0)
                {
                    // Север — короткий обрубок, к нему ведёт только мост из света
                    Side(root, "Side_N", dir * Ring3, rotation, 10f, m);
                    continue;
                }
                if (i == 4)
                {
                    // Юг — две половины, между ними причал лифта
                    Vector3 right = rotation * Vector3.right;
                    Side(root, "Side_S_A", dir * Ring3 + right * 7.3f, rotation, sideLength * 0.5f - 2.2f, m);
                    Side(root, "Side_S_B", dir * Ring3 - right * 7.3f, rotation, sideLength * 0.5f - 2.2f, m);
                    continue;
                }
                if (i == 1 || i == 7)
                {
                    // Северо-восток и северо-запад — тупики: обрываются далеко от северной стороны (рывок 5 м не достаёт)
                    Vector3 r = rotation * Vector3.right;
                    Vector3 away = r * (r.z > 0f ? -1f : 1f);
                    Side(root, "Side_" + i, dir * Ring3 + away * 4f, rotation, sideLength + 0.4f - 8f, m);
                    continue;
                }
                Side(root, "Side_" + i, dir * Ring3, rotation, sideLength + 0.4f, m);
            }

            // Угловые площадки (кроме северо-восточной и северо-западной)
            float vertex = Ring3 / Mathf.Cos(22.5f * Mathf.Deg2Rad);
            for (int i = 1; i < 7; i++)
            {
                float a = 22.5f + i * 45f;
                var corner = OctaPad(root, "Corner_" + i, root.position + Dir(a * Mathf.Deg2Rad) * vertex, RingWidth3 * 0.62f, m, false);
                if (i % 2 == 0)
                {
                    var c = Ruin("Column", corner, Vector3.zero, a, 0.9f);
                    var lamp = CreateBlock(PrimitiveType.Cube, "Lamp", corner, new Vector3(0f, 5.2f, 0f), Vector3.one * 0.45f, m.Lantern, false);
                    lamp.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                }
                else
                    Ruin("ColumnBroken", corner, Vector3.zero, a * 2f, 0.9f);
            }

            // Колоннада по внутреннему краю: целые и обломанные колонны, между ними — обломки арок
            for (int i = 0; i < 8; i++)
            {
                if (i == 4 || i == 0)
                    continue;
                float a = i * 45f;
                var rotation = Quaternion.Euler(0f, a, 0f);
                Vector3 dir = Dir(a * Mathf.Deg2Rad);
                Vector3 right = rotation * Vector3.right;
                // Тупики северо-востока и северо-запада укорочены и сдвинуты от севера (см. выше)
                bool dead = i == 1 || i == 7;
                Vector3 shift = dead ? right * (right.z > 0f ? -1f : 1f) * 4f : Vector3.zero;
                float span = dead ? 3.8f : 6f;
                foreach (float t in new[] { -span, span })
                {
                    Vector3 p = dir * (Ring3 - RingWidth3 * 0.5f + 1.1f) + right * t + shift;
                    bool broken = ((i + (t > 0 ? 1 : 0)) % 3) == 0;
                    Ruin(broken ? "ColumnBroken" : "Column", root, p, a + t * 10f, 0.65f);
                }
                Ruin(i % 2 == 0 ? "ArchPiece_A" : "ArchPiece_B", root, dir * (Ring3 + RingWidth3 * 0.5f - 1.2f) + right * 2f + shift, a + 90f, 0.8f);
                Ruin("FloorSlab", root, dir * Ring3 - right * 2.5f + shift + Vector3.down * 0.24f, a + 12f, 0.9f, false);
            }

            // Опоры из бездны под сторонами
            for (int i = 1; i < 8; i++)
            {
                if (i == 4)
                    continue;
                Vector3 p = Dir(i * 45f * Mathf.Deg2Rad) * Ring3 + Vector3.up * (Y3 - 26f);
                var pier = CreateBlock(PrimitiveType.Cube, "Pier_" + i, parent, p, new Vector3(3.2f, 48f, 3.2f), m.Pillar, false);
                pier.transform.rotation = Quaternion.Euler(0f, i * 45f + 22.5f, 0f);
            }

            // Причал лифта: кольцо плит вокруг шахты, по центру — круг (включается, когда лифт доехал)
            Vector3 lift = new(LiftXZ.x, Y3, LiftXZ.z);
            var dock = new GameObject("LiftDock").transform;
            dock.SetParent(root, true);
            dock.position = lift;
            const int dockSegments = 20;
            for (int i = 0; i < dockSegments; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / dockSegments;
                const float inner = LiftCarRadius + 0.08f, outer = 6.6f;
                var seg = CreateBlock(PrimitiveType.Cube, "Dock_" + i, dock, Dir(a) * ((inner + outer) * 0.5f) + Vector3.down * 0.75f,
                    new Vector3(2f * Mathf.PI * outer / dockSegments * 1.05f, 1.5f, outer - inner), m.Floor, true);
                seg.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 24; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 24f;
                var glow = CreateBlock(PrimitiveType.Cube, "DockGlow_" + i, dock, Dir(a) * 6.3f + Vector3.up * 0.02f, new Vector3(0.9f, 0.04f, 0.1f), m.Glow, false);
                glow.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            var disc = BuildLiftCar("LiftDockDisc", lift + Vector3.up * 0.03f, m, out _);
            disc.transform.SetParent(dock, true);
            dockDisc = disc;

            // Ниши: восток выше (+2, зиккурат), запад ниже (−2, кольцо-врата)
            pads.Add(new Pad3 { Center = root, Radius = Ring3 + RingWidth3 * 0.5f, Checkpoint = Marker3("Checkpoint_Ring", root, lift + new Vector3(5.5f, 0f, 1.2f)) });
            pads.Add(Alcove3(parent, root, "Alcove_East", 90f, 2f, m, true));
            pads.Add(Alcove3(parent, root, "Alcove_West", 270f, -2f, m, false));
            return pads;
        }

        private static void Side(Transform root, string name, Vector3 local, Quaternion rotation, float length, Mats m)
        {
            var side = new GameObject(name).transform;
            side.SetParent(root, false);
            side.localPosition = local;
            side.localRotation = rotation;
            // Дорожка идёт поперёк направления от центра: длина — по локальной X
            CreateBlock(PrimitiveType.Cube, "Deck", side, new Vector3(0f, -0.75f, 0f), new Vector3(length, 1.5f, RingWidth3), m.Floor, true);
            CreateBlock(PrimitiveType.Cube, "Edge_In", side, new Vector3(0f, -0.95f, -RingWidth3 * 0.5f - 0.2f), new Vector3(length, 1.7f, 0.4f), m.FloorDark, false);
            CreateBlock(PrimitiveType.Cube, "Edge_Out", side, new Vector3(0f, -0.95f, RingWidth3 * 0.5f + 0.2f), new Vector3(length, 1.7f, 0.4f), m.FloorDark, false);
            CreateBlock(PrimitiveType.Cube, "Under", side, new Vector3(0f, -2.4f, 0f), new Vector3(length * 0.9f, 1.4f, RingWidth3 * 0.7f), m.Pillar, false);
        }

        private static Pad3 Alcove3(Transform parent, Transform gallery, string name, float angle, float rise, Mats m, bool east)
        {
            const float apothem = 6f;
            Vector3 dir = Dir(angle * Mathf.Deg2Rad);
            Vector3 center = dir * (Ring3 + RingWidth3 * 0.5f + 4.5f + apothem) + Vector3.up * (Y3 + rise);
            var pad = OctaPad(parent, name, center, apothem, m);

            // Пандус от внешнего края галереи к нише
            Vector3 start = dir * (Ring3 + RingWidth3 * 0.5f - 0.6f) + Vector3.up * Y3;
            Vector3 end = center - dir * (apothem - 0.6f);
            BuildLink(parent, name.Replace("Alcove_", "Ramp_"), start, end, 3.4f, m);

            if (east)
            {
                Ruin("Ziggurat", pad, new Vector3(0f, 0f, 0f), 22.5f, 0.75f);
                Ruin("Obelisk", pad, dir * 3.4f + Vector3.forward * 2.6f, 10f, 0.6f);
                Ruin("Rock_C", pad, -dir * 1f + Vector3.back * 3.8f, 40f, 0.7f);
            }
            else
            {
                Ruin("Ring", pad, dir * 2.2f, angle + 90f, 0.85f, true, new Vector2(0f, -4f));
                Ruin("Column", pad, Vector3.forward * 3.8f, 0f, 0.7f);
                Ruin("ColumnBroken", pad, Vector3.back * 3.8f, 30f, 0.8f);
                Ruin("Rock_A", pad, -dir * 1.5f + Vector3.back * 2f, 0f, 0.7f);
            }
            RuneRing(pad, apothem - 1.2f, 12, 0.6f, m);
            return new Pad3 { Center = pad, Radius = apothem, Checkpoint = Marker3("Checkpoint", pad, center - dir * (apothem - 2.2f)) };
        }

        /// <summary>Святилище в центре: приподнятая восьмиугольная площадка, пандусы с юго-востока и юго-запада, головоломка.</summary>
        private static LightMirrorPuzzle BuildSanctum3(Transform parent, Mats m)
        {
            Vector3 center = new(0f, Y3 + SanctumRise, 0f);
            var pad = OctaPad(parent, "Sanctum", center, Sanctum3, m);
            CreateBlock(PrimitiveType.Cube, "Inlay", pad, new Vector3(0f, 0.005f, 0f), new Vector3(14f, 0.01f, 14f), m.FloorDark, false);

            foreach (float a in new[] { 135f, 225f })
            {
                Vector3 dir = Dir(a * Mathf.Deg2Rad);
                Vector3 start = dir * (Ring3 - RingWidth3 * 0.5f + 0.6f) + Vector3.up * Y3;
                Vector3 end = dir * (Sanctum3 - 0.6f) + Vector3.up * (Y3 + SanctumRise);
                BuildLink(parent, a < 180f ? "Ramp_SE" : "Ramp_SW", start, end, 3.4f, m);
            }
            // Колонны по углам святилища (не на пандусах и не на мосту света)
            foreach (float a in new[] { 22.5f, 67.5f, 112.5f, 247.5f, 292.5f, 337.5f })
            {
                Vector3 p = Dir(a * Mathf.Deg2Rad) * (Sanctum3 / Mathf.Cos(22.5f * Mathf.Deg2Rad) - 1.6f);
                Ruin(a % 45f > 30f ? "ColumnBroken" : "Column", pad, p, a, 0.6f);
            }

            var board = new GameObject("LightPuzzle").transform;
            board.SetParent(pad, false);
            var puzzle = board.gameObject.AddComponent<LightMirrorPuzzle>();
            const float cell = 2.6f;
            Vector3 Cell(int x, int y) => new((x - 2f) * cell, 0f, (y - 2f) * cell);

            // Клетки доски — тонкие светлые плиты, чтобы читалась сетка
            for (int x = 0; x < LightMirrorPuzzle.Size; x++)
            for (int y = 0; y < LightMirrorPuzzle.Size; y++)
                CreateBlock(PrimitiveType.Cube, $"Cell_{x}{y}", board, Cell(x, y) + Vector3.up * 0.02f, new Vector3(cell - 0.2f, 0.04f, cell - 0.2f),
                    (x + y) % 2 == 0 ? m.Floor : m.Chunk, false);

            // Источник (запад) и приёмник (север)
            var source = CreateBlock(PrimitiveType.Cube, "Source_Pedestal", board, Cell(-1, 2) + Vector3.up * 0.5f, new Vector3(1.4f, 1f, 1.4f), m.FloorDark, true);
            var sourceCrystal = CreateBlock(PrimitiveType.Cube, "Source_Crystal", board, Cell(-1, 2) + Vector3.up * 1.4f, new Vector3(0.6f, 0.9f, 0.6f), m.Lantern, false);
            sourceCrystal.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            AddFloating(sourceCrystal, 0.1f, 1.2f, new Vector3(0f, 60f, 0f));
            CreateBlock(PrimitiveType.Cube, "Receiver_Pedestal", board, Cell(1, 5) + Vector3.up * 0.5f, new Vector3(1.4f, 1f, 1.4f), m.FloorDark, true);
            var receiver = CreateBlock(PrimitiveType.Cube, "Receiver_Crystal", board, Cell(1, 5) + Vector3.up * 1.6f, new Vector3(0.7f, 1.2f, 0.7f), m.Crystal, false);
            receiver.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            _ = source;

            // Зеркала: (клетка, стартовый наклон, на пути решения, нужный наклон, порядок)
            var specs = new (Vector2Int Cell, bool Slash, bool OnPath, bool Solution, int Order)[]
            {
                (new(3, 2), false, true, true, 0),   // поворачивает луч на север
                (new(3, 4), true, true, false, 1),   // на запад
                (new(1, 4), true, true, false, 2),   // на север — в приёмник
                (new(1, 1), false, false, false, 9), // лишнее
                (new(4, 0), true, false, false, 9),  // лишнее
            };
            var mirrors = new System.Collections.Generic.List<Object>();
            foreach (var s in specs)
            {
                var go = new GameObject($"Mirror_{s.Cell.x}{s.Cell.y}");
                go.transform.SetParent(board, false);
                go.transform.localPosition = Cell(s.Cell.x, s.Cell.y);
                CreateBlock(PrimitiveType.Cylinder, "Pedestal", go.transform, new Vector3(0f, 0.3f, 0f), new Vector3(1.3f, 0.3f, 1.3f), m.FloorDark, true);
                var pivot = new GameObject("Pivot").transform;
                pivot.SetParent(go.transform, false);
                pivot.localPosition = new Vector3(0f, 1.3f, 0f);
                CreateBlock(PrimitiveType.Cube, "Glass", pivot, Vector3.zero, new Vector3(1.9f, 1.5f, 0.14f), m.Crystal, false);
                CreateBlock(PrimitiveType.Cube, "Frame", pivot, new Vector3(0f, -0.82f, 0f), new Vector3(2.05f, 0.16f, 0.3f), m.Pillar, false);
                pivot.localRotation = Quaternion.Euler(0f, LightMirror.YawFor(s.Slash), 0f);
                var mirror = go.AddComponent<LightMirror>();
                mirror.Setup(puzzle, s.Cell, s.Slash, pivot, s.OnPath, s.Solution, s.Order);
                SetFloat(mirror, "radius", 1.9f);
                mirrors.Add(mirror);
            }

            // Колонны-преграды: луч через них не проходит
            var blockers = new[] { new Vector2Int(2, 3), new Vector2Int(0, 4) };
            foreach (var b in blockers)
                Ruin("ColumnBroken", board, Cell(b.x, b.y), 30f * b.x, 0.5f);

            // Луч
            var beamGo = new GameObject("Beam");
            beamGo.transform.SetParent(board, false);
            var beam = beamGo.AddComponent<LineRenderer>();
            beam.sharedMaterial = m.Glow;
            beam.widthMultiplier = 0.22f;
            beam.numCapVertices = 2;
            beam.numCornerVertices = 2;
            beam.useWorldSpace = true;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beam.receiveShadows = false;

            // Мост из света: от северного края святилища вниз к северной стороне галереи
            var bridge = new GameObject("LightBridge").transform;
            bridge.SetParent(parent, false);
            Vector3 from = new(0f, Y3 + SanctumRise, Sanctum3 - 0.6f);
            Vector3 to = new(0f, Y3, Ring3 - RingWidth3 * 0.5f + 0.6f);
            Vector3 delta = to - from;
            var rot = Quaternion.LookRotation(delta.normalized, Vector3.up);
            var ramp = CreateBlock(PrimitiveType.Cube, "Ramp", bridge, (from + to) * 0.5f + rot * (Vector3.down * 0.15f), new Vector3(3.6f, 0.3f, delta.magnitude + 0.4f), m.Glow, true);
            ramp.transform.rotation = rot;
            ramp.GetComponent<Renderer>().enabled = false; // ходим по нему, видны плиты
            const int tiles = 8;
            for (int i = 0; i < tiles; i++)
            {
                float t = (i + 0.5f) / tiles;
                var tile = CreateBlock(PrimitiveType.Cube, "Tile_" + i, bridge, Vector3.Lerp(from, to, t) + Vector3.down * 0.05f,
                    new Vector3(3.4f, 0.12f, delta.magnitude / tiles - 0.12f), m.Glow, false);
                tile.transform.rotation = rot;
            }

            // Печать света на северном краю святилища — до решения туда не пройти (и не перепрыгнуть рывком)
            var barrier = new GameObject("NorthSeal").transform;
            barrier.SetParent(pad, false);
            barrier.localPosition = new Vector3(0f, 0f, Sanctum3 - 0.4f);
            var sealCollider = barrier.gameObject.AddComponent<BoxCollider>();
            sealCollider.center = new Vector3(0f, 2.5f, 0f);
            sealCollider.size = new Vector3(Sanctum3 * 0.9f, 5f, 0.6f);
            for (int i = 0; i < 7; i++)
                CreateBlock(PrimitiveType.Cube, "SealBar_" + i, barrier, new Vector3((i - 3f) * 1.3f, 1.6f + (i % 2) * 0.3f, 0f),
                    new Vector3(0.08f, 3.2f, 0.08f), m.Glow, false);
            CreateBlock(PrimitiveType.Cube, "SealBand", barrier, new Vector3(0f, 0.6f, 0f), new Vector3(8.4f, 0.08f, 0.08f), m.Glow, false);
            SetObject(puzzle, "barrier", barrier.gameObject);

            SetFloat(puzzle, "cellSize", cell);
            SetObjectArray(puzzle, "mirrors", mirrors.ToArray());
            SetObject(puzzle, "beam", beam);
            SetObject(puzzle, "receiverGlow", receiver.GetComponent<Renderer>());
            SetObject(puzzle, "solvedMaterial", m.Lantern);
            SetObject(puzzle, "lightBridge", bridge);
            var so = new SerializedObject(puzzle);
            var arr = so.FindProperty("blockers");
            arr.arraySize = blockers.Length;
            for (int i = 0; i < blockers.Length; i++)
                arr.GetArrayElementAtIndex(i).vector2IntValue = blockers[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return puzzle;
        }

        /// <summary>Север: врата из двух колонн с перемычкой и логово стража (пока — конец этажа).</summary>
        private static void BuildNorthGate3(Transform parent, Mats m)
        {
            var root = new GameObject("NorthGate").transform;
            root.SetParent(parent, false);
            float z = Ring3 + RingWidth3 * 0.5f;
            foreach (float x in new[] { -3.6f, 3.6f })
                Ruin("Column", root, new Vector3(x, Y3, z - 1f), 0f, 1.15f);
            CreateBlock(PrimitiveType.Cube, "Lintel", root, new Vector3(0f, Y3 + 6.5f, z - 1f), new Vector3(9.6f, 1f, 1.8f), m.Pillar, false);
            CreateBlock(PrimitiveType.Cube, "LintelGlow", root, new Vector3(0f, Y3 + 6.5f, z - 1.92f), new Vector3(7f, 0.12f, 0.04f), m.Glow, false);

            const float arenaApothem = 8.5f;
            Vector3 arena = new(0f, Y3, z + 0.6f + arenaApothem);
            var pad = OctaPad(parent, "Lair_Placeholder", arena, arenaApothem, m);
            CreateBlock(PrimitiveType.Cube, "Link", root, new Vector3(0f, Y3 - 0.75f, z + 0.3f), new Vector3(6f, 1.5f, 1.4f), m.Floor, true);
            RuneRing(pad, arenaApothem - 2f, 12, 0.8f, m);
            Ruin("Obelisk", pad, new Vector3(-4.5f, 0f, 4f), 20f, 0.7f);
            Ruin("Obelisk", pad, new Vector3(4.5f, 0f, 4f), -20f, 0.7f);
            Ruin("StairBridge", pad, new Vector3(0f, 0f, 5.2f), 180f, 0.8f);

            // Конец этажа (пока): Адилетов FloorExit — «Продолжение следует», Enter — пройти этаж заново
            var exitGo = new GameObject("FloorExit");
            exitGo.transform.SetParent(pad, false);
            exitGo.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            exitGo.AddComponent<BoxCollider>().size = new Vector3(6f, 4f, 6f);
            var exit = exitGo.AddComponent<FloorExit>();
            SetString(exit, "title", "ЭТАЖ III");
            SetString(exit, "subtitle", "Продолжение следует");
        }

        private static void BuildAbyss3(Transform parent, Mats m, System.Random rng)
        {
            var root = new GameObject("Abyss").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < 30; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                float radius = Range(rng, 6f, Tier3 - 5f);
                Vector3 p = Dir(angle) * radius + Vector3.up * (Y3 + Range(rng, -40f, -8f));
                float size = Range(rng, 2f, 6f);
                if (new Vector2(p.x - LiftXZ.x, p.z - LiftXZ.z).magnitude < 9f + size)
                    continue; // шахта лифта
                if (Mathf.Abs(radius - Ring3) < RingWidth3 + size && p.y > Y3 - 20f)
                    continue;
                CreateChunk(root, "Chunk_" + i, p, size, m, rng);
            }
            // Парящие кольца руин над ярусом
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f + 45f) * Mathf.Deg2Rad;
                var ring = Ruin("Ring", root, Dir(a) * 38f + Vector3.up * (Y3 + 16f + i * 3f), i * 50f, 1.6f, false, new Vector2(20f, 10f * i));
                if (ring != null)
                    AddFloating(ring, 0.6f, 0.15f, new Vector3(0f, 4f, 0f));
            }
        }

        private static void BuildGhosts3(Mats m)
        {
            var root = new GameObject("Ghosts").transform;
            var tints = new[] { new Color(1f, 1f, 1f, 0.93f), new Color(0.98f, 0.98f, 1f, 0.93f), new Color(1f, 0.99f, 0.97f, 0.93f) };
            int index = 0;
            void Cluster(string name, Vector3 center, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = (i * 360f / count + 17f * index) * Mathf.Deg2Rad;
                    float r = count > 1 ? 1.1f + 0.25f * (i % 2) : 0f;
                    var go = new GameObject($"{name}_{i}");
                    go.transform.SetParent(root, false);
                    go.transform.position = center + Dir(angle) * r;
                    var ghost = go.AddComponent<Ghost>();
                    SetObject(ghost, "bodyMaterial", m.Ghost);
                    SetObject(ghost, "scrapMaterial", null);
                    SetObject(ghost, "shadowMaterial", m.BlobShadow);
                    SetFloat(ghost, "size", 0.7f);
                    SetColor(ghost, "tint", tints[index++ % tints.Length]);
                    SetFloat(ghost, "wanderRadius", 0.45f);
                    SetVector2(ghost, "heightRange", new Vector2(1.4f, 2.9f));
                    SetFloat(ghost, "curiosityRadius", 0f);
                    go.AddComponent<SoulPickup>();
                }
            }
            Vector3 Y(Vector3 v, float rise = 0f) => v + Vector3.up * (Y3 + rise);
            Cluster("Souls_Dock", Y(LiftXZ + new Vector3(-9f, 0f, 2f)), 3);
            Cluster("Souls_NE", Y(Dir(45f * Mathf.Deg2Rad) * Ring3), 4);
            Cluster("Souls_NW", Y(Dir(315f * Mathf.Deg2Rad) * Ring3), 4);
            Cluster("Souls_East", Y(Dir(90f * Mathf.Deg2Rad) * (Ring3 + RingWidth3 * 0.5f + 10.5f) + new Vector3(0f, 0f, -3f), 2f), 4);
            Cluster("Souls_West", Y(Dir(270f * Mathf.Deg2Rad) * (Ring3 + RingWidth3 * 0.5f + 10.5f) + new Vector3(0f, 0f, 3f), -2f), 4);
            Cluster("Souls_Sanctum", Y(new Vector3(6.5f, 0f, -7f), SanctumRise), 3);
        }
    }
}
