using System.Collections.Generic;
using System.Reflection;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Динамическая музыка боя (вертикальные слои). Шесть синхронных петель одинаковой длины
    /// (Resources/IsatayMusic/battle_*.flac, рендерит ArtSource/Isatay/Music/render_battle_music.py) стартуют одним
    /// PlayScheduled и смешиваются громкостями по «интенсивности»:
    ///   pad → bass → drums → arp → drums_hi → lead.
    /// Интенсивность растёт с потерянным здоровьем босса, его фазой, уроном по игроку и низким HP игрока
    /// (плюс короткие всплески при смене фазы), падает медленно — музыка «дышит», а не дёргается.
    /// Бой определяет по IBossBar (BossBrain, AngelBoss): FightStarted &amp;&amp; !IsDead. Смерть босса — стингер победы,
    /// смерть игрока / сброс арены — плавное затухание. Эмбиент Адилета (MusicPlayer) на время боя приглушается
    /// через его приватное поле volume, файлов Адилета не трогаем. Громкость — GameSettings.MusicVolume.
    /// </summary>
    [DefaultExecutionOrder(-140)]
    public class BattleMusic : MonoBehaviour
    {
        public const string ResourceFolder = "IsatayMusic";

        private static readonly string[] LayerNames =
            { "battle_pad", "battle_bass", "battle_drums", "battle_arp", "battle_drums_hi", "battle_lead" };

        // Интенсивность, с которой слой начинает звучать → выходит на полную громкость.
        private static readonly Vector2[] LayerRanges =
        {
            new(-1f, 0f),       // pad: всегда
            new(0.12f, 0.28f),  // bass
            new(0.30f, 0.45f),  // drums
            new(0.48f, 0.62f),  // arp
            new(0.62f, 0.76f),  // drums_hi
            new(0.80f, 0.92f),  // lead
        };

        private const float IntensityRise = 0.5f;     // в секунду
        private const float IntensityFall = 0.07f;
        private const float LayerFade = 1.4f;         // скорость выхода слоя (1/сек)
        private const float AmbientDuck = 0.92f;      // на сколько глушим эмбиент на пике боя
        private const float StartDelay = 0.15f;

        private static readonly FieldInfo AmbientVolumeField =
            typeof(MusicPlayer).GetField("volume", BindingFlags.Instance | BindingFlags.NonPublic);

        private AudioSource[] _layers;
        private float[] _layerGain;
        private AudioSource _oneShot;
        private AudioClip _startStinger, _victoryStinger;
        private bool _ready;

        private readonly List<MonoBehaviour> _bosses = new();
        private MonoBehaviour _tracked;
        private TestPlayer _player;
        private MusicPlayer _ambient;
        private float _ambientBase;
        private float _scanTimer;

        private bool _playing;
        private float _master;
        private float _fadeOutRate = 0.35f;
        private float _intensity;
        private float _hurt;
        private float _spike;
        private int _lastPhase;

        /// <summary>Для отладки: состояние в одну строку.</summary>
        public string DebugState =>
            $"playing={_playing} master={_master:F2} intensity={_intensity:F2} hurt={_hurt:F2} spike={_spike:F2} " +
            $"boss={(_tracked != null ? _tracked.name : "-")} layers=[{string.Join(",", System.Array.ConvertAll(_layerGain ?? new float[0], g => g.ToString("F2")))}]";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<BattleMusic>() != null)
                return;
            var go = new GameObject("BattleMusic (Isatay)");
            DontDestroyOnLoad(go);
            go.AddComponent<BattleMusic>();
        }

        private void Awake()
        {
            var clips = new AudioClip[LayerNames.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                clips[i] = Resources.Load<AudioClip>(ResourceFolder + "/" + LayerNames[i]);
                if (clips[i] == null)
                {
                    Debug.LogWarning($"[BattleMusic] нет клипа Resources/{ResourceFolder}/{LayerNames[i]} — музыка боя отключена");
                    enabled = false;
                    return;
                }
            }

            _layers = new AudioSource[clips.Length];
            _layerGain = new float[clips.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.clip = clips[i];
                src.loop = true;
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.priority = 16;
                src.volume = 0f;
                _layers[i] = src;
            }

            _oneShot = gameObject.AddComponent<AudioSource>();
            _oneShot.playOnAwake = false;
            _oneShot.spatialBlend = 0f;
            _oneShot.priority = 16;
            _startStinger = Resources.Load<AudioClip>(ResourceFolder + "/stinger_start");
            _victoryStinger = Resources.Load<AudioClip>(ResourceFolder + "/stinger_victory");
            _ready = true;
        }

        private void OnDestroy()
        {
            RestoreAmbient();
        }

        private void Update()
        {
            if (!_ready)
                return;
            float dt = Time.unscaledDeltaTime;

            _scanTimer -= dt;
            if (_scanTimer <= 0f)
            {
                _scanTimer = 1f;
                Rescan();
            }

            Evaluate(out bool fighting, out float target, out bool bossKilled, out bool playerDead);

            _hurt = Mathf.MoveTowards(_hurt, 0f, 0.2f * dt);
            _spike = Mathf.MoveTowards(_spike, 0f, 0.3f * dt);

            if (bossKilled)
            {
                _fadeOutRate = 1.2f;
                PlayStinger(_victoryStinger, 0.9f);
            }
            else if (playerDead)
            {
                _fadeOutRate = 0.8f;
            }

            if (fighting && !_playing)
                StartLayers();

            if (_playing)
            {
                _master = fighting
                    ? Mathf.MoveTowards(_master, 1f, dt / 1.2f)
                    : Mathf.MoveTowards(_master, 0f, dt * _fadeOutRate);

                float rate = target > _intensity ? IntensityRise : IntensityFall;
                _intensity = Mathf.MoveTowards(_intensity, target, rate * dt);

                float level = GameSettings.MusicVolume * _master;
                for (int i = 0; i < _layers.Length; i++)
                {
                    var range = LayerRanges[i];
                    float want = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(range.x, range.y, _intensity));
                    _layerGain[i] = Mathf.MoveTowards(_layerGain[i], want, LayerFade * dt);
                    _layers[i].volume = _layerGain[i] * level;
                }

                if (!fighting && _master <= 0.001f)
                    StopLayers();
            }

            ApplyAmbientDuck();
        }

        // --- Состояние боя --------------------------------------------------------------------------

        private void Evaluate(out bool fighting, out float target, out bool bossKilled, out bool playerDead)
        {
            fighting = false;
            bossKilled = false;
            target = 0f;
            playerDead = _player != null && _player.IsDead;

            IBossBar active = null;
            float lowestHp = float.MaxValue;
            for (int i = _bosses.Count - 1; i >= 0; i--)
            {
                var mb = _bosses[i];
                if (mb == null)
                {
                    _bosses.RemoveAt(i);
                    continue;
                }
                var bar = (IBossBar)mb;
                if (bar.IsDead)
                {
                    if (_tracked == mb)
                        bossKilled = true;
                    continue;
                }
                if (!bar.FightStarted)
                    continue;
                float hp = bar.Health != null ? bar.Health.Normalized : 1f;
                if (hp < lowestHp)
                {
                    lowestHp = hp;
                    active = bar;
                }
            }

            if (bossKilled)
            {
                _tracked = null;
                return;
            }

            if (active == null)
            {
                // босс пропал (перезагрузка сцены, сброс арены) — просто затухаем
                _tracked = null;
                return;
            }

            var activeMb = (MonoBehaviour)active;
            if (_tracked != activeMb)
            {
                _tracked = activeMb;
                _lastPhase = active.PhaseIndex;
            }
            else if (active.PhaseIndex != _lastPhase)
            {
                if (active.PhaseIndex > _lastPhase)
                    _spike = 1f;
                _lastPhase = active.PhaseIndex;
            }

            fighting = !playerDead;
            float lost = 1f - Mathf.Clamp01(lowestHp);
            float phase = active.PhaseCount > 1 ? active.PhaseIndex / (float)(active.PhaseCount - 1) : 0f;
            float playerHp = _player != null && _player.Health != null ? _player.Health.Normalized : 1f;
            target = 0.36f + lost * 0.28f + phase * 0.18f + _spike * 0.25f + _hurt * 0.20f + (playerHp < 0.35f ? 0.12f : 0f);
            target = Mathf.Clamp01(target);
        }

        private void Rescan()
        {
            foreach (var brain in FindObjectsByType<BossBrain>(FindObjectsSortMode.None))
                if (!_bosses.Contains(brain))
                    _bosses.Add(brain);
            foreach (var angel in FindObjectsByType<AngelBoss>(FindObjectsSortMode.None))
                if (!_bosses.Contains(angel))
                    _bosses.Add(angel);

            if (_player == null)
            {
                var player = FindFirstObjectByType<TestPlayer>();
                if (player != null)
                {
                    _player = player;
                    if (player.Health != null)
                        player.Health.Damaged += OnPlayerDamaged;
                }
            }

            if (_ambient == null && AmbientVolumeField != null)
            {
                _ambient = FindFirstObjectByType<MusicPlayer>();
                if (_ambient != null)
                    _ambientBase = (float)AmbientVolumeField.GetValue(_ambient);
            }
        }

        private void OnPlayerDamaged(DamageInfo info)
        {
            if (info.Amount > 0f)
                _hurt = Mathf.Min(1f, _hurt + 0.5f);
        }

        // --- Проигрывание ---------------------------------------------------------------------------

        private void StartLayers()
        {
            double start = AudioSettings.dspTime + StartDelay;
            for (int i = 0; i < _layers.Length; i++)
            {
                _layerGain[i] = 0f;
                _layers[i].volume = 0f;
                _layers[i].timeSamples = 0;
                _layers[i].PlayScheduled(start);
            }
            _master = 0f;
            _intensity = 0.3f;
            _fadeOutRate = 0.35f;
            _playing = true;
            PlayStinger(_startStinger, 0.8f);
        }

        private void StopLayers()
        {
            foreach (var src in _layers)
                src.Stop();
            for (int i = 0; i < _layerGain.Length; i++)
                _layerGain[i] = 0f;
            _playing = false;
            _intensity = 0f;
        }

        private void PlayStinger(AudioClip clip, float volume)
        {
            if (clip != null)
                _oneShot.PlayOneShot(clip, volume * GameSettings.MusicVolume);
        }

        // --- Эмбиент Адилета ------------------------------------------------------------------------

        private void ApplyAmbientDuck()
        {
            if (_ambient == null || AmbientVolumeField == null)
                return;
            AmbientVolumeField.SetValue(_ambient, _ambientBase * (1f - AmbientDuck * _master));
        }

        private void RestoreAmbient()
        {
            if (_ambient != null && AmbientVolumeField != null)
                AmbientVolumeField.SetValue(_ambient, _ambientBase);
        }
    }
}
