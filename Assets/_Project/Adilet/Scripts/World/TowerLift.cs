using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Adilet
{
    /// <summary>
    /// Лифт Башни: открытая круглая платформа на внешней стене (причалы-кольца внизу и наверху). Спит, пока жив Страж (Unlock() — после победы).
    /// Встал на платформу, нажал E → перила закрываются, платформа едет вверх:
    ///   1) общий план на восток: бездна, облака, далёкие башни (камера отъезжает, туман редеет);
    ///   2) остановка у Знака Стража — души Башни (призраки) поднимаются к лифту, кружат вокруг героя
    ///      и влетают в него, отдавая силу наследнику → выбор 1 из 3 карточек прокачки (UpgradeCardsUI);
    ///   3) второй отрезок: план на запад, камера снизу смотрит на кольца Башни;
    /// Камера в общих планах всегда снаружи Башни: поворот от 70° до 290° (на юг — стена).
    ///   4) прибытие — перила открываются, управление возвращается.
    /// </summary>
    public class TowerLift : ProximityInteractable
    {
        private enum LiftState { Locked, Ready, Riding, Done }

        [Header("Платформа")]
        [Tooltip("Движущаяся часть: пол, перила, алтарь. Игрок едет вместе с ней.")]
        [SerializeField] private Transform car;
        [Tooltip("Перила со стороны Башни: открыты на посадке и на прибытии.")]
        [SerializeField] private Gate carGate;
        [Tooltip("Где игрок считается «на платформе» (половина размера в локальных осях).")]
        [SerializeField] private Vector2 carHalfSize = new(3.6f, 3.6f);
        [Tooltip("Круглая платформа: радиус, внутри которого игрок «на платформе» (0 — квадрат carHalfSize).")]
        [SerializeField] private float carRadius;
        [Tooltip("Стрелка «сюда» над платформой: видна, пока лифт проснулся и ждёт героиню (на платформе — гаснет).")]
        [SerializeField] private GameObject readyArrow;
        [Tooltip("Огни, которые зажигаются, когда лифт просыпается.")]
        [SerializeField] private GameObject[] sleepingLights;
        [Tooltip("Частицы вокруг платформы (мировые): чем быстрее едем, тем больше.")]
        [SerializeField] private ParticleSystem speedParticles;
        [SerializeField] private Transform altarCrystal;

        [Header("Подъём")]
        [Tooltip("Остановка для выбора карточек (метры от старта).")]
        [SerializeField] private float stopHeight = 50f;
        [SerializeField] private float topHeight = 100.3f;
        [SerializeField] private float speed = 6f;
        [SerializeField] private float acceleration = 2.5f;

        [Header("Карточки")]
        [SerializeField] private PlayerUpgrade[] upgradePool;
        [SerializeField] private int cardCount = 3;
        [SerializeField] private string cardsHeader = "ДАР ДУШ БАШНИ";
        [SerializeField] private string cardsSubheader = "Души отдают силу наследнику — выбери одну";

        [Header("Души Башни (призраки)")]
        [Tooltip("Выключенный призрак-образец: на остановке появляются его копии.")]
        [SerializeField] private Ghost ghostTemplate;
        [SerializeField] private int ghostCount = 6;
        [SerializeField] private string[] ghostLines =
        {
            "Души Башни: «Наследник… мы ждали тебя»",
            "«Возьми нашу силу. Победи Стражей — освободи наши души»",
        };

        [Header("Виды и тексты")]
        [SerializeField] private float vistaFogDensity = 0.0032f;
        [SerializeField] private string[] rideLines =
        {
            "Башня поднимает тебя над облаками…",
            "Вдали — другие башни. Другие Стражи.",
        };
        [SerializeField] private string readyHint = "Лифт пробудился. Встань на платформу и нажми E";
        [SerializeField] private string arrivalHint = "Впереди — Врата второго этажа";
        [SerializeField] private string sleepingText = "Лифт спит, пока жив Страж";
        [Tooltip("Поворот камеры после прибытия (180 = смотреть на Башню с севера).")]
        [SerializeField] private float arrivalCameraYaw = 180f;
        [SerializeField] private Transform arrivalCheckpoint;

        public bool IsUnlocked => _state != LiftState.Locked;
        public bool IsRiding => _state == LiftState.Riding;
        public event Action RideStarted;
        public event Action ReachedTop;

        private LiftState _state = LiftState.Locked;
        private Vector3 _carBase;
        private float _height;
        private float _currentSpeed;
        private float _gameplayFog;

        protected override bool CanInteract => _state == LiftState.Ready && PlayerOnCar();
        protected override bool IsLocked => _state == LiftState.Locked;
        protected override string LockedText => sleepingText;
        protected override Vector3 InteractionPoint => car != null ? car.position : transform.position;

        protected override void Awake()
        {
            base.Awake();
            if (car != null)
                _carBase = car.position;
            if (string.IsNullOrEmpty(promptText) || promptText == "Взаимодействовать")
                promptText = "Подняться на лифте";

            SetLights(false);
            if (readyArrow != null)
                readyArrow.SetActive(false);
        }

        private void SetLights(bool on)
        {
            if (sleepingLights == null)
                return;
            foreach (var go in sleepingLights)
                if (go != null)
                    go.SetActive(on);
        }

        protected override void Update()
        {
            base.Update();

            if (readyArrow != null)
            {
                bool show = _state == LiftState.Ready && !PlayerOnCar();
                if (readyArrow.activeSelf != show)
                    readyArrow.SetActive(show);
            }

            if (speedParticles != null)
            {
                var emission = speedParticles.emission;
                emission.rateOverTime = _currentSpeed * 14f;
            }
        }

        /// <summary>Разбудить лифт (после победы над Стражем): огни, открыть перила.</summary>
        public void Unlock()
        {
            if (_state != LiftState.Locked)
                return;

            _state = LiftState.Ready;
            SetLights(true);
            if (carGate != null)
                carGate.Open();

            if (car != null)
            {
                ImpactVfx.Ring(car.position, 4.5f, 0.8f);
                ImpactVfx.Dust(car.position, 4f, 12);
            }
            GameHud.ShowHint(readyHint, 7f);
        }

        protected override void Interact()
        {
            if (_state == LiftState.Ready)
                StartCoroutine(Ride());
        }

        private bool PlayerOnCar()
        {
            if (Player == null || car == null)
                return false;
            Vector3 local = car.InverseTransformPoint(Player.transform.position);
            if (local.y <= -0.5f || local.y >= 2.5f)
                return false;
            if (carRadius > 0f)
                return new Vector2(local.x, local.z).magnitude <= carRadius;
            return Mathf.Abs(local.x) <= carHalfSize.x && Mathf.Abs(local.z) <= carHalfSize.y;
        }

        // =====================================================================
        // Поездка
        // =====================================================================

        private IEnumerator Ride()
        {
            _state = LiftState.Riding;
            var player = Player;
            player.InputEnabled = false;
            player.Health.Invulnerable = true;
            player.AttachTo(car);
            GameHud.ClearHint();
            GameHud.SetLetterbox(true);
            _gameplayFog = RenderSettings.fogDensity;
            RideStarted?.Invoke();

            // Посадка: перила поднимаются, камера отходит в сторону
            if (carGate != null)
                carGate.Close();
            TopDownCamera.PlayShot(pitch: 34f, distance: 22f, yaw: 120f, sharpness: 1.4f);
            yield return new WaitForSeconds(1.5f);

            // Старт с рывком
            ScreenFx.Pulse(radial: 0.08f, split: 4f, duration: 0.5f);
            TopDownCamera.Shake(0.4f);
            ImpactVfx.Dust(car.position, 4f, 16);
            StartCoroutine(FadeFog(vistaFogDensity, 5f));

            // Отрезок 1: бездна, облака, далёкие башни
            bool vista = false;
            yield return MoveTo(stopHeight, speed, height =>
            {
                if (vista || height < 5f)
                    return;
                vista = true;
                TopDownCamera.PlayShot(pitch: 12f, distance: 34f, yaw: 70f, yawDrift: 3.5f, fov: 42f,
                    focusOffset: new Vector3(0f, 2f, 6f), sharpness: 0.8f);
                ShowLine(0);
            });

            // Остановка у Знака Стража
            TopDownCamera.Shake(0.5f);
            ImpactVfx.Dust(car.position, 4f, 14);
            ScreenFx.Pulse(radial: 0.06f, split: 3f, duration: 0.4f);
            // Камера с севера: герой у алтаря, за спиной на стене Башни — Знак Стража
            TopDownCamera.PlayShot(pitch: 16f, distance: 16f, yaw: 160f, fov: 40f,
                focusOffset: new Vector3(0f, 3f, 0f), sharpness: 1.6f);
            yield return new WaitForSeconds(1.4f);

            yield return ChooseUpgrade(player);

            // Отрезок 2: вверх, к кольцам Башни
            TopDownCamera.Shake(0.4f);
            bool lookUp = false, arriving = false;
            yield return MoveTo(topHeight, speed * 1.15f, height =>
            {
                if (!lookUp && height > stopHeight + 3f)
                {
                    lookUp = true;
                    TopDownCamera.PlayShot(pitch: 6f, distance: 40f, yaw: 285f, yawDrift: -3f, fov: 45f,
                        focusOffset: new Vector3(0f, 10f, 0f), sharpness: 0.7f);
                    ShowLine(1);
                }
                if (!arriving && height > topHeight - 14f)
                {
                    arriving = true;
                    TopDownCamera.PlayShot(pitch: 32f, distance: 20f, yaw: arrivalCameraYaw, sharpness: 1.1f);
                }
            });

            // Прибытие
            TopDownCamera.Shake(0.6f);
            ImpactVfx.Dust(car.position, 4f, 20);
            ScreenFx.Pulse(radial: 0.1f, split: 5f, duration: 0.5f);
            StartCoroutine(FadeFog(Mathf.Lerp(vistaFogDensity, _gameplayFog, 0.5f), 3f));
            if (carGate != null)
                carGate.Open();
            yield return new WaitForSeconds(1.3f);

            player.Detach();
            player.Health.Invulnerable = false;
            TopDownCamera.SetBaseYaw(arrivalCameraYaw);
            TopDownCamera.ClearShot(1.5f);
            GameHud.SetLetterbox(false);
            player.InputEnabled = true;

            if (arrivalCheckpoint != null)
            {
                FallRespawn.SetCheckpoint(arrivalCheckpoint);
                FallRespawn.SetKillHeight(arrivalCheckpoint.position.y - 15f);
            }
            GameHud.ShowHint(arrivalHint, 5f);

            _state = LiftState.Done;
            ReachedTop?.Invoke();
        }

        private IEnumerator ChooseUpgrade(TestPlayer player)
        {
            var options = RunUpgrades.Roll(upgradePool, cardCount);
            if (options.Length == 0)
                yield break;

            yield return GhostsGiveStrength(player);

            if (altarCrystal != null)
                ImpactVfx.Hit(altarCrystal.position, Vector3.up, Color.white, 16);

            PlayerUpgrade picked = null;
            bool done = false;
            UpgradeCardsUI.Show(options, upgrade =>
            {
                picked = upgrade;
                done = true;
            }, cardsHeader, cardsSubheader);

            while (!done)
                yield return null;

            if (picked == null)
                yield break;

            RunUpgrades.Take(picked, player);

            // Кристалл алтаря разлетается, сила входит в героя
            Vector3 at = player.transform.position + Vector3.up;
            if (altarCrystal != null)
            {
                ImpactVfx.Hit(altarCrystal.position, Vector3.up, picked.RarityColor, 40);
                altarCrystal.gameObject.SetActive(false);
            }
            ScreenFx.Pulse(radial: 0.2f, split: 10f, chromatic: 1f, white: 0.45f, duration: 1f, worldCenter: at);
            HitFlashVolume.PulseAll(0.6f);
            TopDownCamera.Shake(0.4f);
            ImpactVfx.Ring(player.transform.position, 2.5f, 1f);
            ImpactVfx.Hit(at, Vector3.up, picked.RarityColor, 30);
            GameHud.ShowTitle(picked.title, "Дар принят", 2.6f);
            yield return new WaitForSeconds(2.4f);
        }

        /// <summary>Призраки поднимаются из бездны, кружат вокруг героя и по одному влетают в него.</summary>
        private IEnumerator GhostsGiveStrength(TestPlayer player)
        {
            if (ghostTemplate == null || ghostCount <= 0)
                yield break;

            int absorbed = 0;
            for (int i = 0; i < ghostCount; i++)
            {
                float angle = (i / (float)ghostCount) * Mathf.PI * 2f;
                Vector3 position = car.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(6f, 9f) +
                                   Vector3.down * Random.Range(3f, 6f);
                var ghost = Instantiate(ghostTemplate, position, Quaternion.identity);
                ghost.gameObject.SetActive(true);
                ghost.GiveSoul(player.transform, 2.4f + i * 0.35f, () => absorbed++);
            }

            if (ghostLines != null && ghostLines.Length > 0)
                GameHud.ShowHint(ghostLines[0], 3.5f);

            float wait = 0f;
            while (absorbed < ghostCount && wait < 8f)
            {
                wait += Time.deltaTime;
                yield return null;
            }

            // Вся сила внутри: вспышка
            Vector3 at = player.transform.position + Vector3.up * 1.4f;
            GlowFx.Star(at, 4f, new Color(0.7f, 0.9f, 1f) * 5f, 0.45f, true, 45f);
            GlowFx.Ring(at, Vector3.zero, 0.3f, 4f, new Color(0.7f, 0.9f, 1f) * 3f, 0.5f);
            ScreenFx.Pulse(radial: 0.15f, split: 8f, chromatic: 1f, white: 0.3f, duration: 0.8f, worldCenter: at);
            TopDownCamera.Shake(0.3f);
            if (ghostLines != null && ghostLines.Length > 1)
                GameHud.ShowHint(ghostLines[1], 4.5f);
            yield return new WaitForSeconds(1.6f);
        }

        /// <summary>Плавно доехать до высоты с разгоном и торможением.</summary>
        private IEnumerator MoveTo(float height, float maxSpeed, Action<float> onHeight)
        {
            float velocity = 0f;
            while (_height < height - 0.001f)
            {
                float dt = Time.deltaTime;
                float remaining = height - _height;
                float brake = Mathf.Sqrt(2f * acceleration * remaining);
                velocity = Mathf.MoveTowards(velocity, Mathf.Min(maxSpeed, brake), acceleration * dt);
                velocity = Mathf.Max(velocity, 0.3f);

                SetHeight(Mathf.Min(height, _height + velocity * dt));
                _currentSpeed = velocity;
                onHeight?.Invoke(_height);
                yield return null;
            }

            SetHeight(height);
            _currentSpeed = 0f;
        }

        private void SetHeight(float height)
        {
            _height = height;
            if (car != null)
                car.position = _carBase + Vector3.up * height;
            if (Player != null)
                Player.SyncRide();
        }

        private void ShowLine(int index)
        {
            if (rideLines != null && index >= 0 && index < rideLines.Length && !string.IsNullOrEmpty(rideLines[index]))
                GameHud.ShowHint(rideLines[index], 5f);
        }

        private static IEnumerator FadeFog(float target, float duration)
        {
            float start = RenderSettings.fogDensity;
            float time = 0f;
            while (time < duration)
            {
                time += Time.deltaTime;
                RenderSettings.fogDensity = Mathf.Lerp(start, target, Mathf.SmoothStep(0f, 1f, time / duration));
                yield return null;
            }
            RenderSettings.fogDensity = target;
        }
    }
}
