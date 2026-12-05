using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Adilet;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Isatay
{
    /// <summary>
    /// Подключает звуки к коду Адилета, не трогая его файлов: подписка на готовые события (Health, TestPlayer,
    /// BossBrain, AngelBoss, SoulBank, RunUpgrades, TowerLift, HeavyDoor) и опрос состояния там, где событий нет
    /// (взмах меча, фазы ульты и мечей-крестов, отскоки мячей, снаряды, ворота, интерфейс) — приватные поля
    /// читаются через reflection, как в VelaActionAnimator. Свои скрипты Isatay зовут GameAudio.Play сами.
    /// Живёт на том же объекте, что GameAudio.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public class GameAudioHooks : MonoBehaviour
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags Stat = BindingFlags.Static | BindingFlags.NonPublic;

        private static readonly FieldInfo SwingField = typeof(TestPlayer).GetField("_swingSign", Inst);
        private static readonly FieldInfo HitboxField = typeof(TestPlayer).GetField("hitbox", Inst);
        private static readonly FieldInfo LaserPhaseField = typeof(VelaSuperLaser).GetField("_phase", Inst);
        private static readonly FieldInfo SwordPhaseField = typeof(CrossSword).GetField("_phase", Inst);
        private static readonly FieldInfo BallListField = typeof(AngelBall).GetField("Active", Stat);
        private static readonly FieldInfo BallHopField = typeof(AngelBall).GetField("_hop", Inst);
        private static readonly FieldInfo BallBodyField = typeof(AngelBall).GetField("_ball", Inst);
        private static readonly FieldInfo GhostListField = typeof(Ghost).GetField("All", Stat);
        private static readonly FieldInfo SlimeExplodedField = typeof(SlimeController).GetField("_exploded", Inst);
        private static readonly FieldInfo ProjectileTeamField = typeof(Projectile).GetField("_team", Inst);
        private static readonly FieldInfo ProjectileLifeField = typeof(Projectile).GetField("_life", Inst);
        private static readonly FieldInfo HudInstanceField = typeof(GameHud).GetField("_instance", Stat);
        private static readonly FieldInfo HudCardTimerField = typeof(GameHud).GetField("_cardTimer", Inst);
        private static readonly FieldInfo HudTitleField = typeof(GameHud).GetField("_title", Inst);
        private static readonly FieldInfo MenuFocusField = typeof(MainMenu).GetField("_focus", Inst);
        private static readonly FieldInfo DiceInstanceField = typeof(SoulDiceRoll).GetField("_instance", Stat);
        private static readonly FieldInfo DicePhaseField = typeof(SoulDiceRoll).GetField("_phase", Inst);
        private static readonly FieldInfo DiceListField = typeof(SoulDiceRoll).GetField("_dice", Inst);

        // enum Phase у VelaSuperLaser: Ready, Charging, Firing, Cooldown
        private const int LaserReady = 0, LaserCharging = 1, LaserFiring = 2;
        // enum Phase у CrossSword: Waiting, Rising, Hovering, Falling, Stuck, Sinking
        private const int SwordRising = 1, SwordFalling = 3, SwordStuck = 4;

        private readonly HashSet<int> _bound = new();

        // Героиня
        private TestPlayer _player;
        private CharacterController _playerController;
        private Vector3 _stepLastPos;
        private float _stepDistance, _stepStride = 1.9f;
        private VelaSuperLaser _laser;
        private float _swing;
        private int _laserPhase;
        private bool _held;

        // Боссы и мир
        private readonly List<SlimeController> _slimes = new();
        private readonly Dictionary<SlimeController, bool> _slimeExploded = new();
        private readonly List<AngelBoss> _angels = new();
        private readonly Dictionary<AngelBoss, int> _angelPhase = new();
        private readonly List<Gate> _gates = new();
        private readonly Dictionary<Gate, bool> _gateOpen = new();
        private readonly List<HeavyDoor> _doors = new();
        private readonly Dictionary<HeavyDoor, bool> _doorOpen = new();
        private readonly Dictionary<CrossSword, int> _swords = new();
        private readonly List<CrossSword> _swordScratch = new();
        private readonly Dictionary<AngelBall, (int hop, Vector3 at)> _balls = new();
        private readonly List<AngelBall> _ballScratch = new();
        private readonly List<TrackedShot> _shots = new();
        private readonly HashSet<Projectile> _shotSet = new();
        private float _lastDefeat = -100f;

        // Интерфейс
        private MainMenu _menu;
        private bool _menuOpen, _cardsOpen;
        private int _dicePhase;
        private int _menuFocus = -1;
        private string _title;
        private float _cardTimer;
        private int _souls;

        private float _scanTimer, _shotScanTimer, _whisperTimer = 5f;

        private class TrackedShot
        {
            public Projectile Projectile;
            public Vector3 At;
            public Team Team;
            public float Life;
        }

        private void Awake()
        {
            _souls = SoulBank.Souls;
            SoulBank.Changed += OnSoulsChanged;
            RunUpgrades.UpgradeTaken += OnUpgradeTaken;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SoulBank.Changed -= OnSoulsChanged;
            RunUpgrades.UpgradeTaken -= OnUpgradeTaken;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => _scanTimer = 0f;

        private void OnSoulsChanged(int souls)
        {
            if (souls > _souls)
                GameAudio.Play(Sfx.SoulPickup);
            _souls = souls;
        }

        private static void OnUpgradeTaken(PlayerUpgrade upgrade) => GameAudio.Play(Sfx.UpgradeChosen);

        private void Update()
        {
            _scanTimer -= Time.unscaledDeltaTime;
            if (_scanTimer <= 0f)
            {
                _scanTimer = 1f;
                Scan();
            }

            UpdatePlayer();
            UpdateShots();
            UpdateBosses();
            UpdateWorld();
            UpdateInterface();
        }

        // =====================================================================
        // Поиск объектов сцены (раз в секунду и сразу после загрузки сцены)
        // =====================================================================

        private void Scan()
        {
            if (_player == null)
            {
                var player = FindFirstObjectByType<TestPlayer>();
                if (player != null)
                    BindPlayer(player);
            }

            foreach (var brain in FindObjectsByType<BossBrain>(FindObjectsSortMode.None))
                if (_bound.Add(brain.GetInstanceID()))
                    BindBrain(brain);

            foreach (var slime in FindObjectsByType<SlimeController>(FindObjectsSortMode.None))
                if (_bound.Add(slime.GetInstanceID()))
                {
                    _slimes.Add(slime);
                    _slimeExploded[slime] = Exploded(slime);
                }

            foreach (var angel in FindObjectsByType<AngelBoss>(FindObjectsSortMode.None))
                if (_bound.Add(angel.GetInstanceID()))
                {
                    _angels.Add(angel);
                    _angelPhase[angel] = angel.PhaseIndex;
                    var boss = angel;
                    angel.Defeated += () => OnBossDefeated(Sfx.BossDefeated, boss.transform.position);
                }

            foreach (var gate in FindObjectsByType<Gate>(FindObjectsSortMode.None))
                if (_bound.Add(gate.GetInstanceID()))
                {
                    _gates.Add(gate);
                    _gateOpen[gate] = gate.IsOpen;
                }

            foreach (var door in FindObjectsByType<HeavyDoor>(FindObjectsSortMode.None))
                if (_bound.Add(door.GetInstanceID()))
                {
                    _doors.Add(door);
                    _doorOpen[door] = door.IsOpen;
                    var d = door;
                    door.Opened += () => GameAudio.Play(Sfx.RamImpact, d.transform.position, 0.7f, 0.7f);
                }

            foreach (var lift in FindObjectsByType<TowerLift>(FindObjectsSortMode.None))
                if (_bound.Add(lift.GetInstanceID()))
                {
                    var l = lift;
                    lift.RideStarted += () => GameAudio.Play(Sfx.Lift);
                    lift.ReachedTop += () => GameAudio.Play(Sfx.RamImpact, l.transform.position, 0.5f, 1.2f);
                }

            if (_menu == null)
                _menu = FindFirstObjectByType<MainMenu>();

            _slimes.RemoveAll(s => s == null);
            _angels.RemoveAll(a => a == null);
            _gates.RemoveAll(g => g == null);
            _doors.RemoveAll(d => d == null);
        }

        // =====================================================================
        // Героиня
        // =====================================================================

        private void BindPlayer(TestPlayer player)
        {
            _player = player;
            _laser = player.GetComponentInChildren<VelaSuperLaser>();
            if (_laser == null)
                _laser = player.GetComponentInParent<VelaSuperLaser>();
            if (_laser == null)
                _laser = FindFirstObjectByType<VelaSuperLaser>();
            _swing = SwingField != null ? (float)SwingField.GetValue(player) : 0f;
            _laserPhase = _laser != null && LaserPhaseField != null ? (int)LaserPhaseField.GetValue(_laser) : 0;
            _held = player.IsHeld;

            if (!_bound.Add(player.GetInstanceID()))
                return;
            player.DashStarted += _ => GameAudio.Play(Sfx.Dash, player.transform.position);
            player.Shot += () =>
            {
                GameAudio.Play(Sfx.Shot, player.transform.position);
                ScanShots();
            };
            if (player.Health != null)
            {
                player.Health.Damaged += info =>
                {
                    if (info.Amount > 0f && !player.IsDead)
                        GameAudio.Play(Sfx.PlayerHurt, player.IsHeld ? 0.45f : 1f);
                };
                player.Health.Died += () => GameAudio.Play(Sfx.PlayerDeath);
            }
            if (HitboxField?.GetValue(player) is Hitbox hitbox)
                hitbox.Hit += (target, info) => GameAudio.Play(Sfx.SwordHit, info.HitPoint);
        }

        private void UpdatePlayer()
        {
            if (_player == null)
                return;
            Vector3 at = _player.transform.position;
            UpdateFootsteps(at);

            if (SwingField != null)
            {
                float swing = (float)SwingField.GetValue(_player);
                if (swing != _swing)
                    GameAudio.Play(Sfx.SwordSwing, at);
                _swing = swing;
            }

            if (_laser != null && LaserPhaseField != null)
            {
                int phase = (int)LaserPhaseField.GetValue(_laser);
                if (phase != _laserPhase)
                {
                    if (phase == LaserCharging)
                        GameAudio.Play(Sfx.SuperCharge);
                    else if (phase == LaserFiring)
                    {
                        GameAudio.Stop(Sfx.SuperCharge);
                        GameAudio.Play(Sfx.SuperBeam);
                    }
                    else if (phase == LaserReady && _laserPhase == LaserCharging)
                        GameAudio.Stop(Sfx.SuperCharge);   // зарядку отменили
                }
                _laserPhase = phase;
            }

            // Слизень проглотил / выплюнул
            bool held = _player.IsHeld;
            if (held != _held)
            {
                GameAudio.Play(Sfx.SlimeSpit, at, 1f, held ? 0.7f : 1f);
                if (!held)
                    GameAudio.Play(Sfx.SlimeHop, at, 0.8f, 1.1f);
            }
            _held = held;
        }

        /// <summary>Шаги по пройденному пути (не по таймеру): темп сам следует за скоростью бега и бонусами.
        /// Шаг каждые ~1.9 м (±20%), громкость и высота слегка гуляют, вариант клипа не повторяется подряд.</summary>
        private void UpdateFootsteps(Vector3 at)
        {
            if (_playerController == null)
                _playerController = _player.GetComponent<CharacterController>();
            Vector3 delta = at - _stepLastPos;
            _stepLastPos = at;
            delta.y = 0f;
            bool walking = _player.IsFree && _playerController != null && _playerController.isGrounded
                           && delta.magnitude < 1.5f;   // большой скачок — телепорт или лифт
            if (!walking)
            {
                _stepDistance = 0f;
                return;
            }
            _stepDistance += delta.magnitude;
            if (_stepDistance < _stepStride)
                return;
            _stepDistance = 0f;
            _stepStride = 1.9f * Random.Range(0.8f, 1.2f);
            GameAudio.Play(Sfx.Footstep, at, Random.Range(0.75f, 1f));
        }

        // =====================================================================
        // Снаряды (героини и врагов): звук попадания там, где снаряд исчез раньше срока
        // =====================================================================

        private void ScanShots()
        {
            foreach (var projectile in FindObjectsByType<Projectile>(FindObjectsSortMode.None))
            {
                if (!_shotSet.Add(projectile))
                    continue;
                _shots.Add(new TrackedShot
                {
                    Projectile = projectile,
                    At = projectile.transform.position,
                    Team = ProjectileTeamField != null ? (Team)ProjectileTeamField.GetValue(projectile) : Team.Player,
                    Life = 1f,
                });
            }
        }

        private void UpdateShots()
        {
            _shotScanTimer -= Time.unscaledDeltaTime;
            if (_shotScanTimer <= 0f)
            {
                _shotScanTimer = 0.1f;
                ScanShots();
            }

            for (int i = _shots.Count - 1; i >= 0; i--)
            {
                var shot = _shots[i];
                if (shot.Projectile != null)
                {
                    shot.At = shot.Projectile.transform.position;
                    if (ProjectileLifeField != null)
                        shot.Life = (float)ProjectileLifeField.GetValue(shot.Projectile);
                    continue;
                }
                // Исчез: если срок жизни не вышел — во что-то попал
                if (shot.Life > 0.05f)
                {
                    if (shot.Team == Team.Player)
                        GameAudio.Play(Sfx.ShotImpact, shot.At);
                    else
                        GameAudio.Play(Sfx.SlimeHop, shot.At, 0.35f, 1.45f);
                }
                _shotSet.Remove(shot.Projectile);
                _shots.RemoveAt(i);
            }
        }

        // =====================================================================
        // Боссы
        // =====================================================================

        private void BindBrain(BossBrain brain)
        {
            bool slime = brain.GetComponent<SlimeController>() != null;
            brain.TelegraphStarted += attack =>
            {
                if (attack is JumpSlamAttack)
                    GameAudio.Play(Sfx.SlimeHop, brain.transform.position, 0.5f, 1.2f);
            };
            brain.AttackStarted += attack =>
            {
                if (attack is JumpSlamAttack)
                    GameAudio.Play(Sfx.SlimeHop, brain.transform.position, 1f, 0.75f);
                else if (attack is SpitAttack)
                    GameAudio.Play(Sfx.SlimeSpit, brain.transform.position);
                ScanShots();
            };
            brain.PhaseChanged += _ => GameAudio.Play(Sfx.BossRage);
            brain.Defeated += () => OnBossDefeated(slime ? Sfx.SlimeDeath : Sfx.BossDefeated, brain.transform.position);
        }

        private void OnBossDefeated(Sfx sound, Vector3 at)
        {
            _lastDefeat = Time.unscaledTime;
            GameAudio.Play(sound, at);
        }

        private static bool Exploded(SlimeController slime) =>
            SlimeExplodedField != null && (bool)SlimeExplodedField.GetValue(slime);

        private void UpdateBosses()
        {
            // Слизень: взрыв в конце агонии
            foreach (var slime in _slimes)
            {
                if (slime == null)
                    continue;
                bool exploded = Exploded(slime);
                if (exploded && !_slimeExploded[slime])
                {
                    _lastDefeat = Time.unscaledTime;
                    GameAudio.Play(Sfx.BossDefeated, slime.transform.position);
                }
                _slimeExploded[slime] = exploded;
            }

            bool angelFight = false;
            foreach (var angel in _angels)
            {
                if (angel == null)
                    continue;
                if (angel.PhaseIndex > _angelPhase[angel])
                    GameAudio.Play(Sfx.BossRage);
                _angelPhase[angel] = angel.PhaseIndex;
                angelFight |= angel.FightStarted;
            }
            if (angelFight || _swords.Count > 0 || _balls.Count > 0)
            {
                UpdateSwords();
                UpdateBalls();
            }
        }

        /// <summary>Мечи-кресты Серафима: взлёт, падение, удар.</summary>
        private void UpdateSwords()
        {
            if (SwordPhaseField == null)
                return;
            foreach (var sword in FindObjectsByType<CrossSword>(FindObjectsSortMode.None))
            {
                int phase = (int)SwordPhaseField.GetValue(sword);
                if (!_swords.TryGetValue(sword, out int was))
                    was = 0;
                if (phase != was)
                {
                    Vector3 at = sword.transform.position;
                    if (phase == SwordRising)
                        GameAudio.Play(Sfx.Dash, at, 0.4f, 1.35f);
                    else if (phase == SwordFalling)
                        GameAudio.Play(Sfx.SwordFall, at);
                    else if (phase == SwordStuck)
                        GameAudio.Play(Sfx.CrossImpact, at);
                }
                _swords[sword] = phase;
            }
            _swordScratch.Clear();
            foreach (var pair in _swords)
                if (pair.Key == null)
                    _swordScratch.Add(pair.Key);
            foreach (var dead in _swordScratch)
                _swords.Remove(dead);
        }

        /// <summary>Золотые мячи: отскок — звон, исчез — хлопок.</summary>
        private void UpdateBalls()
        {
            if (BallListField?.GetValue(null) is not IList<AngelBall> active)
                return;
            foreach (var ball in active)
            {
                if (ball == null)
                    continue;
                int hop = BallHopField != null ? (int)BallHopField.GetValue(ball) : 0;
                Vector3 at = BallBodyField?.GetValue(ball) is Transform body && body != null ? body.position : ball.transform.position;
                if (_balls.TryGetValue(ball, out var was) && hop > was.hop)
                    GameAudio.Play(Sfx.BallBounce, at);
                _balls[ball] = (hop, at);
            }
            _ballScratch.Clear();
            foreach (var pair in _balls)
                if (pair.Key == null || !active.Contains(pair.Key))
                    _ballScratch.Add(pair.Key);
            foreach (var gone in _ballScratch)
            {
                GameAudio.Play(Sfx.BallPop, _balls[gone].at);
                _balls.Remove(gone);
            }
        }

        // =====================================================================
        // Мир
        // =====================================================================

        private void UpdateWorld()
        {
            foreach (var gate in _gates)
            {
                if (gate == null)
                    continue;
                bool open = gate.IsOpen;
                if (open != _gateOpen[gate])
                    GameAudio.Play(open ? Sfx.BarrierDown : Sfx.BarrierUp, gate.transform.position);
                _gateOpen[gate] = open;
            }
            foreach (var door in _doors)
            {
                if (door == null)
                    continue;
                bool open = door.IsOpen;
                if (open && !_doorOpen[door])
                    GameAudio.Play(Sfx.Lift, door.transform.position);
                _doorOpen[door] = open;
            }

            // Призраки иногда шепчут — ближайший к героине
            _whisperTimer -= Time.deltaTime;
            if (_whisperTimer <= 0f)
            {
                _whisperTimer = Random.Range(4f, 8f);
                if (_player != null && GhostListField?.GetValue(null) is IList<Ghost> ghosts)
                {
                    Ghost nearest = null;
                    float best = 16f;
                    foreach (var ghost in ghosts)
                    {
                        if (ghost == null || !ghost.IsWandering)
                            continue;
                        float d = Vector3.Distance(ghost.transform.position, _player.transform.position);
                        if (d < best)
                        {
                            best = d;
                            nearest = ghost;
                        }
                    }
                    if (nearest != null)
                        GameAudio.Play(Sfx.GhostWhisper, nearest.transform.position);
                }
            }
        }

        // =====================================================================
        // Интерфейс: меню, карточки, подсказки, представление босса, титры победы
        // =====================================================================

        private void UpdateInterface()
        {
            bool menuOpen = MainMenu.IsOpen;
            if (menuOpen && !_menuOpen)
                GameAudio.Play(Sfx.MenuOpen);
            if (menuOpen)
            {
                if (_menu != null && MenuFocusField != null)
                {
                    int focus = (int)MenuFocusField.GetValue(_menu);
                    if (_menuOpen && focus != _menuFocus)
                        GameAudio.Play(Sfx.UiClick, 0.35f, 1.25f);
                    _menuFocus = focus;
                }
                if (_menuOpen && ConfirmPressed())
                    GameAudio.Play(Sfx.UiClick);
            }
            _menuOpen = menuOpen;

            bool cardsOpen = UpgradeCardsUI.IsOpen;
            if (cardsOpen && !_cardsOpen)
                GameAudio.Play(Sfx.MenuOpen);
            _cardsOpen = cardsOpen;

            UpdateDice();

            var hud = HudInstanceField?.GetValue(null) as GameHud;
            if (hud == null)
                return;
            float card = HudCardTimerField != null ? (float)HudCardTimerField.GetValue(hud) : 0f;
            if (card > _cardTimer + 0.5f)
                GameAudio.Play(Sfx.BossIntro);
            _cardTimer = card;

            string title = HudTitleField?.GetValue(hud) as string;
            if (!string.IsNullOrEmpty(title) && title != _title && Time.unscaledTime - _lastDefeat < 20f)
                StartCoroutine(VictoryAfter(Mathf.Max(0f, _lastDefeat + 2.5f - Time.unscaledTime)));
            _title = title;
        }

        // enum Phase у SoulDiceRoll («Бросок судьбы» по Tab): Closed, Waiting, Rolling, Settling, Result, Leaving
        private void UpdateDice()
        {
            var dice = DiceInstanceField?.GetValue(null) as SoulDiceRoll;
            int phase = dice != null && DicePhaseField != null ? (int)DicePhaseField.GetValue(dice) : 0;
            if (phase == _dicePhase)
                return;
            _dicePhase = phase;
            switch (phase)
            {
                case 1: // лоток с костями выехал
                    GameAudio.Play(Sfx.MenuOpen, 0.6f, 0.85f);
                    break;
                case 2: // игрок бросил: кости катятся ~1.6 с и подскакивают по лотку
                    GameAudio.Play(Sfx.DiceRoll);
                    break;
                case 4: // выпало число
                    PlayDiceResult(dice);
                    break;
            }
        }

        private static void PlayDiceResult(SoulDiceRoll dice)
        {
            int value = 0;
            if (DiceListField?.GetValue(dice) is System.Collections.IList list && list.Count > 0)
            {
                var resultField = list[0].GetType().GetField("Result");
                if (resultField != null)
                    value = (int)resultField.GetValue(list[0]) + 1;
            }
            if (value >= 20)
                GameAudio.Play(Sfx.Victory, 0.9f);                       // критический успех
            else if (value == 1)
                GameAudio.Play(Sfx.PlayerDeath, 0.55f, 0.9f);            // провал
            else
                GameAudio.Play(Sfx.SoulPickup, 0.6f, 0.9f + value / 20f * 0.35f); // чем больше число, тем выше тон
        }

        private static IEnumerator VictoryAfter(float delay)
        {
            if (delay > 0f)
                yield return new WaitForSecondsRealtime(delay);
            GameAudio.Play(Sfx.Victory);
        }

        private static bool ConfirmPressed()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            var pad = Gamepad.current;
            return (mouse != null && mouse.leftButton.wasPressedThisFrame) ||
                   (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)) ||
                   (pad != null && pad.buttonSouth.wasPressedThisFrame);
        }
    }
}
