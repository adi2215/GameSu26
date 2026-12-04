using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Вела — главный героиня вместо капсулы TestPlayer.
    /// Модель, аниматор и пушку делает Исатай (Tools → Isatay → Setup Vela Character → Prefabs/Vela.prefab);
    /// здесь мы только ставим его префаб в визуал TestPlayer, отключаем его VelaAnimator
    /// (он работает с PlayerController Исатая), находим дуло и добавляем супер-атаку и эффекты рывка (DashFx).
    /// Папку Исатая не меняем — только ссылаемся на префаб.
    /// Tools → Adilet → 4. Make Vela The Hero (Open Scene) — то же самое для уже открытой сцены.
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string VelaPrefabPath = "Assets/_Project/Isatay/Prefabs/Vela.prefab";
        private const float VelaScale = 1.6f; // ~2,4 м: крупнее, чтобы героиню было хорошо видно сверху

        private struct FxMaterials
        {
            public Material Glow, Overlay;
        }

        [MenuItem("Tools/Adilet/4. Make Vela The Hero (Open Scene)", false, 14)]
        private static void MakeVelaHeroMenu()
        {
            var player = Object.FindAnyObjectByType<TestPlayer>(FindObjectsInactive.Include);
            if (player == null)
            {
                EditorUtility.DisplayDialog("Adilet", "В открытой сцене нет TestPlayer.", "OK");
                return;
            }

            bool dressed = DressAsVela(player);
            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
            Selection.activeGameObject = player.gameObject;
            Debug.Log(dressed
                ? "[Adilet] Вела — герой. Зажми Q — супер-лазер. Сохрани сцену (Ctrl+S)."
                : "[Adilet] Префаба Велы нет — супер-атака добавлена капсуле. Сначала Tools → Isatay → Setup Vela Character.");
        }

        private static FxMaterials CreateFxMaterials()
        {
            return new FxMaterials
            {
                Glow = GetMaterial("M_FX_Glow", "Adilet/Glow", mat =>
                {
                    mat.SetColor("_Color", Color.white);
                    mat.SetFloat("_EdgePower", 0f);
                    mat.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
                    mat.renderQueue = 3050;
                }),
                Overlay = GetMaterial("M_FX_GlowOverlay", "Adilet/Glow", mat =>
                {
                    mat.SetColor("_Color", Color.white);
                    mat.SetFloat("_EdgePower", 0f);
                    mat.SetFloat("_ZTest", (float)CompareFunction.Always);
                    mat.renderQueue = 3100;
                }),
            };
        }

        /// <summary>Поставить Велу визуалом игрока и добавить супер-атаку. false — префаба нет (остаётся капсула).</summary>
        private static bool DressAsVela(TestPlayer player)
        {
            var fx = CreateFxMaterials();
            var laser = player.GetComponent<VelaSuperLaser>();
            if (laser == null)
                laser = Undo.AddComponent<VelaSuperLaser>(player.gameObject);
            SetObject(laser, "glowMaterial", fx.Glow);
            SetObject(laser, "overlayMaterial", fx.Overlay);

            // Аниме-рывок: силуэты, линии скорости, пыль (ссылка на шейдер — чтобы он попал в билд)
            var dashFx = player.GetComponent<DashFx>();
            if (dashFx == null)
                dashFx = Undo.AddComponent<DashFx>(player.gameObject);
            var dashShader = Shader.Find("Adilet/DashInk");
            if (dashShader == null)
                Debug.LogWarning("[Adilet] Нет шейдера Adilet/DashInk (Art/Shaders/DashInk.shader) — рывок будет без эффектов.");
            SetObject(dashFx, "inkShader", dashShader);
            SetObject(dashFx, "glowMaterial", fx.Glow);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VelaPrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[Adilet] Нет {VelaPrefabPath} — герой остаётся капсулой. " +
                                 "Сделай git pull и Tools → Isatay → Setup Vela Character.");
                return false;
            }

            var visual = player.transform.Find("Visual");
            if (visual == null)
            {
                visual = new GameObject("Visual").transform;
                visual.SetParent(player.transform, false);
                Undo.RegisterCreatedObjectUndo(visual.gameObject, "Create Visual");
                SetObject(player, "visual", visual);
            }

            // Капсулу (или прошлую Велу) убираем
            for (int i = visual.childCount - 1; i >= 0; i--)
                Undo.DestroyObjectImmediate(visual.GetChild(i).gameObject);

            var vela = (GameObject)PrefabUtility.InstantiatePrefab(prefab, visual);
            Undo.RegisterCreatedObjectUndo(vela, "Create Vela");
            vela.name = "Vela";
            var controller = player.GetComponent<CharacterController>();
            // CharacterController висит на skinWidth над полом — опускаем модель на столько же
            vela.transform.localPosition = new Vector3(0f, controller != null ? -controller.skinWidth : 0f, 0f);
            vela.transform.localRotation = Quaternion.identity;
            vela.transform.localScale = Vector3.one * VelaScale;

            // VelaAnimator Исатая ждёт его PlayerController — здесь анимациями управляет TestPlayer
            if (vela.GetComponent("VelaAnimator") is Behaviour isatayDriver)
                isatayDriver.enabled = false;

            var animator = vela.GetComponent<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            var muzzle = FindDeep(vela.transform, "Muzzle");
            if (muzzle == null)
                Debug.LogWarning("[Adilet] У пушки Велы нет точки Muzzle — пули полетят из точки перед героиней.");

            SetObject(player, "animator", animator);
            SetObject(player, "muzzle", muzzle);

            // Тень под крупной героиней — тоже крупнее
            var blob = player.transform.Find("BlobShadow");
            if (blob != null)
                blob.localScale = new Vector3(1.8f, 1.8f, 1f);
            return true;
        }

        private static Transform FindDeep(Transform root, string childName)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == childName)
                    return t;
            return null;
        }
    }
}
