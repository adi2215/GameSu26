using UnityEngine;

namespace Adilet
{
    /// <summary>Что усиливает карточка.</summary>
    public enum UpgradeStat
    {
        MaxHealth,      // +amount к максимуму ОЗ и полное лечение
        MoveSpeed,      // скорость бега ×(1 + amount)
        MeleeDamage,    // урон удара ×(1 + amount)
        AttackSpeed,    // замах и восстановление быстрее в (1 + amount) раз
        ShotDamage,     // урон выстрела ×(1 + amount)
        FireRate,       // перезарядка выстрела ×(1 − amount)
        MultiShot,      // +amount снарядов веером
        DashDistance,   // дальность рывка ×(1 + amount)
        DashCooldown,   // перезарядка рывка ×(1 − amount)
        Lifesteal,      // +amount ОЗ за каждый удар клинком
    }

    public enum UpgradeRarity
    {
        Common,
        Rare,
        Epic,
    }

    /// <summary>
    /// Карточка прокачки героя (данные). Создать: Create → Adilet → Player Upgrade.
    /// Карточки предлагаются по три (выбрать одну) — например, в лифте между этажами.
    /// </summary>
    [CreateAssetMenu(menuName = "Adilet/Player Upgrade", fileName = "Upgrade")]
    public class PlayerUpgrade : ScriptableObject
    {
        [Header("Текст")]
        public string title = "Дар";
        [TextArea(2, 4)] public string description = "";
        [Tooltip("Крупная надпись на карточке, например «+30%» или «×3».")]
        public string valueLabel = "+";

        [Header("Эффект")]
        public UpgradeStat stat;
        public float amount = 0.2f;

        [Header("Выпадение")]
        public UpgradeRarity rarity;
        [Tooltip("Взять можно только один раз за забег.")]
        public bool unique;
        [Tooltip("Множитель шанса выпадения (вдобавок к редкости).")]
        public float weight = 1f;

        public Color RarityColor => ColorOf(rarity);

        public string RarityName => rarity switch
        {
            UpgradeRarity.Rare => "РЕДКАЯ",
            UpgradeRarity.Epic => "ЭПИЧЕСКАЯ",
            _ => "ОБЫЧНАЯ",
        };

        public static Color ColorOf(UpgradeRarity rarity) => rarity switch
        {
            UpgradeRarity.Rare => new Color(0.45f, 0.85f, 1f),
            UpgradeRarity.Epic => new Color(1f, 0.32f, 0.38f),
            _ => new Color(0.86f, 0.88f, 0.94f),
        };

        public static float ChanceOf(UpgradeRarity rarity) => rarity switch
        {
            UpgradeRarity.Rare => 0.6f,
            UpgradeRarity.Epic => 0.3f,
            _ => 1f,
        };
    }
}
