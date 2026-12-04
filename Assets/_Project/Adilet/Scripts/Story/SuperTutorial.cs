using System.Collections;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Обучение супер-атаке (один раз за запуск игры). Пока не изучена — Q не работает и полоски нет.
    /// В бою со Стражем: когда Вела снесла ему damageTrigger урона (по умолчанию 20), он не посреди удара,
    /// а Вела свободна — время почти останавливается, камера отъезжает,
    /// Вела говорит реплику, посреди экрана — «НАЖМИ Q». Пока не нажмёшь — работает только Q.
    /// Нажал — время возвращается, лазер наводится прямо на босса.
    /// Не нажал за autoFireAfter секунд — выстрел сам (один раз), урок засчитан.
    /// </summary>
    public class SuperTutorial : MonoBehaviour
    {
        [SerializeField] private TestPlayer player;
        [SerializeField] private BossBrain boss;
        [Tooltip("Пусто — возьмётся с героини.")]
        [SerializeField] private VelaSuperLaser laser;

        [Header("Когда")]
        [Tooltip("Урок начнётся, когда Вела нанесёт боссу столько урона.")]
        [SerializeField] private float damageTrigger = 20f;
        [Tooltip("Запасной вариант: начать, если бой идёт столько секунд, а урона всё нет. 0 — не использовать.")]
        [SerializeField] private float timeTrigger = 0f;

        [Header("Сцена")]
        [SerializeField, Range(0.01f, 0.5f)] private float slowTimeScale = 0.06f;
        [Tooltip("Если Q не нажата за столько секунд (реального времени) — выстрел сам, один раз.")]
        [SerializeField] private float autoFireAfter = 8f;
        [SerializeField] private string line = "В пушке проснулась сила… Сейчас!";
        [SerializeField] private string promptTitle = "СУПЕР-АТАКА";
        [SerializeField] private string promptText = "Нажми Q!";
        [SerializeField] private string afterHint = "Q — супер-атака. Перезаряжается несколько секунд";

        /// <summary>Пройден ли урок (за запуск игры: перезапуск боя и этажа его не повторяет).</summary>
        public static bool Completed { get; private set; }

        private bool _running;
        private float _fightTime;

        private void Start()
        {
            if (laser == null && player != null)
                laser = player.GetComponent<VelaSuperLaser>();
            if (laser != null && !Completed)
                laser.Locked = true;
        }

        private void OnDisable()
        {
            if (_running)
            {
                Time.timeScale = 1f;
                GameHud.HideKeyPrompt();
            }
        }

        private void Update()
        {
            if (Completed || _running || laser == null || player == null || boss == null)
                return;
            if (!boss.gameObject.activeInHierarchy || !boss.FightStarted || boss.IsDead)
            {
                _fightTime = 0f;
                return;
            }

            _fightTime += Time.deltaTime;
            float dealt = boss.Health != null ? boss.Health.Max - boss.Health.Current : 0f;
            bool due = dealt >= damageTrigger || (timeTrigger > 0f && _fightTime >= timeTrigger);
            if (!due)
                return;

            // Не посреди удара босса и когда Вела свободна
            if (boss.StateName != "Chase" || !player.IsFree || !player.InputEnabled || player.IsDashing)
                return;

            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            _running = true;
            laser.Locked = false;
            laser.IgnoreCameraShots = true;
            laser.AimTarget = boss.transform;

            // На время урока — только Q
            player.AttacksLocked = true;
            player.DashLocked = true;
            player.MoveSpeedMultiplier = 0f;
            player.Health.Invulnerable = true;

            // Время почти останавливается, камера отъезжает и держит обоих
            var focus = new GameObject("SuperTutorial_Focus").transform;
            focus.position = Vector3.Lerp(player.transform.position, boss.transform.position, 0.5f);
            int shot = TopDownCamera.PlayShot(pitch: 42f, distance: 22f, focus: focus, focusOffset: Vector3.up, sharpness: 3f);
            ScreenFx.Pulse(radial: 0.15f, split: 10f, chromatic: 1f, lens: 0.3f, duration: 0.5f,
                worldCenter: player.transform.position);
            HitFlashVolume.PulseAll(0.4f);

            float ramp = 0f;
            while (ramp < 0.3f)
            {
                ramp += Time.unscaledDeltaTime;
                Time.timeScale = Mathf.Lerp(1f, slowTimeScale, ramp / 0.3f);
                yield return null;
            }
            Time.timeScale = slowTimeScale;

            HeroPortrait.Say(line, 5f);
            GameHud.ShowKeyPrompt("Q", promptTitle, promptText);

            // Ждём Q; Вела сама поворачивается к боссу
            float waited = 0f;
            bool autoTried = false;
            while (!laser.IsBusy)
            {
                waited += Time.unscaledDeltaTime;
                Vector3 toBoss = boss.transform.position - player.transform.position;
                player.FaceDirection(toBoss, 4000f);
                focus.position = Vector3.Lerp(player.transform.position, boss.transform.position, 0.5f);

                if (!autoTried && waited >= autoFireAfter)
                {
                    autoTried = true;
                    if (!laser.ForceStart())
                        break; // сейчас никак — просто завершаем урок
                }
                yield return null;
            }

            // Нажал (или само) — время возвращается, лазер бьёт в босса
            Time.timeScale = 1f;
            GameHud.HideKeyPrompt();
            TopDownCamera.ClearShot(2f, shot); // если лазер не перехватил камеру своим планом
            Destroy(focus.gameObject);

            while (laser.IsBusy)
                yield return null;

            // Лазер сам возвращает управление; на всякий случай — ещё раз
            player.AttacksLocked = false;
            player.DashLocked = false;
            player.MoveSpeedMultiplier = 1f;
            player.Health.Invulnerable = false;
            laser.AimTarget = null;
            laser.IgnoreCameraShots = false;

            Completed = true;
            _running = false;
            if (!string.IsNullOrEmpty(afterHint))
                GameHud.ShowHint(afterHint, 5f);
        }
    }
}
