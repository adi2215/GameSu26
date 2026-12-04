using System.Collections.Generic;
using Adilet;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Isatay
{
    /// <summary>
    /// Головоломка этажа 2: шахматная доска 5×5, «мат в 1 ход».
    /// Героиня толкает белые фигуры (упереться и держать направление) — фигура сдвигается на клетку.
    /// Чёрные фигуры не двигаются. Мат — когда от стартовой позиции сделан ровно ОДИН правильный ход белых
    /// (ладья по линии, король на 1 клетку, пешка на 1 вперёд) и чёрному королю мат.
    /// При мате король раскалывается (ChessKingDeath), из него выпадает ключ (ChessKey) — подобрать ключ = решить головоломку.
    /// Если фигуры сдвинуты «не так» — камень сброса (ChessReset) возвращает доску.
    ///
    /// Доска в локальных координатах этого объекта: +X — вертикали a→e, +Z — горизонтали 1→5 (от белых к чёрным).
    /// </summary>
    public class ChessPuzzle : MonoBehaviour
    {
        public const int Size = 5;

        [SerializeField] private ChessPiece[] pieces;
        [SerializeField] private float cellSize = 3f;
        [Tooltip("Подсветка доски — включается, когда головоломка решена.")]
        [SerializeField] private Renderer[] solvedGlow;
        [SerializeField] private Material solvedMaterial;

        [Header("Толкание")]
        [SerializeField] private float contactDistance = 1.9f;
        [Tooltip("Насколько можно стоять вбок от оси толкания — дальше героиню мягко подтягивает к оси.")]
        [SerializeField] private float lateralTolerance = 1.4f;
        [SerializeField] private float alignSpeed = 5f;
        [SerializeField] private float pushHoldTime = 0.2f;
        [SerializeField] private float slideDuration = 0.35f;

        [Header("Тексты")]
        [SerializeField] private string introHint = "Мат в один ход. Толкай белые фигуры";
        [SerializeField] private string blackHint = "Чёрные фигуры не сдвинуть";
        [SerializeField] private string tooManyHint = "Это уже не один ход — сбрось доску у камня";
        [SerializeField] private string solvedTitle = "МАТ";
        [SerializeField] private string solvedSubtitle = "Чёрный король пал";

        private TestPlayer _player;
        private Camera _camera;
        private InputAction _move;
        private ChessPiece _pushPiece;
        private Vector2Int _pushDir;
        private float _pushTimer;
        private bool _introShown, _blackShown, _tooManyShown;
        private CharacterController _controller;

        /// <summary>Мат поставлен — фигуры больше не двигаются (решена головоломка, когда подобран ключ).</summary>
        public bool IsMated { get; private set; }

        private void Awake()
        {
            _move = TestInput.CreateMove();
        }

        private void OnEnable() => _move?.Enable();
        private void OnDisable() => _move?.Disable();
        private void OnDestroy() => _move?.Dispose();

        private void Start()
        {
            _player = FindAnyObjectByType<TestPlayer>();
            if (_player != null)
                _controller = _player.GetComponent<CharacterController>();
            ResetBoard(false);
        }

        public Vector3 CellToWorld(Vector2Int cell)
        {
            float half = (Size - 1) * 0.5f;
            return transform.TransformPoint(new Vector3((cell.x - half) * cellSize, 0f, (cell.y - half) * cellSize));
        }

        public void ResetBoard(bool effects)
        {
            foreach (var p in pieces)
            {
                p.Cell = p.StartCell;
                if (effects)
                {
                    p.SlideTo(CellToWorld(p.Cell), 0.6f);
                    ImpactVfx.Dust(p.transform.position, 1.2f, 6);
                }
                else
                    p.Snap(CellToWorld(p.Cell));
            }
            _tooManyShown = false;
        }

        private void Update()
        {
            if (_player == null || IsMated)
                return;

            ShowIntroWhenNear();

            if (!TryGetPush(out var piece, out var dir, out float lateral))
            {
                _pushPiece = null;
                _pushTimer = 0f;
                return;
            }

            if (piece != _pushPiece || dir != _pushDir)
            {
                _pushPiece = piece;
                _pushDir = dir;
                _pushTimer = 0f;
            }

            AlignPlayer(dir, lateral);

            _pushTimer += Time.deltaTime;
            if (_pushTimer < pushHoldTime)
                return;
            _pushTimer = 0f;

            if (!piece.IsWhite)
            {
                if (!_blackShown)
                {
                    GameHud.ShowHint(blackHint, 3f);
                    _blackShown = true;
                }
                return;
            }

            Vector2Int target = piece.Cell + dir;
            if (!Inside(target) || PieceAt(target) != null)
            {
                TopDownCamera.Shake(0.05f);
                return;
            }

            piece.Cell = target;
            piece.SlideTo(CellToWorld(target), slideDuration);
            ImpactVfx.Dust(piece.transform.position, 1.1f, 8);
            TopDownCamera.Shake(0.12f);
            Evaluate();
        }

        private void ShowIntroWhenNear()
        {
            if (_introShown)
                return;
            Vector3 local = transform.InverseTransformPoint(_player.transform.position);
            float half = Size * cellSize * 0.5f + 1.5f;
            if (Mathf.Abs(local.x) < half && Mathf.Abs(local.z) < half && Mathf.Abs(local.y) < 3f)
            {
                GameHud.ShowHint(introHint, 6f);
                _introShown = true;
            }
        }

        /// <summary>
        /// Игрок упёрся в фигуру и держит направление к ней. Направление толчка берётся из ввода
        /// (ближайшая ось доски), а не из того, где стоит героиня, — поэтому можно толкать, стоя чуть сбоку.
        /// lateral — смещение героини вбок от оси толчка (в локальных метрах доски).
        /// </summary>
        private bool TryGetPush(out ChessPiece piece, out Vector2Int dir, out float lateral)
        {
            piece = null;
            dir = default;
            lateral = 0f;
            if (!_player.InputEnabled || !_player.IsFree || GameHud.DialogueActive)
                return false;

            Vector2 input = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
            if (input.sqrMagnitude < 0.25f)
                return false;

            if (_camera == null)
                _camera = Camera.main;
            Vector3 fwd = Vector3.forward, right = Vector3.right;
            if (_camera != null)
            {
                fwd = Vector3.ProjectOnPlane(_camera.transform.forward, Vector3.up).normalized;
                right = Vector3.ProjectOnPlane(_camera.transform.right, Vector3.up).normalized;
            }
            Vector3 wish = transform.InverseTransformDirection(fwd * input.y + right * input.x);
            var cardinal = Mathf.Abs(wish.x) >= Mathf.Abs(wish.z)
                ? new Vector2Int(wish.x > 0 ? 1 : -1, 0)
                : new Vector2Int(0, wish.z > 0 ? 1 : -1);
            var axis = new Vector3(cardinal.x, 0f, cardinal.y);
            var side = new Vector3(axis.z, 0f, -axis.x);

            Vector3 playerLocal = transform.InverseTransformPoint(_player.transform.position);
            float best = float.MaxValue;
            foreach (var p in pieces)
            {
                if (p.IsMoving)
                    continue;
                Vector3 d = transform.InverseTransformPoint(p.transform.position) - playerLocal;
                if (Mathf.Abs(d.y) > 1.5f)
                    continue;
                d.y = 0f;
                float along = Vector3.Dot(d, axis);
                float across = Vector3.Dot(d, side);
                if (along < 0.3f || along > contactDistance || Mathf.Abs(across) > lateralTolerance)
                    continue;
                if (along < best)
                {
                    best = along;
                    piece = p;
                    dir = cardinal;
                    lateral = across;
                }
            }
            return piece != null;
        }

        /// <summary>Мягко ставит героиню ровно за фигурой, чтобы она не соскальзывала с угла.</summary>
        private void AlignPlayer(Vector2Int dir, float lateral)
        {
            if (_controller == null || !_controller.enabled || Mathf.Abs(lateral) < 0.03f)
                return;
            var axis = new Vector3(dir.x, 0f, dir.y);
            var side = new Vector3(axis.z, 0f, -axis.x);
            float step = Mathf.Sign(lateral) * Mathf.Min(Mathf.Abs(lateral), alignSpeed * Time.deltaTime);
            _controller.Move(transform.TransformDirection(side * step));
        }

        // ------------------------------------------------------------------ шахматы

        private void Evaluate()
        {
            var moved = new List<ChessPiece>();
            foreach (var p in pieces)
                if (p.Cell != p.StartCell)
                    moved.Add(p);

            if (moved.Count > 1 || (moved.Count == 1 && !moved[0].IsWhite))
            {
                if (!_tooManyShown)
                {
                    GameHud.ShowHint(tooManyHint, 5f);
                    _tooManyShown = true;
                }
                return;
            }
            if (moved.Count == 0)
                return;

            var mover = moved[0];
            var start = BoardAtStart();
            if (!IsLegalWhiteMove(start, mover.Type, mover.StartCell, mover.Cell))
                return;

            var now = BoardNow();
            if (InCheck(now, true))
                return;
            if (IsCheckmate(now, false))
                Mate(mover);
        }

        private void Mate(ChessPiece attacker)
        {
            IsMated = true;
            if (solvedGlow != null && solvedMaterial != null)
                foreach (var r in solvedGlow)
                    if (r != null)
                        r.sharedMaterial = solvedMaterial;

            foreach (var p in pieces)
                if (p.IsWhite)
                    ImpactVfx.Hit(p.transform.position + Vector3.up * 1.5f, Vector3.up, Color.white, 20);
            GameHud.ClearHint();
            GameHud.ShowTitle(solvedTitle, solvedSubtitle, 2.5f);
            StartCoroutine(KillKing(attacker));
        }

        /// <summary>Ладья доезжает до клетки — и чёрный король раскалывается, из него выпадает ключ.</summary>
        private System.Collections.IEnumerator KillKing(ChessPiece attacker)
        {
            while (attacker.IsMoving)
                yield return null;
            yield return new WaitForSeconds(0.25f);
            foreach (var p in pieces)
                if (!p.IsWhite && p.Type == ChessPiece.Kind.King && p.TryGetComponent<ChessKingDeath>(out var death))
                    death.Shatter(attacker.transform.position);
        }

        private struct Sq
        {
            public bool Has;
            public bool White;
            public ChessPiece.Kind Kind;
        }

        private Sq[,] BoardAtStart()
        {
            var b = new Sq[Size, Size];
            foreach (var p in pieces)
                b[p.StartCell.x, p.StartCell.y] = new Sq { Has = true, White = p.IsWhite, Kind = p.Type };
            return b;
        }

        private Sq[,] BoardNow()
        {
            var b = new Sq[Size, Size];
            foreach (var p in pieces)
                b[p.Cell.x, p.Cell.y] = new Sq { Has = true, White = p.IsWhite, Kind = p.Type };
            return b;
        }

        private static bool Inside(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Size && c.y < Size;

        private ChessPiece PieceAt(Vector2Int cell)
        {
            foreach (var p in pieces)
                if (p.Cell == cell)
                    return p;
            return null;
        }

        private static bool IsLegalWhiteMove(Sq[,] b, ChessPiece.Kind kind, Vector2Int from, Vector2Int to)
        {
            if (b[to.x, to.y].Has)
                return false; // толканием не бьют
            Vector2Int d = to - from;
            switch (kind)
            {
                case ChessPiece.Kind.King:
                    return Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) == 1;
                case ChessPiece.Kind.Pawn:
                    return d.x == 0 && d.y == 1;
                case ChessPiece.Kind.Rook:
                    if (d.x != 0 && d.y != 0)
                        return false;
                    var step = new Vector2Int(System.Math.Sign(d.x), System.Math.Sign(d.y));
                    for (var c = from + step; c != to; c += step)
                        if (b[c.x, c.y].Has)
                            return false;
                    return true;
            }
            return false;
        }

        private static readonly Vector2Int[] KingSteps =
        {
            new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)
        };

        private static readonly Vector2Int[] RookDirs = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

        /// <summary>Бьёт ли сторона byWhite клетку c.</summary>
        private static bool Attacked(Sq[,] b, Vector2Int c, bool byWhite)
        {
            for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
            {
                var s = b[x, y];
                if (!s.Has || s.White != byWhite)
                    continue;
                var from = new Vector2Int(x, y);
                var d = c - from;
                switch (s.Kind)
                {
                    case ChessPiece.Kind.King:
                        if (d != Vector2Int.zero && Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) == 1)
                            return true;
                        break;
                    case ChessPiece.Kind.Pawn:
                        if (Mathf.Abs(d.x) == 1 && d.y == (byWhite ? 1 : -1))
                            return true;
                        break;
                    case ChessPiece.Kind.Rook:
                        foreach (var dir in RookDirs)
                            for (var p = from + dir; Inside(p); p += dir)
                            {
                                if (p == c)
                                    return true;
                                if (b[p.x, p.y].Has)
                                    break;
                            }
                        break;
                }
            }
            return false;
        }

        private static bool InCheck(Sq[,] b, bool white)
        {
            for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
                if (b[x, y].Has && b[x, y].White == white && b[x, y].Kind == ChessPiece.Kind.King)
                    return Attacked(b, new Vector2Int(x, y), !white);
            return false;
        }

        /// <summary>Мат стороне white: шах и ни одного хода, после которого шаха нет.</summary>
        private static bool IsCheckmate(Sq[,] b, bool white)
        {
            if (!InCheck(b, white))
                return false;

            for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
            {
                var s = b[x, y];
                if (!s.Has || s.White != white)
                    continue;
                var from = new Vector2Int(x, y);
                foreach (var to in PseudoMoves(b, from, s))
                {
                    var copy = (Sq[,])b.Clone();
                    copy[to.x, to.y] = s;
                    copy[from.x, from.y] = default;
                    if (!InCheck(copy, white))
                        return false;
                }
            }
            return true;
        }

        private static IEnumerable<Vector2Int> PseudoMoves(Sq[,] b, Vector2Int from, Sq s)
        {
            switch (s.Kind)
            {
                case ChessPiece.Kind.King:
                    foreach (var d in KingSteps)
                    {
                        var to = from + d;
                        if (Inside(to) && (!b[to.x, to.y].Has || b[to.x, to.y].White != s.White))
                            yield return to;
                    }
                    break;
                case ChessPiece.Kind.Rook:
                    foreach (var d in RookDirs)
                        for (var to = from + d; Inside(to); to += d)
                        {
                            if (b[to.x, to.y].Has)
                            {
                                if (b[to.x, to.y].White != s.White)
                                    yield return to;
                                break;
                            }
                            yield return to;
                        }
                    break;
                case ChessPiece.Kind.Pawn:
                    int fwd = s.White ? 1 : -1;
                    var one = from + new Vector2Int(0, fwd);
                    if (Inside(one) && !b[one.x, one.y].Has)
                        yield return one;
                    foreach (int dx in new[] { -1, 1 })
                    {
                        var cap = from + new Vector2Int(dx, fwd);
                        if (Inside(cap) && b[cap.x, cap.y].Has && b[cap.x, cap.y].White != s.White)
                            yield return cap;
                    }
                    break;
            }
        }
    }
}
