using Adilet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Tools → Isatay → Polish Open Floor 01 — правки этажа 1 (сцена Адилета, по согласованию), можно запускать повторно,
    /// в том числе после пересборки этажа его сборщиком:
    ///   • Хранитель — модель с иконкой-портретом (KeeperModel, IsatayKeeperMenu);
    ///   • свет из врат (HeavyDoor.innerLight) — мягкое пятно, лучи и прожектор (DoorLightSpill) вместо белой плиты;
    ///   • обучающие метки над мишенями: кристаллы ближнего боя — ЛКМ, красные кристаллы у моста — ПКМ.
    /// Сцену помечает изменённой, но не сохраняет.
    /// </summary>
    internal static class IsatayFloor01Polish
    {
        const string SpillMatPath = "Assets/_Project/Isatay/Art/Materials/M_DoorLightSpill.mat";

        [MenuItem("Tools/Isatay/Polish Open Floor 01", false, 26)]
        internal static void Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            int changes = 0;

            // --- Хранитель: модель (в префабе — портрет)
            IsatayKeeperMenu.Build();
            IsatayKeeperMenu.PutIntoOpenScene();
            changes++;

            // --- Свет из врат
            var spillMat = SpillMaterial();
            foreach (var door in Object.FindObjectsByType<HeavyDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var light = new SerializedObject(door).FindProperty("innerLight").objectReferenceValue as GameObject;
                if (light == null)
                    continue;
                var spill = light.GetComponent<DoorLightSpill>();
                if (spill == null) // GetComponent в редакторе возвращает «фальшивый null» — без ??
                    spill = Undo.AddComponent<DoorLightSpill>(light);
                var so = new SerializedObject(spill);
                so.FindProperty("source").objectReferenceValue = door.transform;
                so.FindProperty("material").objectReferenceValue = spillMat;
                so.ApplyModifiedProperties();
                // Белая плита больше не рисуется (и в редакторе тоже)
                if (light.TryGetComponent<MeshRenderer>(out var r))
                {
                    Undo.RecordObject(r, "Hide light slab");
                    r.enabled = false;
                }
                changes++;
            }

            // --- Метки над мишенями
            foreach (var target in Object.FindObjectsByType<BreakableTarget>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bool shoot = target.name.StartsWith("ShootTarget");
                bool melee = target.name.StartsWith("Crystal");
                if (!shoot && !melee)
                    continue;
                var marker = target.GetComponent<TutorialTargetMarker>();
                if (marker == null)
                    marker = Undo.AddComponent<TutorialTargetMarker>(target.gameObject);
                var so = new SerializedObject(marker);
                so.FindProperty("button").enumValueIndex = shoot ? (int)TutorialTargetMarker.MouseButton.Right : (int)TutorialTargetMarker.MouseButton.Left;
                so.FindProperty("label").stringValue = shoot ? "Выстрели в кристалл" : "Разбей кристалл";
                so.FindProperty("accent").colorValue = shoot ? new Color(1f, 0.5f, 0.35f) : new Color(0.55f, 0.9f, 1f);
                so.FindProperty("showDistance").floatValue = shoot ? 24f : 16f;
                so.FindProperty("height").floatValue = 3f;
                so.ApplyModifiedProperties();
                changes++;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[Floor01 Polish] Готово ({changes}): {scene.path}. Сцена не сохранена.");
        }

        static Material SpillMaterial()
        {
            var shader = Shader.Find("Isatay/Light Spill");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SpillMatPath);
            if (mat == null)
            {
                IsatayScenesMenu.EnsureFolder("Assets/_Project/Isatay/Art/Materials");
                mat = new Material(shader) { name = "M_DoorLightSpill" };
                AssetDatabase.CreateAsset(mat, SpillMatPath);
            }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
