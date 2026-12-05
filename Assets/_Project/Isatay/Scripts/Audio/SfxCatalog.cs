using System;
using System.Collections.Generic;
using System.Text;

namespace Isatay
{
    /// <summary>Все звуковые события игры. Имя файла клипа — snake_case имени: SwordSwing → sword_swing.mp3.</summary>
    public enum Sfx
    {
        // Героиня
        SwordSwing, SwordHit, Shot, ShotImpact, Dash, Footstep, PlayerHurt, PlayerDeath, SuperCharge, SuperBeam,
        // Души, апгрейды, интерфейс
        SoulPickup, UpgradeChosen, UiClick, MenuOpen, Hint, DiceRoll,
        // Мир
        Lift, BarrierUp, BarrierDown,
        // Фон
        AmbienceDungeon, AmbienceMine, AmbienceSky,
        // Слизень
        SlimeHop, SlimeDeath, SlimeSpit,
        // Паук
        SpiderHiss, SpiderSkitter, EggHatch,
        // Призраки и души
        GhostWhisper,
        // Боссы — общее
        BossIntro, BossRage, BossDefeated, Victory,
        // Ангел (Серафим)
        SwordFall, CrossImpact, BallBounce, BallPop,
        // Земляная магия Серафима
        StoneErupt, StoneCrumble, Quake, RamImpact, ShieldBlock,
    }

    /// <summary>Настройки одного звука: громкость, высота, разброс, защита от спама, 3D.</summary>
    public readonly struct Cue
    {
        public readonly float Volume, Pitch, PitchJitter, Cooldown, Spatial;
        public readonly int Priority;
        /// <summary>Обрезать звук после стольких секунд (с коротким затуханием); 0 — играть целиком.</summary>
        public readonly float MaxLength;

        public Cue(float volume, float pitchJitter = 0.05f, float cooldown = 0.04f, float spatial = 0.6f,
            float pitch = 1f, int priority = 128, float maxLength = 0f)
        {
            MaxLength = maxLength;
            Volume = volume;
            Pitch = pitch;
            PitchJitter = pitchJitter;
            Cooldown = cooldown;
            Spatial = spatial;
            Priority = priority;
        }
    }

