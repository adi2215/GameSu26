using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Adilet
{
    /// <summary>
    /// Финал игры на этаже 3 Исатая (сцена Isatay_Floor03). Файлы Исатая не трогаем: финал — наш префаб
    /// (Resources/Adilet/Floor03Finale, собирает Tools → Adilet → Build Floor 03 Finale), он сам появляется в сцене этажа 3
    /// при её загрузке (и при бесшовном подъёме с этажа 2). На время игры прячет у Исатая заглушку логова («Продолжение следует»)
    /// и северную панель стены яруса — вместо неё наша такая же, но с проёмом (материал берётся у его панели).
    ///   1) За северными вратами (после головоломки со светом) — мост через проём в стене наружу, к круглой парящей арене
    ///      под открытым небом (как в прото-сцене) и Серафим (AngelBoss): крестовый дождь.
    ///   2) Победа → с неба опускается круг-лифт; встала на него — он летит вверх и к Башне, камера делает полный круг
    ///      (видно всё вокруг) и в конце смотрит на следующую дверь — в верхнюю часть Башни, на балконе.
    ///   3) Балкон: Вела идёт к огромной двери, створки распахиваются внутрь, из проёма бьёт свет, Вела входит в Башню
    ///      и исчезает в свету; с вершины Башни встаёт огромный крест света.
    ///   4) Камера улетает очень далеко — Башня целиком (внизу проявляется её тело), и финальный экран: души, время, дары,
    ///      «Главное меню» / «Выйти из игры» (EndingScreen).
    /// </summary>
    public class Floor03Finale : MonoBehaviour
    {
        public const string FloorSceneName = "Isatay_Floor03";
        public const string ResourcePath = "Adilet/Floor03Finale";

        [Header("Бой")]
        [SerializeField] private AngelBoss boss;
        [Tooltip("Объекты этажа Исатая, которые прячутся на время игры: заглушка логова с FloorExit и северная панель стены " +
                 "(«Родитель/Имя» — точнее).")]
        [SerializeField] private string[] hideOnFloor = { "Lair_Placeholder", "TierWall/Wall_0" };
        [Tooltip("Чей материал взять для нашей стены с проёмом (панель стены Исатая).")]
        [SerializeField] private string wallMaterialSource = "TierWall/Wall_0";
        [SerializeField] private Renderer[] matchWallMaterial;

        [Header("Лифт под открытым небом")]
        [SerializeField] private Transform liftCar;
        [SerializeField] private Collider liftFloor;
        [SerializeField] private Vector3 liftBottom = new(0f, 175.04f, 95f);
        [SerializeField] private Vector3 liftTop = new(0f, 262f, 55.5f);
        [Tooltip("Откуда круг опускается на арену.")]
        [SerializeField] private Vector3 descendFrom = new(0f, 305f, 95f);
        [SerializeField] private float liftRadius = 3f;
        [SerializeField] private float descendTime = 4.5f;
        [SerializeField] private float rideTime = 14f;
        [Tooltip("Доля подъёма, к которой круг уже над причалом; дальше идёт строго вверх — въезжает в кольцо причала снизу.")]
        [SerializeField, Range(0.5f, 1f)] private float approachAt = 0.9f;
        [Tooltip("Камера во время подъёма: с какого поворота начинает и сколько градусов облетает (360 — полный круг, " +
                 "в конце снова смотрит на Башню и дверь).")]
        [SerializeField] private float rideCameraYaw = 180f;
        [SerializeField] private float rideCameraTurn = 360f;
        [SerializeField] private float rideCameraDistance = 30f;

        [Header("Вершина")]
        [SerializeField] private Transform walkPoint;
        [SerializeField] private Transform standPoint;
        [Tooltip("Куда Вела уходит в Башню — за светящийся проём.")]
        [SerializeField] private Transform enterPoint;
        [SerializeField] private Transform leftHinge, rightHinge;
        [SerializeField] private float leftOpenAngle = 105f;
        [SerializeField] private float rightOpenAngle = -105f;
        [SerializeField] private GameObject doorLight;
        [Tooltip("Свет из двери на полу: опора у порога, растягивается к героине по Z.")]
        [SerializeField] private Transform lightSpill;
        [SerializeField] private Transform doorCenter;
        [Tooltip("Вершина Башни — оттуда встаёт огромный крест света.")]
        [SerializeField] private Transform crownTop;
        [Tooltip("Лучи света из проёма (DoorRays): размер проёма и цвет")]
        [SerializeField] private Vector2 rayDoorSize = new(11.5f, 19f);
        [ColorUsage(false, true)]
        [SerializeField] private Color rayColor = new(2f, 1.7f, 1.2f, 1f);
        [SerializeField] private float doorOpenTime = 2.8f;
        [Tooltip("Верх Башни с балконом и дверью — появляется после победы (пока идёт этаж, не отбрасывает тень на ярус)")]
        [SerializeField] private GameObject upperTower;
        [SerializeField] private Material glowMaterial;

        [Header("Общий план")]
        [Tooltip("Тело Башни ниже яруса — включается только в финальном плане.")]
        [SerializeField] private GameObject towerShell;
        [SerializeField] private Vector3 vistaPosition = new(-330f, 340f, 1080f);
        [SerializeField] private Vector3 vistaLookAt = new(0f, 215f, 0f);
        [SerializeField] private float vistaFov = 34f;
        [SerializeField] private float vistaFogDensity = 0.00042f;
        [SerializeField] private float pullBackTime = 18f;
        [SerializeField] private EndingScreen ending;

        [Header("Проверка (только в редакторе и Development Build)")]
        [Tooltip("F6 — к арене Серафима, F7 — победить Серафима (сразу лифт), F8 — сразу на балкон к двери (катсцена и конец)")]
        [SerializeField] private bool debugKeys = true;
        [SerializeField] private Vector3 debugArenaPoint = new(0f, 175.2f, 66f);

        private enum Stage { Fight, LiftComing, LiftReady, Riding, Summit, Ending }

        private Stage _stage = Stage.Fight;
        private TestPlayer _player;
        private float _spillLength = 12f;
        private DoorRays _rays;

        // =====================================================================
        // Появление в сцене этажа 3
        // =====================================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                TrySpawn(SceneManager.GetSceneAt(i));
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TrySpawn(scene);

        private static void TrySpawn(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.name != FloorSceneName)
                return;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponent<Floor03Finale>() != null)
                    return;

            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null)
            {
                Debug.LogWarning("[Adilet] Финала этажа 3 нет (Resources/" + ResourcePath + ") — собери: Tools → Adilet → Build Floor 03 Finale.");
                return;
            }
            var instance = Instantiate(prefab);
            instance.name = "Floor03Finale (Adilet)";
            SceneManager.MoveGameObjectToScene(instance, scene);
        }

        // =====================================================================
        // Жизненный цикл
        // =====================================================================

        private void Start()
        {
            HideFloorPlaceholders();
            if (liftCar != null)
                liftCar.gameObject.SetActive(false);
            if (doorLight != null)
                doorLight.SetActive(false);
            if (towerShell != null)
                towerShell.SetActive(false);
            if (upperTower != null)
                upperTower.SetActive(false);
            if (lightSpill != null)
            {
                _spillLength = Mathf.Max(0.1f, lightSpill.localScale.z);
                SetSpill(0f);
            }
            if (boss != null)
                boss.Defeated += OnBossDefeated;
        }

        private void OnDestroy()
        {
            if (boss != null)
                boss.Defeated -= OnBossDefeated;
        }

        /// <summary>
        /// Спрятать у Исатая заглушку логова и северную панель стены (только на время игры, его сцена и файлы не меняются);
        /// нашей стене с проёмом — материал его панели.
        /// </summary>
        private void HideFloorPlaceholders()
        {
            var scene = gameObject.scene;
            if (!scene.IsValid())
                return;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == gameObject)
                    continue;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!string.IsNullOrEmpty(wallMaterialSource) && Matches(t, wallMaterialSource) &&
                        t.TryGetComponent(out Renderer source) && source.sharedMaterial != null && matchWallMaterial != null)
                        foreach (var target in matchWallMaterial)
                            if (target != null)
                                target.sharedMaterial = source.sharedMaterial;
                    foreach (var path in hideOnFloor)
                        if (Matches(t, path))
                            t.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>Совпадает ли объект с «Имя» или «Родитель/Имя».</summary>
        private static bool Matches(Transform t, string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            var parts = path.Split('/');
            var current = t;
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                if (current == null || current.name != parts[i])
                    return false;
                current = current.parent;
            }
            return true;
        }

        private void Update()
        {
            DebugKeys();
            if (_stage != Stage.LiftReady || liftCar == null)
                return;
            if (_player == null)
                _player = FindAnyObjectByType<TestPlayer>();
            if (_player == null || !_player.IsFree || !_player.InputEnabled)
                return;

            Vector3 d = _player.transform.position - liftCar.position;
            if (new Vector2(d.x, d.z).magnitude < liftRadius && Mathf.Abs(d.y) < 1.5f)
                StartCoroutine(Ride());
        }

        // =====================================================================
        // Проверка: F6 / F7 / F8
        // =====================================================================

        private void DebugKeys()
        {
            var keyboard = Keyboard.current;
            if (!debugKeys || keyboard == null || !(Application.isEditor || Debug.isDebugBuild) || MainMenu.IsOpen || MainMenu.IsPaused)
                return;
            if (_player == null)
                _player = FindAnyObjectByType<TestPlayer>();
            if (_player == null)
                return;

            // F6 — на мост перед ареной (головоломку можно не проходить)
            if (keyboard.f6Key.wasPressedThisFrame && _stage == Stage.Fight)
            {
                _player.Teleport(debugArenaPoint, Quaternion.identity);
                GameHud.ShowHint("Проверка: F7 — победить Серафима, F8 — сразу к двери", 5f);
            }

            // F7 — Серафим повержен → лифт
            if (keyboard.f7Key.wasPressedThisFrame && _stage == Stage.Fight && boss != null && !boss.IsDead &&
                boss.TryGetComponent(out Health health))
            {
                if (Flat(_player.transform.position - boss.transform.position).magnitude > 30f)
                    _player.Teleport(debugArenaPoint, Quaternion.identity);
                health.Invulnerable = false;
                health.TakeDamage(new DamageInfo(health.Current + 1f, null, Team.Player, boss.transform.position + Vector3.up * 4f, Vector3.down));
            }

            // F8 — сразу на балкон: дверь, свет, общий план, финальный экран
            if (keyboard.f8Key.wasPressedThisFrame && (_stage == Stage.Fight || _stage == Stage.LiftComing || _stage == Stage.LiftReady))
            {
                StopAllCoroutines();
                if (upperTower != null)
                    upperTower.SetActive(true);
                if (boss != null && !boss.IsDead)
                    boss.gameObject.SetActive(false);
                if (liftCar != null)
                {
                    liftCar.gameObject.SetActive(true);
                    liftCar.position = liftTop;
                    if (liftFloor != null)
                        liftFloor.enabled = true;
                }
                GameHud.ClearHint();
                _player.InputEnabled = false;
                _player.Teleport(liftTop + Vector3.up * 0.1f, Quaternion.Euler(0f, 180f, 0f));
                StartCoroutine(Summit());
            }
        }

        // =====================================================================
        // Победа → лифт с неба
        // =====================================================================

        private void OnBossDefeated() => StartCoroutine(LiftArrives());

        private IEnumerator LiftArrives()
        {
            _stage = Stage.LiftComing;
            yield return new WaitForSeconds(3.5f);
            GameHud.ShowHint("С неба опускается круг света — встань на него", 8f);

            if (upperTower != null)
                upperTower.SetActive(true);
            liftCar.gameObject.SetActive(true);
            if (liftFloor != null)
                liftFloor.enabled = false;
            for (float t = 0f; t < descendTime; t += Time.deltaTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / descendTime);
                liftCar.position = Vector3.Lerp(descendFrom, liftBottom, u);
                yield return null;
            }
            liftCar.position = liftBottom;
            if (liftFloor != null)
                liftFloor.enabled = true;

            GlowFx.Ring(liftBottom + Vector3.up * 0.1f, Vector3.up, 1f, 6.5f, new Color(2.6f, 1.9f, 0.6f), 0.7f, default, true);
            GlowFx.Star(liftBottom + Vector3.up * 1.5f, 3f, new Color(3f, 2.4f, 1f), 0.3f);
            ImpactVfx.Ring(liftBottom, 3.5f, 0.3f);
            TopDownCamera.Shake(0.4f);
            _stage = Stage.LiftReady;
        }

        /// <summary>
        /// Путь подъёма: вверх равномерно, к Башне — плавно, и к доле approachAt круг уже над причалом;
        /// последние метры — строго вверх, в кольцо причала снизу.
        /// </summary>
        private Vector3 RidePath(float t)
        {
            float across = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.01f, approachAt)));
            Vector3 flat = Vector3.Lerp(liftBottom, liftTop, across);
            flat.y = Mathf.Lerp(liftBottom.y, liftTop.y, t);
            return flat;
        }

        private IEnumerator Ride()
        {
            _stage = Stage.Riding;
            _player.InputEnabled = false;
            GameHud.ClearHint();
            // Сначала — в центр круга, потом круг трогается
            yield return WalkTo(liftCar.position, 0.55f, 2.5f);
            GlowFx.Ring(liftCar.position + Vector3.up * 0.1f, Vector3.up, 0.5f, 4.5f, new Color(2.6f, 1.9f, 0.6f), 0.5f, default, true);
            yield return new WaitForSeconds(0.35f);
            _player.AttachTo(liftCar);
            // Полный облёт за время подъёма: видно всё вокруг, в конце камера снова смотрит на Башню и дверь
            int shot = TopDownCamera.PlayShot(22f, rideCameraDistance, rideCameraYaw, rideCameraTurn / Mathf.Max(1f, rideTime), 0f,
                liftCar, Vector3.up * 2f, 0.8f);
            TopDownCamera.Shake(0.3f);
            ScreenFx.Pulse(radial: 0.08f, split: 4f, duration: 0.6f, worldCenter: liftCar.position);
            if (HeroPortrait.Exists)
                HeroPortrait.Say("Наверх… Там, на Башне, — ещё одна дверь.");

            float nextRing = 0.8f;
            for (float t = 0f; t < rideTime; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / rideTime);
                liftCar.position = RidePath(u * u * (3f - 2f * u));
                _player.SyncRide();
                // Кольца света остаются позади — видно, как быстро поднимаемся
                if (t >= nextRing)
                {
                    nextRing += 1.1f;
                    GlowFx.Ring(liftCar.position + Vector3.up * 1.5f, Vector3.up, 4f, 7.5f, new Color(2f, 1.5f, 0.5f), 0.9f);
                }
                yield return null;
            }
            liftCar.position = liftTop;
            _player.SyncRide();
            _player.Detach();
            TopDownCamera.ClearShot(2f, shot);
            yield return Summit();
        }

        // =====================================================================
        // Вершина: дверь и свет
        // =====================================================================

        private IEnumerator Summit()
        {
            _stage = Stage.Summit;
            GameHud.SetLetterbox(true);
            Vector3 toDoor = Flat(doorCenter.position - _player.transform.position);
            float yaw = Mathf.Atan2(toDoor.x, toDoor.z) * Mathf.Rad2Deg;

            // За спиной героини, низко: впереди — дверь в Башню
            TopDownCamera.PlayShot(12f, 12f, yaw, 0f, 46f, null, Vector3.up * 2.5f, 1.2f);
            yield return new WaitForSeconds(0.8f);
            if (HeroPortrait.Exists)
                HeroPortrait.Say("Дверь в Башню… Значит, путь продолжается.");
            yield return WalkTo(walkPoint.position, 0.75f, 6f);
            yield return new WaitForSeconds(0.5f);

            yield return OpenDoor();

            // К порогу — силуэт в свету
            yield return WalkTo(standPoint.position, 0.6f, 5f);
            yield return new WaitForSeconds(0.4f);
            TopDownCamera.PlayShot(6f, 10f, yaw, 0f, 40f, null, Vector3.up * 2.2f, 1.6f);
            yield return new WaitForSeconds(1f);

            // Камера потихоньку уходит назад, а Вела идёт по коридору в свет
            StartCoroutine(PullBack());
            if (enterPoint != null)
                yield return WalkTo(enterPoint.position, 0.6f, 7f);

            // Ушла в свет — над Башней встаёт крест
            if (_player.Visual != null)
                _player.Visual.gameObject.SetActive(false);
            ScreenFx.Pulse(white: 0.5f, split: 6f, chromatic: 0.6f, duration: 1.6f);
            if (doorCenter != null)
                GlowFx.Orb(doorCenter.position, 7f, new Color(3f, 2.7f, 1.9f), 1f);
            if (crownTop != null)
                CrossBlast.Spawn(crownTop.position, 6f, new Color(4f, 3.6f, 2.4f, 1f), new Color(2.4f, 1.6f, 0.6f, 1f), glowMaterial, 90f);
        }

        private IEnumerator WalkTo(Vector3 target, float speed, float timeout)
        {
            for (float t = 0f; t < timeout; t += Time.deltaTime)
            {
                Vector3 d = Flat(target - _player.transform.position);
                if (d.magnitude < 0.35f)
                    break;
                _player.ScriptedMove = d.normalized * speed * Mathf.Clamp01(d.magnitude / 1.5f + 0.35f);
                yield return null;
            }
            _player.ScriptedMove = null;
        }

        private IEnumerator OpenDoor()
        {
            RunStats.Stop();
            TopDownCamera.Shake(0.5f);
            ScreenFx.Pulse(radial: 0.08f, split: 5f, chromatic: 0.6f, duration: 1.2f, worldCenter: doorCenter.position);
            if (doorLight != null)
                doorLight.SetActive(true);

            GlowFx.Orb(doorCenter.position, 5.5f, new Color(3f, 2.8f, 2f), 0.8f);

            // Лучи света из проёма — наружу, на балкон и в небо
            Vector3 outward = standPoint != null ? Flat(standPoint.position - doorCenter.position) : Vector3.forward;
            if (outward.sqrMagnitude < 0.01f)
                outward = Vector3.forward;
            outward.Normalize();
            if (_rays == null)
                _rays = DoorRays.Spawn(doorCenter.position - outward * 1.2f, Quaternion.LookRotation(outward), rayDoorSize, glowMaterial, rayColor);

            float duration = Mathf.Max(0.5f, doorOpenTime);
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / duration);
                if (leftHinge != null) leftHinge.localRotation = Quaternion.Euler(0f, leftOpenAngle * u, 0f);
                if (rightHinge != null) rightHinge.localRotation = Quaternion.Euler(0f, rightOpenAngle * u, 0f);
                SetSpill(u);
                if (_rays != null)
                    _rays.Target = Mathf.Clamp01(t / duration * 1.4f);
                yield return null;
            }
            if (leftHinge != null) leftHinge.localRotation = Quaternion.Euler(0f, leftOpenAngle, 0f);
            if (rightHinge != null) rightHinge.localRotation = Quaternion.Euler(0f, rightOpenAngle, 0f);
            SetSpill(1f);
            if (_rays != null)
                _rays.Target = 1f;
            ScreenFx.Pulse(white: 0.45f, duration: 1.4f);
        }

        private void SetSpill(float k)
        {
            if (lightSpill == null)
                return;
            var scale = lightSpill.localScale;
            scale.z = Mathf.Max(0.001f, _spillLength * k);
            lightSpill.localScale = scale;
        }

        // =====================================================================
        // Общий план и итоги
        // =====================================================================

        private IEnumerator PullBack()
        {
            _stage = Stage.Ending;
            if (towerShell != null)
                towerShell.SetActive(true);

            var camera = Camera.main;
            if (camera == null)
            {
                ShowEnding();
                yield break;
            }
            var follow = camera.GetComponent<TopDownCamera>();
            if (follow != null)
                follow.enabled = false;

            Vector3 startPosition = camera.transform.position;
            Quaternion startRotation = camera.transform.rotation;
            Vector3 startLook = startPosition + startRotation * Vector3.forward * 10f;
            float startFov = camera.fieldOfView;
            float startFog = RenderSettings.fogDensity;
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, 6000f);

            bool shown = false;
            for (float t = 0f; ; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / pullBackTime);
                float e = u < 0.5f ? 4f * u * u * u : 1f - Mathf.Pow(-2f * u + 2f, 3f) * 0.5f;
                // Сначала еле заметно, потом всё быстрее — очень далеко назад и вверх по дуге; потом медленный облёт
                float drift = Mathf.Max(0f, t - pullBackTime) * 0.4f;
                Vector3 vista = vistaLookAt + Quaternion.Euler(0f, drift, 0f) * (vistaPosition - vistaLookAt);
                Vector3 position = Vector3.Lerp(startPosition, vista, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 120f;
                Vector3 look = Vector3.Lerp(startLook, vistaLookAt, Mathf.SmoothStep(0f, 1f, u));
                camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position));
                camera.fieldOfView = Mathf.Lerp(startFov, vistaFov, e);
                RenderSettings.fogDensity = Mathf.Lerp(startFog, vistaFogDensity, e);

                if (!shown && u >= 0.75f)
                {
                    shown = true;
                    ShowEnding();
                }
                yield return null;
            }
        }

        private void ShowEnding()
        {
            GameHud.SetLetterbox(false);
            if (ending != null)
                ending.Show();
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
