using System.Collections.Generic;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Метка «едет на следующий этаж»: при бесшовном переходе на лифте (Floor02Lift) эти объекты — героиня, камера,
    /// HUD, музыка, свет и пост-обработка — переносятся в сцену следующего этажа, а старая сцена выгружается.
    /// Вешать только на корневые объекты сцены.
    /// </summary>
    public class CarryToNextFloor : MonoBehaviour
    {
        private static readonly List<CarryToNextFloor> Active = new();

        public static IReadOnlyList<CarryToNextFloor> All => Active;

        private void OnEnable() => Active.Add(this);
        private void OnDisable() => Active.Remove(this);
    }
}
