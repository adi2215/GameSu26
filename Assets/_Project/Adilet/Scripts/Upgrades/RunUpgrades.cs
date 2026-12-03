using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Adilet
{
    /// <summary>
    /// Карточки, взятые за текущий забег. Живут между сценами (статический список),
    /// поэтому на следующем этаже TestPlayer применит их заново при старте.
    ///   RunUpgrades.Roll(пул, 3)          — выбрать 3 разные карточки для показа
    ///   RunUpgrades.Take(карточка, игрок) — запомнить и применить
    ///   RunUpgrades.Clear()               — новый забег
    /// </summary>
    public static class RunUpgrades
    {
        private static readonly List<PlayerUpgrade> _taken = new();

        public static IReadOnlyList<PlayerUpgrade> Taken => _taken;

        /// <summary>Вызывается, когда игрок взял карточку.</summary>
        public static event Action<PlayerUpgrade> UpgradeTaken;

        public static void Take(PlayerUpgrade upgrade, TestPlayer player)
        {
            if (upgrade == null)
                return;

            _taken.Add(upgrade);
            if (player != null)
                player.ApplyUpgrade(upgrade);
            UpgradeTaken?.Invoke(upgrade);
        }

        /// <summary>Применить все взятые карточки к игроку (новая сцена — новый игрок).</summary>
        public static void ApplyAll(TestPlayer player)
        {
            if (player == null)
                return;
            foreach (var upgrade in _taken)
                player.ApplyUpgrade(upgrade);
        }

        public static void Clear() => _taken.Clear();

        /// <summary>Случайные разные карточки из пула с учётом редкости; уникальные взятые не повторяются.</summary>
        public static PlayerUpgrade[] Roll(IReadOnlyList<PlayerUpgrade> pool, int count)
        {
            var candidates = new List<PlayerUpgrade>();
            if (pool != null)
            {
                foreach (var upgrade in pool)
                {
                    if (upgrade == null || candidates.Contains(upgrade))
                        continue;
                    if (upgrade.unique && _taken.Contains(upgrade))
                        continue;
                    candidates.Add(upgrade);
                }
            }

            var result = new List<PlayerUpgrade>();
            while (result.Count < count && candidates.Count > 0)
            {
                float total = 0f;
                foreach (var c in candidates)
                    total += Weight(c);

                float roll = Random.value * total;
                int index = candidates.Count - 1;
                for (int i = 0; i < candidates.Count; i++)
                {
                    roll -= Weight(candidates[i]);
                    if (roll <= 0f)
                    {
                        index = i;
                        break;
                    }
                }

                result.Add(candidates[index]);
                candidates.RemoveAt(index);
            }

            return result.ToArray();
        }

        private static float Weight(PlayerUpgrade upgrade) =>
            Mathf.Max(0.01f, upgrade.weight) * PlayerUpgrade.ChanceOf(upgrade.rarity);

        // Сброс при входе в Play Mode (если отключена перезагрузка домена)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _taken.Clear();
            UpgradeTaken = null;
        }
    }
}
