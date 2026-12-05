using UnityEditor;
using UnityEngine;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Часть сборки этажа 1: лифт наверх и всё, что видно во время подъёма.
    /// Лифт — круг лифта Исатая (тот же, что на этаже 2: префаб Isatay/Prefabs/LiftCar — каменная чаша со светящимися швами)
    /// в каркасе на северной внешней стене Башни (z = 66); внизу и наверху — причалы-кольца, как на этаже 3.
    /// Старт на уровне пола (мост из зала Стража через проём в стене), остановка на 50 м
    /// у Знака Стража (карточки прокачки), прибытие на 100.3 м — площадка и Врата второго этажа.
    /// «Задник» для подъёма стоит к востоку и западу от лифта — туда смотрит камера в общих планах
    /// (на юг нельзя: там сама Башня): далёкие башни, вертикальные кольца-гало, плиты, море облаков.
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string UpgradesFolder = Root + "/Data/Upgrades";

        private const float LiftZ = 66f;
        private const float LiftStopHeight = 50f;
        private const float LiftTopHeight = 100.3f;
        private const string IsatayLiftPrefab = "Assets/_Project/Isatay/Prefabs/LiftCar.prefab";
        private const float LiftRadius = 3.3f;      // круг лифта Исатая (SM_Lift)
        private const float LiftCarTop = 0.11f;     // верх круга чуть выше причала — как у Исатая (Floor03Link.LiftCarTop)
        private const float LiftDockOuter = 6.6f;   // причалы-кольца внизу и наверху
        private const float ShaftRadius = 5.2f;     // четыре стойки каркаса по бокам от круга (60°, 120°, 240°, 300°)

        private struct LiftRefs
        {
            public TowerLift Lift;
            public Transform ArrivalCheckpoint;
            public Transform Portal;
            public FloorExit Exit;
        }

        // =====================================================================
        // Карточки прокачки
        // =====================================================================

        private static PlayerUpgrade[] CreateUpgrades()
        {
            EnsureFolder(UpgradesFolder);
            string f = UpgradesFolder + "/";

            PlayerUpgrade Make(string file, string title, string description, string value, UpgradeStat stat,
                float amount, UpgradeRarity rarity, bool unique = false) =>
                GetOrCreateAsset<PlayerUpgrade>(f + file + ".asset", u =>
                {
                    u.title = title;
                    u.description = description;
                    u.valueLabel = value;
                    u.stat = stat;
                    u.amount = amount;
                    u.rarity = rarity;
                    u.unique = unique;
                });

            return new[]
            {
                Make("Up_StoneFortress", "Крепость Камня", "+30 к максимуму ОЗ. Раны затягиваются полностью.", "+30",
                    UpgradeStat.MaxHealth, 30f, UpgradeRarity.Common),
                Make("Up_WandererBoots", "Сапоги Странника", "Бег быстрее на 12%.", "+12%",
                    UpgradeStat.MoveSpeed, 0.12f, UpgradeRarity.Common),
                Make("Up_GuardianBlade", "Клинок Стража", "Удар клинком сильнее на 30%.", "+30%",
                    UpgradeStat.MeleeDamage, 0.3f, UpgradeRarity.Common),
                Make("Up_BerserkFury", "Ярость Берсерка", "Замах и восстановление после удара быстрее на 20%.", "+20%",
                    UpgradeStat.AttackSpeed, 0.2f, UpgradeRarity.Rare),
                Make("Up_HunterEye", "Око Охотника", "Выстрел сильнее на 40%.", "+40%",
                    UpgradeStat.ShotDamage, 0.4f, UpgradeRarity.Common),
                Make("Up_QuickString", "Быстрая Тетива", "Перезарядка выстрела короче на 25%.", "−25%",
                    UpgradeStat.FireRate, 0.25f, UpgradeRarity.Rare),
                Make("Up_TripleVolley", "Тройной Залп", "Каждый выстрел — три снаряда веером.", "×3",
                    UpgradeStat.MultiShot, 2f, UpgradeRarity.Epic, true),
                Make("Up_ShadowStep", "Шаг Тени", "Рывок дальше на 35%.", "+35%",
                    UpgradeStat.DashDistance, 0.35f, UpgradeRarity.Common),
                Make("Up_WindGust", "Порыв Ветра", "Перезарядка рывка короче на 40%.", "−40%",
                    UpgradeStat.DashCooldown, 0.4f, UpgradeRarity.Rare),
                Make("Up_SlimeThirst", "Жажда Слизня", "Каждый удар клинком лечит 2 ОЗ.", "+2 ОЗ",
                    UpgradeStat.Lifesteal, 2f, UpgradeRarity.Epic, true),
            };
        }

        // =====================================================================
        // Лифт
        // =====================================================================

        private static LiftRefs BuildLift(WhiteMaterials w, Materials m, PlayerUpgrade[] upgrades, TestPlayer player)
        {
            var refs = new LiftRefs();

            // Материалы без текстур: на движущейся платформе текстура в мировых координатах «поплыла» бы
            var metal = PS1("M_F1_LiftMetal", new Color(0.2f, 0.2f, 0.24f), null, 0.25f, 0f, snap: 0f);
            var trim = PS1("M_F1_LiftTrim", new Color(0.7f, 0.71f, 0.75f), null, 0.25f, 0f, snap: 0f);

            var root = new GameObject("TowerLift").transform;
            root.position = new Vector3(0f, 0f, LiftZ);
            var lights = new System.Collections.Generic.List<GameObject>();

            // --- Движущаяся платформа: тот же круг, что на этаже 2 (префаб Исатая). Без перил — просто круг.
            var car = new GameObject("Car").transform;
            car.SetParent(root, false);
            var body = car.gameObject.AddComponent<Rigidbody>(); // как у Исатая: кинематический — везёт героиню
            body.isKinematic = true;
            body.useGravity = false;

            GameObject carGlow;
            var liftPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(IsatayLiftPrefab);
            if (liftPrefab != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(liftPrefab, car);
                model.name = "LiftCar";
                model.transform.localPosition = Vector3.up * LiftCarTop;
                model.transform.localRotation = Quaternion.identity;
                var glowT = FindDeep(model.transform, "Lift_Glow");
                carGlow = glowT != null ? glowT.gameObject : null;
            }
            else
            {
                Debug.LogWarning("[Adilet] Нет префаба круга лифта Исатая (" + IsatayLiftPrefab + ") — запусти Tools → Isatay → Build Lift Prefab " +
                                 "и пересобери лифт. Пока — простой круг.");
                carGlow = BuildFallbackLiftDisc(car, w, metal, trim);
            }
            if (carGlow != null)
                lights.Add(carGlow);

            // Пылинки вокруг (в мировых координатах — проносятся мимо, пока едем)
            var specks = CreateParticles("SpeedSpecks", car, new Vector3(0f, 9f, 0f), m.ParticleSpeck, true);
            ConfigureAmbient(specks, new Vector3(26f, 8f, 26f), 0f, new Vector2(2.5f, 4f), new Vector2(0f, 0.2f),
                new Vector2(0.05f, 0.22f), new Color(0.5f, 0.5f, 0.55f), new Color(0.25f, 0.25f, 0.3f), 0f, 600, 0.3f);

            // --- Причалы-кольца: внизу (у моста из зала Стража) и наверху (у площадки Врат), как на этажах 2 и 3
            var dockLights = new GameObject("DockLights").transform;
            dockLights.SetParent(root, false);
            lights.Add(dockLights.gameObject);
            BuildLiftDock(root, dockLights, "Dock_Bottom", 0f, 30f, w, metal, trim);
            BuildLiftDock(root, dockLights, "Dock_Top", LiftTopHeight, 40f, w, metal, trim);

            // --- Неподвижный каркас шахты: четыре стойки по бокам (симметрично) и кольца (уходят в бездну и выше площадки)
            var shaft = new GameObject("Shaft").transform;
            shaft.SetParent(root, false);
            var shaftLights = new GameObject("GuideLights").transform;
            shaftLights.SetParent(shaft, false);
            lights.Add(shaftLights.gameObject);

            const float bottom = -60f, top = 110f;
            float postHeight = top - bottom;
            float postY = (top + bottom) * 0.5f;
            foreach (float deg in new[] { 60f, 120f, 240f, 300f }) // по бокам от круга — ни посередине, ни перед камерой
            {
                Vector3 dir = Dir(deg * Mathf.Deg2Rad);
                Vector3 p = dir * ShaftRadius;
                CreateBlock(PrimitiveType.Cube, "Post", shaft, p + Vector3.up * postY, new Vector3(0.7f, postHeight, 0.7f), w.Pillar, false)
                    .transform.localRotation = Quaternion.Euler(0f, deg, 0f);
                CreateBlock(PrimitiveType.Cube, "PostCap", shaft, p + Vector3.up * (top + 0.6f), Vector3.one * 1.2f, w.Lantern, false)
                    .transform.localRotation = Quaternion.Euler(45f, deg, 45f);
                CreateBlock(PrimitiveType.Cube, "GuideGlow", shaftLights, dir * (ShaftRadius - 0.45f) + Vector3.up * postY,
                    new Vector3(0.12f, postHeight, 0.12f), w.Glow, false);
            }

            // Кольца каркаса (у причалов колец нет — там сами причалы)
            const int ringSegments = 20;
            float ringLength = 2f * Mathf.PI * ShaftRadius / ringSegments * 1.05f;
            for (float y = -48f; y <= top; y += 12f)
            {
                if (Mathf.Abs(y) < 4f || Mathf.Abs(y - LiftTopHeight) < 4f)
                    continue;
                for (int i = 0; i < ringSegments; i++)
                {
                    float deg = (i + 0.5f) * 360f / ringSegments;
                    var beam = CreateBlock(PrimitiveType.Cube, "Ring", shaft, Dir(deg * Mathf.Deg2Rad) * ShaftRadius + Vector3.up * y,
                        new Vector3(ringLength, 0.5f, 0.5f), w.Pillar, false);
                    beam.transform.localRotation = Quaternion.Euler(0f, deg, 0f);
                }
            }

            // --- Знак Стража на стене Башни у остановки (виден за спиной во время выбора карточек)
            BuildGuardianSigil(new Vector3(0f, LiftStopHeight + 5f, 56.2f), w);

            // --- Площадка наверху и Врата второго этажа
            BuildTopLanding(w, trim, out refs.ArrivalCheckpoint, out refs.Portal, out var exitZone);
            FitExitRailsToDock();

            // --- Компоненты
            var lift = root.gameObject.AddComponent<TowerLift>();
            SetObject(lift, "car", car);
            SetObjectArray(lift, "sleepingLights", lights.ToArray());
            SetObject(lift, "speedParticles", specks);
            SetObjectArray(lift, "upgradePool", upgrades);
            SetObject(lift, "arrivalCheckpoint", refs.ArrivalCheckpoint);
            SetFloat(lift, "stopHeight", LiftStopHeight);
            SetFloat(lift, "topHeight", LiftTopHeight);
            SetFloat(lift, "radius", 6f);
            SetFloat(lift, "carRadius", LiftRadius - 0.3f);
            SetString(lift, "promptText", "Подняться на лифте");
            refs.Lift = lift;

            var exit = exitZone.gameObject.AddComponent<FloorExit>();
            SetObject(exit, "player", player);
            SetObject(exit, "portal", refs.Portal);
            refs.Exit = exit;

            return refs;
        }

        /// <summary>
        /// Причал-кольцо вокруг круга лифта (как на этажах Исатая): плиты, тёмный бортик, светящийся пунктир и кромка,
        /// парапет с фонарями по внешнему краю — кроме стороны Башни (юг, ±openHalfAngle), откуда заходят.
        /// Верх плит — на высоте top (локально от корня лифта).
        /// </summary>
        private static void BuildLiftDock(Transform root, Transform lights, string name, float top, float openHalfAngle,
            WhiteMaterials w, Material metal, Material trim)
        {
            var dock = new GameObject(name).transform;
            dock.SetParent(root, false);
            dock.localPosition = Vector3.up * top;
            const int segments = 24;
            const float inner = LiftRadius + 0.08f;
            for (int i = 0; i < segments; i++)
            {
                float deg = (i + 0.5f) * 360f / segments;
                Vector3 dir = Dir(deg * Mathf.Deg2Rad);
                var plate = CreateBlock(PrimitiveType.Cube, "Plate_" + i, dock, dir * ((inner + LiftDockOuter) * 0.5f) + Vector3.down * 0.75f,
                    new Vector3(2f * Mathf.PI * LiftDockOuter / segments * 1.05f, 1.5f, LiftDockOuter - inner), w.Floor, true);
                plate.transform.localRotation = Quaternion.Euler(0f, deg, 0f);
                var fascia = CreateBlock(PrimitiveType.Cube, "Fascia_" + i, dock, dir * (LiftDockOuter + 0.15f) + Vector3.down * 0.95f,
                    new Vector3(2f * Mathf.PI * (LiftDockOuter + 0.15f) / segments * 1.05f, 1.7f, 0.4f), metal, false);
                fascia.transform.localRotation = Quaternion.Euler(0f, deg, 0f);
                var under = CreateBlock(PrimitiveType.Cube, "Corbel_" + i, dock, dir * (LiftDockOuter - 1.2f) + Vector3.down * 2.2f,
                    new Vector3(0.7f, 1.4f, 1.8f), w.Pillar, false);
                under.transform.localRotation = Quaternion.Euler(0f, deg, 0f);

                var glow = CreateBlock(PrimitiveType.Cube, "Glow_" + i, lights, root.InverseTransformPoint(dock.TransformPoint(dir * 6.3f + Vector3.up * 0.02f)),
                    new Vector3(0.9f, 0.04f, 0.1f), w.Glow, false);
                glow.transform.localRotation = Quaternion.Euler(0f, deg, 0f);
                var edge = CreateBlock(PrimitiveType.Cube, "Edge_" + i, dock, dir * (inner + 0.12f) + Vector3.up * 0.015f,
                    new Vector3(2f * Mathf.PI * inner / segments * 0.7f, 0.03f, 0.1f), trim, false);
                edge.transform.localRotation = Quaternion.Euler(0f, deg, 0f);
            }

            // Невидимый бортик по внешнему краю (видимых перил нет), кроме прохода к Башне
            const int barrierSegments = 28;
            float barrierLength = 2f * Mathf.PI * LiftDockOuter / barrierSegments * 1.08f;
            for (int i = 0; i < barrierSegments; i++)
            {
                float deg = (i + 0.5f) * 360f / barrierSegments;
                if (Mathf.Abs(Mathf.DeltaAngle(deg, 180f)) < openHalfAngle)
                    continue;
                var barrier = new GameObject("Barrier_" + i);
                barrier.transform.SetParent(dock, false);
                barrier.transform.localPosition = Dir(deg * Mathf.Deg2Rad) * (LiftDockOuter + 0.15f) + Vector3.up * 1.5f;
                barrier.transform.localRotation = Quaternion.Euler(0f, deg, 0f);
                barrier.AddComponent<BoxCollider>().size = new Vector3(barrierLength, 3f, 0.3f);
            }
        }

        /// <summary>Если префаба Исатая нет: простой круг в его стиле (тёмный диск, вставка, руны, светящийся обод). Вернёт огни.</summary>
        private static GameObject BuildFallbackLiftDisc(Transform car, WhiteMaterials w, Material metal, Material trim)
        {
            var disc = CreateBlock(PrimitiveType.Cylinder, "Disc", car, new Vector3(0f, LiftCarTop - 0.15f, 0f),
                new Vector3(LiftRadius * 2f, 0.15f, LiftRadius * 2f), metal, false);
            var collider = disc.AddComponent<MeshCollider>();
            collider.sharedMesh = disc.GetComponent<MeshFilter>().sharedMesh;
            collider.convex = true;
            CreateBlock(PrimitiveType.Cylinder, "Inlay", car, new Vector3(0f, LiftCarTop + 0.005f, 0f),
                new Vector3(LiftRadius * 1.5f, 0.005f, LiftRadius * 1.5f), trim, false);
            var glow = new GameObject("Lift_Glow");
            glow.transform.SetParent(car, false);
            for (int i = 0; i < 16; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 16f;
                CreateBlock(PrimitiveType.Cube, "Rim_" + i, glow.transform, Dir(a) * (LiftRadius - 0.2f) + Vector3.up * (LiftCarTop + 0.02f),
                    new Vector3(0.7f, 0.04f, 0.1f), w.Glow, false).transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                CreateBlock(PrimitiveType.Cube, "Rune_" + i, glow.transform, Dir(a) * 1.8f + Vector3.up * (LiftCarTop + 0.02f),
                    new Vector3(0.12f, 0.04f, 0.6f), w.Glow, false).transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            return glow;
        }

        /// <summary>
        /// Tools → Adilet → Rebuild Floor 01 Lift (Open Scene) — пересобрать только лифт (платформа, каркас, причалы,
        /// Знак Стража, площадка и Врата наверху) в открытой сцене этажа 1, не трогая остальное. Ссылки (BossEncounter,
        /// призраки, карточки, герой) переносятся со старого лифта.
        /// </summary>
        [MenuItem("Tools/Adilet/Rebuild Floor 01 Lift (Open Scene)", false, 4)]
        private static void RebuildFloor01Lift()
        {
            var old = Object.FindAnyObjectByType<TowerLift>(FindObjectsInactive.Include);
            if (old == null)
            {
                EditorUtility.DisplayDialog("Adilet", "В открытой сцене нет лифта (TowerLift). Открой Adilet_Floor01.", "Ок");
                return;
            }

            var so = new SerializedObject(old);
            var ghostTemplate = so.FindProperty("ghostTemplate").objectReferenceValue;
            var poolProperty = so.FindProperty("upgradePool");
            var upgrades = new PlayerUpgrade[poolProperty.arraySize];
            for (int i = 0; i < upgrades.Length; i++)
                upgrades[i] = poolProperty.GetArrayElementAtIndex(i).objectReferenceValue as PlayerUpgrade;
            if (upgrades.Length == 0)
                upgrades = CreateUpgrades();
            var player = Object.FindAnyObjectByType<TestPlayer>(FindObjectsInactive.Include);

            Undo.DestroyObjectImmediate(old.gameObject);
            foreach (var rootName in new[] { "TopLanding", "GuardianSigil" })
            {
                var stale = GameObject.Find(rootName);
                if (stale != null && stale.transform.parent == null)
                    Undo.DestroyObjectImmediate(stale);
            }

            var w = CreateWhiteMaterials();
            var m = CreateMaterials();
            var refs = BuildLift(w, m, upgrades, player);
            if (ghostTemplate != null)
                SetObject(refs.Lift, "ghostTemplate", ghostTemplate);
            var encounter = Object.FindAnyObjectByType<BossEncounter>(FindObjectsInactive.Include);
            if (encounter != null)
                SetObject(encounter, "lift", refs.Lift);

            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(refs.Lift.gameObject.scene);
            Selection.activeGameObject = refs.Lift.gameObject;
            Debug.Log("[Adilet] Лифт этажа 1 пересобран (круглая платформа, причалы). Сохрани сцену (Ctrl+S).");
        }

        private static void BuildGuardianSigil(Vector3 center, WhiteMaterials w)
        {
            var sigil = new GameObject("GuardianSigil").transform;
            sigil.position = center;

            void Ring(float radius, int count, float length, float thickness)
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = i * 360f / count;
                    float rad = angle * Mathf.Deg2Rad;
                    var piece = CreateBlock(PrimitiveType.Cube, "Seg", sigil,
                        new Vector3(Mathf.Sin(rad) * radius, Mathf.Cos(rad) * radius, 0f),
                        new Vector3(length, thickness, 0.12f), w.Glow, false);
                    piece.transform.localRotation = Quaternion.Euler(0f, 0f, -angle);
                }
            }

            Ring(6.5f, 28, 1.1f, 0.22f);
            Ring(3.8f, 16, 1.1f, 0.16f);
            CreateBlock(PrimitiveType.Cube, "Spine", sigil, Vector3.zero, new Vector3(0.16f, 11f, 0.12f), w.Glow, false);
            var eye = CreateBlock(PrimitiveType.Cube, "Eye", sigil, new Vector3(0f, 0f, 0.05f), new Vector3(1.4f, 1.4f, 0.14f), w.GlowWarm, false);
            eye.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        private static void BuildTopLanding(WhiteMaterials w, Material trim, out Transform checkpoint, out Transform portal, out BoxCollider exitZone)
        {
            var root = new GameObject("TopLanding").transform;
            float y = LiftTopHeight;
            const float southZ = 53f, northZ = 62f;
            float midZ = (southZ + northZ) * 0.5f;
            float length = northZ - southZ;

            CreateBlock(PrimitiveType.Cube, "Deck", root, new Vector3(0f, y - 0.75f, midZ), new Vector3(8.4f, 1.5f, length), w.Floor, true);
            // Бортики — до кольца причала, внутрь круга не заходят
            float railEnd = DockEdgeZ(4.05f) - 0.2f;
            float railMid = (southZ + railEnd) * 0.5f, railLength = railEnd - southZ;
            CreateBlock(PrimitiveType.Cube, "Rail_W", root, new Vector3(-4.05f, y + 0.5f, railMid), new Vector3(0.3f, 1f, railLength), trim, true);
            CreateBlock(PrimitiveType.Cube, "Rail_E", root, new Vector3(4.05f, y + 0.5f, railMid), new Vector3(0.3f, 1f, railLength), trim, true);

            // Невидимые стенки: с площадки не упасть (дальше — невидимый бортик причала)
            AddInvisibleWall(root, "Block_W", new Vector3(-4.35f, y + 1.5f, railMid), new Vector3(0.3f, 3f, railLength));
            AddInvisibleWall(root, "Block_E", new Vector3(4.35f, y + 1.5f, railMid), new Vector3(0.3f, 3f, railLength));
            AddInvisibleWall(root, "Block_S", new Vector3(0f, y + 1.5f, southZ - 0.2f), new Vector3(8.4f, 3f, 0.3f));

            // Врата второго этажа: тёмные пилоны, белое сияние внутри
            const float portalZ = 54f;
            CreateBlock(PrimitiveType.Cube, "Pylon_W", root, new Vector3(-2.6f, y + 4.5f, portalZ), new Vector3(1.2f, 9f, 1.2f), w.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Pylon_E", root, new Vector3(2.6f, y + 4.5f, portalZ), new Vector3(1.2f, 9f, 1.2f), w.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Lintel", root, new Vector3(0f, y + 9.6f, portalZ), new Vector3(6.6f, 1.2f, 1.4f), w.DoorLeaf, true);
            CreateBlock(PrimitiveType.Cube, "Trim_W", root, new Vector3(-1.95f, y + 4.5f, portalZ + 0.62f), new Vector3(0.12f, 9f, 0.08f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Trim_E", root, new Vector3(1.95f, y + 4.5f, portalZ + 0.62f), new Vector3(0.12f, 9f, 0.08f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Trim_T", root, new Vector3(0f, y + 8.95f, portalZ + 0.72f), new Vector3(4f, 0.12f, 0.08f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Radiance", root, new Vector3(0f, y + 4.45f, portalZ), new Vector3(4f, 8.9f, 0.1f), w.DoorLight, false);

            portal = CreateMarker("PortalCenter", root, new Vector3(0f, y + 3f, portalZ), Quaternion.identity);
            checkpoint = CreateMarker("Checkpoint_Top", root, new Vector3(0f, y, 59f), Quaternion.Euler(0f, 180f, 0f));

            var zone = new GameObject("FloorExit");
            zone.transform.SetParent(root, false);
            zone.transform.position = new Vector3(0f, y + 1.5f, portalZ + 1.3f);
            exitZone = zone.AddComponent<BoxCollider>();
            exitZone.size = new Vector3(4f, 3f, 1.4f);
            exitZone.isTrigger = true;
        }

        /// <summary>Где на линии x внешний край причала-кольца (южная сторона), z.</summary>
        private static float DockEdgeZ(float x) => LiftZ - Mathf.Sqrt(Mathf.Max(0f, LiftDockOuter * LiftDockOuter - x * x));

        /// <summary>Бортики моста из зала Стража (ExitRail_W/E, Floor01Builder) — тоже до кольца причала, не внутрь круга.</summary>
        private static void FitExitRailsToDock()
        {
            foreach (var name in new[] { "ExitRail_W", "ExitRail_E" })
            {
                var rail = GameObject.Find(name);
                if (rail == null)
                    continue;
                var t = rail.transform;
                float start = t.position.z - t.lossyScale.z * 0.5f;
                float end = DockEdgeZ(Mathf.Abs(t.position.x) + t.lossyScale.x * 0.5f) - 0.15f;
                if (end <= start + 0.5f)
                    continue;
                Undo.RecordObject(t, "Fit exit rail");
                var scale = t.localScale;
                scale.z = end - start;
                t.localScale = scale;
                t.position = new Vector3(t.position.x, t.position.y, (start + end) * 0.5f);
            }
        }

        private static void AddInvisibleWall(Transform parent, string name, Vector3 position, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<BoxCollider>().size = size;
        }

        // =====================================================================
        // Задник для подъёма: далёкие башни, гало, плиты, море облаков
        // =====================================================================

        private static void BuildLiftVista(WhiteMaterials w, Materials m)
        {
            var rng = new System.Random(202);
            var root = new GameObject("LiftVista").transform;

            // Далёкие башни — силуэты в дымке (восток: первый отрезок подъёма, запад: второй)
            BuildDistantTower(root, "FarTower_East", new Vector3(300f, -40f, 330f), 44f, 300f, w, rng);
            BuildDistantTower(root, "FarTower_SouthEast", new Vector3(380f, -40f, -20f), 28f, 180f, w, rng);
            BuildDistantTower(root, "FarTower_West", new Vector3(-330f, -40f, 160f), 34f, 240f, w, rng);
            BuildDistantTower(root, "FarTower_NorthWest", new Vector3(-260f, -40f, 330f), 24f, 160f, w, rng);

            // Вертикальные кольца-гало, развёрнутые к лифту
            CreateWhiteRing(root, "Halo_East", new Vector3(170f, 60f, 150f), 38f, new Vector3(0f, 25f, 90f), 40,
                new Vector3(5f, 1.4f, 2.4f), new Vector3(0f, 2f, 0f), w, rng);
            CreateWhiteRing(root, "Halo_West", new Vector3(-200f, 140f, 90f), 55f, new Vector3(0f, -15f, 90f), 48,
                new Vector3(6f, 1.6f, 2.8f), new Vector3(0f, -1.5f, 0f), w, rng);

            // Парящие плиты и обломки: по сторонам от лифта
            for (int i = 0; i < 28; i++)
            {
                float angle = (i % 2 == 0 ? Range(rng, 35f, 135f) : Range(rng, 225f, 325f)) * Mathf.Deg2Rad;
                Vector3 position = Dir(angle) * Range(rng, 110f, 320f) + Vector3.up * Range(rng, -30f, 170f);
                CreateWhiteChunk(root, "VistaSlab_" + i, position, Range(rng, 6f, 26f), w, rng);
            }

            // Парящие монолиты со светящейся гранью
            for (int i = 0; i < 8; i++)
            {
                float angle = (i % 2 == 0 ? Range(rng, 40f, 130f) : Range(rng, 230f, 320f)) * Mathf.Deg2Rad;
                var monolith = new GameObject("Monolith_" + i);
                monolith.transform.SetParent(root, false);
                monolith.transform.position = Dir(angle) * Range(rng, 130f, 300f) + Vector3.up * Range(rng, 0f, 120f);
                monolith.transform.rotation = Quaternion.Euler(Range(rng, -8f, 8f), Range(rng, 0f, 360f), Range(rng, -8f, 8f));
                float height = Range(rng, 50f, 90f);
                CreateBlock(PrimitiveType.Cube, "Body", monolith.transform, Vector3.zero, new Vector3(6f, height, 6f), w.Pillar, false);
                CreateBlock(PrimitiveType.Cube, "Glow", monolith.transform, new Vector3(0f, 0f, 3.05f), new Vector3(0.5f, height * 0.8f, 0.1f), w.Glow, false);
                AddFloating(monolith, Range(rng, 1f, 3f), Range(rng, 0.05f, 0.15f), new Vector3(0f, Range(rng, -1f, 1f), 0f));
            }

            // Море облаков внизу
            var sea = CreateParticles("CloudSea", root, new Vector3(0f, -32f, 60f), w.Smoke, false);
            ConfigureSmoke(sea, false, new Vector3(800f, 12f, 700f), 0f, 0f, 16f, new Vector2(30f, 45f),
                new Vector2(40f, 80f), new Color(1f, 1f, 1f, 0.45f), new Color(0.92f, 0.94f, 0.98f, 0.6f), 600);

            // Облака на уровне подъёма — сквозь них «пролетаем»
            var wisps = CreateParticles("CloudWisps", root, new Vector3(0f, 55f, 85f), w.Smoke, false);
            ConfigureSmoke(wisps, false, new Vector3(320f, 70f, 110f), 0f, 0f, 3f, new Vector2(30f, 45f),
                new Vector2(20f, 40f), new Color(1f, 1f, 1f, 0.15f), new Color(0.95f, 0.96f, 1f, 0.25f), 120);
        }

        private static void BuildDistantTower(Transform parent, string name, Vector3 basePosition, float radius, float height,
            WhiteMaterials w, System.Random rng)
        {
            var tower = new GameObject(name).transform;
            tower.SetParent(parent, false);
            tower.position = basePosition;

            float y = 0f;
            float r = radius;
            int tiers = 4;
            for (int t = 0; t < tiers; t++)
            {
                float h = height / tiers * Range(rng, 0.8f, 1.2f);
                CreateBlock(PrimitiveType.Cylinder, "Tier_" + t, tower, new Vector3(0f, y + h * 0.5f, 0f),
                    new Vector3(r * 2f, h * 0.5f, r * 2f), w.Chunk, false);
                CreateBlock(PrimitiveType.Cylinder, "Ledge_" + t, tower, new Vector3(0f, y + h, 0f),
                    new Vector3(r * 2f + 4f, 0.8f, r * 2f + 4f), w.FloorDark, false);
                y += h;
                r *= 0.72f;
            }

            CreateBlock(PrimitiveType.Cube, "Beacon", tower, new Vector3(0f, y + 6f, 0f), new Vector3(2f, 12f, 2f), w.Glow, false);
        }
    }
}
