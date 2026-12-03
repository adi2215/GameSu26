using System.Reflection;
using Adilet;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Isatay
{
    /// <summary>
    /// ВРЕМЕННЫЙ мост «этаж 1 → этаж 2», чтобы не править файлы Адилета.
    /// Когда грузится Adilet_Floor01, во Врата этажа II (FloorExit) подставляется сцена Isatay_Floor02 —
    /// только если поле nextScene пустое. Как только Адилет впишет nextScene в своём билдере
    /// (Floor01LiftBuilder → BuildLift: SetString(exit, "nextScene", Floor02Link.ScenePath)),
    /// этот файл можно удалить.
    /// Для билда сцену Isatay_Floor02 нужно добавить в Build Settings (путь .unity работает только в редакторе).
    /// </summary>
    public static class Floor02Link
    {
        public const string ScenePath = "Assets/_Project/Isatay/Scenes/Isatay_Floor02.unity";
        public const string SceneName = "Isatay_Floor02";
        public const string Subtitle = "Платформа над бездной";
        private const string Floor01SceneName = "Adilet_Floor01";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != Floor01SceneName)
                return;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            FieldInfo nextField = typeof(FloorExit).GetField("nextScene", flags);
            FieldInfo subtitleField = typeof(FloorExit).GetField("subtitle", flags);
            if (nextField == null)
            {
                Debug.LogWarning("[Isatay] У FloorExit нет поля nextScene — мост этаж 1 → этаж 2 не подключён.");
                return;
            }

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var exit in root.GetComponentsInChildren<FloorExit>(true))
                {
                    if (!string.IsNullOrEmpty(nextField.GetValue(exit) as string))
                        continue; // Адилет уже указал сцену сам

#if UNITY_EDITOR
                    nextField.SetValue(exit, ScenePath);
#else
                    nextField.SetValue(exit, SceneName);
#endif
                    subtitleField?.SetValue(exit, Subtitle);
                    Debug.Log("[Isatay] Врата этажа II ведут в " + SceneName);
                }
            }
        }
    }
}
