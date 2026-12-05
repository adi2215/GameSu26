using System.Collections;
using System.Collections.Generic;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Головоломка этажа 3 — «Путь света». На святилище доска 5×5: с запада бьёт луч из кристалла-источника,
    /// на клетках стоят поворотные зеркала (LightMirror, E — поворот «/» ↔ «\») и колонны, которые луч не проходит.
    /// Луч всегда виден и пересчитывается после каждого поворота. Довести луч до кристалла-приёмника на севере —
    /// решение: приёмник вспыхивает, свет бьёт вверх, и из света складывается мост к северной части кольца (к вратам).
    /// Проверяется только то, куда сейчас приходит луч, а не порядок поворотов.
    /// Долго ничего не получается — подсвечивается зеркало, которое стоит повернуть.
    ///
    /// Доска в локальных координатах объекта: +X — клетки x (запад→восток), +Z — клетки y (юг→север).
    /// </summary>
    public class LightMirrorPuzzle : MonoBehaviour
    {
        public const int Size = 5;

        [SerializeField] private float cellSize = 2.6f;
        [SerializeField] private float beamHeight = 1.3f;
        [Tooltip("Клетка источника (за краем доски) и направление луча.")]
        [SerializeField] private Vector2Int sourceCell = new(-1, 2);
        [SerializeField] private Vector2Int sourceDir = new(1, 0);
        [Tooltip("Клетка приёмника (за краем доски).")]
        [SerializeField] private Vector2Int receiverCell = new(1, 5);
        [SerializeField] private Vector2Int[] blockers;
        [SerializeField] private LightMirror[] mirrors;
        [SerializeField] private LineRenderer beam;
        [SerializeField] private Renderer receiverGlow;
        [SerializeField] private Material solvedMaterial;
        [Tooltip("Мост из света — появляется, когда луч дошёл.")]
        [SerializeField] private Transform lightBridge;
        [Tooltip("Печать на краю святилища — снимается, когда луч дошёл.")]
        [SerializeField] private GameObject barrier;

        [Header("Тексты")]
        [SerializeField] private string introHint = "Поворачивай зеркала [E] — доведи луч до кристалла на севере";
        [SerializeField] private string solvedTitle = "СВЕТ НАШЁЛ ПУТЬ";
        [SerializeField] private string solvedSubtitle = "Мост к вратам";
        [SerializeField] private float hintDelay = 12f;
        [SerializeField] private string hintText = "Подсказка: поверни мерцающее зеркало";
        [SerializeField] private Color beamColor = new(1f, 0.9f, 0.6f);

        public bool Solved { get; private set; }

        private TestPlayer _player;
        private bool _introShown;
        private float _idle, _nextHintPulse;
        private bool _hinting;
        private readonly List<Vector3> _points = new();

        private void Start()
        {
            _player = FindAnyObjectByType<TestPlayer>();
            if (lightBridge != null)
                lightBridge.gameObject.SetActive(false);
            Trace();
        }

        public Vector3 CellToWorld(Vector2Int cell, float height = 0f)
        {
            float half = (Size - 1) * 0.5f;
            return transform.TransformPoint(new Vector3((cell.x - half) * cellSize, height, (cell.y - half) * cellSize));
        }

        public void MirrorTurned(LightMirror mirror)
        {
            _idle = 0f;
            _hinting = false;
            if (Trace() && !Solved)
                StartCoroutine(Solve());
        }

        private static bool Inside(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Size && c.y < Size;

        /// <summary>Провести луч по клеткам; true — дошёл до приёмника.</summary>
        private bool Trace()
        {
            _points.Clear();
            _points.Add(CellToWorld(sourceCell, beamHeight));
            Vector2Int cell = sourceCell, dir = sourceDir;
            bool reached = false;
            for (int guard = 0; guard < 64; guard++)
            {
                Vector2Int next = cell + dir;
                if (next == receiverCell)
                {
                    _points.Add(CellToWorld(next, beamHeight));
                    reached = true;
                    break;
                }
                if (!Inside(next))
                {
                    // Луч уходит за край доски — гаснет в полуклетке за ней
                    _points.Add(CellToWorld(cell, beamHeight) + transform.TransformDirection(new Vector3(dir.x, 0f, dir.y)) * cellSize * 1.1f);
                    break;
                }
                if (System.Array.IndexOf(blockers, next) >= 0)
                {
                    _points.Add(CellToWorld(cell, beamHeight) + transform.TransformDirection(new Vector3(dir.x, 0f, dir.y)) * cellSize * 0.6f);
                    break;
                }
                cell = next;
                var mirror = MirrorAt(cell);
                if (mirror != null)
                {
                    _points.Add(CellToWorld(cell, beamHeight));
                    dir = mirror.Slash ? new Vector2Int(dir.y, dir.x) : new Vector2Int(-dir.y, -dir.x);
                }
            }

            if (beam != null)
            {
                beam.positionCount = _points.Count;
                beam.SetPositions(_points.ToArray());
            }
            return reached;
        }

        private LightMirror MirrorAt(Vector2Int cell)
        {
            foreach (var m in mirrors)
                if (m != null && m.Cell == cell)
                    return m;
            return null;
        }

        private IEnumerator Solve()
        {
            Solved = true;
            Vector3 at = CellToWorld(receiverCell, beamHeight);
            if (receiverGlow != null && solvedMaterial != null)
                receiverGlow.sharedMaterial = solvedMaterial;
            // Решение — мягкий акцент, без засветки: небольшая звезда и кольцо у приёмника, лёгкий импульс экрана
            GlowFx.Star(at, 1.2f, beamColor * 1.4f, 0.5f);
            GlowFx.Ring(at, Vector3.up, 0.4f, 3f, beamColor * 1.4f, 0.6f);
            ScreenFx.Pulse(radial: 0.04f, chromatic: 0.12f, duration: 0.5f, worldCenter: at);
            TopDownCamera.Shake(0.08f);
            GameAudio.Play(Sfx.Victory, 0.8f);
            GameHud.ClearHint();
            GameHud.ShowTitle(solvedTitle, solvedSubtitle, 3f);

            // Луч света уходит вверх из приёмника — тонкие короткие блики
            for (int i = 0; i < 3; i++)
                GlowFx.Flare(at + Vector3.up * (1.5f + i * 2f), 1.6f, 0.2f, beamColor * 1.2f, 0.6f, 90f, false);

            if (barrier != null)
            {
                foreach (Transform bar in barrier.transform)
                    GlowFx.Glow(bar.position, 0.6f, beamColor * 1.2f, 0.4f);
                barrier.SetActive(false);
                GameAudio.Play(Sfx.BarrierDown, barrier.transform.position);
            }
            if (lightBridge == null)
                yield break;

            // Мост складывается из света: от святилища к кольцу
            // Фокус — середина моста (корень моста может стоять где угодно, например в начале координат)
            var focus = new GameObject("LightBridgeFocus").transform;
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (Transform t in lightBridge)
            {
                sum += t.position;
                count++;
            }
            focus.position = count > 0 ? sum / count : at;
            int shot = TopDownCamera.PlayShot(pitch: 38f, distance: 24f, focus: focus, sharpness: 1.6f);
            yield return new WaitForSeconds(0.6f);
            lightBridge.gameObject.SetActive(true);
            var parts = new List<Transform>();
            foreach (Transform t in lightBridge)
                parts.Add(t);
            var scales = new List<Vector3>();
            foreach (var t in parts)
            {
                scales.Add(t.localScale);
                t.localScale = Vector3.zero;
            }
            for (int i = 0; i < parts.Count; i++)
            {
                for (float k = 0f; k < 1f; k += Time.deltaTime / 0.12f)
                {
                    parts[i].localScale = Vector3.Lerp(Vector3.zero, scales[i], Mathf.SmoothStep(0f, 1f, k));
                    yield return null;
                }
                parts[i].localScale = scales[i];
                GlowFx.Glow(parts[i].position + Vector3.up * 0.2f, 0.8f, beamColor * 1.1f, 0.35f);
            }
            yield return new WaitForSeconds(0.8f);
            TopDownCamera.ClearShot(1.5f, shot);
            Destroy(focus.gameObject);
        }

        private void Update()
        {
            if (Solved || _player == null)
                return;

            Vector3 local = transform.InverseTransformPoint(_player.transform.position);
            float half = Size * cellSize * 0.5f + 3f;
            bool near = Mathf.Abs(local.x) < half && Mathf.Abs(local.z) < half && Mathf.Abs(local.y) < 3f;
            if (!near || !_player.InputEnabled)
            {
                _idle = 0f;
                return;
            }
            if (!_introShown)
            {
                _introShown = true;
                GameHud.ShowHint(introHint, 6f);
            }

            // Мерцание луча
            if (beam != null)
                beam.widthMultiplier = 0.22f + 0.04f * Mathf.Sin(Time.time * 9f);

            _idle += Time.deltaTime;
            if (!_hinting && _idle >= hintDelay)
            {
                _hinting = true;
                GameHud.ShowHint(hintText, 5f);
            }
            if (_hinting && Time.time >= _nextHintPulse)
            {
                _nextHintPulse = Time.time + 1.1f;
                LightMirror wrong = null;
                foreach (var m in mirrors)
                    if (m != null && m.IsWrong && (wrong == null || m.SolutionOrder < wrong.SolutionOrder))
                        wrong = m;
                if (wrong != null)
                {
                    GlowFx.Ring(wrong.transform.position + Vector3.up * 0.1f, Vector3.up, 0.5f, 1.8f, beamColor * 2.5f, 0.9f, thick: true);
                    GlowFx.Star(wrong.transform.position + Vector3.up * 3f, 0.8f, beamColor * 2.5f, 0.8f);
                }
            }
        }
    }
}
