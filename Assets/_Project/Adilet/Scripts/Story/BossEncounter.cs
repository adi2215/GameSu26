using System.Collections;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Появление босса: игрок входит в зону → ворота за спиной закрываются, всё дрожит,
    /// на полу растёт тень, босс падает сверху. Приземление — максимум эффектов
    /// (радиальный блюр, сплит, моушн-блюр, линза, вспышка). Затем представление в духе Persona: камера резкими
    /// склейками под вспышку показывает босса с разных ракурсов (низко спереди — рёв, сбоку — плашка с именем,
    /// из-за спины героини), потом плавно возвращается к героине — и бой.
    /// После победы: камера держит в кадре героя и босса, пока длится сцена смерти
    /// (у слизня — взрыв и ядро), затем заголовок, дальние ворота открываются, лифт просыпается.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class BossEncounter : MonoBehaviour
    {
        [SerializeField] private BossArena arena;
        [SerializeField] private BossBrain boss;
        [SerializeField] private TestPlayer player;
        [SerializeField] private Gate entryGate;
        [SerializeField] private Gate exitGate;
        [Tooltip("Тень на полу, растущая перед падением (плоский объект).")]
        [SerializeField] private Transform dropShadow;

        [Header("Появление")]
        [SerializeField] private string bossTitle = "СЛИЗЕНЬ";
        [SerializeField] private string bossSubtitle = "Страж Врат";
        [SerializeField] private float warningTime = 1.6f;
        [SerializeField] private float dropHeight = 45f;
        [SerializeField] private float dropDuration = 0.9f;
        [SerializeField] private Color impactColor = new(0.6f, 0.95f, 1f);
        [Tooltip("Представление босса с разных ракурсов (как в Persona). Выключи — короткий заголовок, как раньше.")]
        [SerializeField] private bool showcase = true;

        [Header("Победа")]
        [SerializeField] private string victoryTitle = "ЭТАЖ ПРОЙДЕН";
        [SerializeField] private string victorySubtitle = "Путь наверх открыт";
        [Tooltip("Лифт наверх: проснётся после победы.")]
        [SerializeField] private TowerLift lift;
        [Tooltip("Призраки в этом радиусе от босса освобождаются после победы.")]
        [SerializeField] private float releaseRadius = 30f;
        [Tooltip("Сколько ждать сцену смерти босса, если она зависла.")]
        [SerializeField] private float maxDeathSequenceTime = 8f;

        private BoxCollider _zone;
        private bool _started;

        private void Awake()
        {
            _zone = GetComponent<BoxCollider>();
            _zone.isTrigger = true;

            if (boss != null)
                boss.gameObject.SetActive(false);
            if (dropShadow != null)
                dropShadow.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (arena != null)
                arena.Defeated += OnVictory;
        }

        private void OnDisable()
        {
            if (arena != null)
                arena.Defeated -= OnVictory;
        }

        private void Update()
        {
            if (_started || player == null || boss == null)
                return;

            if (_zone.bounds.Contains(player.transform.position + Vector3.up * 0.5f))
                StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            _started = true;
            if (entryGate != null)
                entryGate.Close();

            player.InputEnabled = false;
            GameHud.SetLetterbox(true);

            Vector3 landing = boss.transform.position;

            // Предупреждение: растущая тень, дрожь, пыль сыплется
            if (dropShadow != null)
            {
                dropShadow.gameObject.SetActive(true);
                dropShadow.position = landing + Vector3.up * 0.03f;
            }

            float time = 0f;
            while (time < warningTime)
            {
                time += Time.deltaTime;
                float k = Mathf.Clamp01(time / warningTime);
                if (dropShadow != null)
                {
                    float size = Mathf.Lerp(0.5f, 7f, k * k);
                    dropShadow.localScale = new Vector3(size, size, 1f);
                }

                TopDownCamera.Shake(1.2f * k * Time.deltaTime);
                if (Random.value < 0.3f)
                {
                    Vector2 offset = Random.insideUnitCircle * 12f;
                    ImpactVfx.Dust(landing + new Vector3(offset.x, 0f, offset.y), 0.5f, 1);
                }
                yield return null;
            }

            // Падение
            boss.gameObject.SetActive(true);
            boss.BeginFlight();
            time = 0f;
            while (time < dropDuration)
            {
                time += Time.deltaTime;
                float k = Mathf.Clamp01(time / dropDuration);
                boss.SetFlightPosition(landing + Vector3.up * (dropHeight * (1f - k * k)));
                yield return null;
            }
            boss.SetFlightPosition(landing);
            boss.EndFlight();

            if (dropShadow != null)
                dropShadow.gameObject.SetActive(false);

            // Приземление — все эффекты сразу
            ScreenFx.Pulse(radial: 0.3f, split: 16f, chromatic: 1f, motion: 1f, lens: -0.6f, white: 0.5f,
                duration: 1.3f, worldCenter: landing);
            HitFlashVolume.PulseAll(1f);
            TopDownCamera.Shake(1f);
            ImpactVfx.Ring(landing, 5f, 0.8f);
            ImpactVfx.Ring(landing, 9f, 0.4f);
            ImpactVfx.Dust(landing, 6f, 40);
            ImpactVfx.Hit(landing + Vector3.up * 2f, Vector3.up, impactColor, 40);

            var slime = boss.GetComponent<SlimeController>();
            if (slime != null)
                slime.OnLanded(1.8f);

            Vector3 away = player.transform.position - landing;
            away.y = 0f;
            if (away.magnitude < 12f && away.sqrMagnitude > 0.01f)
                player.Launch(away.normalized * 10f + Vector3.up * 6f, 0.3f);

            if (showcase)
            {
                yield return new WaitForSeconds(0.5f);
                yield return Showcase(landing, slime);
            }
            else
            {
                yield return new WaitForSeconds(0.7f);
                GameHud.ShowTitle(bossTitle, bossSubtitle, 3.5f);
                if (slime != null)
                    slime.Roar();
                yield return new WaitForSeconds(2.2f);
            }
            GameHud.SetLetterbox(false);
            player.InputEnabled = true;

            if (arena != null)
            {
                arena.AutoStart = true;
                arena.StartFight();
            }
            else
            {
                boss.StartFight();
            }
        }

        /// <summary>Представление босса: три плана со склейками под вспышку, плашка с именем, возврат к героине.</summary>
        private IEnumerator Showcase(Vector3 landing, SlimeController slime)
        {
            // Камера смотрит на босса со стороны героини
            Vector3 toPlayer = player.transform.position - landing;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.01f)
                toPlayer = boss.transform.forward;
            toPlayer.Normalize();
            float faceYaw = Mathf.Atan2(-toPlayer.x, -toPlayer.z) * Mathf.Rad2Deg;

            var bossFocus = new GameObject("Showcase_Boss").transform;
            var middleFocus = new GameObject("Showcase_Middle").transform;
            UpdateFocus(bossFocus, middleFocus);

            // 1. Низко спереди, близко — рёв
            Cut();
            TopDownCamera.CutToShot(pitch: 4f, distance: 9.5f, yaw: faceYaw + 20f, yawDrift: -8f, fov: 40f,
                focus: bossFocus, focusOffset: Vector3.up * 2.8f, sharpness: 1.2f);
            if (slime != null)
                slime.Roar();
            yield return Hold(1.3f, bossFocus, middleFocus);

            // 2. Сбоку, медленный облёт — плашка с именем
            Cut();
            TopDownCamera.CutToShot(pitch: 15f, distance: 15f, yaw: faceYaw + 100f, yawDrift: 10f, fov: 46f,
                focus: bossFocus, focusOffset: Vector3.up * 2.2f, sharpness: 1.2f);
            GameHud.ShowBossCard(bossTitle, bossSubtitle, 2.9f);
            yield return Hold(1.7f, bossFocus, middleFocus);

            // 3. Из-за спины героини — на босса
            Cut();
            Vector3 between = boss.transform.position - player.transform.position;
            between.y = 0f;
            TopDownCamera.CutToShot(pitch: 22f, distance: between.magnitude * 0.5f + 10f, yaw: faceYaw - 14f, yawDrift: 4f,
                fov: 50f, focus: middleFocus, focusOffset: Vector3.up * 1.6f, sharpness: 1.2f);
            yield return Hold(1.4f, bossFocus, middleFocus);

            // Плавно назад к героине
            TopDownCamera.ClearShot(2.2f);
            yield return new WaitForSecondsRealtime(0.6f);
            Destroy(bossFocus.gameObject);
            Destroy(middleFocus.gameObject);
        }

        private IEnumerator Hold(float seconds, Transform bossFocus, Transform middleFocus)
        {
            float time = 0f;
            while (time < seconds)
            {
                time += Time.unscaledDeltaTime;
                UpdateFocus(bossFocus, middleFocus);
                yield return null;
            }
        }

        private void UpdateFocus(Transform bossFocus, Transform middleFocus)
        {
            bossFocus.position = boss.transform.position;
            middleFocus.position = Vector3.Lerp(player.transform.position, boss.transform.position, 0.5f);
        }

        /// <summary>Склейка: короткая вспышка со сплитом прячет смену плана.</summary>
        private static void Cut()
        {
            ScreenFx.Pulse(split: 14f, chromatic: 1f, white: 0.6f, duration: 0.2f);
            TopDownCamera.Shake(0.15f);
        }

        private void OnVictory()
        {
            StartCoroutine(VictoryRoutine());
        }

        private IEnumerator VictoryRoutine()
        {
            // Катсцена: управление выключено, камера держит героя и босса
            player.InputEnabled = false;
            player.Health.Invulnerable = true;
            GameHud.SetLetterbox(true);

            var focus = new GameObject("VictoryFocus").transform;
            focus.position = boss.transform.position;
            TopDownCamera.PlayShot(pitch: 34f, distance: 24f, focus: focus, focusOffset: Vector3.up * 1.5f, sharpness: 2f);

            var slime = boss.GetComponent<SlimeController>();
            float time = 0f;
            float limit = slime != null ? maxDeathSequenceTime : 1.2f;
            while (time < limit && (slime == null || !slime.DeathFinished))
            {
                time += Time.unscaledDeltaTime;
                Vector3 a = boss.transform.position;
                Vector3 b = player.transform.position;
                focus.position = Vector3.Lerp(a, b, 0.5f);
                yield return null;
            }

            Destroy(focus.gameObject);
            TopDownCamera.ClearShot(1.5f);
            GameHud.SetLetterbox(false);
            player.InputEnabled = true;
            player.Health.Invulnerable = false;

            ScreenFx.Pulse(radial: 0.15f, white: 0.6f, duration: 1.5f);
            GameHud.ShowTitle(victoryTitle, victorySubtitle, 4f);
            if (exitGate != null)
                exitGate.Open();

            // Души, которых держал Страж, свободны: взлетают и тают
            Ghost.ReleaseAll(boss.transform.position, releaseRadius);

            yield return new WaitForSeconds(1.2f);
            if (lift != null)
                lift.Unlock();
        }
    }
}
