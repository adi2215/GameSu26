using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>Камень у края шахматной доски: E — вернуть все фигуры на стартовые клетки.</summary>
    public class ChessReset : ProximityInteractable
    {
        [SerializeField] private ChessPuzzle board;

        protected override bool CanInteract => board != null && !board.IsMated;

        protected override void Interact()
        {
            board.ResetBoard(true);
            ImpactVfx.Ring(transform.position, 2.5f);
            TopDownCamera.Shake(0.15f);
            GameHud.ShowHint("Фигуры вернулись на места", 2.5f);
        }
    }
}
