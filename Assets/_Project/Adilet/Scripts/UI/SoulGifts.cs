using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// «Дар душ»: когда в копилке (SoulBank) набралось NextCost душ, по Tab открываются три карточки улучшений
    /// (UpgradeCardsUI) — выбранная сразу применяется (RunUpgrades.Take), души тратятся. Перед карточками —
    /// «Бросок судьбы» (SoulDiceRoll): лоток с костями, любая клавиша — бросок, выпавшее число, потом карточки.
    /// Нельзя в бою с боссом, в диалоге и в катсцене — тогда подсказка, почему.
    /// Когда душ впервые хватает на дар (и можно открыть: не в бою, не в диалоге и не в катсцене) — обучение:
    /// большая подсказка посреди экрана, как у супер-атаки Q: затемнённая полоса, «ДАР ДУШ», большая пульсирующая
    /// клавиша TAB с расходящимися рамками и текст под ней; до нажатия или ~9 с; дальше — короткая подсказка.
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

        [Header("Обучение (первый раз)")]
        [SerializeField] private string tutorialTitle = "ДАР ДУШ";
        [SerializeField] private string tutorialText = "Душ хватает на дар — нажми TAB и выбери силу";
        [SerializeField] private float tutorialTime = 9f;

        private static SoulGifts _instance;
        private InputAction _open;
        private TestPlayer _player;
        private bool _announced;
        private float _tutorialTimer; // > 0, пока на экране наша большая подсказка
        private static bool _taught;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _taught = false;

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

            // Первый раз — обучение: большая подсказка «TAB», как у супер-атаки
            if (!_taught && SoulBank.CanBuy && CanTeachNow())
            {
                _taught = true;
                _announced = true;
                _tutorialTimer = tutorialTime;
                GameHud.ShowKeyPrompt("TAB", tutorialTitle, tutorialText);
            }
            if (_tutorialTimer > 0f)
            {
                _tutorialTimer -= Time.unscaledDeltaTime;
                if (_tutorialTimer <= 0f || !SoulBank.CanBuy || GameHud.DialogueActive || GameHud.LetterboxOn || BossFightActive())
                    StopTutorial();
            }

            // Дальше — короткая подсказка, когда душ снова хватает
            if (_taught && SoulBank.CanBuy && !_announced && _player.InputEnabled && !GameHud.DialogueActive)
            {
                _announced = true;
                GameHud.ShowHint("Душ хватает на дар — нажми [Tab]", 4f);
            }
            if (!SoulBank.CanBuy)
                _announced = false;

            if (_open.WasPressedThisFrame())
            {
                if (_tutorialTimer > 0f)
                    StopTutorial();
                TryOpen();
            }
        }

        private void TryOpen()
        {
            if (UpgradeCardsUI.IsOpen || SoulDiceRoll.IsOpen)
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

            // Сначала «Бросок судьбы» (кости, как в D&D), потом карточки
            var player = _player;
            SoulDiceRoll.Play(() => UpgradeCardsUI.Show(options, picked =>
            {
                if (picked != null)
                    RunUpgrades.Take(picked, player);
                player.InputEnabled = true;
            }, header, subheader));
        }

        private void StopTutorial()
        {
            _tutorialTimer = 0f;
            GameHud.HideKeyPrompt();
        }

        /// <summary>Можно ли сейчас показать обучение: героиня свободна, нет диалога, катсцены, меню, боя и другой подсказки.</summary>
        private bool CanTeachNow()
        {
            if (!_player.InputEnabled || !_player.IsFree || _player.IsDead)
                return false;
            if (GameHud.DialogueActive || GameHud.LetterboxOn || GameHud.KeyPromptOn || TopDownCamera.ShotActive)
                return false;
            if (MainMenu.IsOpen || MainMenu.IsPaused || UpgradeCardsUI.IsOpen)
                return false;
            return !BossFightActive();
        }

        private static bool BossFightActive()
        {
            foreach (var boss in FindObjectsByType<BossBrain>(FindObjectsSortMode.None))
                if (boss.FightStarted && !boss.IsDead)
                    return true;
            foreach (var angel in FindObjectsByType<AngelBoss>(FindObjectsSortMode.None))
                if (angel.FightStarted && !angel.IsDead)
                    return true;
            return false;
        }

        private bool CanOpenNow(out string reason)
        {
            reason = null;
            if (GameHud.DialogueActive || TopDownCamera.ShotActive || !_player.InputEnabled)
                return false;
            if (!_player.IsFree)
                return false;
            if (BossFightActive())
            {
                reason = "В бою с боссом не до даров";
                return false;
            }
            return true;
        }
    }
}
