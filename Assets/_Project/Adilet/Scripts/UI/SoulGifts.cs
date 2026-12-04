using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// «Дар душ»: когда в копилке (SoulBank) набралось NextCost душ, по Tab открываются три карточки улучшений
    /// (UpgradeCardsUI) — выбранная сразу применяется (RunUpgrades.Take), души тратятся.
    /// Нельзя в бою с боссом, в диалоге и в катсцене — тогда подсказка, почему.
    /// Когда душ впервые хватает на дар — подсказка «[Tab] — Дар душ».
    /// </summary>
    public class SoulGifts : MonoBehaviour
    {
        [Tooltip("Из каких карточек выбирать (обычно тот же набор, что в лифте).")]
        [SerializeField] private PlayerUpgrade[] upgradePool;
        [Tooltip("Сколько душ стоит первый дар.")]
        [SerializeField] private int cost = 4;
        [Tooltip("На сколько дорожает каждый следующий дар.")]
        [SerializeField] private int costStep = 0;
        [SerializeField] private string header = "ДАР ДУШ";
        [SerializeField] private string subheader = "Собранные души отдают тебе силу — выбери одну";

        private static SoulGifts _instance;
        private InputAction _open;
        private TestPlayer _player;
        private bool _announced;

        /// <summary>Есть ли «Дар душ» на этой сцене (HUD показывает подсказку [Tab]).</summary>
        public static bool Exists => _instance != null;

        private void Awake()
        {
            _instance = this;
            SoulBank.BaseCost = Mathf.Max(1, cost);
            SoulBank.CostStep = Mathf.Max(0, costStep);
            _open = TestInput.CreateButton("SoulGift", "<Keyboard>/tab", "<Gamepad>/select");
        }

        private void OnEnable() => _open.Enable();
        private void OnDisable() => _open.Disable();

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            _open?.Dispose();
        }

        private void Start() => _player = FindAnyObjectByType<TestPlayer>();

        private void Update()
        {
            if (_player == null)
                return;

            // Душ впервые хватает на дар — подсказка
            if (SoulBank.CanBuy && !_announced && _player.InputEnabled && !GameHud.DialogueActive)
            {
                _announced = true;
                GameHud.ShowHint("Душ хватает на дар — нажми [Tab]", 4f);
            }
            if (!SoulBank.CanBuy)
                _announced = false;

            if (_open.WasPressedThisFrame())
                TryOpen();
        }

        private void TryOpen()
        {
            if (UpgradeCardsUI.IsOpen)
                return;
            if (!SoulBank.CanBuy)
            {
                GameHud.ShowHint($"Нужно душ: {SoulBank.Souls} / {SoulBank.NextCost}", 2f);
                return;
            }
            if (!CanOpenNow(out string reason))
            {
                if (!string.IsNullOrEmpty(reason))
                    GameHud.ShowHint(reason, 2f);
                return;
            }

            var options = upgradePool != null && upgradePool.Length > 0 ? RunUpgrades.Roll(upgradePool, 3) : null;
            if (options == null || options.Length == 0)
            {
                GameHud.ShowHint("Все дары уже собраны", 2f);
                return;
            }

            SoulBank.TrySpend();
            _player.InputEnabled = false;
            Vector3 center = _player.transform.position + Vector3.up * 1.5f;
            ScreenFx.Pulse(radial: 0.15f, split: 8f, chromatic: 1f, duration: 0.5f, worldCenter: center);
            GlowFx.Ring(center, Vector3.zero, 0.3f, 4f, new Color(0.8f, 0.95f, 1f) * 3f, 0.5f);

            var player = _player;
            UpgradeCardsUI.Show(options, picked =>
            {
                if (picked != null)
                    RunUpgrades.Take(picked, player);
                player.InputEnabled = true;
            }, header, subheader);
        }

        private bool CanOpenNow(out string reason)
        {
            reason = null;
            if (GameHud.DialogueActive || TopDownCamera.ShotActive || !_player.InputEnabled)
                return false;
            if (!_player.IsFree)
                return false;
            foreach (var boss in FindObjectsByType<BossBrain>(FindObjectsSortMode.None))
            {
                if (boss.FightStarted && !boss.IsDead)
                {
                    reason = "В бою не до даров — сначала одолей Стража";
                    return false;
                }
            }
            return true;
        }
    }
}
