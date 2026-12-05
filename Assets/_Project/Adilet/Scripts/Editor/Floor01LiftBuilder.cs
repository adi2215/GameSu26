using UnityEditor;
using UnityEngine;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Часть сборки этажа 1: лифт наверх и всё, что видно во время подъёма.
    /// Лифт — открытая квадратная платформа в каркасе на северной внешней стене Башни (z = 66). Вместо голых кубов —
    /// модели с текстурами (Floor01LiftModels.cs): каменная плита с фасками и плиточным полом, резная балюстрада,
    /// тумбы с фонарями, тёмный киль снизу; стойки и балки каркаса — тоже модели.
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
        private const float LiftHalf = 4f;          // платформа 8 × 8
        private const float ShaftPostX = 4.6f;      // стойки каркаса
        private const float ShaftPostZNear = 61.4f;
        private const float ShaftPostZFar = 70.6f;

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

            // Материалы с развёрткой меша (не мировой): на движущейся платформе текстура не «плывёт»
            var lm = CreateLiftMaterials();
            var root = new GameObject("TowerLift").transform;
            root.position = new Vector3(0f, 0f, LiftZ);
            var lights = new System.Collections.Generic.List<GameObject>();

            // --- Движущаяся платформа 8 × 8: каменная плита с фасками, плиточный пол, балюстрада, тумбы с фонарями, киль
            var car = new GameObject("Car").transform;
            car.SetParent(root, false);

            LiftModel("Base", car, new Vector3(0f, -0.75f, 0f), LiftBox(new Vector3(LiftHalf * 2f, 1.5f, LiftHalf * 2f), 0.12f, 0.5f), lm.Stone,
                new Vector3(LiftHalf * 2f, 1.5f, LiftHalf * 2f));
            LiftModel("Deck", car, new Vector3(0f, 0.01f, 0f), LiftBox(new Vector3(7.3f, 0.04f, 7.3f), 0.015f, 0.5f), lm.Plate);
            LiftModel("Keel", car, new Vector3(0f, -1.5f, 0f), LiftFrustum(7.4f, 3.2f, 1.6f, 1f), lm.Dark);

            // Балюстрада по трём сторонам; со стороны Башни (юг) — такая же, но это ворота: уходят в пол, когда открыты
            const float railOffset = 3.85f, railLength = 7.24f;
            var rail = LiftBalustrade(railLength, 1f);
            var railCollider = new Vector3(railLength + 0.5f, 1.1f, 0.3f);
            var railCenter = new Vector3(0f, 0.55f, 0f);
            LiftModel("Rail_W", car, new Vector3(-railOffset, 0f, 0f), rail, lm.Rail, railCollider, railCenter).transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            LiftModel("Rail_E", car, new Vector3(railOffset, 0f, 0f), rail, lm.Rail, railCollider, railCenter).transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            LiftModel("Rail_N", car, new Vector3(0f, 0f, railOffset), rail, lm.Rail, railCollider, railCenter);
            var gateGo = LiftModel("Rail_Gate", car, new Vector3(0f, 0f, -railOffset), rail, lm.Rail, railCollider, railCenter);
            var gate = gateGo.AddComponent<Gate>();
            SetVector3(gate, "openOffset", new Vector3(0f, -1.15f, 0f));
            SetFloat(gate, "duration", 0.9f);
            SetFloat(gate, "dustRadius", 3f);

            // Тумбы по углам с навершиями
            var newel = LiftBox(new Vector3(0.46f, 1.3f, 0.46f), 0.05f, 1f);
            var newelCap = LiftPyramid(0.56f, 0.3f, 1f);
            foreach (var corner in new[] { new Vector3(-railOffset, 0f, railOffset), new Vector3(railOffset, 0f, railOffset),
                         new Vector3(-railOffset, 0f, -railOffset), new Vector3(railOffset, 0f, -railOffset) })
            {
                LiftModel("Newel", car, corner + Vector3.up * 0.65f, newel, lm.Stone, new Vector3(0.46f, 1.3f, 0.46f));
                LiftModel("NewelCap", car, corner + Vector3.up * 1.3f, newelCap, lm.Dark);
            }

            // Огни (зажигаются, когда лифт просыпается)
            var carLights = new GameObject("Lights").transform;
            carLights.SetParent(car, false);
            lights.Add(carLights.gameObject);
            CreateBlock(PrimitiveType.Cube, "Band_N", carLights, new Vector3(0f, -0.35f, LiftHalf), new Vector3(8.1f, 0.14f, 0.1f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Band_S", carLights, new Vector3(0f, -0.35f, -LiftHalf), new Vector3(8.1f, 0.14f, 0.1f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Band_W", carLights, new Vector3(-LiftHalf, -0.35f, 0f), new Vector3(0.1f, 0.14f, 8.1f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "Band_E", carLights, new Vector3(LiftHalf, -0.35f, 0f), new Vector3(0.1f, 0.14f, 8.1f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "RailGlow_W", carLights, new Vector3(-railOffset, 1.12f, 0f), new Vector3(0.1f, 0.04f, railLength), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "RailGlow_E", carLights, new Vector3(railOffset, 1.12f, 0f), new Vector3(0.1f, 0.04f, railLength), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "RailGlow_N", carLights, new Vector3(0f, 1.12f, railOffset), new Vector3(railLength, 0.04f, 0.1f), w.Glow, false);
            foreach (var corner in new[] { new Vector3(-railOffset, 1.8f, railOffset), new Vector3(railOffset, 1.8f, railOffset),
                         new Vector3(-railOffset, 1.8f, -railOffset), new Vector3(railOffset, 1.8f, -railOffset) })
                CreateBlock(PrimitiveType.Cube, "Lantern", carLights, corner, Vector3.one * 0.32f, w.Lantern, false)
                    .transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            // Знак на полу — простая «звезда-компас»: контур ромба, четыре луча из его углов и камень в середине
            var sigil = new GameObject("Sigil").transform;
            sigil.SetParent(carLights, false);
            sigil.localPosition = Vector3.up * 0.045f;
            const float sigilHalf = 1.25f; // от центра до угла ромба
            float edge = sigilHalf * Mathf.Sqrt(2f);
            for (int i = 0; i < 4; i++)
            {
                float deg = i * 90f;
                Vector3 mid = Dir((deg + 45f) * Mathf.Deg2Rad) * (sigilHalf * 0.7071f);
                CreateBlock(PrimitiveType.Cube, "Edge_" + i, sigil, mid, new Vector3(edge, 0.03f, 0.1f), w.Glow, false)
                    .transform.localRotation = Quaternion.Euler(0f, deg + 45f, 0f);
                Vector3 dir = Dir(deg * Mathf.Deg2Rad);
                CreateBlock(PrimitiveType.Cube, "Ray_" + i, sigil, dir * (sigilHalf + 0.55f), new Vector3(0.1f, 0.03f, 0.9f), w.Glow, false)
                    .transform.localRotation = Quaternion.Euler(0f, deg, 0f);
            }
            CreateBlock(PrimitiveType.Cube, "Gem", sigil, Vector3.up * 0.01f, new Vector3(0.5f, 0.04f, 0.5f), w.Lantern, false)
                .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);

            // Стрелка «сюда» над платформой: светится, покачивается и медленно вращается, пока лифт ждёт героиню
            var arrow = new GameObject("ReadyArrow");
            arrow.transform.SetParent(car, false);
            arrow.transform.localPosition = Vector3.up * 3.6f;
            LiftModel("Head", arrow.transform, Vector3.zero, LiftPyramid(1.1f, 0.9f, 1f), w.Lantern).transform.localRotation = Quaternion.Euler(180f, 45f, 0f);
            LiftModel("Shaft", arrow.transform, Vector3.up * 0.55f, LiftBox(new Vector3(0.36f, 0.9f, 0.36f), 0.04f, 1f), w.Lantern)
                .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            AddFloating(arrow, 0.35f, 2.2f, new Vector3(0f, 90f, 0f));
            CreateBlock(PrimitiveType.Cube, "KeelGlow", carLights, new Vector3(0f, -3.12f, 0f), new Vector3(1.6f, 0.06f, 1.6f), w.Glow, false)
                .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);

            // Пылинки вокруг (в мировых координатах — проносятся мимо, пока едем)
            var specks = CreateParticles("SpeedSpecks", car, new Vector3(0f, 9f, 0f), m.ParticleSpeck, true);
            ConfigureAmbient(specks, new Vector3(26f, 8f, 26f), 0f, new Vector2(2.5f, 4f), new Vector2(0f, 0.2f),
                new Vector2(0.05f, 0.22f), new Color(0.5f, 0.5f, 0.55f), new Color(0.25f, 0.25f, 0.3f), 0f, 600, 0.3f);

            // --- Неподвижный каркас шахты (уходит в бездну и выше площадки): каменные стойки, тёмные балки
            var shaft = new GameObject("Shaft").transform;
            shaft.SetParent(root, false);
            var shaftLights = new GameObject("GuideLights").transform;
            shaftLights.SetParent(shaft, false);
            lights.Add(shaftLights.gameObject);

            const float bottom = -60f, top = 110f;
            float postHeight = top - bottom;
            float postY = (top + bottom) * 0.5f;
            float nearZ = ShaftPostZNear - LiftZ, farZ = ShaftPostZFar - LiftZ;
            var post = LiftBox(new Vector3(0.7f, postHeight, 0.7f), 0.08f, 0.5f);
            var postCap = LiftPyramid(1.1f, 0.7f, 1f);
            foreach (float x in new[] { -ShaftPostX, ShaftPostX })
            {
                foreach (float z in new[] { nearZ, farZ })
                {
                    LiftModel("Post", shaft, new Vector3(x, postY, z), post, lm.Stone);
                    LiftModel("PostCap", shaft, new Vector3(x, top, z), postCap, lm.Dark);
                    CreateBlock(PrimitiveType.Cube, "PostLantern", shaft, new Vector3(x, top + 1.2f, z), Vector3.one * 0.7f, w.Lantern, false)
                        .transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                    CreateBlock(PrimitiveType.Cube, "GuideGlow", shaftLights,
                        new Vector3(x - Mathf.Sign(x) * 0.4f, postY, z - Mathf.Sign(z) * 0.4f), new Vector3(0.12f, postHeight, 0.12f), w.Glow, false);
                }
            }

            var beamAcross = LiftBox(new Vector3(ShaftPostX * 2f + 0.7f, 0.5f, 0.5f), 0.06f, 1f);
            var beamAlong = LiftBox(new Vector3(0.5f, 0.5f, farZ - nearZ + 0.7f), 0.06f, 1f);
            for (float y = -48f; y <= top; y += 12f)
            {
                LiftModel("Beam_N", shaft, new Vector3(0f, y, farZ), beamAcross, lm.Dark);
                LiftModel("Beam_W", shaft, new Vector3(-ShaftPostX, y, 0f), beamAlong, lm.Dark);
                LiftModel("Beam_E", shaft, new Vector3(ShaftPostX, y, 0f), beamAlong, lm.Dark);
                if (y > 4f && Mathf.Abs(y - LiftTopHeight) > 4f) // проходы на старте и на прибытии свободны
                    LiftModel("Beam_S", shaft, new Vector3(0f, y, nearZ), beamAcross, lm.Dark);
            }

            // --- Знак Стража на стене Башни у остановки (виден за спиной во время выбора карточек)
            BuildGuardianSigil(new Vector3(0f, LiftStopHeight + 5f, 56.2f), w);

            // --- Площадка наверху и Врата второго этажа
            BuildTopLanding(w, lm, out refs.ArrivalCheckpoint, out refs.Portal, out var exitZone);
            RestoreExitRails();

            // --- Компоненты
            var lift = root.gameObject.AddComponent<TowerLift>();
            SetObject(lift, "car", car);
            SetObject(lift, "carGate", gate);
            SetObject(lift, "readyArrow", arrow);
            SetObjectArray(lift, "sleepingLights", lights.ToArray());
            SetObject(lift, "speedParticles", specks);
            SetObjectArray(lift, "upgradePool", upgrades);
            SetObject(lift, "arrivalCheckpoint", refs.ArrivalCheckpoint);
            SetFloat(lift, "stopHeight", LiftStopHeight);
            SetFloat(lift, "topHeight", LiftTopHeight);
            SetFloat(lift, "radius", 6f);
            SetString(lift, "promptText", "Подняться на лифте");
            refs.Lift = lift;

            var exit = exitZone.gameObject.AddComponent<FloorExit>();
            SetObject(exit, "player", player);
            SetObject(exit, "portal", refs.Portal);
            refs.Exit = exit;

            return refs;
        }

        /// <summary>
        /// Tools → Adilet → Rebuild Floor 01 Lift (Open Scene) — пересобрать только лифт (платформа, каркас,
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
            Debug.Log("[Adilet] Лифт этажа 1 пересобран (квадратная платформа из моделей с текстурами). Сохрани сцену (Ctrl+S).");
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

        private static void BuildTopLanding(WhiteMaterials w, LiftMaterials lm, out Transform checkpoint, out Transform portal, out BoxCollider exitZone)
        {
            var root = new GameObject("TopLanding").transform;
            float y = LiftTopHeight;
            const float southZ = 53f, northZ = 62f;
            float midZ = (southZ + northZ) * 0.5f;
            float length = northZ - southZ;

            LiftModel("Deck", root, new Vector3(0f, y - 0.75f, midZ), LiftBox(new Vector3(8.4f, 1.5f, length), 0.12f, 0.5f), lm.Stone,
                new Vector3(8.4f, 1.5f, length));
            LiftModel("DeckPlate", root, new Vector3(0f, y + 0.01f, midZ), LiftBox(new Vector3(7.4f, 0.04f, length - 0.6f), 0.015f, 0.5f), lm.Plate);
            var landingRail = LiftBalustrade(length - 0.5f, 1f);
            foreach (float x in new[] { -4.05f, 4.05f })
            {
                LiftModel(x < 0f ? "Rail_W" : "Rail_E", root, new Vector3(x, y, midZ), landingRail, lm.Rail,
                    new Vector3(length, 1.1f, 0.3f), new Vector3(0f, 0.55f, 0f)).transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                foreach (float z in new[] { southZ + 0.25f, northZ - 0.25f })
                {
                    LiftModel("Newel", root, new Vector3(x, y + 0.65f, z), LiftBox(new Vector3(0.46f, 1.3f, 0.46f), 0.05f, 1f), lm.Stone);
                    LiftModel("NewelCap", root, new Vector3(x, y + 1.3f, z), LiftPyramid(0.56f, 0.3f, 1f), lm.Dark);
                }
            }

            // Невидимые стенки: с площадки не упасть
            AddInvisibleWall(root, "Block_W", new Vector3(-4.35f, y + 1.5f, midZ), new Vector3(0.3f, 3f, length));
            AddInvisibleWall(root, "Block_E", new Vector3(4.35f, y + 1.5f, midZ), new Vector3(0.3f, 3f, length));
            AddInvisibleWall(root, "Block_S", new Vector3(0f, y + 1.5f, southZ - 0.2f), new Vector3(8.4f, 3f, 0.3f));

            // Врата второго этажа: тёмные пилоны, белое сияние внутри
            const float portalZ = 54f;
            var pylon = LiftBox(new Vector3(1.2f, 9f, 1.2f), 0.1f, 0.5f);
            LiftModel("Pylon_W", root, new Vector3(-2.6f, y + 4.5f, portalZ), pylon, lm.DarkStone, new Vector3(1.2f, 9f, 1.2f));
            LiftModel("Pylon_E", root, new Vector3(2.6f, y + 4.5f, portalZ), pylon, lm.DarkStone, new Vector3(1.2f, 9f, 1.2f));
            LiftModel("Lintel", root, new Vector3(0f, y + 9.6f, portalZ), LiftBox(new Vector3(6.6f, 1.2f, 1.4f), 0.1f, 0.5f), lm.DarkStone,
                new Vector3(6.6f, 1.2f, 1.4f));
            foreach (float x in new[] { -2.6f, 2.6f })
                LiftModel("PylonCap", root, new Vector3(x, y + 10.2f, portalZ), LiftPyramid(1.3f, 0.6f, 1f), lm.Dark);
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

        /// <summary>Бортики моста из зала Стража (ExitRail_W/E, Floor01Builder) — до края платформы, как были (z 54…62).</summary>
        private static void RestoreExitRails()
        {
            foreach (var name in new[] { "ExitRail_W", "ExitRail_E" })
            {
                var rail = GameObject.Find(name);
                if (rail == null)
                    continue;
                var t = rail.transform;
                Undo.RecordObject(t, "Restore exit rail");
                var scale = t.localScale;
                scale.z = 8f;
                t.localScale = scale;
                t.position = new Vector3(t.position.x, t.position.y, 58f);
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
