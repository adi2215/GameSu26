using System;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Настройки игрока (сохраняются в PlayerPrefs):
    ///   MusicVolume  — громкость музыки (MusicPlayer)
    ///   MasterVolume — общая громкость (AudioListener.volume)
    ///   Fullscreen   — полноэкранный режим
    /// </summary>
    public static class GameSettings
    {
        private const string MusicKey = "DT_MusicVolume";
        private const string MasterKey = "DT_MasterVolume";

        public static float MusicVolume { get; private set; } = 0.7f;
        public static float MasterVolume { get; private set; } = 0.9f;
        public static bool Fullscreen => Screen.fullScreen;

        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            Changed = null;
            MusicVolume = PlayerPrefs.GetFloat(MusicKey, 0.7f);
            MasterVolume = PlayerPrefs.GetFloat(MasterKey, 0.9f);
            AudioListener.volume = MasterVolume;
        }

        public static void SetMusicVolume(float value)
        {
            MusicVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(MusicKey, MusicVolume);
            Changed?.Invoke();
        }

        public static void SetMasterVolume(float value)
        {
            MasterVolume = Mathf.Clamp01(value);
            AudioListener.volume = MasterVolume;
            PlayerPrefs.SetFloat(MasterKey, MasterVolume);
            Changed?.Invoke();
        }

        public static void SetFullscreen(bool on)
        {
            Screen.fullScreen = on;
            Changed?.Invoke();
        }

        public static void Save() => PlayerPrefs.Save();
    }
}
