using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Меню Tools → Adilet.
    /// 0 — собрать тестовую сцену целиком (арена над бездной, игрок, босс, манекен,
    ///     парящая мегаструктура, частицы, дым, пост-эффекты).
    /// 1–3 — отдельные шаги для любой другой сцены.
    /// Файл лежит в папке Editor, поэтому в билд не попадает.
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string Root = "Assets/_Project/Adilet";
        private const string SettingsFolder = Root + "/Settings";
        private const string MaterialsFolder = Root + "/Art/Materials";
        private const string TexturesFolder = Root + "/Art/Textures";
        private const string AttacksFolder = Root + "/Data/BossTest";
        private const string ScenesFolder = Root + "/Scenes";
        private const string ScenePath = ScenesFolder + "/Adilet_BossTest.unity";
        private const string BaseProfilePath = SettingsFolder + "/Adilet_StylizedProfile.asset";
        private const string HitProfilePath = SettingsFolder + "/Adilet_HitFlashProfile.asset";
        private const string PostShaderName = "Hidden/Adilet/StylizedPost";

        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string UnlitShader = "Universal Render Pipeline/Unlit";
        private const string ParticleShader = "Universal Render Pipeline/Particles/Unlit";
        private const string SoftShader = "Adilet/SoftParticle";
        private const string PS1Shader = "Adilet/PS1 Lit";

        private const float ArenaRadius = 22f;

        // Палитра по рефам: стально-синий туман, тёмный камень, красное свечение, белые искры
        private static readonly Color FogColor = new(0.29f, 0.35f, 0.46f);

        private struct Materials
        {
            public Material Floor, FloorInlay, Pillar, Rock, Monolith, Ring, Glow;
            public Material Boss, BossGlow, Player, PlayerGlow, Dummy;
            public Material TelegraphOuter, TelegraphFill;
            public Material ParticleGlow, ParticleSpeck, Smoke, DustPuff, TrailSlash, TrailDash, BlobShadow;
        }

        // =====================================================================
        // 0. Всё сразу
        // =====================================================================

        [MenuItem("Tools/Adilet/0. Build Boss Test Scene", false, 1)]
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
                    "Сцена Adilet_BossTest будет пересоздана.\n" +
                    "Материалы и профили эффектов обновятся под новый стиль, атаки босса останутся как есть.",
                    "Пересоздать", "Отмена"))
                return;

            EnsureAllFolders();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var rng = new System.Random(2026);
            var m = CreateMaterials();

            SetupAtmosphere();
            BuildArena(m, rng);
            BuildFloatingWorld(m, rng);
            BuildAmbientParticles(m);
            BuildImpactVfx(m);

            var arenaGo = new GameObject("BossArena");
            var playerSpawn = CreateMarker("PlayerSpawn", arenaGo.transform, new Vector3(0f, 0f, -12f), Quaternion.identity);
            var bossSpawn = CreateMarker("BossSpawn", arenaGo.transform, new Vector3(0f, 0f, 10f), Quaternion.Euler(0f, 180f, 0f));

            var player = BuildTestPlayer(playerSpawn.position, playerSpawn.rotation, m);
            BuildTrainingDummy(new Vector3(-10f, 1f, -7f), m.Dummy);

            var attacks = CreateTestAttacks();
            var boss = BuildTestBoss(bossSpawn.position, bossSpawn.rotation, m, attacks, player.transform);

            var arena = arenaGo.AddComponent<BossArena>();
            SetObject(arena, "boss", boss);
            SetObject(arena, "player", player);
            SetObject(arena, "playerSpawn", playerSpawn);
            SetObject(arena, "bossSpawn", bossSpawn);

            SetupPostProcessingInScene(true);

            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeGameObject = arenaGo;

            Debug.Log("[Adilet] Сцена Adilet_BossTest готова — жми Play. " +
                      "WASD бег, Space рывок, ЛКМ удар, ПКМ выстрел, Q (зажать) супер-лазер, СКМ вращать камеру, Z/X поворот, C сброс камеры, колесо зум, " +
                      "F1 старт, F2 фаза, F3 убить босса, F4 бессмертие, R сброс.");
        }

        // =====================================================================
        // 1–3. Отдельные шаги
        // =====================================================================

        [MenuItem("Tools/Adilet/1. Create Test Player", false, 11)]
        private static void CreateTestPlayerMenu()
        {
            EnsureAllFolders();
            var player = BuildTestPlayer(Vector3.zero, Quaternion.identity, CreateMaterials());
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

            SetupPostProcessingInScene(false);
            Debug.Log("[Adilet] Пост-процессинг настроен. Смотри в Game view.");
        }

        // =====================================================================
        // Материалы
        // =====================================================================

        private static Materials CreateMaterials()
        {
            // Пиксельные текстуры с точечной фильтрацией — как на PS1
            var tiles = GetOrCreateTexture("T_StoneTiles", 64, StoneTilesShade);
            var bricks = GetOrCreateTexture("T_Bricks", 64, BricksShade);
            var rock = GetOrCreateTexture("T_Rock", 32, RockShade);
            var panel = GetOrCreateTexture("T_Panel", 32, PanelShade);

            return new Materials
            {
                Floor = PS1("M_Floor", new Color(0.17f, 0.18f, 0.23f), tiles, 0.25f, 0f, snap: 0f),
                FloorInlay = PS1("M_Floor_Inlay", new Color(0.11f, 0.115f, 0.15f), tiles, 0.25f, 0f, snap: 0f),
                Pillar = PS1("M_Pillar", new Color(0.22f, 0.23f, 0.29f), bricks, 0.35f, 0f, snap: 0f),
                Rock = PS1("M_Rock", new Color(0.14f, 0.14f, 0.18f), rock, 0.3f, 0f),
                Monolith = PS1("M_Monolith", new Color(0.12f, 0.13f, 0.17f), bricks, 0.08f, 0f, snap: 0f),
                Ring = PS1("M_Ring", new Color(0.16f, 0.17f, 0.22f), panel, 0.3f, 0f),
                Glow = PS1("M_Glow_Red", Color.black, null, 0.25f, 0f, new Color(2.6f, 0.12f, 0.16f)),

                Boss = PS1("M_Boss_Stone", new Color(0.42f, 0.41f, 0.46f), rock, 0.5f, 0f),
                BossGlow = PS1("M_Boss_Glow", Color.black, null, 0.25f, 0f, new Color(3.2f, 0.25f, 0.3f)),
                Player = PS1("M_Player", new Color(0.95f, 0.94f, 0.97f), null, 0.25f, 0f),
                PlayerGlow = PS1("M_Player_Glow", Color.black, null, 0.25f, 0f, new Color(1.6f, 2f, 2.4f)),
                Dummy = PS1("M_Dummy", new Color(0.55f, 0.46f, 0.38f), panel, 0.5f, 0f),

                TelegraphOuter = Unlit("M_Telegraph_Outer", new Color(0.5f, 0.02f, 0.05f)),
                TelegraphFill = Unlit("M_Telegraph_Fill", new Color(3f, 0.25f, 0.3f)),

                ParticleGlow = ParticleMat("M_Particle_Glow", new Color(2.5f, 2.5f, 2.6f)),
                ParticleSpeck = ParticleMat("M_Particle_Speck", new Color(0.05f, 0.05f, 0.07f)),
                Smoke = Soft("M_Smoke", new Color(0.62f, 0.68f, 0.8f), false, false, 1.2f, 0.6f),
                DustPuff = Soft("M_DustPuff", new Color(0.85f, 0.88f, 0.95f), false, false, 1.5f, 0.4f),
                TrailSlash = Soft("M_Trail_Slash", new Color(2.2f, 2.2f, 2.4f), true, true, 1f, 0f),
                TrailDash = Soft("M_Trail_Dash", new Color(0.6f, 1.4f, 2f), true, true, 1.2f, 0f),
                BlobShadow = Soft("M_BlobShadow", new Color(0.02f, 0.02f, 0.05f, 0.75f), false, false, 1.2f, 0f, false),
            };
        }

        /// <summary>Материал на PS1-шейдере: дрожание вершин, «плывущие» текстуры, свет по вершинам.</summary>
        private static Material PS1(string name, Color color, Texture2D texture, float worldUVScale, float affine,
            Color emission = default, float snap = 270f)
        {
            return GetMaterial(name, PS1Shader, mat =>
            {
                mat.SetColor("_BaseColor", color);
                mat.SetTexture("_BaseMap", texture);
                mat.SetColor("_EmissionColor", emission);
                mat.SetFloat("_WorldUV", 1f);
                mat.SetFloat("_WorldUVScale", worldUVScale);
                mat.SetFloat("_AffineStrength", affine);
                // Дрожание вершин в пределах виртуального пикселя (270 строк); 0 = выключено (большие полы и стены)
                mat.SetFloat("_SnapResolution", snap);
                mat.SetFloat("_AmbientStrength", 1f);
            });
        }

        private static Material Lit(string name, Color color) =>
            GetMaterial(name, LitShader, mat =>
            {
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", 0.15f);
            });

        private static Material Unlit(string name, Color color) =>
            GetMaterial(name, UnlitShader, mat => mat.SetColor("_BaseColor", color));

        private static Material ParticleMat(string name, Color color) =>
            GetMaterial(name, ParticleShader, mat => mat.SetColor("_BaseColor", color));

        private static Material Soft(string name, Color color, bool additive, bool trail, float softness, float noise,
            bool useVertexColor = true) =>
            GetMaterial(name, SoftShader, mat =>
            {
                mat.SetFloat("_UseVertexColor", useVertexColor ? 1f : 0f);
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Softness", softness);
                mat.SetFloat("_NoiseStrength", noise);
                mat.SetFloat("_TrailMode", trail ? 1f : 0f);
                mat.SetFloat("_Additive", additive ? 1f : 0f);
                mat.SetFloat("_SrcBlend", additive ? 1f : 5f);   // One : SrcAlpha
                mat.SetFloat("_DstBlend", additive ? 1f : 10f);  // One : OneMinusSrcAlpha
                mat.renderQueue = 3000;
            });

        /// <summary>Создаёт материал или обновляет существующий под текущий стиль.</summary>
        private static Material GetMaterial(string name, string shaderName, System.Action<Material> configure)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[Adilet] Не найден шейдер {shaderName}. Использую URP Unlit.");
                shader = Shader.Find(UnlitShader);
            }

            string path = $"{MaterialsFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = material == null;

            if (created)
                material = new Material(shader) { name = name };
            else if (material.shader != shader)
                material.shader = shader;

            configure(material);

            if (created)
                AssetDatabase.CreateAsset(material, path);
            else
                EditorUtility.SetDirty(material);
            return material;
        }

        // =====================================================================
        // Пиксельные текстуры (генерируются один раз и сохраняются в PNG)
        // =====================================================================

        private static Texture2D GetOrCreateTexture(string name, int size, System.Func<int, int, float> shade)
        {
            string assetPath = $"{TexturesFolder}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null)
                return existing;

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float v = Mathf.Clamp01(shade(x, y));
                texture.SetPixel(x, y, new Color(v, v, v, 1f));
            }
            texture.Apply();

            string projectRoot = System.IO.Directory.GetParent(Application.dataPath).FullName;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(projectRoot, assetPath), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 144665;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        // Каменные плиты 16x16 со швами, разным тоном плит и трещинами
        private static float StoneTilesShade(int x, int y)
        {
            int tx = x / 16, ty = y / 16, lx = x % 16, ly = y % 16;
            if (lx == 0 || ly == 0)
                return 0.42f;

            float v = 0.78f + (Hash(tx, ty, 1) - 0.5f) * 0.18f + (Hash(x, y, 2) - 0.5f) * 0.1f;
            if (lx == 1 || ly == 1)
                v += 0.08f; // светлая фаска
            if (Hash(tx, ty, 3) > 0.7f && Mathf.Abs(lx - ly) <= 0 && lx > 3 && lx < 13)
                v -= 0.3f; // трещина
            return v;
        }

        // Кирпичная кладка 16x8 со смещением рядов
        private static float BricksShade(int x, int y)
        {
            int row = y / 8;
            int shifted = x + (row % 2) * 8;
            int bx = shifted / 16, lx = shifted % 16, ly = y % 8;
            if (lx == 0 || ly == 0)
                return 0.45f;
            return 0.76f + (Hash(bx, row, 4) - 0.5f) * 0.2f + (Hash(x, y, 5) - 0.5f) * 0.08f;
        }

        // Пятнистый камень
        private static float RockShade(int x, int y)
        {
            float blotch = Hash(x / 4, y / 4, 6) * 0.6f + Hash(x / 2, y / 2, 7) * 0.4f;
            return 0.6f + blotch * 0.3f + (Hash(x, y, 8) - 0.5f) * 0.1f;
        }

        // Металлическая/каменная панель с рамкой и заклёпками
        private static float PanelShade(int x, int y)
        {
            int lx = x % 32, ly = y % 32;
            if (lx == 0 || ly == 0 || lx == 31 || ly == 31)
                return 0.4f;
            if ((lx == 3 || lx == 28) && (ly == 3 || ly == 28))
                return 1f;
            if (lx == 1 || ly == 1)
                return 0.9f;
            return 0.72f + (Hash(x, y, 9) - 0.5f) * 0.08f + (ly > 15 ? -0.04f : 0f);
        }

        // =====================================================================
        // Атмосфера и арена
        // =====================================================================

        private static void SetupAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.016f;
            RenderSettings.fogColor = FogColor;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.32f, 0.37f, 0.48f);
            RenderSettings.ambientGroundColor = new Color(0.1f, 0.1f, 0.14f);

            var camera = Camera.main;
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = FogColor;
                camera.farClipPlane = 400f;
            }

            var sun = Object.FindAnyObjectByType<Light>();
            if (sun != null)
            {
                sun.color = new Color(0.92f, 0.95f, 1f);
                sun.intensity = 1.2f;
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
            }
        }

        private static void BuildArena(Materials m, System.Random rng)
        {
            var root = new GameObject("Arena").transform;

            // Круглая платформа над бездной
            var floor = CreateBlock(PrimitiveType.Cylinder, "Floor", root,
                new Vector3(0f, -0.5f, 0f), new Vector3(ArenaRadius * 2f, 0.5f, ArenaRadius * 2f), m.Floor, false);
            floor.AddComponent<MeshCollider>().sharedMesh = floor.GetComponent<MeshFilter>().sharedMesh;

            // Узор пола: тёмное кольцо-вставка и светящиеся линии

            for (int i = 0; i < 24; i++)
            {
                float angle = i * Mathf.PI * 2f / 24f;
                var line = CreateBlock(PrimitiveType.Cube, "GlowRing_" + i, root,
                    Dir(angle) * 12f + Vector3.up * 0.04f, new Vector3(0.12f, 0.08f, 2.6f), m.Glow, false);
                line.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
            }

            for (int i = 0; i < 6; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / 6f;
                var line = CreateBlock(PrimitiveType.Cube, "GlowLine_" + i, root,
                    Dir(angle) * 7.5f + Vector3.up * 0.04f, new Vector3(0.1f, 0.08f, 7f), m.Glow, false);
                line.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }

            for (int i = 0; i < 16; i++)
            {
                float angle = i * Mathf.PI * 2f / 16f;
                var rune = CreateBlock(PrimitiveType.Cube, "Rune_" + i, root,
                    Dir(angle) * 19.5f + Vector3.up * 0.04f, new Vector3(0.4f, 0.08f, 1.3f), m.Glow, false);
                rune.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }

            // Обломанные колонны по краю
            float[] heights = { 6f, 3.5f, 8f, 2.5f, 5f, 4f, 7f, 3f, 5.5f, 2f };
            for (int i = 0; i < heights.Length; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / heights.Length;
                var pillar = CreateBlock(PrimitiveType.Cube, "Pillar_" + i, root,
                    Dir(angle) * (ArenaRadius - 1.2f) + Vector3.up * (heights[i] * 0.5f),
                    new Vector3(1.6f, heights[i], 1.6f), m.Pillar, true);
                pillar.transform.rotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);

                if (i % 2 == 0)
                {
                    var crack = CreateBlock(PrimitiveType.Cube, "Crack", pillar.transform,
                        new Vector3(0.51f, 0.1f, 0f), new Vector3(0.02f, 0.6f, 0.08f), m.Glow, false);
                    crack.transform.localRotation = Quaternion.Euler(0f, 0f, 12f);
                }
            }

            // Невидимый бортик, чтобы не падать с арены при рывке
            var wall = new GameObject("EdgeWall").transform;
            wall.SetParent(root, false);
            const int wallSegments = 40;
            for (int i = 0; i < wallSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / wallSegments;
                var segment = new GameObject("Wall_" + i);
                segment.transform.SetParent(wall, false);
                segment.transform.SetPositionAndRotation(Dir(angle) * (ArenaRadius + 0.3f) + Vector3.up * 2f,
                    Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f));
                segment.AddComponent<BoxCollider>().size = new Vector3(3.6f, 4f, 0.6f);
            }

            // «Корни» парящего острова под платформой
            var underside = new GameObject("Underside").transform;
            underside.SetParent(root, false);
            for (int i = 0; i < 46; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                float radius = Range(rng, 8f, ArenaRadius - 1f);
                float length = Range(rng, 3f, 14f);
                float width = Range(rng, 1.5f, 4.5f);
                var rock = CreateBlock(PrimitiveType.Cube, "Rock_" + i, underside,
                    Dir(angle) * radius + Vector3.up * (-1f - length * 0.5f),
                    new Vector3(width, length, width * Range(rng, 0.6f, 1.2f)), m.Rock, false);
                rock.transform.rotation = Quaternion.Euler(Range(rng, -6f, 6f), Range(rng, 0f, 360f), Range(rng, -6f, 6f));

                if (rng.NextDouble() < 0.2)
                    CreateBlock(PrimitiveType.Cube, "Crack", rock.transform,
                        new Vector3(0.51f, Range(rng, -0.3f, 0.3f), 0f), new Vector3(0.02f, 0.5f, 0.1f), m.Glow, false);
            }
        }

        /// <summary>
        /// Мегаструктура вокруг и под ареной. Камера смотрит сверху, поэтому почти всё
        /// лежит ниже платформы и тонет в тумане — так видна глубина бездны.
        /// </summary>
        private static void BuildFloatingWorld(Materials m, System.Random rng)
        {
            var root = new GameObject("Megastructure").transform;

            // Гигантские разорванные кольца
            CreateRing(root, "Ring_Inner", new Vector3(0f, -18f, 0f), 34f, new Vector3(10f, 0f, -6f), 44,
                new Vector3(3.5f, 1.2f, 2f), new Vector3(0f, 2f, 0f), m, rng);
            CreateRing(root, "Ring_Outer", new Vector3(0f, -38f, 0f), 52f, new Vector3(-8f, 0f, 12f), 56,
                new Vector3(5f, 1.6f, 2.6f), new Vector3(0f, -1.2f, 0f), m, rng);

            // Парящие воксельные обломки
            var chunks = new GameObject("Chunks").transform;
            chunks.SetParent(root, false);
            for (int i = 0; i < 46; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                float radius = Range(rng, 26f, 80f);
                float y = radius < 32f ? Range(rng, -40f, -8f) : Range(rng, -55f, -3f);
                float size = Range(rng, 1.5f, 7f);

                var chunk = new GameObject("Chunk_" + i).transform;
                chunk.SetParent(chunks, false);
                chunk.position = Dir(angle) * radius + Vector3.up * y;
                chunk.rotation = Quaternion.Euler(Range(rng, -15f, 15f), Range(rng, 0f, 360f), Range(rng, -15f, 15f));
                AddFloating(chunk.gameObject, Range(rng, 0.4f, 1.4f), Range(rng, 0.12f, 0.35f),
                    new Vector3(Range(rng, -3f, 3f), Range(rng, -8f, 8f), Range(rng, -3f, 3f)));

                CreateBlock(PrimitiveType.Cube, "Core", chunk, Vector3.zero, Vector3.one * size, m.Rock, false);
                int bits = rng.Next(2, 5);
                for (int b = 0; b < bits; b++)
                {
                    var offset = new Vector3(Range(rng, -0.6f, 0.6f), Range(rng, -0.6f, 0.6f), Range(rng, -0.6f, 0.6f)) * size;
                    CreateBlock(PrimitiveType.Cube, "Bit", chunk, offset, Vector3.one * (size * Range(rng, 0.25f, 0.6f)), m.Rock, false);
                }

                if (rng.NextDouble() < 0.45)
                {
                    var crack = CreateBlock(PrimitiveType.Cube, "Crack", chunk, new Vector3(0f, size * 0.5f + 0.02f, 0f),
                        new Vector3(size * Range(rng, 0.4f, 0.9f), 0.1f, 0.12f), m.Glow, false);
                    crack.transform.localRotation = Quaternion.Euler(0f, Range(rng, 0f, 180f), 0f);
                }
            }

            // Колонны, поднимающиеся из бездны
            var columns = new GameObject("Columns").transform;
            columns.SetParent(root, false);
            for (int i = 0; i < 14; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                float radius = Range(rng, 30f, 85f);
                float height = Range(rng, 25f, 60f);
                float top = Range(rng, -22f, -6f);
                float width = Range(rng, 2.5f, 6f);

                var column = new GameObject("Column_" + i).transform;
                column.SetParent(columns, false);
                column.position = Dir(angle) * radius + Vector3.up * (top - height * 0.5f);
                column.rotation = Quaternion.Euler(Range(rng, -6f, 6f), Range(rng, 0f, 360f), Range(rng, -6f, 6f));
                AddFloating(column.gameObject, Range(rng, 0.3f, 0.8f), Range(rng, 0.1f, 0.2f), new Vector3(0f, Range(rng, -1f, 1f), 0f));

                CreateBlock(PrimitiveType.Cube, "Body", column, Vector3.zero, new Vector3(width, height, width), m.Monolith, false);
                CreateBlock(PrimitiveType.Cube, "Cap", column, new Vector3(width * 0.2f, height * 0.5f + 0.8f, 0f),
                    new Vector3(width * 0.6f, 1.6f, width * 0.7f), m.Monolith, false);
                CreateBlock(PrimitiveType.Cube, "Crack", column, new Vector3(width * 0.51f, height * 0.25f, 0f),
                    new Vector3(0.02f, height * 0.35f, 0.15f), m.Glow, false);
            }

            // Далёкие монолиты
            var monoliths = new GameObject("Monoliths").transform;
            monoliths.SetParent(root, false);
            for (int i = 0; i < 8; i++)
            {
                float angle = (i + 0.3f) * Mathf.PI * 2f / 8f;
                float height = Range(rng, 80f, 150f);
                float width = Range(rng, 10f, 20f);
                var monolith = CreateBlock(PrimitiveType.Cube, "Monolith_" + i, monoliths,
                    Dir(angle) * Range(rng, 95f, 130f) + Vector3.up * (Range(rng, -10f, 15f) - height * 0.5f),
                    new Vector3(width, height, width * 0.7f), m.Monolith, false);
                monolith.transform.rotation = Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f);
            }

            // Мелкие обломки, парящие у края арены
            var debris = new GameObject("EdgeDebris").transform;
            debris.SetParent(root, false);
            for (int i = 0; i < 30; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                bool glowing = rng.NextDouble() < 0.2;
                var bit = CreateBlock(PrimitiveType.Cube, "Debris_" + i, debris,
                    Dir(angle) * Range(rng, ArenaRadius + 1.5f, ArenaRadius + 8f) + Vector3.up * Range(rng, -6f, 0.5f),
                    Vector3.one * Range(rng, 0.3f, 1.2f), glowing ? m.Glow : m.Rock, false);
                bit.transform.rotation = Quaternion.Euler(Range(rng, 0f, 360f), Range(rng, 0f, 360f), Range(rng, 0f, 360f));
                AddFloating(bit, Range(rng, 0.2f, 0.5f), Range(rng, 0.3f, 0.6f),
                    new Vector3(Range(rng, -20f, 20f), Range(rng, -20f, 20f), Range(rng, -20f, 20f)));
            }
        }

        private static void CreateRing(Transform parent, string name, Vector3 center, float radius, Vector3 tilt,
            int segments, Vector3 segmentSize, Vector3 spin, Materials m, System.Random rng)
        {
            var ring = new GameObject(name).transform;
            ring.SetParent(parent, false);
            ring.SetPositionAndRotation(center, Quaternion.Euler(tilt));
            AddFloating(ring.gameObject, 0.6f, 0.15f, spin);

            for (int i = 0; i < segments; i++)
            {
                if (rng.NextDouble() < 0.15)
                    continue; // разрывы в кольце

                float angle = i * Mathf.PI * 2f / segments;
                var segment = CreateBlock(PrimitiveType.Cube, "Segment_" + i, ring, Dir(angle) * radius, segmentSize,
                    rng.NextDouble() < 0.08 ? m.Glow : m.Ring, false);
                segment.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
            }
        }

        // =====================================================================
        // Частицы
        // =====================================================================

        private static void BuildAmbientParticles(Materials m)
        {
            var root = new GameObject("Atmosphere").transform;

            // Тёмные пылинки-обломки по всему объёму (как в DOSMIC)
            var specks = CreateParticles("Dust_Specks", root, new Vector3(0f, -5f, 0f), m.ParticleSpeck, true);
            ConfigureAmbient(specks, new Vector3(70f, 40f, 70f), 60f, new Vector2(12f, 20f), new Vector2(0.05f, 0.3f),
                new Vector2(0.04f, 0.22f), Color.white, new Color(0.8f, 0.8f, 0.85f), 0f, 1200, 0.5f);

            // Белые светящиеся искорки, медленно поднимаются над ареной
            var motes = CreateParticles("Glow_Motes", root, new Vector3(0f, 2f, 0f), m.ParticleGlow, true);
            ConfigureAmbient(motes, new Vector3(55f, 14f, 55f), 22f, new Vector2(8f, 14f), new Vector2(0.1f, 0.4f),
                new Vector2(0.04f, 0.1f), Color.white, new Color(0.75f, 0.85f, 1f), -0.03f, 400, 0.6f);

            // Красные угольки, всплывающие из бездны
            var embers = CreateParticles("Embers", root, new Vector3(0f, -12f, 0f), m.ParticleGlow, true);
            ConfigureAmbient(embers, new Vector3(50f, 30f, 50f), 14f, new Vector2(10f, 18f), new Vector2(0.1f, 0.3f),
                new Vector2(0.05f, 0.12f), new Color(1f, 0.15f, 0.15f), new Color(1f, 0.35f, 0.3f), -0.05f, 300, 0.8f);

            // Дым: в бездне, у края арены и слоем между ними
            var abyss = CreateParticles("Smoke_Abyss", root, new Vector3(0f, -24f, 0f), m.Smoke, false);
            ConfigureSmoke(abyss, false, new Vector3(130f, 10f, 130f), 0f, 0f, 4f, new Vector2(25f, 40f),
                new Vector2(20f, 40f), new Color(0.55f, 0.62f, 0.75f, 0.18f), new Color(0.6f, 0.66f, 0.8f, 0.3f), 160);

            var low = CreateParticles("Smoke_Low", root, new Vector3(0f, -8f, 0f), m.Smoke, false);
            ConfigureSmoke(low, false, new Vector3(90f, 6f, 90f), 0f, 0f, 3f, new Vector2(20f, 30f),
                new Vector2(14f, 24f), new Color(0.7f, 0.75f, 0.85f, 0.12f), new Color(0.75f, 0.8f, 0.9f, 0.2f), 100);

            var rim = CreateParticles("Smoke_Rim", root, new Vector3(0f, -2f, 0f), m.Smoke, false);
            ConfigureSmoke(rim, true, Vector3.one, ArenaRadius + 8f, 7f, 4f, new Vector2(20f, 30f),
                new Vector2(10f, 18f), new Color(0.65f, 0.7f, 0.82f, 0.12f), new Color(0.7f, 0.75f, 0.88f, 0.2f), 120);
        }

        private static void BuildImpactVfx(Materials m)
        {
            var root = new GameObject("ImpactVfx");

            // Искры-пиксели: разлетаются и падают
            var sparks = CreateParticles("Sparks", root.transform, Vector3.zero, m.ParticleGlow, true);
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

            // Облачка пыли от рывков и ударов по земле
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
                // Частицы-кубики: при пикселизации выглядят как «пиксели» в мире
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

            if (noiseStrength > 0f)
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = noiseStrength;
                noise.frequency = 0.15f;
                noise.scrollSpeed = 0.05f;
                noise.quality = ParticleSystemNoiseQuality.Medium;
            }
        }

        private static void ConfigureSmoke(ParticleSystem ps, bool donut, Vector3 box, float donutRadius, float donutThickness,
            float rate, Vector2 lifetime, Vector2 size, Color colorA, Color colorB, int maxParticles)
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
            if (donut)
            {
                shape.shapeType = ParticleSystemShapeType.Donut;
                shape.radius = donutRadius;
                shape.donutRadius = donutThickness;
                shape.rotation = new Vector3(90f, 0f, 0f); // кольцо лёжа
            }
            else
            {
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = box;
            }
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
        // Игрок, манекен, босс
        // =====================================================================

        private static TestPlayer BuildTestPlayer(Vector3 position, Quaternion rotation, Materials m)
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
            CreateBlock(PrimitiveType.Capsule, "Body", visual, new Vector3(0f, 0.6f, 0f), new Vector3(0.7f, 0.6f, 0.7f), m.Player, false);
            CreateBlock(PrimitiveType.Sphere, "Head", visual, new Vector3(0f, 1.5f, 0f), new Vector3(0.95f, 0.95f, 0.95f), m.Player, false);
            CreateBlock(PrimitiveType.Cube, "Visor", visual, new Vector3(0f, 1.5f, 0.44f), new Vector3(0.6f, 0.16f, 0.12f), m.PlayerGlow, false);
            CreateBlobShadow(root.transform, 1.4f, m.BlobShadow);

            // Широкая зона удара перед игроком (дуга удара ~150°)
            var hitbox = CreateHitboxObject<BoxCollider>("Hitbox", root.transform, Team.Player);
            hitbox.transform.localPosition = new Vector3(0f, 1f, 1f);
            hitbox.GetComponent<BoxCollider>().size = new Vector3(2.4f, 1.4f, 1.8f);

            // След удара: «кончик клинка» описывает дугу вокруг игрока
            var slashPivot = new GameObject("SlashPivot").transform;
            slashPivot.SetParent(root.transform, false);
            slashPivot.localPosition = new Vector3(0f, 1f, 0f);
            var slashTip = new GameObject("SlashTip").transform;
            slashTip.SetParent(slashPivot, false);
            slashTip.localPosition = new Vector3(0f, 0f, 1.5f);
            var slashTrail = CreateTrail(slashTip.gameObject, m.TrailSlash, 0.18f, 0.55f);

            // След рывка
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

            // Камера сверху под углом
            var camera = GetOrCreateMainCamera();
            var orbit = camera.GetComponent<OrbitCamera>();
            if (orbit != null)
                Undo.DestroyObjectImmediate(orbit);

            var topDown = camera.GetComponent<TopDownCamera>();
            if (topDown == null)
                topDown = Undo.AddComponent<TopDownCamera>(camera.gameObject);
            SetObject(topDown, "target", root.transform);
            // По умолчанию камера сверху-слева-сзади и смотрит по диагонали
            const float cameraPitch = 40f, cameraYawOffset = 45f, cameraDistance = 18f;
            float cameraYaw = rotation.eulerAngles.y + cameraYawOffset;
            SetFloat(topDown, "yaw", cameraYaw);
            SetFloat(topDown, "pitch", cameraPitch);
            SetFloat(topDown, "distance", cameraDistance);

            var cameraRotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
            camera.transform.SetPositionAndRotation(
                position + Vector3.up - cameraRotation * Vector3.forward * cameraDistance, cameraRotation);
            camera.fieldOfView = 35f;
            EnablePostProcessing(camera);

            // Главная героиня — Вела Исатая (если её префаб уже есть), плюс супер-атака
            DressAsVela(player);

            return player;
        }

        /// <summary>Круглая мягкая тень под персонажем (как в играх PS1 без настоящих теней).</summary>
        private static void CreateBlobShadow(Transform parent, float size, Material material)
        {
            var shadow = CreateBlock(PrimitiveType.Quad, "BlobShadow", parent, new Vector3(0f, 0.025f, 0f),
                new Vector3(size, size, 1f), material, false);
            shadow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var renderer = shadow.GetComponent<Renderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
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

            // Начало следа яркое, конец прозрачный
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = gradient;
            return trail;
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

        private static BossBrain BuildTestBoss(Vector3 position, Quaternion rotation, Materials m,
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

            // Каменный голем-заглушка с красными глазами и руной
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            CreateBlock(PrimitiveType.Cube, "Legs", visual, new Vector3(0f, 0.45f, 0f), new Vector3(2f, 0.9f, 1.5f), m.Boss, false);
            CreateBlock(PrimitiveType.Cube, "Torso", visual, new Vector3(0f, 2f, 0f), new Vector3(2.6f, 2.2f, 1.9f), m.Boss, false);
            CreateBlock(PrimitiveType.Cube, "Head", visual, new Vector3(0f, 3.7f, 0.1f), new Vector3(1.6f, 1.2f, 1.4f), m.Boss, false);
            CreateBlock(PrimitiveType.Cube, "Eye_L", visual, new Vector3(-0.35f, 3.75f, 0.82f), new Vector3(0.35f, 0.14f, 0.05f), m.BossGlow, false);
            CreateBlock(PrimitiveType.Cube, "Eye_R", visual, new Vector3(0.35f, 3.75f, 0.82f), new Vector3(0.35f, 0.14f, 0.05f), m.BossGlow, false);
            CreateBlock(PrimitiveType.Cube, "ChestRune", visual, new Vector3(0f, 2.1f, 0.97f), new Vector3(0.7f, 0.7f, 0.05f), m.BossGlow, false);
            CreateBlock(PrimitiveType.Cube, "Arm_L", visual, new Vector3(-1.75f, 1.9f, 0.2f), new Vector3(0.8f, 2.6f, 0.8f), m.Boss, false);
            CreateBlock(PrimitiveType.Cube, "Arm_R", visual, new Vector3(1.75f, 1.9f, 0.2f), new Vector3(0.8f, 2.6f, 0.8f), m.Boss, false);
            CreateBlobShadow(root.transform, 4.2f, m.BlobShadow);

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

        private static void SetupPostProcessingInScene(bool recreateProfiles)
        {
            EnsureFolder(SettingsFolder);

            var baseProfile = GetProfile(BaseProfilePath, FillBaseProfile, recreateProfiles);
            var hitProfile = GetProfile(HitProfilePath, FillHitProfile, recreateProfiles);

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
            color.postExposure.Override(0.1f);
            color.contrast.Override(18f);
            color.saturation.Override(-5f);

            // «Диффузия»: мягкое широкое свечение
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(0.9f);
            bloom.intensity.Override(1.1f);
            bloom.scatter.Override(0.8f);

            // Холодные синие тени, тёплые света
            var split = profile.Add<SplitToning>();
            split.shadows.Override(new Color(0.38f, 0.48f, 0.68f));
            split.highlights.Override(new Color(0.7f, 0.56f, 0.52f));
            split.balance.Override(-15f);

            var motionBlur = profile.Add<MotionBlur>();
            motionBlur.mode.Override(MotionBlurMode.CameraOnly);
            motionBlur.quality.Override(MotionBlurQuality.Medium);
            motionBlur.intensity.Override(0.15f);
            motionBlur.clamp.Override(0.04f);

            var chromatic = profile.Add<ChromaticAberration>();
            chromatic.intensity.Override(0.2f);

            var vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.32f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(new Color(0.02f, 0.02f, 0.05f));

            // PS1: низкое разрешение 270 строк, 5-битный цвет с фирменным дизерингом,
            // штриховка «крестиками» только в самых тёмных местах, строки ЭЛТ
            var stylized = profile.Add<StylizedPost>();
            stylized.targetHeight.Override(270);
            stylized.pixelSize.Override(4);
            stylized.pixelMask.Override(0f);
            stylized.colorLevels.Override(20);
            stylized.ditherStrength.Override(1.2f);
            stylized.ditherScale.Override(1);
            stylized.toneMode.Override(ToneMode.Crosshatch);
            stylized.toneScale.Override(4f);
            stylized.toneStrength.Override(0.5f);
            stylized.toneThreshold.Override(0.18f);
            stylized.toneEdgeMask.Override(0.2f);
            stylized.toneColor.Override(new Color(0.04f, 0.04f, 0.09f));
            stylized.scanlines.Override(0.12f);
            stylized.radialBlur.Override(0f);
            stylized.radialSamples.Override(8);
            stylized.rgbSplit.Override(0f); // сплит только вспышками при ударах
            stylized.rgbSplitAngle.Override(0f);
        }

        private static void FillHitProfile(VolumeProfile profile)
        {
            // Только то, что «вспыхивает» при ударе; остальное — из основного профиля
            var stylized = profile.Add<StylizedPost>();
            stylized.radialBlur.Override(0.12f);
            stylized.rgbSplit.Override(6f);

            var chromatic = profile.Add<ChromaticAberration>();
            chromatic.intensity.Override(0.8f);
        }

        private static VolumeProfile GetProfile(string path, System.Action<VolumeProfile> fill, bool recreate)
        {
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null)
            {
                if (!recreate)
                    return existing;
                AssetDatabase.DeleteAsset(path);
            }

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
            featureSo.FindProperty("shader").objectReferenceValue = Shader.Find(PostShaderName);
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

        private static Vector3 Dir(float angleRadians) =>
            new(Mathf.Sin(angleRadians), 0f, Mathf.Cos(angleRadians));

        private static float Range(System.Random rng, float min, float max) =>
            min + (float)rng.NextDouble() * (max - min);

        private static void AddFloating(GameObject go, float bobHeight, float bobSpeed, Vector3 rotationSpeed)
        {
            var floating = go.AddComponent<FloatingObject>();
            var so = new SerializedObject(floating);
            so.FindProperty("bobHeight").floatValue = bobHeight;
            so.FindProperty("bobSpeed").floatValue = bobSpeed;
            so.FindProperty("rotationSpeed").vector3Value = rotationSpeed;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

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
            return camera;
        }

        private static void EnablePostProcessing(Camera camera)
        {
            var data = camera.GetUniversalAdditionalCameraData();
            Undo.RecordObject(data, "Enable Post Processing");
            data.renderPostProcessing = true;
            EditorUtility.SetDirty(data);
        }

        private static void EnsureAllFolders()
        {
            EnsureFolder(SettingsFolder);
            EnsureFolder(MaterialsFolder);
            EnsureFolder(TexturesFolder);
            EnsureFolder(AttacksFolder);
            EnsureFolder(ScenesFolder);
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
