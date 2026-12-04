using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Здоровье босса поделено на части-«сохранения» (по умолчанию 3). Сбил часть — отметка сохранена:
    /// если героиня погибнет, босс восстановится только до начала текущей части, а не до полного здоровья.
    /// Работает поверх BossArena (keepBossHealthOnPlayerDeath — здоровье при гибели не сбрасывается):
    /// после сброса арены доливает здоровье до отметки. Полный сброс (R) — снова с полного.
    /// Отметки рисуются на полосе босса (GameplayHud Адилета, иначе BossArena).
    /// </summary>
    [RequireComponent(typeof(BossBrain))]
    public class BossCheckpoints : MonoBehaviour
    {
        [SerializeField, Min(1)] private int segments = 3;
        [SerializeField] private string savedHint = "Треть Арахнида-инкубатора пройдена — отметка сохранена";
        [SerializeField] private string restoredHint = "Арахнид-инкубатор оправился — но лишь до последней отметки";

        private BossBrain _brain;
        private Health _health;
        private float _saved;
        private bool _wasFighting;

        /// <summary>До скольки HP босс восстановится после гибели героини.</summary>
        public float SavedHealth => _saved;

        private void Awake()
        {
            _brain = GetComponent<BossBrain>();
            _health = GetComponent<Health>();
        }

        private void Start() => _saved = _health.Max;

        private void Update()
        {
            if (_brain.IsDead)
                return;
            float current = _health.Current;

            if (!_brain.FightStarted)
            {
                if (current >= _health.Max - 0.001f)
                    _saved = _health.Max;               // полный сброс
                else if (current < _saved)
                {
                    _health.Heal(_saved - current);      // назад к отметке
                    if (_wasFighting)
                        GameHud.ShowHint(restoredHint, 3f);
                }
                _wasFighting = false;
                return;
            }
            _wasFighting = true;

            float mark = CeilMark(current);
            if (mark < _saved - 0.001f)
            {
                _saved = mark;
                GameHud.ShowHint(savedHint, 2.5f);
                ScreenFx.Pulse(radial: 0.08f, chromatic: 0.3f, duration: 0.4f, worldCenter: transform.position);
                // Инкубатор: из сот вырывается доля душ (последняя часть — при смерти)
                if (TryGetComponent<SpiderBoss>(out var spider))
                    spider.ReleaseSegmentSouls(segments);
            }
        }

        /// <summary>Начало части, в которой сейчас здоровье (ближайшая отметка сверху).</summary>
        private float CeilMark(float current)
        {
            float step = _health.Max / segments;
            int k = Mathf.CeilToInt(current / step - 0.0001f);
            return Mathf.Clamp(k, 1, segments) * step;
        }

        private static Texture2D _white;
        private GameplayHud _gameplayHud;
        private bool _hudSearched;

        /// <summary>
        /// Полоса здоровья босса на экране: у GameplayHud Адилета (сверху по центру, под именем),
        /// если его нет — у BossArena. Геометрия повторяет их OnGUI.
        /// </summary>
        private Rect BarRect()
        {
            if (!_hudSearched)
            {
                _gameplayHud = FindAnyObjectByType<GameplayHud>();
                _hudSearched = true;
            }
            if (_gameplayHud != null && _gameplayHud.isActiveAndEnabled)
            {
                float s = Mathf.Max(0.5f, Screen.height / 1080f);
                float w = Mathf.Min(760f * s, Screen.width * 0.62f);
                var outer = new Rect((Screen.width - w) * 0.5f, 52f * s, w, 20f * s);
                float border = Mathf.Max(1f, 2f * s) + 1f;
                return new Rect(outer.x + border, outer.y, outer.width - border * 2f, outer.height);
            }
            float width = Mathf.Min(600f, Screen.width - 40f);
            return new Rect((Screen.width - width) * 0.5f, 18f, width, 18f);
        }

        private void OnGUI()
        {
            GUI.depth = -10;   // поверх полосы BossArena (глубину надо ставить в каждом событии GUI)
            if (_brain == null || !_brain.FightStarted || _brain.IsDead || segments < 2 || !_brain.gameObject.activeInHierarchy)
                return;
            if (Event.current.type != EventType.Repaint)
                return;
            if (_white == null)
                _white = Texture2D.whiteTexture;

            if (GameHud.LetterboxOn)
                return;
            Rect bar = BarRect();
            float step = _health.Max / segments;
            for (int i = 1; i < segments; i++)
            {
                float hp = step * i;
                float x = bar.x + bar.width * (hp / _health.Max);
                bool saved = _saved <= hp + 0.001f;
                GUI.color = new Color(0.05f, 0.03f, 0.06f, 0.9f);
                GUI.DrawTexture(new Rect(x - 1.5f, bar.y - 3f, 3f, bar.height + 6f), _white);
                // Ромбик сохранения: пройден — светится
                GUI.color = saved ? new Color(1f, 0.92f, 0.6f) : new Color(0.35f, 0.3f, 0.35f);
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, new Vector2(x, bar.y - 6f));
                GUI.DrawTexture(new Rect(x - 4f, bar.y - 10f, 8f, 8f), _white);
                GUI.matrix = m;
            }
            GUI.color = Color.white;
        }
    }
}