    public static class SfxCatalog
    {
        // Spatial: 0 — «в ухо», 1 — полностью в точке. Камера сверху и далеко, поэтому мягкое 3D (0.5–0.7):
        // звук сдвигается по панораме, но почти не теряет громкость.
        private static readonly Dictionary<Sfx, Cue> Cues = new()
        {
            [Sfx.SwordSwing]    = new Cue(0.55f, 0.08f, 0.05f, 0.3f),
            [Sfx.SwordHit]      = new Cue(0.75f, 0.08f, 0.04f, 0.5f),
            [Sfx.Shot]          = new Cue(0.45f, 0.07f, 0.05f, 0.3f),
            [Sfx.ShotImpact]    = new Cue(0.35f, 0.10f, 0.03f, 0.6f),
            [Sfx.Dash]          = new Cue(0.5f, 0.06f, 0.1f, 0.3f),
            [Sfx.Footstep]      = new Cue(0.4f, 0.08f, 0.12f, 0.2f),
            [Sfx.PlayerHurt]    = new Cue(0.8f, 0.06f, 0.15f, 0f, priority: 32),
            [Sfx.PlayerDeath]   = new Cue(0.85f, 0f, 1f, 0f, priority: 16),
            [Sfx.SuperCharge]   = new Cue(0.6f, 0f, 0.5f, 0f, priority: 40),
            [Sfx.SuperBeam]     = new Cue(0.8f, 0f, 0.5f, 0f, priority: 32),

            [Sfx.SoulPickup]    = new Cue(0.5f, 0.06f, 0.06f, 0f),
            [Sfx.UpgradeChosen] = new Cue(0.7f, 0f, 0.3f, 0f, priority: 40),
            [Sfx.UiClick]       = new Cue(0.45f, 0.03f, 0.05f, 0f, priority: 24),
            [Sfx.MenuOpen]      = new Cue(0.5f, 0f, 0.2f, 0f, priority: 24),
            [Sfx.Hint]          = new Cue(0.35f, 0f, 1.5f, 0f),
            [Sfx.DiceRoll]      = new Cue(0.8f, 0.04f, 0.3f, 0f, priority: 40, maxLength: 2f),

            [Sfx.Lift]          = new Cue(0.9f, 0.03f, 1f, 0.4f),
            [Sfx.BarrierUp]     = new Cue(0.6f, 0.04f, 0.3f, 0.5f),
            [Sfx.BarrierDown]   = new Cue(0.65f, 0.04f, 0.3f, 0.5f),

            // Фон: громкость лупа (поверх играет синт-музыка MusicPlayer)
            [Sfx.AmbienceDungeon] = new Cue(0.35f, 0f, 0f, 0f, priority: 8),
            [Sfx.AmbienceMine]    = new Cue(0.35f, 0f, 0f, 0f, priority: 8),
            [Sfx.AmbienceSky]     = new Cue(0.3f, 0f, 0f, 0f, priority: 8),

            [Sfx.SlimeHop]      = new Cue(0.75f, 0.08f, 0.12f, 0.6f),
            [Sfx.SlimeDeath]    = new Cue(0.9f, 0.03f, 0.5f, 0.4f, priority: 32),
            [Sfx.SlimeSpit]     = new Cue(0.7f, 0.1f, 0.08f, 0.6f),

            [Sfx.SpiderHiss]    = new Cue(0.7f, 0.08f, 0.4f, 0.6f),
            [Sfx.SpiderSkitter] = new Cue(0.4f, 0.1f, 1.6f, 0.7f),
            [Sfx.EggHatch]      = new Cue(0.6f, 0.12f, 0.08f, 0.7f),

            [Sfx.GhostWhisper]  = new Cue(0.35f, 0.12f, 2.5f, 0.8f),

            [Sfx.BossIntro]     = new Cue(0.75f, 0f, 2f, 0f, priority: 16),
            [Sfx.BossRage]      = new Cue(0.8f, 0f, 2f, 0f, priority: 16),
            [Sfx.BossDefeated]  = new Cue(0.9f, 0f, 2f, 0f, priority: 16),
            [Sfx.Victory]       = new Cue(0.7f, 0f, 3f, 0f, priority: 16),

            [Sfx.SwordFall]     = new Cue(0.4f, 0.1f, 0.09f, 0.6f),
            [Sfx.CrossImpact]   = new Cue(0.7f, 0.08f, 0.08f, 0.6f),
            [Sfx.BallBounce]    = new Cue(0.5f, 0.1f, 0.05f, 0.7f),
            [Sfx.BallPop]       = new Cue(0.55f, 0.08f, 0.06f, 0.6f),

            [Sfx.StoneErupt]    = new Cue(0.6f, 0.1f, 0.07f, 0.6f),
            [Sfx.StoneCrumble]  = new Cue(0.55f, 0.1f, 0.07f, 0.6f),
            [Sfx.Quake]         = new Cue(0.85f, 0.04f, 0.4f, 0.3f, priority: 32),
            [Sfx.RamImpact]     = new Cue(0.8f, 0.06f, 0.12f, 0.5f),
            [Sfx.ShieldBlock]   = new Cue(0.6f, 0.08f, 0.08f, 0.5f),
        };

        private static readonly Cue Default = new(0.7f);
        private static Dictionary<string, Sfx> _byName;

        public static Cue Get(Sfx id) => Cues.TryGetValue(id, out var cue) ? cue : Default;

        /// <summary>Имя клипа (snake_case или PascalCase, без суффикса варианта) → звук.</summary>
        public static bool TryParse(string clipName, out Sfx id)
        {
            if (_byName == null)
            {
                _byName = new Dictionary<string, Sfx>(StringComparer.OrdinalIgnoreCase);
                foreach (Sfx value in Enum.GetValues(typeof(Sfx)))
                {
                    _byName[value.ToString()] = value;
                    _byName[FileName(value)] = value;
                }
            }
            return _byName.TryGetValue(clipName.Trim(), out id);
        }

        /// <summary>SwordSwing → sword_swing.</summary>
        public static string FileName(Sfx id)
        {
            string name = id.ToString();
            var sb = new StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (char.IsUpper(c) && i > 0)
                    sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>Фон для сцены (по имени). Этаж 1 и 3 — открытое небо, этаж 2 — недра Башни.</summary>
        public static Sfx? AmbienceFor(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
                return null;
            if (sceneName.Contains("Floor01") || sceneName.Contains("Floor03") || sceneName.Contains("BossTest") ||
                sceneName.Contains("ProtoBoss"))
                return Sfx.AmbienceSky;
            if (sceneName.Contains("Floor02"))
                return Sfx.AmbienceMine;
            if (sceneName.Contains("Dungeon") || sceneName.Contains("Playground"))
                return Sfx.AmbienceDungeon;
            return null;
        }
    }
}
