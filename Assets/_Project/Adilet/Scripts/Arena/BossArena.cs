using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Точка входа для разработки босса: старт боя, сброс, отладочные клавиши
    /// и экранная панель со состоянием боя.
    ///   F1 — начать бой      F2 — следующая фаза    F3 — убить босса
    ///   F4 — бессмертие      R  — сброс арены
    /// </summary>
    public class BossArena : MonoBehaviour
    {
        [Header("Участники")]
        [SerializeField] private BossBrain boss;
        [SerializeField] private TestPlayer player;

        [Header("Точки появления (пусто = позиции на старте)")]
        [SerializeField] private Transform playerSpawn;
        [SerializeField] private Transform bossSpawn;

        [Header("Старт и сброс")]
        [SerializeField] private bool autoStart = true;
        [SerializeField] private float autoStartDelay = 1.5f;
        [SerializeField] private bool autoResetOnPlayerDeath = true;
        [SerializeField] private float resetDelay = 3f;
        [Tooltip("Героиня погибла — босс возвращается на место, но его здоровье (и фаза) не восстанавливается. " +
                 "R (отладка) всё равно сбрасывает полностью.")]
        [SerializeField] private bool keepBossHealthOnPlayerDeath = true;
        [Tooltip("Если игрок упал ниже — возвращаем на точку появления.")]
        [SerializeField] private float killPlaneY = -15f;

        [Header("Интерфейс")]
        [Tooltip("Имя босса над полосой здоровья. Пусто = имя объекта.")]
        [SerializeField] private string bossTitle = "";
        [SerializeField] private bool showOverlay = true;
        [Tooltip("Панель отладки (F12 — показать/скрыть).")]
        [SerializeField] private bool showDebugPanel = true;

        /// <summary>Начинать бой автоматически после старта/сброса.</summary>
        public bool AutoStart
        {
            get => autoStart;
            set => autoStart = value;
        }

        private bool BossActive => boss != null && boss.gameObject.activeInHierarchy;

        /// <summary>Босс побеждён. Сюда потом подпишется лифт.</summary>
        public event Action Defeated;

        private Health _playerHealth;
        private Vector3 _playerStartPosition, _bossStartPosition;
        private Quaternion _playerStartRotation, _bossStartRotation;

        private bool _godMode;
        private float _startTimer = -1f;
        private float _resetTimer = -1f;
        private bool _keepBossHealthOnReset;

        private GUIStyle _labelStyle;

        private void Awake()
        {
            if (player != null)
                _playerHealth = player.GetComponent<Health>();
        }

        private void OnEnable()
        {
            if (boss != null) boss.Defeated += OnBossDefeated;
            if (_playerHealth != null) _playerHealth.Died += OnPlayerDied;
        }

        private void OnDisable()
        {
            if (boss != null) boss.Defeated -= OnBossDefeated;
            if (_playerHealth != null) _playerHealth.Died -= OnPlayerDied;
        }

        private void Start()
        {
            if (player != null)
            {
                _playerStartPosition = player.transform.position;
                _playerStartRotation = player.transform.rotation;
            }

            if (boss != null)
            {
                _bossStartPosition = boss.transform.position;
                _bossStartRotation = boss.transform.rotation;
            }

            ScheduleStart();
        }

        private void Update()
        {
            HandleDebugKeys();

            if (_godMode && _playerHealth != null)
                _playerHealth.Invulnerable = true;

            if (_startTimer > 0f)
            {
                _startTimer -= Time.deltaTime;
                if (_startTimer <= 0f)
                    StartFight();
            }

            if (_resetTimer > 0f)
            {
                _resetTimer -= Time.deltaTime;
                if (_resetTimer <= 0f)
                    ResetArena(_keepBossHealthOnReset);
            }

            if (BossActive && player != null && player.transform.position.y < killPlaneY)
            {
                GetPlayerSpawn(out var position, out var rotation);
                player.ResetPlayer(position, rotation);
            }
        }

        // ---------------- Управление боем ----------------

        public void StartFight()
        {
            _startTimer = -1f;
            if (BossActive)
                boss.StartFight();
        }

        /// <summary>Сброс боя. keepBossHealth — босс на место, но с тем же здоровьем (после гибели героини).</summary>
        public void ResetArena(bool keepBossHealth = false)
        {
            _resetTimer = -1f;

            if (BossActive)
            {
                GetBossSpawn(out var position, out var rotation);
                boss.ResetBoss(position, rotation, keepBossHealth);
            }

            if (player != null)
            {
                GetPlayerSpawn(out var position, out var rotation);
                player.ResetPlayer(position, rotation);
            }

            ScheduleStart();
            Debug.Log("[BossArena] Арена сброшена.");
        }

        private void ScheduleStart()
        {
            _startTimer = autoStart ? Mathf.Max(0.01f, autoStartDelay) : -1f;
        }

        private void OnBossDefeated()
        {
            Debug.Log("[BossArena] Победа! R — заново.");
            Defeated?.Invoke();
        }

        private void OnPlayerDied()
        {
            if (autoResetOnPlayerDeath && BossActive)
            {
                _resetTimer = resetDelay;
                _keepBossHealthOnReset = keepBossHealthOnPlayerDeath;
            }
        }

        private void HandleDebugKeys()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard.f12Key.wasPressedThisFrame) showDebugPanel = !showDebugPanel;
            if (!BossActive)
                return;

            if (keyboard.f1Key.wasPressedThisFrame) StartFight();
            if (keyboard.f2Key.wasPressedThisFrame && boss != null) boss.ForceNextPhase();
            if (keyboard.f3Key.wasPressedThisFrame && boss != null) boss.Kill();
            if (keyboard.rKey.wasPressedThisFrame) ResetArena();

            if (keyboard.f4Key.wasPressedThisFrame)
            {
                _godMode = !_godMode;
                if (!_godMode && _playerHealth != null)
                    _playerHealth.Invulnerable = false;
            }
        }

        private void GetPlayerSpawn(out Vector3 position, out Quaternion rotation)
        {
            position = playerSpawn != null ? playerSpawn.position : _playerStartPosition;
            rotation = playerSpawn != null ? playerSpawn.rotation : _playerStartRotation;
        }

        private void GetBossSpawn(out Vector3 position, out Quaternion rotation)
        {
            position = bossSpawn != null ? bossSpawn.position : _bossStartPosition;
            rotation = bossSpawn != null ? bossSpawn.rotation : _bossStartRotation;
        }

        // ---------------- Отладочная панель ----------------

        private void OnGUI()
        {
            if (!showOverlay)
                return;

            _labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };

            // Полоса HP босса сверху по центру — только во время боя
            if (BossActive && boss.Health != null && boss.FightStarted && !boss.IsDead)
            {
                float width = Mathf.Min(600f, Screen.width - 40f);
                var bar = new Rect((Screen.width - width) * 0.5f, 18f, width, 18f);
                DrawBar(bar, boss.Health.Normalized, new Color(0.9f, 0.2f, 0.45f));
                GUI.Label(new Rect(bar.x, bar.yMax + 2f, width, 22f),
                    $"<b>{(string.IsNullOrEmpty(bossTitle) ? boss.name : bossTitle)}</b>  {Mathf.CeilToInt(boss.Health.Current)}/{boss.Health.Max}", _labelStyle);
            }

            if (!showDebugPanel)
                return;

            GUILayout.BeginArea(new Rect(12f, 60f, 400f, 290f), GUI.skin.box);

            if (BossActive && boss.Health != null)
            {
                string phase = boss.CurrentPhase != null ? boss.CurrentPhase.name : "-";
                GUILayout.Label($"Фаза: <b>{boss.PhaseIndex + 1}/{Mathf.Max(1, boss.PhaseCount)}</b> {phase}", _labelStyle);
                GUILayout.Label($"Состояние: <b>{boss.StateName}</b>", _labelStyle);
                if (boss.CurrentAttack != null)
                    GUILayout.Label($"Атака: {boss.CurrentAttack.name} — {boss.CurrentStep} {boss.StepProgress:P0}", _labelStyle);
                else
                    GUILayout.Label("Атака: -", _labelStyle);
            }

            if (_playerHealth != null)
            {
                string god = _godMode ? "  <color=#7CFFB2>[бессмертие]</color>" : "";
                GUILayout.Label($"Игрок: {Mathf.CeilToInt(_playerHealth.Current)}/{_playerHealth.Max}{god}", _labelStyle);
            }

            GUILayout.Space(6f);
            GUILayout.Label("WASD бег · ЛКМ удар · ПКМ выстрел · Space рывок", _labelStyle);
            GUILayout.Label("СКМ вращать · Alt+СКМ двигать камеру · C сброс", _labelStyle);
            GUILayout.Label("Z/X поворот на 45° · колесо зум", _labelStyle);
            GUILayout.Label("F1 старт · F2 фаза · F3 убить · F4 бессмертие · R сброс · F12 панель", _labelStyle);

            GUILayout.EndArea();
        }

        private static void DrawBar(Rect rect, float fill, Color color)
        {
            var previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fill), rect.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
