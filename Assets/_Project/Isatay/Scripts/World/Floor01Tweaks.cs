using UnityEngine;
using UnityEngine.SceneManagement;

namespace Isatay
{
    /// <summary>
    /// Правки этажа 1 без изменения сцены Адилета: в самом начале, до ворот (площадь у Хранителя и дорога), остаются
    /// только 3 души, которые можно подобрать. Лишних (Plaza_B, Plaza_C) выключаем при загрузке сцены.
    /// </summary>
    public static class Floor01Tweaks
    {
        private const string SceneName = "Adilet_Floor01";
        // Остаются: Ghost_Road_A, Ghost_Road_B (вдоль дороги) и Ghost_Plaza_A (у Хранителя)
        private static readonly string[] Removed = { "Ghost_Plaza_B", "Ghost_Plaza_C" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => SceneManager.sceneLoaded += OnSceneLoaded;

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != SceneName)
                return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (System.Array.IndexOf(Removed, t.name) >= 0)
                        t.gameObject.SetActive(false);
        }
    }
}
