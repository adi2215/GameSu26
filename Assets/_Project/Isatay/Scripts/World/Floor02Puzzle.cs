using System;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Головоломка этажа 2 (шахматы «мат в 1 ход» — ChessPuzzle).
    /// Когда она будет готова, её скрипт просто вызывает Solve() — врата Стража (BossGate) откроются.
    /// </summary>
    public class Floor02Puzzle : MonoBehaviour
    {
        public event Action Solved;

        public bool IsSolved { get; private set; }

        public void Solve()
        {
            if (IsSolved)
                return;
            IsSolved = true;
            Solved?.Invoke();
        }
    }
}
