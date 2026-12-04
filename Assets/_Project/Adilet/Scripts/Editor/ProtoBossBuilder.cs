using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Tools → Adilet → Build Proto Boss (Angel · Cross Rain) — отдельная сцена Adilet_ProtoBoss для проверки механик:
    /// белый мир как на этаже 1, круглая парящая платформа (радиус 22, светящиеся круги и крест в центре, ступень по краю,
    /// обломанные колонны с огоньками из кита Исатая, невидимый бортик), Вела у края и прото-босс «Серафим» (AngelBoss)
    /// в центре — крестовый дождь жёлтыми мечами со взрывами-крестами.
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string ProtoBossScenePath = ScenesFolder + "/Adilet_ProtoBoss.unity";
        private const float ProtoPlatformRadius = 22f;

        [MenuItem("Tools/Adilet/Build Proto Boss (Angel · Cross Rain)", false, 2)]
        private static void BuildProtoBossScene()
        {
            if (UniversalRenderPipeline.asset == null)
            {
                Debug.LogError("[Adilet] URP не активен. Проверь Project Settings → Graphics.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ProtoBossScenePath) != null &&
                !EditorUtility.DisplayDialog("Adilet", "Сцена Adilet_ProtoBoss будет пересоздана. Продолжить?", "Пересоздать", "Отмена"))
                return;

            EnsureAllFolders();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var rng = new System.Random(77);

            var m = CreateMaterials();
            var w = CreateWhiteMaterials();
            var fx = CreateFxMaterials();

            SetupWhiteAtmosphere();
            BuildProtoPlatform(w, rng);
            BuildWhiteParticles(m, w);
            BuildImpactVfx(m);

            // Героиня у южного края, смотрит на центр
            var spawn = CreateMarker("PlayerSpawn", null, new Vector3(0f, 0f, -15f), Quaternion.identity);
            var playerMaterials = m;
            playerMaterials.Player = w.PlayerDark;
            var player = BuildTestPlayer(spawn.position, spawn.rotation, playerMaterials);

            // Интерфейс и эффекты экрана
            var hud = new GameObject("GameHud").AddComponent<GameHud>();
            SetObject(hud, "uiStylizeShader", Shader.Find("Hidden/Adilet/UiStylize"));
            var fxGo = new GameObject("ScreenFx");
            fxGo.AddComponent<Volume>();
            fxGo.AddComponent<ScreenFx>();
            var gameplayHud = new GameObject("GameplayHud").AddComponent<GameplayHud>();
            SetObject(gameplayHud, "player", player);
            SetString(gameplayHud, "bossName", "СЕРАФИМ");

            var respawn = new GameObject("FallRespawn").AddComponent<FallRespawn>();
            SetObject(respawn, "player", player);
            SetObject(respawn, "defaultCheckpoint", spawn);

            // Серафим
            var gold = PS1("M_PB_Gold", new Color(0.95f, 0.74f, 0.25f), null, 0.25f, 0f, new Color(1.5f, 1.0f, 0.2f));
            var body = PS1("M_PB_AngelBody", new Color(0.1f, 0.1f, 0.14f), null, 0.25f, 0f, new Color(0.04f, 0.03f, 0.01f));

            var angelGo = new GameObject("Seraph");
            var health = angelGo.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", 600f);
            // Коллайдер от пола до макушки: по нему попадают пули, клинок и лазер
            var capsule = angelGo.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 3.4f, 0f);
            capsule.height = 6.8f;
            capsule.radius = 1.9f;
            var angel = angelGo.AddComponent<AngelBoss>();
            SetObject(angel, "player", player);
            SetObject(angel, "playerSpawn", spawn);
            SetFloat(angel, "arenaRadius", ProtoPlatformRadius - 2f);
            SetObject(angel, "bodyMaterial", body);
            SetObject(angel, "goldMaterial", gold);
            SetObject(angel, "glowMaterial", fx.Glow);
            SetObject(angel, "telegraphOuter", m.TelegraphOuter);
            SetObject(angel, "telegraphFill", m.TelegraphFill);
            CreateBlobShadow(angelGo.transform, 4.5f, m.BlobShadow);

            SetupFloor01PostProcessing();

            EditorSceneManager.SaveScene(scene, ProtoBossScenePath);
            Selection.activeGameObject = angelGo;
            Debug.Log("[Adilet] Сцена Adilet_ProtoBoss готова — жми Play. Серафим: крестовый дождь. " +
                      "1 — охота, 2 — линия, 3 — великий крест, 4 — сферы, R — бой заново, K — победить.");
        }

        /// <summary>Круглая парящая платформа прото-сцены в центре мира и обломки вокруг.</summary>
        private static void BuildProtoPlatform(WhiteMaterials w, System.Random rng)
        {
            var root = new GameObject("ProtoPlatform").transform;
            float r = ProtoPlatformRadius;
            BuildRoundArena(root, r, w, rng, LoadRuinsKit(w), 0f);

            // Вокруг — парящие глыбы и белые кольца в глубине
            var sky = new GameObject("ProtoSky").transform;
            for (int i = 0; i < 26; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                Vector3 position = Dir(angle) * Range(rng, r + 14f, 95f) + Vector3.up * Range(rng, -35f, 28f);
                CreateWhiteChunk(sky, "Chunk_" + i, position, Range(rng, 2f, 9f), w, rng);
            }
            CreateWhiteRing(sky, "HaloRing", new Vector3(0f, -24f, 0f), 46f, new Vector3(8f, 0f, -5f), 56,
                new Vector3(4f, 1.2f, 2f), new Vector3(0f, 2f, 0f), w, rng);
            CreateWhiteRing(sky, "HaloRingHigh", new Vector3(0f, 34f, 0f), 60f, new Vector3(-10f, 0f, 6f), 64,
                new Vector3(5f, 1.4f, 2.5f), new Vector3(0f, -1.2f, 0f), w, rng);
        }
        /// <summary>
        /// Круглая парящая арена Серафима (прото-сцена и этаж 3): root стоит в центре, верх пола — на его высоте.
        /// Пол радиусом r, ступень по краю, основание из глыб, светящиеся круги на 8 и 15 м, лучи, крест-инкрустация в центре,
        /// обломанные колонны с огоньками по краю (вход с юга свободен), невидимый бортик (entryHalfAngle > 0 — проход с юга).
        /// </summary>
        private static void BuildRoundArena(Transform root, float r, WhiteMaterials w, System.Random rng, bool kit, float entryHalfAngle)
        {
            // Пол (верх — у root) и ступень пониже по краю
            var floor = CreateBlock(PrimitiveType.Cylinder, "Floor", root, new Vector3(0f, -0.5f, 0f), new Vector3(r * 2f, 0.5f, r * 2f), w.Floor, false);
            floor.AddComponent<MeshCollider>().sharedMesh = floor.GetComponent<MeshFilter>().sharedMesh;
            CreateBlock(PrimitiveType.Cylinder, "Ledge", root, new Vector3(0f, -0.95f, 0f), new Vector3(r * 2f + 3f, 0.6f, r * 2f + 3f), w.FloorDark, false);
            // Основание уходит вниз конусом из глыб
            CreateBlock(PrimitiveType.Cylinder, "Base", root, new Vector3(0f, -5f, 0f), new Vector3(r * 1.6f, 3.5f, r * 1.6f), w.Chunk, false);
            CreateBlock(PrimitiveType.Cylinder, "BaseLow", root, new Vector3(0f, -11f, 0f), new Vector3(r * 0.9f, 3f, r * 0.9f), w.Chunk, false);
            for (int i = 0; i < 14; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                Vector3 local = Dir(angle) * Range(rng, 4f, r * 0.8f) + Vector3.up * Range(rng, -20f, -9f);
                CreateWhiteChunk(root, "Under_" + i, root.TransformPoint(local), Range(rng, 2f, 6f), w, rng);
            }

            // Светящиеся круги из штрихов (радиусы 8 и 15) и лучи от центра
            foreach (var (radius, count) in new[] { (8f, 20), (15f, 32) })
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = i * Mathf.PI * 2f / count;
                    var dash = CreateBlock(PrimitiveType.Cube, "Ring_" + radius + "_" + i, root, Dir(angle) * radius + Vector3.up * 0.04f,
                        new Vector3(0.12f, 0.08f, radius * 0.11f), w.Glow, false);
                    dash.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
                }
            }
            for (int i = 0; i < 8; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / 8f;
                var ray = CreateBlock(PrimitiveType.Cube, "Ray_" + i, root, Dir(angle) * (r - 3.5f) + Vector3.up * 0.04f,
                    new Vector3(0.12f, 0.08f, 4f), w.Glow, false);
                ray.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }
            // Крест-инкрустация в центре (под Серафимом)
            CreateBlock(PrimitiveType.Cube, "SigilCross_A", root, new Vector3(0f, 0.04f, 0f), new Vector3(0.2f, 0.08f, 11f), w.Glow, false);
            CreateBlock(PrimitiveType.Cube, "SigilCross_B", root, new Vector3(0f, 0.04f, 0f), new Vector3(11f, 0.08f, 0.2f), w.Glow, false);

            // По краю — обломанные колонны с огоньками (кит руин Исатая; без него — простые столбы); вход с юга свободен
            for (int i = 0; i < 10; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / 10f;
                if (Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, 180f)) < 25f)
                    continue;
                Vector3 local = Dir(angle) * (r - 1.3f);
                bool whole = i % 3 == 0;
                if (kit)
                    Ruin(whole ? "Column" : "ColumnBroken", root, root.TransformPoint(local), angle * Mathf.Rad2Deg + 90f, whole ? 0.75f : 0.8f);
                else
                    CreateBlock(PrimitiveType.Cube, "Pillar_" + i, root, local + Vector3.up * 1.5f, new Vector3(1.2f, 3f, 1.2f), w.Pillar, true);
                var lamp = CreateBlock(PrimitiveType.Cube, "Lamp_" + i, root, local + Vector3.up * (whole ? 4.6f : 2.6f),
                    Vector3.one * 0.35f, w.Lantern, false);
                lamp.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            }

            // Невидимый бортик: с платформы не упасть (кроме прохода с юга)
            const int segments = 48;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                if (entryHalfAngle > 0f && Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, 180f)) < entryHalfAngle)
                    continue;
                var segment = new GameObject("Wall_" + i);
                segment.transform.SetParent(root, false);
                segment.transform.localPosition = Dir(angle) * (r + 0.3f) + Vector3.up * 2f;
                segment.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
                segment.AddComponent<BoxCollider>().size = new Vector3(3.2f, 4f, 0.6f);
            }
        }
    }
}
