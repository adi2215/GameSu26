using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Поворотное зеркало головоломки света (LightMirrorPuzzle): подойди и нажми E — зеркало поворачивается на 90°
    /// («/» ↔ «\»). Клетку и проверку луча ведёт головоломка.
    /// </summary>
    public class LightMirror : ProximityInteractable
    {
        [Tooltip("Клетка на доске головоломки: x — запад→восток, y — юг→север.")]
        [SerializeField] private Vector2Int cell;
        [Tooltip("Наклон «/» (иначе «\\»).")]
        [SerializeField] private bool slash;
        [Tooltip("Поворотная часть (стекло зеркала).")]
        [SerializeField] private Transform pivot;
        [Header("Решение (для подсказки)")]
        [SerializeField] private bool onSolutionPath;
        [SerializeField] private bool solutionSlash;
        [SerializeField] private int solutionOrder;

        private LightMirrorPuzzle _puzzle;
        private float _yaw, _targetYaw;

        public Vector2Int Cell => cell;
        public bool Slash => slash;
        public bool IsWrong => onSolutionPath && slash != solutionSlash;
        public int SolutionOrder => solutionOrder;

        protected override bool CanInteract => _puzzle != null && !_puzzle.Solved;

        public void Setup(LightMirrorPuzzle puzzle, Vector2Int c, bool isSlash, Transform glass, bool onPath, bool solution, int order)
        {
            _puzzle = puzzle;
            cell = c;
            slash = isSlash;
            pivot = glass;
            onSolutionPath = onPath;
            solutionSlash = solution;
            solutionOrder = order;
        }

        protected override void Awake()
        {
            base.Awake();
            promptText = "Повернуть зеркало";
            _puzzle = GetComponentInParent<LightMirrorPuzzle>();
            _yaw = _targetYaw = YawFor(slash);
            ApplyYaw();
        }

        /// <summary>Поворот стекла: длинная ось «/» — на северо-восток, «\» — на юго-восток (в осях доски).</summary>
        public static float YawFor(bool isSlash) => isSlash ? -45f : 45f;

        protected override void Interact()
        {
            slash = !slash;
            _targetYaw += 90f;
            ImpactVfx.Dust(transform.position, 0.8f, 5);
            TopDownCamera.Shake(0.08f);
            _puzzle.MirrorTurned(this);
        }

        protected override void Update()
        {
            base.Update();
            if (Mathf.Abs(_yaw - _targetYaw) > 0.01f)
            {
                _yaw = Mathf.MoveTowards(_yaw, _targetYaw, 360f * Time.deltaTime);
                ApplyYaw();
            }
        }

        private void ApplyYaw()
        {
            if (pivot != null)
                pivot.localRotation = Quaternion.Euler(0f, _yaw, 0f);
        }
    }
}
