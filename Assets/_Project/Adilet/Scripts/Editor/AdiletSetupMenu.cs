using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Меню Tools → Adilet.
    /// 0 — собрать тестовую сцену целиком (арена, игрок, босс, манекен, эффекты).
    /// 1–3 — отдельные шаги для любой другой сцены.
    /// Файл лежит в папке Editor, поэтому в билд не попадает.
    /// </summary>
    public static class AdiletSetupMenu
    {
        private const string Root = "Assets/_Project/Adilet";
        private const string SettingsFolder = Root + "/Settings";
        private const string MaterialsFolder = Root + "/Art/Materials";
        private const string AttacksFolder = Root + "/Data/BossTest";
        private const string ScenesFolder = Root + "/Scenes";
        private const string ScenePath = ScenesFolder + "/Adilet_BossTest.unity";
        private const string BaseProfilePath = SettingsFolder + "/Adilet_StylizedProfile.asset";
        private const string HitProfilePath = SettingsFolder + "/Adilet_HitFlashProfile.asset";
        private const string ShaderName = "Hidden/Adilet/StylizedPost";

        private struct ArenaMaterials
        {
            public Material Floor, Pillar, Rune, Monolith;
            public Material Boss, BossEyes;
            public Material Player, PlayerAccent, Dummy;
            public Material TelegraphOuter, TelegraphFill;
        }

        // =====================================================================
        // 0. Всё сразу
        // =====================================================================

        [MenuItem("Tools/Adilet/0. Build Boss Test Scene", false, 0)]
        private static void BuildBossTestScene()
        {
            if (UniversalRenderPipeline.asset == null)
            {
                Debug.LogError("[Adilet] URP не активен. Проверь Project Settings → Graphics.");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("Adilet",
                    "Сцена Adilet_BossTest уже есть. Пересоздать её?\n" +
                    "Атаки, материалы и профили эффектов останутся как есть.",
                    "Пересоздать", "Отмена"))
                return;

            EnsureFolder(SettingsFolder);
            EnsureFolder(MaterialsFolder);
            EnsureFolder(AttacksFolder);
            EnsureFolder(ScenesFolder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var materials = CreateMaterials();
            SetupAtmosphere();
            BuildArenaGeometry(materials);

            var arenaGo = new GameObject("BossArena");
            var playerSpawn = CreateMarker("PlayerSpawn", arenaGo.transform, new Vector3(0f, 0f, -10f), Quaternion.identity);
            var bossSpawn = CreateMarker("BossSpawn", arenaGo.transform, new Vector3(0f, 0f, 8f), Quaternion.Euler(0f, 180f, 0f));

            var player = BuildTestPlayer(playerSpawn.position, playerSpawn.rotation, materials.Player, materials.PlayerAccent);
            BuildTrainingDummy(new Vector3(-9f, 1f, -6f), materials.Dummy);

            var attacks = CreateTestAttacks();
            var boss = BuildTestBoss(bossSpawn.position, bossSpawn.rotation, materials, attacks, player.transform);

            var arena = arenaGo.AddComponent<BossArena>();
            SetObject(arena, "boss", boss);
            SetObject(arena, "player", player);
            SetObject(arena, "playerSpawn", playerSpawn);
            SetObject(arena, "bossSpawn", bossSpawn);

            SetupPostProcessingInScene();

            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeGameObject = arenaGo;

            Debug.Log("[Adilet] Сцена Adilet_BossTest готова — жми Play. " +
                      "WASD бег, Shift спринт, ЛКМ удар, F1 старт, F2 фаза, F3 убить босса, F4 бессмертие, R сброс.");
        }

        // =====================================================================
        // 1–3. Отдельные шаги
        // =====================================================================

        [MenuItem("Tools/Adilet/1. Create Test Player", false, 11)]
        private static void CreateTestPlayerMenu()
        {
            var player = BuildTestPlayer(Vector3.zero, Quaternion.identity, null, null);
            Selection.activeGameObject = player.gameObject;
            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        }

        [MenuItem("Tools/Adilet/2. Create Training Dummy", false, 12)]
        private static void CreateTrainingDummyMenu()
        {
            var dummy = BuildTrainingDummy(new Vector3(0f, 1f, 4f), null);
            Selection.activeGameObject = dummy;
            EditorSceneManager.MarkSceneDirty(dummy.scene);
        }

        [MenuItem("Tools/Adilet/3. Setup Stylized Post-Processing", false, 13)]
        private static void SetupPostProcessingMenu()
        {
            if (UniversalRenderPipeline.asset == null)
            {
                Debug.LogError("[Adilet] URP не активен. Проверь Project Settings → Graphics.");
                return;
            }

            SetupPostProcessingInScene();
            Debug.Log("[Adilet] Пост-процессинг настроен. Смотри в Game view.");
        }

        // =====================================================================
        // Окружение
        // =====================================================================

        private static ArenaMaterials CreateMaterials()
        {
            return new ArenaMaterials
            {
                Floor = GetOrCreateMaterial("M_Floor", new Color(0.2f, 0.18f, 0.26f), false),
                Pillar = GetOrCreateMaterial("M_Pillar", new Color(0.34f, 0.31f, 0.42f), false),
                Rune = GetOrCreateMaterial("M_Rune_Glow", new Color(0.3f, 1.8f, 2f), true),
                Monolith = GetOrCreateMaterial("M_Monolith", new Color(0.12f, 0.1f, 0.18f), false),
                Boss = GetOrCreateMaterial("M_Boss_Stone", new Color(0.5f, 0.42f, 0.38f), false),
                BossEyes = GetOrCreateMaterial("M_Boss_Glow", new Color(3f, 0.4f, 1.4f), true),
                Player = GetOrCreateMaterial("M_Player", new Color(0.9f, 0.88f, 0.95f), false),
                PlayerAccent = GetOrCreateMaterial("M_Player_Glow", new Color(0.2f, 1.2f, 1.5f), true),
                Dummy = GetOrCreateMaterial("M_Dummy", new Color(0.6f, 0.45f, 0.3f), false),
                TelegraphOuter = GetOrCreateMaterial("M_Telegraph_Outer", new Color(0.45f, 0.03f, 0.1f), true),
                TelegraphFill = GetOrCreateMaterial("M_Telegraph_Fill", new Color(2f, 0.15f, 0.45f), true),
            };
        }

        private static void SetupAtmosphere()
        {
            // Пустота: тёмно-фиолетовый фон и туман того же цвета
            var voidColor = new Color(0.07f, 0.05f, 0.12f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.018f;
            RenderSettings.fogColor = voidColor;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.4f, 0.35f, 0.55f);
            RenderSettings.ambientEquatorColor = new Color(0.22f, 0.17f, 0.32f);
            RenderSettings.ambientGroundColor = new Color(0.06f, 0.05f, 0.09f);

            var camera = Camera.main;
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = voidColor;
                camera.farClipPlane = 300f;
            }

            var light = Object.FindAnyObjectByType<Light>();
            if (light != null)
            {
                light.color = new Color(1f, 0.86f, 0.78f);
                light.intensity = 1.4f;
                light.shadows = LightShadows.Soft;
                light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
            }
        }

        private static void BuildArenaGeometry(ArenaMaterials m)
        {
            var root = new GameObject("Arena").transform;

            // Круглая платформа над пустотой (радиус 18 м)
            var floor = CreateBlock(PrimitiveType.Cylinder, "Floor", root,
                new Vector3(0f, -0.5f, 0f), new Vector3(36f, 0.5f, 36f), m.Floor, false);
            var floorCollider = floor.AddComponent<MeshCollider>();
            floorCollider.sharedMesh = floor.GetComponent<MeshFilter>().sharedMesh;

            // Светящиеся руны по кругу
            const int runeCount = 16;
            for (int i = 0; i < runeCount; i++)
            {
                float angle = i * Mathf.PI * 2f / runeCount;
                var position = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 14f + Vector3.up * 0.02f;
                var rune = CreateBlock(PrimitiveType.Cube, "Rune_" + i, root, position,
                    new Vector3(0.5f, 0.04f, 1.6f), m.Rune, false);
                rune.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }

            // Колонны-руины разной высоты
            float[] heights = { 10f, 6f, 12f, 4f, 9f, 7f, 11f, 5f };
            for (int i = 0; i < heights.Length; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / heights.Length;
                var position = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 16.5f + Vector3.up * (heights[i] * 0.5f);
                var pillar = CreateBlock(PrimitiveType.Cube, "Pillar_" + i, root, position,
                    new Vector3(1.6f, heights[i], 1.6f), m.Pillar, true);
                pillar.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }

            // Далёкие монолиты мегаструктуры, тонущие в тумане (без коллизий)
            var far = new GameObject("Megastructure").transform;
            far.SetParent(root, false);
            Vector3[] spots =
            {
                new(-70f, 0f, 60f), new(50f, 0f, 90f), new(95f, 0f, 10f),
                new(-100f, 0f, -30f), new(30f, 0f, -95f), new(-40f, 0f, -110f)
            };
            float[] towerHeights = { 80f, 120f, 60f, 100f, 70f, 140f };
            float[] towerWidths = { 12f, 18f, 10f, 16f, 14f, 20f };
            for (int i = 0; i < spots.Length; i++)
            {
                float h = towerHeights[i];
                var monolith = CreateBlock(PrimitiveType.Cube, "Monolith_" + i, far,
                    spots[i] + Vector3.up * (h * 0.5f - 40f),
                    new Vector3(towerWidths[i], h, towerWidths[i] * 0.7f), m.Monolith, false);
                monolith.transform.rotation = Quaternion.Euler(0f, i * 37f, 0f);
            }
        }

        // =====================================================================
        // Игрок, манекен, босс
        // =====================================================================

        private static TestPlayer BuildTestPlayer(Vector3 position, Quaternion rotation, Material body, Material accent)
        {
            var root = new GameObject("TestPlayer");
            Undo.RegisterCreatedObjectUndo(root, "Create Test Player");
            root.transform.SetPositionAndRotation(position, rotation);

            var controller = root.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 1f, 0f);
            controller.height = 2f;
            controller.radius = 0.4f;

            var health = root.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Player);
            SetFloat(health, "maxHealth", 100f);

            // Semi-Chibi болванка: маленькое тело, большая голова, светящийся визор показывает взгляд
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            CreateBlock(PrimitiveType.Capsule, "Body", visual, new Vector3(0f, 0.6f, 0f), new Vector3(0.7f, 0.6f, 0.7f), body, false);
            CreateBlock(PrimitiveType.Sphere, "Head", visual, new Vector3(0f, 1.5f, 0f), new Vector3(0.95f, 0.95f, 0.95f), body, false);
            CreateBlock(PrimitiveType.Cube, "Visor", visual, new Vector3(0f, 1.5f, 0.44f), new Vector3(0.6f, 0.16f, 0.12f), accent, false);

            var hitbox = CreateHitboxObject<BoxCollider>("Hitbox", root.transform, Team.Player);
            hitbox.transform.localPosition = new Vector3(0f, 1f, 1f);
            hitbox.GetComponent<BoxCollider>().size = new Vector3(1.4f, 1.2f, 1.2f);

            var player = root.AddComponent<TestPlayer>();
            SetObject(player, "hitbox", hitbox);
            SetObject(player, "visual", visual);

            // Камера за спиной игрока
            var camera = GetOrCreateMainCamera();
            camera.transform.SetPositionAndRotation(
                position + rotation * new Vector3(0f, 3f, -6f),
                Quaternion.Euler(15f, rotation.eulerAngles.y, 0f));

            var orbit = camera.GetComponent<OrbitCamera>();
            if (orbit == null)
                orbit = Undo.AddComponent<OrbitCamera>(camera.gameObject);
            SetObject(orbit, "target", root.transform);
            EnablePostProcessing(camera);

            return player;
        }

        private static GameObject BuildTrainingDummy(Vector3 position, Material material)
        {
            var dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            dummy.name = "TrainingDummy";
            Undo.RegisterCreatedObjectUndo(dummy, "Create Training Dummy");
            dummy.transform.position = position;
            if (material != null)
                dummy.GetComponent<Renderer>().sharedMaterial = material;

            var health = dummy.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", 200f);

            var trainingDummy = dummy.AddComponent<TrainingDummy>();
            SetObject(trainingDummy, "flashRenderer", dummy.GetComponent<Renderer>());
            return dummy;
        }

        private static BossAttack[] CreateTestAttacks()
        {
            var slam = GetOrCreateAttack("Slam", a =>
            {
                a.minRange = 0f; a.maxRange = 4.5f; a.cooldown = 2f; a.weight = 1.2f;
                a.telegraphTime = 0.9f; a.activeTime = 0.15f; a.recoveryTime = 0.9f;
                a.damage = 20f; a.shape = AttackShape.Circle; a.radius = 2.8f; a.forwardOffset = 2.2f;
                a.trackTargetDuringTelegraph = true; a.telegraphTurnSpeed = 200f;
            });

            var sweep = GetOrCreateAttack("Sweep", a =>
            {
                a.minRange = 0f; a.maxRange = 5f; a.cooldown = 3f; a.weight = 1f;
                a.telegraphTime = 0.7f; a.activeTime = 0.2f; a.recoveryTime = 0.7f;
                a.damage = 15f; a.shape = AttackShape.Rectangle; a.width = 7f; a.length = 4.5f; a.forwardOffset = 0.5f;
                a.trackTargetDuringTelegraph = true; a.telegraphTurnSpeed = 150f;
            });

            var charge = GetOrCreateAttack("Charge", a =>
            {
                a.minRange = 6f; a.maxRange = 16f; a.cooldown = 6f; a.weight = 1f;
                a.telegraphTime = 1f; a.activeTime = 0.45f; a.recoveryTime = 1.2f;
                a.damage = 25f; a.shape = AttackShape.Rectangle; a.width = 2.6f; a.length = 3f; a.forwardOffset = 0.5f;
                a.lungeDistance = 10f;
                a.trackTargetDuringTelegraph = true; a.telegraphTurnSpeed = 120f;
            });

            var shockwave = GetOrCreateAttack("Shockwave", a =>
            {
                a.minRange = 0f; a.maxRange = 7f; a.cooldown = 8f; a.weight = 1.5f;
                a.telegraphTime = 1.4f; a.activeTime = 0.2f; a.recoveryTime = 1f;
                a.damage = 30f; a.shape = AttackShape.Circle; a.radius = 7f; a.forwardOffset = 0f;
                a.trackTargetDuringTelegraph = false;
            });

            return new[] { slam, sweep, charge, shockwave };
        }

        private static BossBrain BuildTestBoss(Vector3 position, Quaternion rotation, ArenaMaterials m,
            BossAttack[] attacks, Transform target)
        {
            var root = new GameObject("Boss_TestGolem");
            root.transform.SetPositionAndRotation(position, rotation);

            var controller = root.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 2f, 0f);
            controller.height = 4f;
            controller.radius = 1.3f;

            var health = root.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", 300f);

            // Каменный голем-заглушка
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            CreateBlock(PrimitiveType.Cube, "Legs", visual, new Vector3(0f, 0.45f, 0f), new Vector3(2f, 0.9f, 1.5f), m.Boss, false);
            CreateBlock(PrimitiveType.Cube, "Torso", visual, new Vector3(0f, 2f, 0f), new Vector3(2.6f, 2.2f, 1.9f), m.Boss, false);
            CreateBlock(PrimitiveType.Cube, "Head", visual, new Vector3(0f, 3.7f, 0.1f), new Vector3(1.6f, 1.2f, 1.4f), m.Boss, false);
            CreateBlock(PrimitiveType.Cube, "Eye_L", visual, new Vector3(-0.35f, 3.75f, 0.82f), new Vector3(0.35f, 0.14f, 0.05f), m.BossEyes, false);
            CreateBlock(PrimitiveType.Cube, "Eye_R", visual, new Vector3(0.35f, 3.75f, 0.82f), new Vector3(0.35f, 0.14f, 0.05f), m.BossEyes, false);
            CreateBlock(PrimitiveType.Cube, "ChestRune", visual, new Vector3(0f, 2.1f, 0.97f), new Vector3(0.7f, 0.7f, 0.05f), m.BossEyes, false);
            CreateBlock(PrimitiveType.Cube, "Arm_L", visual, new Vector3(-1.75f, 1.9f, 0.2f), new Vector3(0.8f, 2.6f, 0.8f), m.Boss, false);
            CreateBlock(PrimitiveType.Cube, "Arm_R", visual, new Vector3(1.75f, 1.9f, 0.2f), new Vector3(0.8f, 2.6f, 0.8f), m.Boss, false);

            var circleHitbox = CreateHitboxObject<CapsuleCollider>("Hitbox_Circle", root.transform, Team.Enemy);
            var boxHitbox = CreateHitboxObject<BoxCollider>("Hitbox_Box", root.transform, Team.Enemy);

            var brain = root.AddComponent<BossBrain>();
            SetObject(brain, "circleHitbox", circleHitbox);
            SetObject(brain, "boxHitbox", boxHitbox);
            SetObject(brain, "visual", visual);
            SetObject(brain, "target", target);

            // Две фазы: вторая с 50% HP — быстрее и с ударной волной
            var so = new SerializedObject(brain);
            var phases = so.FindProperty("phases");
            phases.arraySize = 2;
            FillPhase(phases.GetArrayElementAtIndex(0), "Пробуждение", 1f, 1f, 1f,
                attacks[0], attacks[1], attacks[2]);
            FillPhase(phases.GetArrayElementAtIndex(1), "Ярость", 0.5f, 1.3f, 1.25f,
                attacks[0], attacks[1], attacks[2], attacks[3]);
            so.ApplyModifiedPropertiesWithoutUndo();

            var telegraph = root.AddComponent<TelegraphView>();
            SetObject(telegraph, "outerMaterial", m.TelegraphOuter);
            SetObject(telegraph, "fillMaterial", m.TelegraphFill);

            return brain;
        }

        private static void FillPhase(SerializedProperty phase, string phaseName, float threshold,
            float moveMultiplier, float attackMultiplier, params BossAttack[] attacks)
        {
            phase.FindPropertyRelative("name").stringValue = phaseName;
            phase.FindPropertyRelative("healthThreshold").floatValue = threshold;
            phase.FindPropertyRelative("moveSpeedMultiplier").floatValue = moveMultiplier;
            phase.FindPropertyRelative("attackSpeedMultiplier").floatValue = attackMultiplier;

            var list = phase.FindPropertyRelative("attacks");
            list.arraySize = attacks.Length;
            for (int i = 0; i < attacks.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = attacks[i];
        }

        private static Hitbox CreateHitboxObject<T>(string objectName, Transform parent, Team team) where T : Collider
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);

            var collider = go.AddComponent<T>();
            collider.isTrigger = true;

            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var hitbox = go.AddComponent<Hitbox>();
            SetEnum(hitbox, "ownerTeam", (int)team);
            return hitbox;
        }

        // =====================================================================
        // Пост-процессинг
        // =====================================================================

        private static void SetupPostProcessingInScene()
        {
            EnsureFolder(SettingsFolder);

            var baseProfile = LoadOrCreateProfile(BaseProfilePath, FillBaseProfile);
            var hitProfile = LoadOrCreateProfile(HitProfilePath, FillHitProfile);

            CreateVolume("Global Volume (Adilet Stylized)", baseProfile, 0f, false);
            CreateVolume("Hit Flash Volume", hitProfile, 10f, true);

            EnablePostProcessing(GetOrCreateMainCamera());
            EnsureRendererFeature();
        }

        private static void FillBaseProfile(VolumeProfile profile)
        {
            var tonemapping = profile.Add<Tonemapping>();
            tonemapping.mode.Override(TonemappingMode.Neutral);

            var color = profile.Add<ColorAdjustments>();
            color.contrast.Override(12f);
            color.saturation.Override(15f);

            // «Диффузия»: мягкое широкое свечение
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(0.75f);
            bloom.intensity.Override(1.2f);
            bloom.scatter.Override(0.85f);

            // Сплит-тонирование: холодные тени, розово-тёплые света
            var split = profile.Add<SplitToning>();
            split.shadows.Override(new Color(0.35f, 0.55f, 0.7f));
            split.highlights.Override(new Color(0.75f, 0.5f, 0.65f));
            split.balance.Override(-10f);

            var motionBlur = profile.Add<MotionBlur>();
            motionBlur.mode.Override(MotionBlurMode.CameraOnly);
            motionBlur.quality.Override(MotionBlurQuality.Medium);
            motionBlur.intensity.Override(0.35f);
            motionBlur.clamp.Override(0.05f);

            var chromatic = profile.Add<ChromaticAberration>();
            chromatic.intensity.Override(0.2f);

            var vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.3f);
            vignette.smoothness.Override(0.45f);

            var stylized = profile.Add<StylizedPost>();
            stylized.pixelSize.Override(3);
            stylized.colorLevels.Override(16);
            stylized.ditherStrength.Override(1f);
            stylized.radialBlur.Override(0.02f);
            stylized.radialSamples.Override(8);
            stylized.rgbSplit.Override(1.5f);
            stylized.rgbSplitAngle.Override(0f);
        }

        private static void FillHitProfile(VolumeProfile profile)
        {
            // Только то, что «вспыхивает» при ударе; остальное — из основного профиля
            var stylized = profile.Add<StylizedPost>();
            stylized.radialBlur.Override(0.15f);
            stylized.rgbSplit.Override(8f);

            var chromatic = profile.Add<ChromaticAberration>();
            chromatic.intensity.Override(1f);
        }

        private static VolumeProfile LoadOrCreateProfile(string path, System.Action<VolumeProfile> fill)
        {
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null)
                return existing;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            fill(profile);

            // Компоненты профиля хранятся внутри ассета профиля
            foreach (var component in profile.components)
            {
                component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(component, profile);
            }

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static void CreateVolume(string volumeName, VolumeProfile profile, float priority, bool hitFlash)
        {
            if (GameObject.Find(volumeName) != null)
                return;

            var go = new GameObject(volumeName);
            Undo.RegisterCreatedObjectUndo(go, "Create " + volumeName);

            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = priority;
            volume.sharedProfile = profile;

            if (hitFlash)
            {
                volume.weight = 0f;
                go.AddComponent<HitFlashVolume>();
            }

            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        private static void EnsureRendererFeature()
        {
            var pipelineAsset = UniversalRenderPipeline.asset;
            var assetSo = new SerializedObject(pipelineAsset);
            var list = assetSo.FindProperty("m_RendererDataList");
            var indexProperty = assetSo.FindProperty("m_DefaultRendererIndex");
            int index = indexProperty != null ? indexProperty.intValue : 0;

            if (list == null || index < 0 || index >= list.arraySize)
            {
                Debug.LogWarning("[Adilet] Не найден URP Renderer. Добавь Stylized Post Feature вручную.");
                return;
            }

            var data = list.GetArrayElementAtIndex(index).objectReferenceValue as ScriptableRendererData;
            if (data == null)
            {
                Debug.LogWarning("[Adilet] URP Renderer пустой. Добавь Stylized Post Feature вручную.");
                return;
            }

            if (data.rendererFeatures.Exists(f => f is StylizedPostFeature))
                return;

            // То же, что делает кнопка «Add Renderer Feature» в инспекторе
            var feature = ScriptableObject.CreateInstance<StylizedPostFeature>();
            feature.name = "Adilet Stylized Post";
            var featureSo = new SerializedObject(feature);
            featureSo.FindProperty("shader").objectReferenceValue = Shader.Find(ShaderName);
            featureSo.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

            var dataSo = new SerializedObject(data);
            var features = dataSo.FindProperty("m_RendererFeatures");
            var map = dataSo.FindProperty("m_RendererFeatureMap");

            features.InsertArrayElementAtIndex(features.arraySize);
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            map.InsertArrayElementAtIndex(map.arraySize);
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            dataSo.ApplyModifiedProperties();

            data.SetDirty();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            Debug.Log($"[Adilet] Stylized Post Feature добавлен в {data.name}.");
        }

        // =====================================================================
        // Помощники
        // =====================================================================

        private static BossAttack GetOrCreateAttack(string fileName, System.Action<BossAttack> setup)
        {
            string path = $"{AttacksFolder}/{fileName}.asset";
            var attack = AssetDatabase.LoadAssetAtPath<BossAttack>(path);
            if (attack != null)
                return attack;

            attack = ScriptableObject.CreateInstance<BossAttack>();
            setup(attack);
            AssetDatabase.CreateAsset(attack, path);
            return attack;
        }

        private static Material GetOrCreateMaterial(string materialName, Color color, bool unlit)
        {
            string path = $"{MaterialsFolder}/{materialName}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;

            var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            material = new Material(shader) { name = materialName };
            material.SetColor("_BaseColor", color);
            if (!unlit)
                material.SetFloat("_Smoothness", 0.15f);

            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static GameObject CreateBlock(PrimitiveType type, string objectName, Transform parent,
            Vector3 localPosition, Vector3 localScale, Material material, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = objectName;
            if (!keepCollider)
                Object.DestroyImmediate(go.GetComponent<Collider>());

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

        private static Camera GetOrCreateMainCamera()
        {
            var camera = Camera.main;
            if (camera != null)
                return camera;

            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            Undo.RegisterCreatedObjectUndo(go, "Create Main Camera");
            camera = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
            go.transform.position = new Vector3(0f, 3f, -6f);
            return camera;
        }

        private static void EnablePostProcessing(Camera camera)
        {
            var data = camera.GetUniversalAdditionalCameraData();
            Undo.RecordObject(data, "Enable Post Processing");
            data.renderPostProcessing = true;
            EditorUtility.SetDirty(data);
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

        private static void SetEnum(Object target, string field, int index)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).enumValueIndex = index;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).floatValue = value;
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
