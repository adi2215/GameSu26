using System.Collections.Generic;
using Adilet;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Isatay
{
    /// <summary>
    /// Головоломка этажа 2: шахматная доска 5×5, «мат в 1 ход».
    /// Героиня толкает белые фигуры (упереться и держать направление) — фигура сдвигается на клетку.
    /// Чёрные фигуры не двигаются. Проверяется только позиция на доске, а не то, как к ней пришли:
    /// после любого толчка, если чёрному королю мат (а белый король не под шахом), — головоломка решена.
    /// При мате король раскалывается (ChessKingDeath), из него выпадает ключ (ChessKey) — подобрать ключ = решить головоломку.
    /// Запуталась — камень сброса (ChessReset) возвращает доску в начальную расстановку.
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
        [SerializeField] private string solvedTitle = "МАТ";
        [SerializeField] private string solvedSubtitle = "Чёрный король пал";

        [Header("Подсказка")]
        [Tooltip("Сколько секунд героиня у доски ничего не сдвинула — тогда подсвечивается ладья и путь к мату.")]
        [SerializeField] private float hintDelay = 6f;
        [SerializeField] private string hintText = "Подсказка: толкай ладью к светящейся клетке";
        [SerializeField] private string resetHintText = "Подсказка: верни фигуры камнем сброса — и попробуй ладьёй";
        [SerializeField] private Color hintColor = new(1f, 0.85f, 0.45f);

        [Header("Автопомощь")]
        [Tooltip("Сколько секунд героиня у доски ничего не двигает, прежде чем ладья сама дойдёт до мата и король расколется. 0 — выключено.")]
        [SerializeField] private float autoSolveDelay = 25f;
        [SerializeField] private string autoSolveText = "Башня сама подсказала ход";

        private TestPlayer _player;
        private Camera _camera;
        private InputAction _move;
        private ChessPiece _pushPiece;
        private Vector2Int _pushDir;
        private float _pushTimer;
        private bool _introShown, _blackShown;
        private CharacterController _controller;
        private float _idleTime, _nextPulse;
        private bool _hintActive;
        private ChessPiece _hintPiece;
        private Vector2Int _hintTarget;
        private readonly List<GameObject> _hintMarks = new();
        private Transform _hintDiamond;
        private float _thinkTime;
        private bool _autoSolving;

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
            StopHint();
            _thinkTime = 0f;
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
        }

        private void Update()
        {
            if (_player == null || IsMated)
                return;

            ShowIntroWhenNear();
            UpdateHint();
            UpdateAutoSolve();
            if (_autoSolving)
                return;   // ладья идёт сама — толкать фигуры нельзя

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
            StopHint();
            _thinkTime = 0f;
            piece.SlideTo(CellToWorld(target), slideDuration);
            ImpactVfx.Dust(piece.transform.position, 1.1f, 8);
            TopDownCamera.Shake(0.12f);
            Evaluate(piece);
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

        // ------------------------------------------------------------------ подсказка

        private bool PlayerAtBoard()
        {
            Vector3 local = transform.InverseTransformPoint(_player.transform.position);
            float half = Size * cellSize * 0.5f + 3f;
            return Mathf.Abs(local.x) < half && Mathf.Abs(local.z) < half && Mathf.Abs(local.y) < 3f;
        }

        /// <summary>Героиня у доски и долго ничего не двигает — подсветить ладью и клетку, где будет мат.</summary>
        private void UpdateHint()
        {
            if (!PlayerAtBoard() || !_player.InputEnabled)
            {
                _idleTime = 0f;
                return;
            }

            if (!_hintActive)
            {
                _idleTime += Time.deltaTime;
                if (_idleTime >= hintDelay)
                    StartHint();
                return;
            }

            if (_hintPiece == null || _hintPiece.IsMoving)
                return;

            // Ромб над ладьёй покачивается и крутится, отметки пути и клетки мата пульсируют
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
            if (_hintDiamond != null)
            {
                _hintDiamond.position = _hintPiece.transform.position + Vector3.up * (3.4f + Mathf.Sin(Time.time * 3f) * 0.2f);
                _hintDiamond.rotation = Quaternion.Euler(45f, Time.time * 120f, 45f);
            }
            for (int i = 0; i < _hintMarks.Count; i++)
                if (_hintMarks[i] != null)
                {
                    bool last = i == _hintMarks.Count - 1;
                    float size = last ? cellSize * 0.8f : 0.45f;
                    _hintMarks[i].transform.localScale = new Vector3(size * pulse, 0.04f, size * pulse);
                }

            if (Time.time < _nextPulse)
                return;
            _nextPulse = Time.time + 1.1f;
            Vector3 at = _hintPiece.transform.position;
            GlowFx.Ring(at + Vector3.up * 0.1f, Vector3.up, 0.6f, 1.9f, hintColor * 2.5f, 0.9f, thick: true);
            GlowFx.Star(at + Vector3.up * 3.4f, 1.1f, hintColor * 2.5f, 0.8f);
        }

        /// <summary>Отметки подсказки: ромб над ладьёй, точки по пути и плита на клетке мата (материал подсветки доски).</summary>
        private void CreateHintMarks()
        {
            ClearHintMarks();
            GameObject Mark(PrimitiveType type, Vector3 position, Vector3 scale)
            {
                var go = GameObject.CreatePrimitive(type);
                Destroy(go.GetComponent<Collider>());
                go.name = "ChessHint";
                go.transform.SetParent(transform, true);
                go.transform.position = position;
                go.transform.localScale = scale;
                if (solvedMaterial != null)
                    go.GetComponent<Renderer>().sharedMaterial = solvedMaterial;
                go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return go;
            }
            _hintDiamond = Mark(PrimitiveType.Cube, _hintPiece.transform.position + Vector3.up * 3.4f, Vector3.one * 0.55f).transform;

            Vector2Int step = _hintTarget - _hintPiece.Cell;
            step = new Vector2Int(System.Math.Sign(step.x), System.Math.Sign(step.y));
            var cell = _hintPiece.Cell;
            int guard = 0;
            while (cell != _hintTarget && guard++ < Size * 2)
            {
                cell += step.x != 0 && cell.x != _hintTarget.x ? new Vector2Int(step.x, 0) : new Vector2Int(0, step.y);
                _hintMarks.Add(Mark(PrimitiveType.Cylinder, CellToWorld(cell) + Vector3.up * 0.06f, new Vector3(0.45f, 0.04f, 0.45f)));
            }
        }

        private void ClearHintMarks()
        {
            foreach (var go in _hintMarks)
                if (go != null)
                    Destroy(go);
            _hintMarks.Clear();
            if (_hintDiamond != null)
                Destroy(_hintDiamond.gameObject);
            _hintDiamond = null;
        }

        private void StartHint()
        {
            _hintActive = true;
            _nextPulse = 0f;
            _hintPiece = FindMatingRook(out _hintTarget);
            GameHud.ShowHint(_hintPiece != null ? hintText : resetHintText, 6f);
            if (_hintPiece == null)
                _hintActive = false; // мата ладьёй нет — только совет сбросить доску, повторим через hintDelay
            else
                CreateHintMarks();
            _idleTime = 0f;
        }

        /// <summary>Героиня долго думает у доски — ладья сама доходит до мата, и король раскалывается.</summary>
        private void UpdateAutoSolve()
        {
            if (autoSolveDelay <= 0f || _autoSolving)
                return;
            if (!PlayerAtBoard() || !_player.InputEnabled)
            {
                _thinkTime = 0f;
                return;
            }
            _thinkTime += Time.deltaTime;
            if (_thinkTime >= autoSolveDelay)
                StartCoroutine(AutoSolve());
        }

        private System.Collections.IEnumerator AutoSolve()
        {
            _autoSolving = true;
            StopHint();

            var rook = FindMatingRook(out var target);
            if (rook == null)
            {
                // Фигуры сдвинуты в тупик: возвращаем доску на место и берём ход оттуда
                ResetBoard(true);
                yield return new WaitForSeconds(1f);
                rook = FindMatingRook(out target);
            }
            if (rook == null)
            {
                _autoSolving = false;
                _thinkTime = 0f;
                yield break;
            }

            GameHud.ShowHint(autoSolveText, 3f);
            yield return new WaitForSeconds(0.6f);
            foreach (var cell in RookPath(rook.Cell, target))
            {
                rook.Cell = cell;
                rook.SlideTo(CellToWorld(cell), slideDuration);
                ImpactVfx.Dust(rook.transform.position, 1.1f, 8);
                TopDownCamera.Shake(0.12f);
                while (rook.IsMoving)
                    yield return null;
            }

            _autoSolving = false;
            _thinkTime = 0f;
            Evaluate(rook);   // мат, король раскалывается (Mate → KillKing)
        }

        /// <summary>Путь ладьи по свободным клеткам (поиск в ширину), без стартовой клетки.</summary>
        private List<Vector2Int> RookPath(Vector2Int from, Vector2Int to)
        {
            var prev = new Dictionary<Vector2Int, Vector2Int> { [from] = from };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                if (c == to)
                    break;
                foreach (var d in RookDirs)
                {
                    var n = c + d;
                    if (!Inside(n) || prev.ContainsKey(n) || PieceAt(n) != null)
                        continue;
                    prev[n] = c;
                    queue.Enqueue(n);
                }
            }

            var path = new List<Vector2Int>();
            if (!prev.ContainsKey(to))
                return path;
            for (var c = to; c != from; c = prev[c])
                path.Add(c);
            path.Reverse();
            return path;
        }

        private void StopHint()
        {
            ClearHintMarks();
            _hintActive = false;
            _hintPiece = null;
            _idleTime = 0f;
        }

        /// <summary>Белая ладья и ближайшая клетка, куда её можно дотолкать (путь свободен) и где будет мат.</summary>
        private ChessPiece FindMatingRook(out Vector2Int target)
        {
            target = default;
            ChessPiece rook = null;
            foreach (var p in pieces)
                if (p.IsWhite && p.Type == ChessPiece.Kind.Rook)
                    rook = p;
            if (rook == null)
                return null;

            // Клетки, куда ладью можно дотолкать по одной (поиск в ширину по свободным клеткам)
            var dist = new Dictionary<Vector2Int, int> { [rook.Cell] = 0 };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(rook.Cell);
            int best = int.MaxValue;
            bool found = false;
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                if (dist[c] > 0 && dist[c] < best)
                {
                    var b = BoardNow();
                    b[rook.Cell.x, rook.Cell.y] = default;
                    b[c.x, c.y] = new Sq { Has = true, White = true, Kind = ChessPiece.Kind.Rook };
                    if (!InCheck(b, true) && IsCheckmate(b, false))
                    {
                        best = dist[c];
                        target = c;
                        found = true;
                    }
                }
                foreach (var d in RookDirs)
                {
                    var n = c + d;
                    if (!Inside(n) || dist.ContainsKey(n) || PieceAt(n) != null)
                        continue;
                    dist[n] = dist[c] + 1;
                    queue.Enqueue(n);
                }
            }
            return found ? rook : null;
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

        /// <summary>Мат по текущей позиции — неважно, сколько фигур и как двигали до этого.</summary>
        private void Evaluate(ChessPiece moved)
        {
            var now = BoardNow();
            if (InCheck(now, true))
                return;   // белый король под шахом — так не бывает после хода белых
            if (IsCheckmate(now, false))
                Mate(moved);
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
            GameAudio.Play(Sfx.Victory, 0.8f);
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
