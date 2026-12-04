using Adilet;
using UnityEditor;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Tools → Isatay → Build Flyuger Prefab: NPC «Флюгер» (модель — ArtSource/Isatay/Flyuger_Character,
    /// собирается BuildFlyuger.py в Blender). Материалы в стиле PS1 Lit, диалог — Adilet.Npc,
    /// стрела и крест над головой крутятся отдельно (Isatay.Weathervane).
    /// Сборщик этажа 2 вызывает его сам, если префаба ещё нет. Можно запускать повторно.
    /// </summary>
    internal static class IsatayFlyugerMenu
    {
        const string Root = "Assets/_Project/Isatay/Art/Characters/Flyuger";
        const string ModelPath = Root + "/Models/SM_Flyuger.fbx";
        const string MatDir = Root + "/Materials";
        internal const string PrefabPath = "Assets/_Project/Isatay/Prefabs/Flyuger.prefab";
        /// <summary>Флюгер — великан: в 2 раза больше модели (~6.5 м со стрелой, героиня ~2.4 м).</summary>
        internal const float Scale = 2f;
        const string BlobShadowPath = "Assets/_Project/Adilet/Art/Materials/M_BlobShadow.mat";

        [MenuItem("Tools/Isatay/Build Flyuger Prefab", false, 22)]
        internal static GameObject Build()
        {
            var shader = Shader.Find("Adilet/PS1 Lit");
            if (shader == null)
            {
                Debug.LogError("[Flyuger] Нет шейдера Adilet/PS1 Lit.");
                return null;
            }

            // --- материалы (имена совпадают с материалами в FBX → ремап при импорте)
            IsatayScenesMenu.EnsureFolder(MatDir);
            var robe = Mat("M_Flyuger_Robe", shader, new Color(0.16f, 0.165f, 0.19f), Color.black);
            var skin = Mat("M_Flyuger_Skin", shader, new Color(0.36f, 0.37f, 0.40f), Color.black);
            var wood = Mat("M_Flyuger_Wood", shader, new Color(0.30f, 0.23f, 0.17f), Color.black);
            var iron = Mat("M_Flyuger_Iron", shader, new Color(0.17f, 0.18f, 0.21f), new Color(0.02f, 0.05f, 0.12f));
            var voidMat = Mat("M_Flyuger_Void", shader, Color.black, Color.black);
            voidMat.SetFloat("_AmbientStrength", 0f);
            // Стрела — чёрное железо
            var arrow = Mat("M_Flyuger_Arrow", shader, new Color(0.035f, 0.035f, 0.045f), Color.black);

            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null)
            {
                Debug.LogError("[Flyuger] Нет модели " + ModelPath + " — экспортируй из Blender (BuildFlyuger.py → export).");
                return null;
            }
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var mat in new[] { robe, skin, wood, iron, voidMat })
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name), mat);
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);

            // --- префаб
            var root = new GameObject("Flyuger");
            root.transform.localScale = Vector3.one * Scale;
            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 1.3f, 0f);
            collider.height = 2.6f;
            collider.radius = 0.6f;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
            body.name = "Model";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;

            var arrowT = FindDeep(body.transform, "Flyuger_Arrow");
            var crossT = FindDeep(body.transform, "Flyuger_Cross");
            if (arrowT == null || crossT == null)
                Debug.LogError("[Flyuger] В модели нет Flyuger_Arrow / Flyuger_Cross.");
            if (arrowT != null && arrowT.TryGetComponent<MeshRenderer>(out var arrowRenderer))
                arrowRenderer.sharedMaterial = arrow;

            var shadowMat = AssetDatabase.LoadAssetAtPath<Material>(BlobShadowPath);
            if (shadowMat != null)
            {
                var shadow = GameObject.CreatePrimitive(PrimitiveType.Quad);
                shadow.name = "BlobShadow";
                Object.DestroyImmediate(shadow.GetComponent<Collider>());
                shadow.transform.SetParent(root.transform, false);
                shadow.transform.localPosition = new Vector3(0f, 0.025f, 0f);
                shadow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                shadow.transform.localScale = new Vector3(2.2f, 2.2f, 1f);
                var r = shadow.GetComponent<MeshRenderer>();
                r.sharedMaterial = shadowMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            var npc = root.AddComponent<Npc>();
            var so = new SerializedObject(npc);
            so.FindProperty("speakerName").stringValue = "Флюгер";
            so.FindProperty("radius").floatValue = 5.5f;      // мировые метры, от центра великана
            so.FindProperty("lookAtDistance").floatValue = 14f;
            so.FindProperty("visual").objectReferenceValue = visual;
            SetLines(so.FindProperty("lines"), new[]
            {
                "Ш-ш-ш... Ветер принёс путницу. Давно он не приносил ничего живого.",
                "Я Флюгер. Стою здесь так долго, что забыл, куда смотрел в самом начале.",
                "Стрела над моей головой ловит ветер. Крест — помнит стороны света. Иногда они спорят.",
                "На востоке, за мостами, — каменная доска. Белым нужен всего один ход, чтобы чёрный король пал. Фигуры тяжёлые, но поддаются, если толкать.",
                "Поставишь мат — и печать на южных вратах спадёт.",
                "За южными вратами ждёт Страж этажа. Ветер оттуда холодный... Не спеши."
            });
            SetLines(so.FindProperty("repeatLines"), new[]
            {
                "Смотри на мою стрелу — она знает дорогу. Сейчас к доске, а после мата — к Стражу."
            });
            so.ApplyModifiedPropertiesWithoutUndo();

            var vane = root.AddComponent<Weathervane>();
            var vso = new SerializedObject(vane);
            vso.FindProperty("arrow").objectReferenceValue = arrowT;
            vso.FindProperty("cross").objectReferenceValue = crossT;
            vso.FindProperty("arrowTipAxis").vector3Value = ArrowTipAxis(arrowT);
            vso.FindProperty("pointRadius").floatValue = 14f;
            vso.ApplyModifiedPropertiesWithoutUndo();

            // Разговор: портрет над диалогом, отъезд камеры, стрела по репликам (цели назначает сборщик этажа)
            var talk = root.AddComponent<FlyugerTalk>();
            var tso = new SerializedObject(talk);
            tso.FindProperty("vane").objectReferenceValue = vane;
            tso.ApplyModifiedPropertiesWithoutUndo();

            IsatayScenesMenu.EnsureFolder("Assets/_Project/Isatay/Prefabs");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[Flyuger] Префаб собран: " + PrefabPath);
            return prefab;
        }

        /// <summary>Куда смотрит наконечник: дальний от центра конец меша вдоль самой длинной оси.</summary>
        static Vector3 ArrowTipAxis(Transform arrow)
        {
            if (arrow == null || !arrow.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null)
                return Vector3.right;
            var b = mf.sharedMesh.bounds;
            Vector3 axis = b.size.x >= b.size.z ? Vector3.right : Vector3.forward;
            // острие наконечника торчит дальше от центра, чем перья оперения (BuildFlyuger.py)
            float maxPlus = float.MinValue, maxMinus = float.MinValue;
            foreach (var v in mf.sharedMesh.vertices)
            {
                float along = Vector3.Dot(v, axis);
                maxPlus = Mathf.Max(maxPlus, along);
                maxMinus = Mathf.Max(maxMinus, -along);
            }
            return maxPlus >= maxMinus ? axis : -axis;
        }

        static void SetLines(SerializedProperty prop, string[] lines)
        {
            prop.arraySize = lines.Length;
            for (int i = 0; i < lines.Length; i++)
                prop.GetArrayElementAtIndex(i).stringValue = lines[i];
        }

        static Material Mat(string name, Shader shader, Color color, Color emission)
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
