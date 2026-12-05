using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Isatay
{
    /// <summary>
    /// Звуковые эффекты всей игры. Один объект на всё время игры (создаётся сам), пул источников:
    ///   GameAudio.Play(Sfx.SwordSwing, position) — звук в точке (или без точки — «в ухо»);
    ///   GameAudio.SetAmbience(Sfx.AmbienceSky) — фон сцены, плавная смена.
    /// Клипы — Resources/IsatayAudio/<имя звука>.mp3|wav|ogg; несколько вариантов: <имя>_2, <имя>_3 —
    /// берётся случайный. Нет клипа — звук просто молчит (набор можно пополнять постепенно).
    /// Громкость, разброс высоты, защита от спама одинаковыми звуками — в таблице Cues (SfxCatalog).
    /// Общая громкость — GameSettings.MasterVolume (AudioListener.volume), отдельная громкость эффектов — SfxVolume.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class GameAudio : MonoBehaviour
    {
        public const string ResourceFolder = "IsatayAudio";
        private const int PoolSize = 28;
        private const string SfxVolumeKey = "Isatay_SfxVolume";

        private static GameAudio _instance;

        private readonly Dictionary<Sfx, AudioClip[]> _clips = new();
        private readonly Dictionary<Sfx, float> _lastPlayed = new();
        private readonly Dictionary<Sfx, int> _lastVariant = new();
        private AudioSource[] _pool;
        private Sfx?[] _playing;
        private float[] _startedAt, _stopAt, _baseVolume;
        private const float CutFade = 0.06f;
        private int _next;

        private AudioSource _ambienceA, _ambienceB;
        private Sfx? _ambience;
        private float _ambienceGain = 1f, _ambienceFade, _ambienceFadeTime = 2f, _ambienceOutVolume;

        /// <summary>Громкость эффектов 0..1 (сохраняется).</summary>
        public static float SfxVolume { get; private set; } = 1f;

        public static void SetSfxVolume(float value)
        {
            SfxVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(SfxVolumeKey, SfxVolume);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (_instance != null)
                return;
            SfxVolume = PlayerPrefs.GetFloat(SfxVolumeKey, 1f);
            var go = new GameObject("GameAudio (Isatay)");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<GameAudio>();
            go.AddComponent<GameAudioHooks>();
        }

        private void Awake()
        {
            _pool = new AudioSource[PoolSize];
            _playing = new Sfx?[PoolSize];
            _startedAt = new float[PoolSize];
            _stopAt = new float[PoolSize];
            _baseVolume = new float[PoolSize];
            for (int i = 0; i < PoolSize; i++)
                _pool[i] = NewSource("Sfx_" + i, false);
            _ambienceA = NewSource("Ambience_A", true);
            _ambienceB = NewSource("Ambience_B", true);
            LoadClips();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this)
                _instance = null;
        }

        private AudioSource NewSource(string sourceName, bool loop)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 10f;
            source.maxDistance = 60f;
            return source;
        }

        private void LoadClips()
        {
            _clips.Clear();
            var all = Resources.LoadAll<AudioClip>(ResourceFolder);
            var grouped = new Dictionary<Sfx, List<AudioClip>>();
            foreach (var clip in all)
            {
                // «sword_swing_2» → SwordSwing (вариант 2); имя без суффикса — вариант 1
                string key = clip.name;
                int underscore = key.LastIndexOf('_');
                if (underscore > 0 && int.TryParse(key.Substring(underscore + 1), out _))
                    key = key.Substring(0, underscore);
                if (!SfxCatalog.TryParse(key, out var id))
                {
                    Debug.LogWarning($"[GameAudio] Клип «{clip.name}» не подходит ни к одному звуку (Sfx)");
                    continue;
                }
                if (!grouped.TryGetValue(id, out var list))
                    grouped[id] = list = new List<AudioClip>();
                list.Add(clip);
            }
            foreach (var pair in grouped)
                _clips[pair.Key] = pair.Value.ToArray();
        }

        // =====================================================================
        // Эффекты
        // =====================================================================

        /// <summary>Есть ли у звука клип (для проверок и запасных вариантов).</summary>
        public static bool Has(Sfx id) => _instance != null && _instance._clips.ContainsKey(id);

        /// <summary>Звук в точке мира.</summary>
        public static void Play(Sfx id, Vector3 position, float volume = 1f, float pitch = 1f) =>
            _instance?.PlayInternal(id, position, true, volume, pitch);

        /// <summary>Звук «в ухо» (интерфейс, героиня, события на весь экран).</summary>
        public static void Play(Sfx id, float volume = 1f, float pitch = 1f) =>
            _instance?.PlayInternal(id, Vector3.zero, false, volume, pitch);

        /// <summary>Оборвать все звучащие копии звука (например, зарядку ульты при отмене).</summary>
        public static void Stop(Sfx id)
        {
            if (_instance == null)
                return;
            for (int i = 0; i < _instance._pool.Length; i++)
                if (_instance._playing[i] == id && _instance._pool[i].isPlaying)
                {
                    _instance._pool[i].Stop();
                    _instance._playing[i] = null;
                }
        }

        private void PlayInternal(Sfx id, Vector3 position, bool positional, float volume, float pitch)
        {
            if (!_clips.TryGetValue(id, out var variants) || variants.Length == 0)
                return;
            var cue = SfxCatalog.Get(id);
            float now = Time.unscaledTime;
            if (cue.Cooldown > 0f && _lastPlayed.TryGetValue(id, out float last) && now - last < cue.Cooldown)
                return;
            _lastPlayed[id] = now;

            // Случайный вариант, но не тот же дважды подряд
            int index = 0;
            if (variants.Length > 1)
            {
                _lastVariant.TryGetValue(id, out int previous);
                index = Random.Range(0, variants.Length - 1);
                if (index >= previous)
                    index++;
                _lastVariant[id] = index;
            }

            var source = TakeSource(id);
            source.clip = variants[index];
            source.volume = Mathf.Clamp01(cue.Volume * volume * SfxVolume);
            source.pitch = pitch * cue.Pitch * Random.Range(1f - cue.PitchJitter, 1f + cue.PitchJitter);
            source.priority = cue.Priority;
            if (positional && cue.Spatial > 0f)
            {
                source.transform.position = position;
                source.spatialBlend = cue.Spatial;
            }
            else
            {
                source.transform.localPosition = Vector3.zero;
                source.spatialBlend = 0f;
            }
            source.Play();
            int k = System.Array.IndexOf(_pool, source);
            _baseVolume[k] = source.volume;
            _stopAt[k] = cue.MaxLength > 0f ? Time.unscaledTime + cue.MaxLength / Mathf.Max(0.05f, source.pitch) : 0f;
        }

        /// <summary>Свободный источник, а если все заняты — тот, что играет дольше всех.</summary>
        private AudioSource TakeSource(Sfx id)
        {
            for (int i = 0; i < _pool.Length; i++)
            {
                int k = (_next + i) % _pool.Length;
                if (!_pool[k].isPlaying)
                {
                    _next = (k + 1) % _pool.Length;
                    return Claim(k, id);
                }
            }
            int oldest = 0;
            for (int i = 1; i < _pool.Length; i++)
                if (_startedAt[i] < _startedAt[oldest])
                    oldest = i;
            _pool[oldest].Stop();
            return Claim(oldest, id);
        }

        private AudioSource Claim(int k, Sfx id)
        {
            _startedAt[k] = Time.unscaledTime;
            _stopAt[k] = 0f;
            _playing[k] = id;
            return _pool[k];
        }

        // =====================================================================
        // Фон
        // =====================================================================

        /// <summary>Фоновый звук сцены (null — тишина). Смена — плавным перекрёстным затуханием.</summary>
        public static void SetAmbience(Sfx? id, float fade = 2.5f)
        {
            if (_instance == null || _instance._ambience == id)
                return;
            _instance.SwapAmbience(id, fade);
        }

        /// <summary>Приглушить фон (например, на время ролика или финала): 0..1.</summary>
        public static void SetAmbienceGain(float gain) { if (_instance != null) _instance._ambienceGain = Mathf.Clamp01(gain); }

        private void SwapAmbience(Sfx? id, float fade)
        {
            _ambience = id;
            (_ambienceA, _ambienceB) = (_ambienceB, _ambienceA);   // A — новый, B — уходящий
            _ambienceA.Stop();
            _ambienceOutVolume = _ambienceB.volume;
            _ambienceFade = 0f;
            _ambienceFadeTime = Mathf.Max(0.05f, fade);
            if (id.HasValue && _clips.TryGetValue(id.Value, out var variants) && variants.Length > 0)
            {
                _ambienceA.clip = variants[0];
                _ambienceA.volume = 0f;
                _ambienceA.spatialBlend = 0f;
                _ambienceA.Play();
            }
        }

        private void Update()
        {
            // Обрезка длинных хвостов (Cue.MaxLength) с коротким затуханием
            float time = Time.unscaledTime;
            for (int i = 0; i < _pool.Length; i++)
            {
                if (_stopAt[i] <= 0f || !_pool[i].isPlaying)
                    continue;
                float left = _stopAt[i] - time;
                if (left <= 0f)
                {
                    _pool[i].Stop();
                    _stopAt[i] = 0f;
                }
                else if (left < CutFade)
                    _pool[i].volume = _baseVolume[i] * left / CutFade;
            }

            _ambienceFade = Mathf.MoveTowards(_ambienceFade, 1f, Time.unscaledDeltaTime / _ambienceFadeTime);
            float target = _ambience.HasValue ? SfxCatalog.Get(_ambience.Value).Volume * _ambienceGain * SfxVolume : 0f;
            if (_ambienceA.isPlaying)
                _ambienceA.volume = target * _ambienceFade;
            if (_ambienceB.isPlaying)
            {
                _ambienceB.volume = _ambienceOutVolume * (1f - _ambienceFade);
                if (_ambienceFade >= 1f)
                    _ambienceB.Stop();
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Этаж 3 грузится поверх этажа 2 (Additive) — фон меняем, если у новой сцены он свой
            var ambience = SfxCatalog.AmbienceFor(scene.name);
            if (mode == LoadSceneMode.Single || ambience.HasValue)
                SetAmbience(ambience);
        }
    }
}
