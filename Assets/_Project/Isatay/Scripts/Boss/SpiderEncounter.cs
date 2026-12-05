using System.Collections;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Встреча с Инкубатором на арене этажа 2. Героиня входит в зону → врата Стража за спиной
    /// закрываются, сверху по нити спускается паук (лапы поджаты), зависает, обрывает нить и падает,
    /// встаёт на дыбы — заголовок, бой (Adilet.BossArena: полоса здоровья, сброс при гибели героини).
    /// Победа: камера держит паука, пока он оседает и соты лопаются — души вылетают на свободу;
    /// потом заголовок и врата открываются.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class SpiderEncounter : MonoBehaviour
    {
        [SerializeField] private BossArena arena;
        [SerializeField] private BossBrain boss;
        [SerializeField] private SpiderBoss spider;
        [SerializeField] private TestPlayer player;
        [SerializeField] private Gate entryGate;
        [Tooltip("Где паук приземлится (обычно центр арены).")]
        [SerializeField] private Transform landing;
        [SerializeField] private Material threadMaterial;

        [Header("Появление")]
        [SerializeField] private string bossTitle = "АРАХНИД-ИНКУБАТОР";
        [SerializeField] private string bossSubtitle = "Тюремщик душ";
        [SerializeField] private float descendHeight = 32f;
        [SerializeField] private float descendTime = 3.2f;
        [SerializeField] private float hangHeight = 3f;
        [Tooltip("Представление босса с разных ракурсов, как у Слизня на этаже 1 (Persona). Выключи — короткий заголовок.")]
        [SerializeField] private bool showcase = true;

        [Header("Победа")]
        [SerializeField] private string victoryTitle = "ДУШИ СВОБОДНЫ";
        [SerializeField] private string victorySubtitle = "Арахнид-инкубатор пал";
        [SerializeField] private float maxDeathSequenceTime = 10f;

        public bool Started => _started;
        public bool Won { get; private set; }

        private BoxCollider _zone;
        private bool _started;
        private LineRenderer _thread;

        private void Awake()
        {
            _zone = GetComponent<BoxCollider>();
            _zone.isTrigger = true;
            if (boss != null)
                boss.gameObject.SetActive(false);

            var go = new GameObject("SpiderThread");
            go.transform.SetParent(transform, false);
            _thread = go.AddComponent<LineRenderer>();
            _thread.positionCount = 2;
            _thread.widthMultiplier = 0.09f;
            _thread.sharedMaterial = threadMaterial;
            _thread.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _thread.enabled = false;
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

        /// <summary>Начать встречу сразу (отладка).</summary>
        public void Begin()
        {
            if (!_started)
                StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            _started = true;
            if (entryGate != null)
                entryGate.Close();
            player.InputEnabled = false;
            GameHud.SetLetterbox(true);

            Vector3 land = landing != null ? landing.position : boss.transform.position;
            Quaternion facing = boss.transform.rotation;
            Vector3 toPlayer = player.transform.position - land;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.01f)
                facing = Quaternion.LookRotation(toPlayer);

            var focus = new GameObject("SpiderIntroFocus").transform;
            focus.position = land + Vector3.up * descendHeight * 0.5f;
            int shot = TopDownCamera.PlayShot(pitch: 30f, distance: 30f, focus: focus, focusOffset: Vector3.up * 2f, sharpness: 2.5f);

            // Сверху — пыль и дрожь: что-то спускается
            float time = 0f;
            while (time < 0.9f)
            {
                time += Time.deltaTime;
                TopDownCamera.Shake(0.5f * Time.deltaTime);
                if (Random.value < 0.25f)
                {
                    Vector2 o = Random.insideUnitCircle * 9f;
                    ImpactVfx.Dust(land + new Vector3(o.x, 0f, o.y), 0.4f, 1);
                }
                yield return null;
            }

            // Спуск на нити: быстро, потом всё медленнее, покачиваясь и поворачиваясь к героине
            boss.gameObject.SetActive(true);
            boss.BeginFlight();
            boss.transform.rotation = facing * Quaternion.Euler(0f, 160f, 0f);
            _thread.enabled = true;
            Vector3 top = land + Vector3.up * (descendHeight + 25f);
            time = 0f;
            while (time < descendTime)
            {
                time += Time.deltaTime;
                float k = Mathf.Clamp01(time / descendTime);
                float e = 1f - Mathf.Pow(1f - k, 3f);
                Vector3 sway = new Vector3(Mathf.Sin(time * 1.7f), 0f, Mathf.Cos(time * 1.3f)) * (0.6f * (1f - k));
                Vector3 pos = land + Vector3.up * Mathf.Lerp(descendHeight, hangHeight, e) + sway;
                boss.SetFlightPosition(pos);
                boss.transform.rotation = Quaternion.Slerp(boss.transform.rotation, facing, Time.deltaTime * 1.2f);
                focus.position = Vector3.Lerp(focus.position, pos, Time.deltaTime * 3f);
                DrawThread(top);
                yield return null;
            }

            // Висит и смотрит — затем обрывает нить и падает
            time = 0f;
            while (time < 0.7f)
            {
                time += Time.deltaTime;
                boss.transform.rotation = Quaternion.Slerp(boss.transform.rotation, facing, Time.deltaTime * 4f);
                boss.SetFlightPosition(land + Vector3.up * (hangHeight + Mathf.Sin(time * 6f) * 0.08f));
                DrawThread(top);
                yield return null;
            }
            boss.transform.rotation = facing;
            _thread.enabled = false;
            GlowFx.Star(boss.transform.position + Vector3.up * 5f, 1.2f, Color.white * 2f, 0.25f);
            GameAudio.Play(Sfx.SwordFall, boss.transform.position, 1f, 0.8f);

            time = 0f;
            const float drop = 0.28f;
            while (time < drop)
            {
                time += Time.deltaTime;
                float k = Mathf.Clamp01(time / drop);
                boss.SetFlightPosition(land + Vector3.up * (hangHeight * (1f - k * k)));
                yield return null;
            }
            boss.SetFlightPosition(land);
            boss.EndFlight();

            ScreenFx.Pulse(radial: 0.25f, split: 10f, chromatic: 0.8f, motion: 0.6f, white: 0.3f, duration: 1.1f, worldCenter: land);
            HitFlashVolume.PulseAll(0.8f);
            TopDownCamera.Shake(0.9f);
            GameAudio.Play(Sfx.RamImpact, land, 1f, 0.75f);
            ImpactVfx.Ring(land, 6f, 0.7f);
            ImpactVfx.Ring(land, 10f, 0.3f);
            ImpactVfx.Dust(land, 6f, 36);

            Vector3 away = player.transform.position - land;
            away.y = 0f;
            if (away.magnitude < 9f && away.sqrMagnitude > 0.01f)
                player.Launch(away.normalized * 9f + Vector3.up * 5f, 0.3f);

            focus.position = land;
            if (showcase)
            {
                yield return new WaitForSeconds(0.5f);
                Destroy(focus.gameObject);
                yield return Showcase(land);
            }
            else
            {
                yield return new WaitForSeconds(0.6f);
                if (spider != null)
                    spider.Roar(2.2f);
                GameHud.ShowTitle(bossTitle, bossSubtitle, 3.5f);
                yield return new WaitForSeconds(2.4f);
                TopDownCamera.ClearShot(1.5f, shot);
                Destroy(focus.gameObject);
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

        /// <summary>
        /// Представление в духе Persona (как Adilet.BossEncounter у Слизня): три плана со склейками под вспышку —
        /// низко спереди (паук встаёт на дыбы и ревёт), сбоку с облётом (плашка с именем), из-за спины героини.
        /// Паук крупнее слизня — планы дальше и выше.
        /// </summary>
        private IEnumerator Showcase(Vector3 land)
        {
            Vector3 toPlayer = player.transform.position - land;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.01f)
                toPlayer = boss.transform.forward;
            toPlayer.Normalize();
            float faceYaw = Mathf.Atan2(-toPlayer.x, -toPlayer.z) * Mathf.Rad2Deg;

            var bossFocus = new GameObject("Showcase_Boss").transform;
            var middleFocus = new GameObject("Showcase_Middle").transform;
            UpdateFocus(bossFocus, middleFocus);

            // 1. Низко спереди — рёв
            Cut();
            TopDownCamera.CutToShot(pitch: 6f, distance: 13f, yaw: faceYaw + 22f, yawDrift: -8f, fov: 42f,
                focus: bossFocus, focusOffset: Vector3.up * 3.6f, sharpness: 1.2f);
            if (spider != null)
                spider.Roar(1.8f);
            yield return Hold(1.5f, bossFocus, middleFocus);

            // 2. Сбоку, медленный облёт — плашка с именем
            Cut();
            TopDownCamera.CutToShot(pitch: 16f, distance: 19f, yaw: faceYaw + 100f, yawDrift: 10f, fov: 46f,
                focus: bossFocus, focusOffset: Vector3.up * 2.8f, sharpness: 1.2f);
            GameHud.ShowBossCard(bossTitle, bossSubtitle, 2.9f);
            yield return Hold(1.8f, bossFocus, middleFocus);

            // 3. Сверху из-за плеча героини — на паука (круто сверху: за спиной у неё закрытые врата логова)
            Cut();
            Vector3 between = boss.transform.position - player.transform.position;
            between.y = 0f;
            float overShoulder = Mathf.Clamp(between.magnitude * 0.6f + 11f, 16f, 24f);
            TopDownCamera.CutToShot(pitch: 58f, distance: overShoulder, yaw: faceYaw - 20f, yawDrift: 4f,
                fov: 56f, focus: middleFocus, focusOffset: Vector3.up * 1.5f, sharpness: 1.2f);
            yield return Hold(1.4f, bossFocus, middleFocus);

            // Плавно назад к героине
            TopDownCamera.ClearShot(2.2f);
            yield return new WaitForSecondsRealtime(0.6f);
            Destroy(bossFocus.gameObject);
            Destroy(middleFocus.gameObject);
        }

        private IEnumerator Hold(float seconds, Transform bossFocus, Transform middleFocus)
        {
            for (float time = 0f; time < seconds; time += Time.unscaledDeltaTime)
            {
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

        private void DrawThread(Vector3 top)
        {
            Vector3 anchor = spider != null ? spider.AbdomenCenter + Vector3.up * 1.6f : boss.transform.position + Vector3.up * 4f;
            _thread.SetPosition(0, top);
            _thread.SetPosition(1, anchor);
        }

        private void OnVictory()
        {
            if (!Won)
                StartCoroutine(VictoryRoutine());
        }

        private IEnumerator VictoryRoutine()
        {
            Won = true;
            player.InputEnabled = false;
            player.Health.Invulnerable = true;
            GameHud.SetLetterbox(true);

            var focus = new GameObject("SpiderVictoryFocus").transform;
            focus.position = boss.transform.position;
            int shot = TopDownCamera.PlayShot(pitch: 36f, distance: 26f, focus: focus, focusOffset: Vector3.up * 2.5f, sharpness: 2f);

            float time = 0f;
            while (time < maxDeathSequenceTime && (spider == null || !spider.DeathFinished))
            {
                time += Time.unscaledDeltaTime;
                // Сначала — паук, потом камера чуть поднимается вслед за душами
                focus.position = Vector3.Lerp(focus.position, boss.transform.position + Vector3.up * Mathf.Min(time, 4f) * 0.6f,
                    Time.unscaledDeltaTime * 2f);
                yield return null;
            }

            TopDownCamera.ClearShot(1.5f, shot);
            Destroy(focus.gameObject);
            GameHud.SetLetterbox(false);
            player.InputEnabled = true;
            player.Health.Invulnerable = false;

            ScreenFx.Pulse(radial: 0.12f, white: 0.15f, duration: 1.2f);
            GameHud.ShowTitle(victoryTitle, victorySubtitle, 4f);
            if (entryGate != null)
                entryGate.Open();
        }
    }
}
