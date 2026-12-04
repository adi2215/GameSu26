using System;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Копилка душ за забег: призраки на этаже (SoulPickup) вселяются в героиню и добавляют души,
    /// а за NextCost душ можно взять дар — выбор из трёх карточек улучшений (SoulGifts, клавиша Tab).
    /// Живёт между сценами, как RunUpgrades; Clear() — новый забег.
    /// </summary>
    public static class SoulBank
    {
        /// <summary>Сколько душ сейчас.</summary>
        public static int Souls { get; private set; }

        /// <summary>Сколько душ собрано за забег всего (с потраченными) — для итогов в конце игры.</summary>
        public static int TotalCollected { get; private set; }

        /// <summary>Сколько даров уже взято за души.</summary>
        public static int GiftsBought { get; private set; }

        /// <summary>Цена первого дара и прибавка к цене за каждый следующий (задаёт SoulGifts).</summary>
        public static int BaseCost = 4;
        public static int CostStep = 0;

        public static int NextCost => Mathf.Max(1, BaseCost + GiftsBought * CostStep);
        public static bool CanBuy => Souls >= NextCost;

        /// <summary>Когда в последний раз прибавилась душа (для вспышки в HUD).</summary>
        public static float LastGainTime { get; private set; } = -10f;

        public static event Action<int> Changed;

        public static void Add(int amount = 1)
        {
            if (amount <= 0)
                return;
            Souls += amount;
            TotalCollected += amount;
            LastGainTime = Time.unscaledTime;
            Changed?.Invoke(Souls);
        }

        /// <summary>Заплатить за дар. false — не хватает душ.</summary>
        public static bool TrySpend()
        {
            if (!CanBuy)
                return false;
            Souls -= NextCost;
            GiftsBought++;
            Changed?.Invoke(Souls);
            return true;
        }

        public static void Clear()
        {
            Souls = 0;
            TotalCollected = 0;
            GiftsBought = 0;
            Changed?.Invoke(Souls);
        }
    }
}
