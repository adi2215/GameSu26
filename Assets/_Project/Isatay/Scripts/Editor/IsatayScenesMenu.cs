using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Tools → Isatay → Build Playground Scene: собирает сцену с персонажем,
    /// камерой и простой локацией (ступеньки, пандус, платформы для прыжков, колонны).
    /// Сцену можно пересобрать в любой момент: она перезапишется.
    /// </summary>
    public static class IsatayScenesMenu
    {
        private const string Root = "Assets/_Project/Isatay";
        private const string MaterialsFolder = Root + "/Art/Materials";
        private const string ScenePath = Root + "/Scenes/Isatay_Playground.unity";

        internal struct Palette
        {
            public Material Ground, Wall, Block, Accent, Player, PlayerFace;
        }

        [MenuItem("Tools/Isatay/Build Playground Scene", false, 0)]
        private static void BuildPlayground()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (System.IO.File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Isatay", $"Сцена {ScenePath} уже есть. Пересобрать её заново?",
                    "Пересобрать", "Отмена"))
                return;

            var palette = CreatePalette();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SetupLighting();
            BuildLevel(palette, out Vector3 spawn);
            var player = CreatePlayer(palette.Player, palette.PlayerFace, spawn);
            CreateCamera(player.transform);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = player;

            Debug.Log($"[Isatay] Сцена собрана: {ScenePath}. Жми Play: WASD — бег, Shift — спринт, Space — прыжок, мышь — камера, Esc — курсор.");
        }

        // ---------------------------------------------------------------------
        // Свет
        // ---------------------------------------------------------------------

        private static void SetupLighting()
        {
            var sun = new GameObject("Sun");
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.95f, 0.86f);
            light.intensity = 1.3f;
            light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.47f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.19f, 0.18f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.78f, 0.86f);
            RenderSettings.fogStartDistance = 35f;
            RenderSettings.fogEndDistance = 110f;
        }

        // ---------------------------------------------------------------------
        // Локация
        // ---------------------------------------------------------------------

        private static void BuildLevel(Palette p, out Vector3 spawn)
        {
            var level = new GameObject("Level").transform;
            spawn = new Vector3(0f, 0.05f, -8f);

            // Пол и стены по периметру
            Box(level, "Ground", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f), p.Ground);

            var walls = Group(level, "Walls");
            Box(walls, "Wall_N", new Vector3(0f, 1.5f, 30.5f), new Vector3(62f, 3f, 1f), p.Wall);
            Box(walls, "Wall_S", new Vector3(0f, 1.5f, -30.5f), new Vector3(62f, 3f, 1f), p.Wall);
            Box(walls, "Wall_E", new Vector3(30.5f, 1.5f, 0f), new Vector3(1f, 3f, 60f), p.Wall);
            Box(walls, "Wall_W", new Vector3(-30.5f, 1.5f, 0f), new Vector3(1f, 3f, 60f), p.Wall);

            // Лестница: ступеньки ниже stepOffset персонажа — заходит без прыжка
            var stairs = Group(level, "Stairs");
            const float stepHeight = 0.3f, stepDepth = 0.6f;
            const int stepCount = 8;
            for (int i = 0; i < stepCount; i++)
            {
                // Последняя ступенька упирается в площадку (её передний край на z = 1.2)
                float h = stepHeight * (i + 1);
                float z = 1.2f - (stepCount - i - 0.5f) * stepDepth;
                Box(stairs, $"Step_{i + 1}", new Vector3(-12f, h * 0.5f, z), new Vector3(4f, h, stepDepth), p.Block);
            }
            float topHeight = stepHeight * 8f;
            Box(stairs, "Stairs_Top", new Vector3(-12f, topHeight * 0.5f, 3.2f), new Vector3(4f, topHeight, 4f), p.Block);

            // Пандус на ту же высоту
            var ramp = Group(level, "Ramp");
            const float rampLength = 9f, rampThickness = 0.4f;
            Box(ramp, "Ramp_Top", new Vector3(-17f, topHeight * 0.5f, 3.2f), new Vector3(4f, topHeight, 4f), p.Block);

            // Верхняя грань пандуса идёт от пола до переднего края площадки (z = 1.2)
            float angle = Mathf.Asin(topHeight / rampLength);
            var rampRotation = Quaternion.Euler(-angle * Mathf.Rad2Deg, 0f, 0f);
            var surfaceMiddle = new Vector3(-17f, topHeight * 0.5f, 1.2f - rampLength * 0.5f * Mathf.Cos(angle));
            var rampGo = Box(ramp, "Ramp", surfaceMiddle + rampRotation * Vector3.down * (rampThickness * 0.5f),
                new Vector3(4f, rampThickness, rampLength), p.Accent);
            rampGo.transform.rotation = rampRotation;

            // Платформы для прыжков: каждая выше предыдущей на высоту, которую берёт прыжок
            var jumps = Group(level, "JumpPlatforms");
            Vector3[] platforms =
            {
                new(8f, 0.5f, 0f),
                new(11f, 1.5f, 3f),
                new(14f, 2.5f, 6f),
                new(11f, 3.5f, 9.5f),
                new(7f, 4.5f, 12f),
            };
            for (int i = 0; i < platforms.Length; i++)
            {
                Vector3 top = platforms[i];
                // Столб до пола, чтобы платформа не висела в воздухе
                Box(jumps, $"Platform_{i + 1}", new Vector3(top.x, top.y * 0.5f, top.z),
                    new Vector3(2.5f, top.y, 2.5f), i == platforms.Length - 1 ? p.Accent : p.Block);
            }

            // Колонны и укрытия — чтобы было что обходить и проверять камеру у стен
            var props = Group(level, "Props");
            Vector3[] pillars = { new(-5f, 0f, 12f), new(0f, 0f, 16f), new(5f, 0f, 20f), new(-8f, 0f, 20f) };
            for (int i = 0; i < pillars.Length; i++)
                Box(props, $"Pillar_{i + 1}", pillars[i] + Vector3.up * 2.5f, new Vector3(1.4f, 5f, 1.4f), p.Wall);

            Box(props, "Cover_1", new Vector3(4f, 0.6f, -16f), new Vector3(5f, 1.2f, 1f), p.Block);
            Box(props, "Cover_2", new Vector3(-4f, 0.6f, -20f), new Vector3(5f, 1.2f, 1f), p.Block);
            Box(props, "Tunnel_Roof", new Vector3(20f, 2.6f, -12f), new Vector3(4f, 0.4f, 8f), p.Wall);
            Box(props, "Tunnel_WallL", new Vector3(18.2f, 1.2f, -12f), new Vector3(0.4f, 2.4f, 8f), p.Wall);
            Box(props, "Tunnel_WallR", new Vector3(21.8f, 1.2f, -12f), new Vector3(0.4f, 2.4f, 8f), p.Wall);

            var spawnMarker = new GameObject("PlayerSpawn").transform;
            spawnMarker.SetParent(level, false);
            spawnMarker.position = spawn;
        }

        // ---------------------------------------------------------------------
        // Персонаж и камера
        // ---------------------------------------------------------------------

        internal static GameObject CreatePlayer(Material bodyMaterial, Material faceMaterial, Vector3 spawn)
        {
            var root = new GameObject("Player") { tag = "Player" };
            root.transform.position = spawn;

            var controller = root.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.35f;
            controller.slopeLimit = 50f;
            controller.skinWidth = 0.05f;

            root.AddComponent<PlayerController>();

            // Визуал без коллайдеров: тело + «лицо», чтобы видеть, куда персонаж смотрит
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);

            var body = Primitive(PrimitiveType.Capsule, "Body", visual, bodyMaterial);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);

            var face = Primitive(PrimitiveType.Cube, "Face", visual, faceMaterial);
            face.transform.localPosition = new Vector3(0f, 1.45f, 0.3f);
            face.transform.localScale = new Vector3(0.45f, 0.15f, 0.12f);

            // если Вела уже собрана (Tools → Isatay → Setup Vela Character) — играем ею, а не капсулой
            IsatayVelaMenu.AttachVela(root);
            return root;
        }

        internal static Camera CreateCamera(Transform player)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = go.AddComponent<Camera>();
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            go.AddComponent<AudioListener>();
            go.transform.position = player.position + new Vector3(0f, 3f, -5f);
            go.transform.LookAt(player.position + Vector3.up * 1.6f);

            var orbit = go.AddComponent<ThirdPersonCamera>();
            var so = new SerializedObject(orbit);
            so.FindProperty("target").objectReferenceValue = player;
            so.ApplyModifiedPropertiesWithoutUndo();

            var controller = player.GetComponent<PlayerController>();
            var playerSo = new SerializedObject(controller);
            playerSo.FindProperty("cameraTransform").objectReferenceValue = go.transform;
            playerSo.ApplyModifiedPropertiesWithoutUndo();

            if (player.GetComponentInChildren<VelaAnimator>(true) != null)
                IsatayVelaMenu.FitCamera(orbit);
            return camera;
        }

        // ---------------------------------------------------------------------
        // Помощники
        // ---------------------------------------------------------------------

        internal static Palette CreatePalette()
        {
            EnsureFolder(MaterialsFolder);
            return new Palette
            {
                Ground = GetOrCreateMaterial("M_Ground", new Color(0.42f, 0.45f, 0.4f), 0.15f),
                Wall = GetOrCreateMaterial("M_Wall", new Color(0.62f, 0.6f, 0.56f), 0.1f),
                Block = GetOrCreateMaterial("M_Block", new Color(0.78f, 0.74f, 0.66f), 0.2f),
                Accent = GetOrCreateMaterial("M_Accent", new Color(0.93f, 0.55f, 0.24f), 0.35f),
                Player = GetOrCreateMaterial("M_Player", new Color(0.2f, 0.5f, 0.85f), 0.5f),
                PlayerFace = GetOrCreateMaterial("M_PlayerFace", new Color(0.95f, 0.95f, 0.95f), 0.6f),
            };
        }

        internal static Material GetOrCreateMaterial(string materialName, Color color, float smoothness)
        {
            string path = $"{MaterialsFolder}/{materialName}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                material = new Material(shader) { name = materialName };
                AssetDatabase.CreateAsset(material, path);
            }

            material.color = color; // у URP Lit это _BaseColor
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static Transform Group(Transform parent, string groupName)
        {
            var go = new GameObject(groupName).transform;
            go.SetParent(parent, false);
            return go;
        }

        private static GameObject Box(Transform parent, string boxName, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = boxName;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
            return go;
        }

        private static GameObject Primitive(PrimitiveType type, string objectName, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = objectName;
            go.transform.SetParent(parent, false);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
