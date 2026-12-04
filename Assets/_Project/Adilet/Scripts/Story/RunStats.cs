using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Итоги забега для финального экрана: время в игре (без главного меню и паузы; с «Играть» до финальной катсцены).
    /// Души — SoulBank.TotalCollected, дары — RunUpgrades.Taken. Reset() — новый забег, Stop() — финиш.
    /// Счётчик ставится сам при запуске игры (один на всю игру).
    /// </summary>
    public static class RunStats
    {
        public static float PlayTime { get; private set; }
        public static bool Running { get; private set; } = true;

        public static void Reset()
        {
            PlayTime = 0f;
            Running = true;
        }

        public static void Stop() => Running = false;

        /// <summary>«12:34» или «1:02:03».</summary>
        public static string Format(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int h = total / 3600, m = total / 60 % 60, s = total % 60;
            return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Reset();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Object.FindAnyObjectByType<Ticker>() != null)
                return;
            var go = new GameObject("RunStats");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Ticker>();
        }

        private sealed class Ticker : MonoBehaviour
        {
            private void Update()
            {
                if (Running && !MainMenu.IsOpen)
                    PlayTime += Time.unscaledDeltaTime;
            }
        }
    }
}
