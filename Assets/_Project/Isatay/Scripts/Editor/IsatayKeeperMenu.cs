using Adilet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Хранитель — каменный страж с нимбом (NPC в начале этажа 1). Модель — ArtSource/Isatay/Keeper_Character
    /// (BuildKeeper.py в Blender).
    ///   • Tools → Isatay → Build Keeper Prefab — материалы PS1 Lit + префаб Prefabs/KeeperModel.prefab
    ///     (только визуал: модель + парящий нимб HaloFloat). Можно запускать повторно.
    ///   • Tools → Isatay → Put Keeper Model Into Open Scene — в открытой сцене находит NPC «Keeper» (Adilet.Npc),
    ///     выключает его заглушку из примитивов и ставит модель внутрь его Visual (сцену НЕ сохраняет).
    /// </summary>
    internal static class IsatayKeeperMenu
    {
        const string Root = "Assets/_Project/Isatay/Art/Characters/Keeper";
        const string ModelPath = Root + "/Models/SM_Keeper.fbx";
        const string TexturePath = Root + "/Textures/T_Keeper_Stone.png";
        const string MatDir = Root + "/Materials";
        internal const string PrefabPath = "Assets/_Project/Isatay/Prefabs/KeeperModel.prefab";
        const string VelaBodyPath = "Assets/_Project/Isatay/Art/Characters/Vela/Materials/M_Vela_Body.mat";
        static readonly string[] PlaceholderParts = { "Robe", "Hood", "Face", "Staff", "Lantern" };

        [MenuItem("Tools/Isatay/Build Keeper Prefab", false, 23)]
        internal static GameObject Build()
        {
            var shader = Shader.Find("Adilet/PS1 Lit");
            if (shader == null)
            {
                Debug.LogError("[Keeper] Нет шейдера Adilet/PS1 Lit.");
                return null;
            }

            // --- текстура камня: пиксели без сглаживания, тайлинг
            if (AssetImporter.GetAtPath(TexturePath) is TextureImporter ti)
            {
                ti.filterMode = FilterMode.Point;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
            var stoneTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);

            // --- материалы (имена совпадают с материалами в FBX → ремап при импорте)
            IsatayScenesMenu.EnsureFolder(MatDir);
            var stone = Mat("M_Keeper_Stone", shader, new Color(0.97f, 0.96f, 0.93f), Color.black, stoneTex);
            var patina = Mat("M_Keeper_Patina", shader, new Color(0.74f, 0.86f, 0.82f), Color.black, stoneTex);
            var bronze = Mat("M_Keeper_Bronze", shader, new Color(0.50f, 0.42f, 0.27f), Color.black, null);
            var voidMat = Mat("M_Keeper_Void", shader, Color.black, Color.black, null);
            voidMat.SetFloat("_AmbientStrength", 0f);
            var glow = Mat("M_Keeper_Glow", shader, new Color(0.55f, 0.95f, 1f), new Color(0.55f, 0.95f, 1f) * 4f, null);
            var halo = Mat("M_Keeper_Halo", shader, new Color(0.55f, 0.95f, 1f), new Color(0.55f, 0.95f, 1f) * 3.5f, null);

            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null)
            {
                Debug.LogError("[Keeper] Нет модели " + ModelPath + " — экспортируй из Blender (BuildKeeper.py → export).");
                return null;
            }
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var mat in new[] { stone, patina, bronze, voidMat, glow })
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name), mat);
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var root = new GameObject("KeeperModel");
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            body.name = "Model";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;

            var haloT = FindDeep(body.transform, "Keeper_Halo");
            if (haloT == null)
                Debug.LogError("[Keeper] В модели нет Keeper_Halo.");
            else
            {
                if (haloT.TryGetComponent<MeshRenderer>(out var hr))
                {
                    hr.sharedMaterial = halo;
                    hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                haloT.gameObject.AddComponent<HaloFloat>();
            }
            // Нимб и глаз — свет, а не камень: тени не отбрасывают
            var eye = FindDeep(body.transform, "Keeper_Eye");
            if (eye != null && eye.TryGetComponent<MeshRenderer>(out var er))
                er.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Чёрный контур как у Велы: второй материал (inverted hull) на всё, кроме света (нимб, глаз) и пустоты лица
            var outline = OutlineMat();
            if (outline != null)
                foreach (var r in body.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name == "Keeper_Halo" || r.name == "Keeper_Eye" || r.name == "Keeper_Void")
                        continue;
                    r.sharedMaterials = new[] { r.sharedMaterial, outline };
                }

            // Мягкий голубой отсвет нимба на капюшон
            var lightGo = new GameObject("HaloLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 3.0f, -0.35f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.55f, 0.95f, 1f);
            light.range = 3.5f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;

            // Иконка-портрет над диалогом (говорящий в Adilet.Npc — «Хранитель»)
            root.AddComponent<NpcPortrait>();

            IsatayScenesMenu.EnsureFolder("Assets/_Project/Isatay/Prefabs");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[Keeper] Префаб собран: " + PrefabPath);
            return prefab;
        }

        [MenuItem("Tools/Isatay/Put Keeper Model Into Open Scene", false, 24)]
        internal static void PutIntoOpenScene()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) ?? Build();
            if (prefab == null)
                return;

            int placed = 0;
            foreach (var npc in Object.FindObjectsByType<Npc>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (npc.name != "Keeper")
                    continue;
                var visual = new SerializedObject(npc).FindProperty("visual").objectReferenceValue as Transform;
                if (visual == null)
                    visual = npc.transform;

                foreach (Transform child in visual)
                {
                    if (System.Array.IndexOf(PlaceholderParts, child.name) >= 0)
                    {
                        Undo.RecordObject(child.gameObject, "Hide Keeper placeholder");
                        child.gameObject.SetActive(false);
                    }
                    else if (child.name == "KeeperModel")
                        Undo.DestroyObjectImmediate(child.gameObject);
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, visual);
                instance.name = "KeeperModel";
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;
                Undo.RegisterCreatedObjectUndo(instance, "Put Keeper model");
                EditorSceneManager.MarkSceneDirty(npc.gameObject.scene);
                placed++;
            }

            if (placed == 0)
                Debug.LogWarning("[Keeper] В открытой сцене нет NPC «Keeper» (Adilet.Npc). Открой Adilet_Floor01.");
            else
                Debug.Log("[Keeper] Модель поставлена (" + placed + "). Сцена не сохранена — проверь и сохрани сам.");
        }

        /// <summary>Контур с параметрами Велы (M_Vela_Body): цвет и толщина в долях высоты экрана.</summary>
        static Material OutlineMat()
        {
            var shader = Shader.Find("Isatay/Outline Hull");
            if (shader == null)
            {
                Debug.LogError("[Keeper] Нет шейдера Isatay/Outline Hull.");
                return null;
            }
            string path = MatDir + "/M_Keeper_Outline.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = "M_Keeper_Outline" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            var vela = AssetDatabase.LoadAssetAtPath<Material>(VelaBodyPath);
            bool fromVela = vela != null && vela.HasProperty("_OutlineColor") && vela.HasProperty("_OutlineWidth");
            mat.SetColor("_OutlineColor", fromVela ? vela.GetColor("_OutlineColor") : new Color(0.15f, 0.12f, 0.13f));
            mat.SetFloat("_OutlineWidth", fromVela ? vela.GetFloat("_OutlineWidth") : 0.0025f);
            mat.SetFloat("_UseSmoothNormals", 1f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material Mat(string name, Shader shader, Color color, Color emission, Texture texture)
        {
            string path = MatDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_EmissionColor", emission);
            mat.SetTexture("_BaseMap", texture);
            mat.SetFloat("_WorldUV", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
        }
    }
}
