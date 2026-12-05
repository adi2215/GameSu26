using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Tools → Isatay → Build Seraph Prefab: материалы PS1 Lit и префаб Resources/IsatayModels/SeraphModel.prefab
    /// из FBX SM_Seraph (Blender: ArtSource/Isatay/Seraph/Scripts/BuildSeraph.py). Префаб в Resources, потому что
    /// Серафим создаётся из префаба Адилета в рантайме — модель ставит на него SeraphSkin. Можно запускать повторно.
    /// </summary>
    internal static class IsatayBuildSeraph
    {
        const string Root = "Assets/_Project/Isatay/Art/Bosses/Seraph";
        const string ModelPath = Root + "/Models/SM_Seraph.fbx";
        const string MatDir = Root + "/Materials";
        const string StoneTexturePath = "Assets/_Project/Isatay/Art/Characters/Keeper/Textures/T_Keeper_Stone.png";
        internal const string PrefabFolder = "Assets/_Project/Isatay/Resources/IsatayModels";
        internal const string PrefabPath = PrefabFolder + "/SeraphModel.prefab";

        [MenuItem("Tools/Isatay/Build Seraph Prefab", false, 25)]
        internal static GameObject Build()
        {
            var shader = Shader.Find("Adilet/PS1 Lit");
            if (shader == null)
            {
                Debug.LogError("[Seraph] Нет шейдера Adilet/PS1 Lit.");
                return null;
            }

            var gold = new Color(1f, 0.78f, 0.3f);
            var glow = new Color(1f, 0.9f, 0.6f);
            var stoneTex = AssetDatabase.LoadAssetAtPath<Texture2D>(StoneTexturePath);

            IsatayScenesMenu.EnsureFolder(MatDir);
            var materials = new[]
            {
                ("SR_Stone", Mat("M_Seraph_Stone", shader, new Color(0.9f, 0.88f, 0.82f), Color.black, stoneTex)),
                ("SR_Bronze", Mat("M_Seraph_Bronze", shader, new Color(0.62f, 0.47f, 0.2f), Color.black, null)),
                ("SR_Gold", Mat("M_Seraph_Gold", shader, gold, gold * 2.1f, null)),
                ("SR_Glow", Mat("M_Seraph_Glow", shader, glow, glow * 2.6f, null)),
                ("SR_FeatherA", Mat("M_Seraph_FeatherA", shader, new Color(0.5f, 0.47f, 0.43f), Color.black, null)),
                ("SR_FeatherB", Mat("M_Seraph_FeatherB", shader, new Color(0.66f, 0.63f, 0.57f), Color.black, null)),
                ("SR_FeatherC", Mat("M_Seraph_FeatherC", shader, new Color(0.8f, 0.77f, 0.7f), Color.black, null)),
            };

            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null)
            {
                Debug.LogError("[Seraph] Нет модели " + ModelPath + " — экспортируй из Blender (BuildSeraph.py → export).");
                return null;
            }
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var (source, mat) in materials)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source), mat);
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var root = new GameObject("SeraphModel");
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            body.name = "Model";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;

            // Свет, а не камень: ядро, ромбы, нимб и обручи-свечение не отбрасывают тени; остальное — тоже без теней (парит в небе)
            foreach (var r in body.GetComponentsInChildren<MeshRenderer>(true))
                r.shadowCastingMode = ShadowCastingMode.Off;

            // Нимб покачивается и вращается сам (тот же компонент, что у Хранителя), цвет — золотой
            var halo = FindDeep(body.transform, "Seraph_Halo");
            if (halo == null)
                Debug.LogError("[Seraph] В модели нет Seraph_Halo.");
            else
            {
                var floatComponent = halo.gameObject.AddComponent<HaloFloat>();
                var so = new SerializedObject(floatComponent);
                so.FindProperty("glow").colorValue = gold;
                so.FindProperty("glowMin").floatValue = 1.6f;
                so.FindProperty("glowMax").floatValue = 2.8f;
                so.FindProperty("spinSpeed").floatValue = 35f;
                so.FindProperty("bobHeight").floatValue = 0.12f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // Тёплый золотой отсвет ядра на арену (интенсивность меняет SeraphSkin)
            var lightGo = new GameObject("CoreLight");
            lightGo.transform.SetParent(root.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.82f, 0.45f);
            light.range = 12f;
            light.intensity = 2.2f;
            light.shadows = LightShadows.None;

            IsatayScenesMenu.EnsureFolder("Assets/_Project/Isatay/Resources");
            IsatayScenesMenu.EnsureFolder(PrefabFolder);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[Seraph] Префаб собран: " + PrefabPath);
            return prefab;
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
