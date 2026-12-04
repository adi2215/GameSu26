using UnityEngine;

namespace Isatay
{
    /// <summary>Фигура на доске головоломки (ChessPuzzle). Клетку и движение ведёт доска.</summary>
    public class ChessPiece : MonoBehaviour
    {
        public enum Kind { King, Rook, Pawn }

        [SerializeField] private Kind kind;
        [SerializeField] private bool white;
        [Tooltip("Стартовая клетка: x — вертикаль (0 = a), y — горизонталь (0 = 1-я, сторона белых).")]
        [SerializeField] private Vector2Int startCell;

        public Kind Type => kind;
        public bool IsWhite => white;
        public Vector2Int StartCell => startCell;
        public Vector2Int Cell { get; set; }
        public bool IsMoving => _t < 1f;

        private Vector3 _from, _to;
        private float _t = 1f, _duration = 0.3f;

        public void Setup(Kind k, bool isWhite, Vector2Int cell)
        {
            kind = k;
            white = isWhite;
            startCell = cell;
        }

        public void SlideTo(Vector3 worldPosition, float duration)
        {
            _from = transform.position;
            _to = worldPosition;
            _duration = Mathf.Max(0.01f, duration);
            _t = 0f;
        }

        public void Snap(Vector3 worldPosition)
        {
            _t = 1f;
            transform.position = worldPosition;
        }

        private void Update()
        {
            if (_t >= 1f)
                return;
            _t = Mathf.Min(1f, _t + Time.deltaTime / _duration);
            float e = 1f - (1f - _t) * (1f - _t); // ease-out: тяжёлый камень трогается и тормозит
            transform.position = Vector3.LerpUnclamped(_from, _to, e);
        }
    }
}
