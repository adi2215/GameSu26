using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Уровень-подземелье из моделей Art/Models/Dungeon (SM_Dungeon_*.fbx).
    ///   Tools → Isatay → Build Dungeon Level
    /// Маршрут: стартовая комната → коридор → зал с колоннами → ворота → комната арены с алтарём.
    /// Всё строится по сетке 4 м; координаты комнат задаются в клетках.
    /// </summary>
    public static class IsatayDungeonMenu
    {
        private const string Root = "Assets/_Project/Isatay";
        private const string ModelsFolder = Root + "/Art/Models/Dungeon";
        private const string MaterialsFolder = Root + "/Art/Materials/Dungeon";
        private const string SettingsFolder = Root + "/Settings";
        private const string ProfilePath = SettingsFolder + "/Isatay_DungeonProfile.asset";
        private const string ScenePath = Root + "/Scenes/Isatay_Dungeon.unity";

        private const float Tile = 4f;
        private static readonly Color RuneColor = new(0.82f, 0.9f, 1f);
        private static readonly Color LightColor = new(0.72f, 0.8f, 1f);

        private enum Side { North, South, East, West }

        // =====================================================================
        // Меню
        // =====================================================================

        [MenuItem("Tools/Isatay/Build Dungeon Level", false, 30)]
        private static void BuildDungeon()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (System.IO.File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Isatay", $"Сцена {ScenePath} уже есть. Пересобрать её заново?",
                    "Пересобрать", "Отмена"))
                return;

            SetupMaterialsAndImport();

            var kit = new Kit();
            if (!kit.Load())
                return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupLighting();

            var level = new GameObject("Level").transform;
            var random = new System.Random(2026);
            var b = new LevelBuilder(kit, level, random);

            // ---- 1. Стартовая комната 3×3 (выход на север) ----
            var start = b.Room("StartRoom", -1, 1, -1, 1, new[] { (Side.North, 0) });
            b.Arch(start, new Vector3(0f, 0f, 1.5f * Tile));
            b.AddLight(start, new Vector3(0f, 4.5f, 0f), 2.2f, 11f);

            // ---- 2. Коридор 1×4 ----
            var corridor = b.Corridor("Corridor", 0, 2, 5);
            b.AddLight(corridor, new Vector3(0f, 4f, 3.5f * Tile), 1.6f, 9f);

            // ---- 3. Зал с колоннами 5×5 ----
            var hall = b.Room("PillarHall", -2, 2, 6, 10, new[] { (Side.South, 0), (Side.North, 0) });
            b.Arch(hall, new Vector3(0f, 0f, 5.5f * Tile));
            for (int i = 0; i < 3; i++)
            {
                float z = (6.5f + i * 1.5f) * Tile;
                b.Place(i % 2 == 0 ? kit.PillarA : kit.PillarB, hall, new Vector3(-5f, 0f, z), Quaternion.identity, "Pillar");
                b.Place(i % 2 == 0 ? kit.PillarB : kit.PillarA, hall, new Vector3(5f, 0f, z), Quaternion.identity, "Pillar");
            }
            b.AddLight(hall, new Vector3(0f, 5f, 8f * Tile), 2.6f, 16f);

            // ---- 4. Проход к воротам 1×1 ----
            var passage = b.Corridor("Passage", 0, 11, 11);

            // ---- 5. Комната арены 7×7, ворота на южной стене ----
            var arenaRoom = b.Room("ArenaRoom", -3, 3, 12, 18, new[] { (Side.South, 0) });
            var gateBoundary = new Vector3(0f, 0f, 11.5f * Tile);
            b.Gate(arenaRoom, gateBoundary, Vector3.back);
            b.AddLight(passage, new Vector3(0f, 3.5f, 11f * Tile), 1.8f, 8f);

            var arenaCenter = new Vector3(0f, 0f, 15f * Tile);
            b.Place(kit.Arena, arenaRoom, arenaCenter, Quaternion.identity, "BossArena");
            b.AddLight(arenaRoom, arenaCenter + Vector3.up * 5f, 3.5f, 18f);
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                var p = arenaCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 8.5f;
                b.Place(i % 2 == 0 ? kit.PillarA : kit.PillarB, arenaRoom, p, Quaternion.identity, "Pillar_Arena");
            }

            var altarPos = new Vector3(0f, 0f, 17.6f * Tile);
            b.Place(kit.Altar, arenaRoom, altarPos, Quaternion.identity, "Altar");
            b.AddLight(arenaRoom, altarPos + new Vector3(0f, 3f, -1.5f), 2f, 8f);

            // ---- Игрок, камера, постобработка ----
            var palette = IsatayScenesMenu.CreatePalette();
            var player = IsatayScenesMenu.CreatePlayer(palette.Player, palette.PlayerFace, new Vector3(0f, 0.05f, -2.5f));
            var camera = IsatayScenesMenu.CreateCamera(player.transform);
            SetupCamera(camera);
            CreatePostProcessing();

            var arenaMarker = new GameObject("BossSpawn").transform;
            arenaMarker.SetParent(arenaRoom, false);
            arenaMarker.position = arenaCenter + Vector3.up * 0.75f;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = player;
            Debug.Log($"[Isatay] Подземелье собрано: {ScenePath}. Жми Play.");
        }

        // =====================================================================
        // Материалы и импорт моделей
        // =====================================================================

        private static void SetupMaterialsAndImport()
        {
            IsatayScenesMenu.EnsureFolder(MaterialsFolder);

            var mats = new Dictionary<string, Material>
            {
                ["M_DungeonStone"] = Lit("M_DungeonStone", new Color(0.2f, 0.21f, 0.24f), 0.18f),
                ["M_DungeonStoneDark"] = Lit("M_DungeonStoneDark", new Color(0.085f, 0.09f, 0.105f), 0.12f),
                ["M_RuneGlow"] = Glow("M_RuneGlow", RuneColor, 3.5f),
            };

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                    continue;

                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.addCollider = true;
                importer.importAnimation = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importNormals = ModelImporterNormals.Import; // фаски из Blender со «жёсткими» нормалями

                foreach (var pair in mats)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);

                importer.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
        }

        private static Material GetOrCreate(string name)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            return mat;
        }

        private static Material Lit(string name, Color color, float smoothness)
        {
            var mat = GetOrCreate(name);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            mat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material Glow(string name, Color color, float intensity)
        {
            var mat = GetOrCreate(name);
            mat.SetColor("_BaseColor", color * 0.7f);
            mat.SetFloat("_Smoothness", 0.5f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * intensity);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =====================================================================
        // Набор моделей
        // =====================================================================

        private class Kit
        {
            public GameObject FloorPlain, FloorCross, FloorStrips, FloorInset;
            public GameObject WallA, WallB, Arch, PillarA, PillarB, Gate, Arena, Altar;
            public Vector3 WallAFront, WallBFront, GateFront;

            public bool Load()
            {
                FloorPlain = Model("Floor_Plain"); FloorCross = Model("Floor_Cross");
                FloorStrips = Model("Floor_Strips"); FloorInset = Model("Floor_Inset");
                WallA = Model("Wall_A"); WallB = Model("Wall_B"); Arch = Model("Arch");
                PillarA = Model("Pillar_A"); PillarB = Model("Pillar_B");
                Gate = Model("Gate"); Arena = Model("Arena"); Altar = Model("Altar");

                var all = new[] { FloorPlain, FloorCross, FloorStrips, FloorInset, WallA, WallB, Arch, PillarA, PillarB, Gate, Arena, Altar };
                foreach (var m in all)
                {
                    if (m != null)
                        continue;
                    EditorUtility.DisplayDialog("Isatay", $"Не хватает моделей в {ModelsFolder} (нужны SM_Dungeon_*.fbx).", "OK");
                    return false;
                }

                WallAFront = FrontOf(WallA);
                WallBFront = FrontOf(WallB);
                GateFront = FrontOf(Gate);
                return true;
            }

            private static GameObject Model(string name) =>
                AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsFolder}/SM_Dungeon_{name}.fbx");

            /// <summary>
            /// Сторона с рельефом: выступы смещают центр габаритов вперёд от точки опоры.
            /// Не зависит от того, как оси Blender легли при импорте.
            /// </summary>
            private static Vector3 FrontOf(GameObject prefab)
            {
                var temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var bounds = GetBounds(temp);
                Object.DestroyImmediate(temp);

                if (bounds.size.y < 3f)
                    Debug.LogWarning($"[Isatay] {prefab.name}: высота {bounds.size.y:0.0} м — похоже, модель импортирована лёжа.");

                // Рельеф идёт поперёк ширины: ширина — большая горизонтальная ось, лицо — по другой
                bool widthAlongX = bounds.size.x >= bounds.size.z;
                return widthAlongX
                    ? new Vector3(0f, 0f, bounds.center.z >= 0f ? 1f : -1f)
                    : new Vector3(bounds.center.x >= 0f ? 1f : -1f, 0f, 0f);
            }
        }

        private static Bounds GetBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            var b = renderers.Length > 0 ? renderers[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in renderers)
                b.Encapsulate(r.bounds);
            return b;
        }

        // =====================================================================
        // Сборщик уровня
        // =====================================================================

        private class LevelBuilder
        {
            private readonly Kit _kit;
            private readonly Transform _level;
            private readonly System.Random _random;

            public LevelBuilder(Kit kit, Transform level, System.Random random)
            {
                _kit = kit;
                _level = level;
                _random = random;
            }

            public GameObject Place(GameObject prefab, Transform parent, Vector3 position, Quaternion rotation, string name = null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.transform.SetPositionAndRotation(position, rotation);
                if (!string.IsNullOrEmpty(name))
                    go.name = name;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
                return go;
            }

            private GameObject RandomFloor()
            {
                double r = _random.NextDouble();
                if (r < 0.45) return _kit.FloorPlain;
                if (r < 0.65) return _kit.FloorStrips;
                if (r < 0.85) return _kit.FloorCross;
                return _kit.FloorInset;
            }

            private Quaternion RandomQuarter() => Quaternion.Euler(0f, _random.Next(4) * 90f, 0f);

            private void Floor(Transform parent, int ix, int iz, GameObject prefab = null)
            {
                Place(prefab ?? RandomFloor(), parent, new Vector3(ix * Tile, 0f, iz * Tile), RandomQuarter(), $"Floor_{ix}_{iz}");
            }

            /// <summary>Стена на линии границы, рельефом внутрь.</summary>
            public void Wall(Transform parent, Vector3 boundaryPoint, Vector3 inward)
            {
                bool useA = _random.NextDouble() < 0.5;
                var prefab = useA ? _kit.WallA : _kit.WallB;
                var front = useA ? _kit.WallAFront : _kit.WallBFront;
                var rotation = Quaternion.Euler(0f, Vector3.SignedAngle(front, inward, Vector3.up), 0f);
                // Задняя грань (0.42 м за опорой) ложится на границу, рельеф уходит внутрь
                Place(prefab, parent, boundaryPoint + inward * 0.42f, rotation, "Wall");
            }

            /// <summary>Комната из клеток [ix0..ix1]×[iz0..iz1]; openings — проёмы (сторона, клетка по X или Z).</summary>
            public Transform Room(string name, int ix0, int ix1, int iz0, int iz1, (Side side, int cell)[] openings)
            {
                var room = IsatayScenesMenu.Group(_level, name);
                var open = new HashSet<(Side, int)>(openings);

                for (int ix = ix0; ix <= ix1; ix++)
                for (int iz = iz0; iz <= iz1; iz++)
                    Floor(room, ix, iz);

                float xMin = (ix0 - 0.5f) * Tile, xMax = (ix1 + 0.5f) * Tile;
                float zMin = (iz0 - 0.5f) * Tile, zMax = (iz1 + 0.5f) * Tile;

                for (int ix = ix0; ix <= ix1; ix++)
                {
                    if (!open.Contains((Side.North, ix))) Wall(room, new Vector3(ix * Tile, 0f, zMax), Vector3.back);
                    if (!open.Contains((Side.South, ix))) Wall(room, new Vector3(ix * Tile, 0f, zMin), Vector3.forward);
                }
                for (int iz = iz0; iz <= iz1; iz++)
                {
                    if (!open.Contains((Side.East, iz))) Wall(room, new Vector3(xMax, 0f, iz * Tile), Vector3.left);
                    if (!open.Contains((Side.West, iz))) Wall(room, new Vector3(xMin, 0f, iz * Tile), Vector3.right);
                }

                // Колонны во внутренних углах закрывают стыки стен
                foreach (var corner in new[] { new Vector3(xMin, 0f, zMin), new Vector3(xMin, 0f, zMax), new Vector3(xMax, 0f, zMin), new Vector3(xMax, 0f, zMax) })
                {
                    var inward = new Vector3(-Mathf.Sign(corner.x - (xMin + xMax) / 2f), 0f, -Mathf.Sign(corner.z - (zMin + zMax) / 2f));
                    Place(_kit.PillarA, room, corner + inward * 0.55f, Quaternion.identity, "Pillar_Corner");
                }
                return room;
            }

            /// <summary>Коридор шириной в одну клетку по оси Z (открыт с обоих концов).</summary>
            public Transform Corridor(string name, int ix, int iz0, int iz1)
            {
                var corridor = IsatayScenesMenu.Group(_level, name);
                float xMin = (ix - 0.5f) * Tile, xMax = (ix + 0.5f) * Tile;
                for (int iz = iz0; iz <= iz1; iz++)
                {
                    Floor(corridor, ix, iz, iz % 2 == 0 ? _kit.FloorStrips : _kit.FloorPlain);
                    Wall(corridor, new Vector3(xMax, 0f, iz * Tile), Vector3.left);
                    Wall(corridor, new Vector3(xMin, 0f, iz * Tile), Vector3.right);
                }
                return corridor;
            }

            /// <summary>Арка в проёме на линии север–юг.</summary>
            public void Arch(Transform parent, Vector3 boundaryPoint)
            {
                Place(_kit.Arch, parent, boundaryPoint, Quaternion.identity, "Arch");
            }

            /// <summary>Ворота на границе, лицом наружу (outward — откуда подходит игрок).</summary>
            public void Gate(Transform parent, Vector3 boundaryPoint, Vector3 outward)
            {
                var rotation = Quaternion.Euler(0f, Vector3.SignedAngle(_kit.GateFront, outward, Vector3.up), 0f);
                Place(_kit.Gate, parent, boundaryPoint, rotation, "Gate");
                AddLight(parent, boundaryPoint + outward * 2.5f + Vector3.up * 3f, 1.8f, 8f);
            }

            public void AddLight(Transform parent, Vector3 position, float intensity, float range)
            {
                var go = new GameObject("DungeonLight");
                go.transform.SetParent(parent, false);
                go.transform.position = position;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = LightColor;
                light.intensity = intensity;
                light.range = range;
                light.shadows = LightShadows.Soft;
            }
        }

        // =====================================================================
        // Свет, камера, постобработка
        // =====================================================================

        private static void SetupLighting()
        {
            var moon = new GameObject("Moonlight");
            var light = moon.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.6f, 0.66f, 0.85f);
            light.intensity = 0.45f;
            light.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(58f, -35f, 0f);

            RenderSettings.sun = light;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.17f, 0.22f);
            RenderSettings.ambientEquatorColor = new Color(0.1f, 0.1f, 0.13f);
            RenderSettings.ambientGroundColor = new Color(0.04f, 0.04f, 0.05f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.035f, 0.035f, 0.045f);
            RenderSettings.fogDensity = 0.018f;
        }

        private static void SetupCamera(Camera camera)
        {
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.03f, 0.03f, 0.04f);
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        }

        private static void CreatePostProcessing()
        {
            IsatayScenesMenu.EnsureFolder(SettingsFolder);

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);

                var bloom = Add<Bloom>(profile);
                bloom.threshold.Override(1f);
                bloom.intensity.Override(0.9f);
                bloom.scatter.Override(0.6f);

                var tonemapping = Add<Tonemapping>(profile);
                tonemapping.mode.Override(TonemappingMode.ACES);

                var vignette = Add<Vignette>(profile);
                vignette.intensity.Override(0.32f);
                vignette.smoothness.Override(0.5f);

                var color = Add<ColorAdjustments>(profile);
                color.postExposure.Override(0.4f);
                color.contrast.Override(10f);
                color.saturation.Override(-15f);

                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
            }

            var go = new GameObject("Global Volume");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        private static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }
    }
}
