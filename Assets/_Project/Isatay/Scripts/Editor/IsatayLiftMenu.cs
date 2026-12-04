using UnityEditor;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Tools → Isatay → Build Lift Prefab: круг лифта Башни (модель — ArtSource/Isatay/Lift, BuildLift.py в Blender).
    /// Каменная чаша с ободом из блоков и плиточным полом; светящиеся швы — отдельный объект Lift_Glow
    /// (на этаже 2 гаснет, пока лифт спит). Префаб Prefabs/LiftCar.prefab ставят сборщики этажей 2 и 3
    /// (лифт и причал). Можно запускать повторно.
    /// </summary>
    internal static class IsatayLiftMenu
    {
        const string Root = "Assets/_Project/Isatay/Art/Props/Lift";
        const string ModelPath = Root + "/Models/SM_Lift.fbx";
        const string TexturePath = Root + "/Textures/T_Lift_Stone.png";
        const string MatDir = Root + "/Materials";
        internal const string PrefabPath = "Assets/_Project/Isatay/Prefabs/LiftCar.prefab";
        internal const string GlowName = "Lift_Glow";

        [MenuItem("Tools/Isatay/Build Lift Prefab", false, 25)]
        internal static GameObject Build()
        {
            var shader = Shader.Find("Adilet/PS1 Lit");
            if (shader == null)
            {
                Debug.LogError("[Lift] Нет шейдера Adilet/PS1 Lit.");
                return null;
            }

            if (AssetImporter.GetAtPath(TexturePath) is TextureImporter ti)
            {
                ti.filterMode = FilterMode.Point;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
            var stoneTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);

            IsatayScenesMenu.EnsureFolder(MatDir);
            var stone = Mat("M_Lift_Stone", shader, new Color(0.92f, 0.93f, 0.96f), Color.black, stoneTex);
            var groove = Mat("M_Lift_Groove", shader, new Color(0.07f, 0.08f, 0.1f), Color.black, null);
            var glow = Mat("M_Lift_Glow", shader, new Color(0.45f, 0.9f, 1f), new Color(0.45f, 0.9f, 1f) * 3.5f, null);

            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null)
            {
                Debug.LogError("[Lift] Нет модели " + ModelPath + " — экспортируй из Blender (BuildLift.py → export).");
                return null;
            }
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var mat in new[] { stone, groove, glow })
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name), mat);
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var root = new GameObject("LiftCar");
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            body.name = "Model";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;

            // Пол и обод — твёрдые (кинематический лифт везёт героиню, стоящую на этом коллайдере)
            var stoneT = FindDeep(body.transform, "Lift_Stone");
            if (stoneT != null && stoneT.TryGetComponent<MeshFilter>(out var mf))
                stoneT.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            else
                Debug.LogError("[Lift] В модели нет Lift_Stone.");

            foreach (var name in new[] { "Lift_Grooves", GlowName })
                if (FindDeep(body.transform, name) is { } t && t.TryGetComponent<MeshRenderer>(out var r))
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (FindDeep(body.transform, GlowName) == null)
                Debug.LogError("[Lift] В модели нет " + GlowName + ".");

            IsatayScenesMenu.EnsureFolder("Assets/_Project/Isatay/Prefabs");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[Lift] Префаб собран: " + PrefabPath);
            return prefab;
        }

        /// <summary>Поставить круг лифта; glow — светящиеся швы (можно гасить).</summary>
        internal static GameObject Place(string name, Vector3 position, out GameObject glow)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) ?? Build();
            var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            car.name = name;
            car.transform.position = position;
            var t = FindDeep(car.transform, GlowName);
            glow = t != null ? t.gameObject : null;
            return car;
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
            // Без PS1-снапа вершин: круг лежит почти вплотную к полу, дрожь глубины давала мерцание сквозь пол
            if (mat.HasProperty("_SnapResolution"))
                mat.SetFloat("_SnapResolution", 0f);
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
