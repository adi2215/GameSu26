using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Adilet
{
    /// <summary>
    /// Финал игры на этаже 3 Исатая (сцена Isatay_Floor03). Файлы Исатая не трогаем: финал — наш префаб
    /// (Resources/Adilet/Floor03Finale, собирает Tools → Adilet → Build Floor 03 Finale), он сам появляется в сцене этажа 3
    /// при её загрузке (и при бесшовном подъёме с этажа 2), а заглушку логова Исатая («Продолжение следует») прячет на время игры.
    ///   1) За северными вратами (после головоломки со светом) — круглая арена и Серафим (AngelBoss): крестовый дождь.
    ///   2) Победа → с неба опускается круг-лифт; встала на него — подъём под открытым небом над ярусом, сквозь кольца света.
    ///   3) Вершина: катсцена — Вела идёт к огромной двери, дверь открывается, из неё бьёт свет, над Башней встаёт крест света,
    ///      Вела стоит в проёме, в самом свету.
    ///   4) Камера уходит назад — Башня издалека (внизу проявляется её тело), и финальный экран: души, время, дары,
    ///      «Главное меню» / «Выйти из игры» (EndingScreen).
    /// </summary>
    public class Floor03Finale : MonoBehaviour
    {
        public const string FloorSceneName = "Isatay_Floor03";
        public const string ResourcePath = "Adilet/Floor03Finale";

        [Header("Бой")]
        [SerializeField] private AngelBoss boss;
        [Tooltip("Объекты этажа Исатая, которые прячутся на время игры (заглушка логова с FloorExit «Продолжение следует»).")]
        [SerializeField] private string[] hideOnFloor = { "Lair_Placeholder" };

        [Header("Лифт под открытым небом")]
        [SerializeField] private Transform liftCar;
        [SerializeField] private Collider liftFloor;
        [SerializeField] private Vector3 liftBottom = new(0f, 175.04f, 37.5f);
        [SerializeField] private Vector3 liftTop = new(0f, 262f, 37.5f);
        [SerializeField] private float liftRadius = 3f;
        [SerializeField] private float descendTime = 4.5f;
        [SerializeField] private float rideTime = 13f;

        [Header("Вершина")]
        [SerializeField] private Transform walkPoint;
        [SerializeField] private Transform standPoint;
        [SerializeField] private Transform leftHinge, rightHinge;
        [SerializeField] private GameObject doorLight;
        [Tooltip("Свет из двери на полу: опора у порога, растягивается к героине по Z.")]
        [SerializeField] private Transform lightSpill;
        [SerializeField] private Transform doorCenter;
        [SerializeField] private Material glowMaterial;

        [Header("Общий план")]
        [Tooltip("Тело Башни ниже яруса — включается только в финальном плане.")]
        [SerializeField] private GameObject towerShell;
        [SerializeField] private Vector3 vistaPosition = new(-190f, 245f, -330f);
        [SerializeField] private Vector3 vistaLookAt = new(0f, 205f, 20f);
        [SerializeField] private float vistaFov = 38f;
        [SerializeField] private float vistaFogDensity = 0.0012f;
        [SerializeField] private float pullBackTime = 10f;
        [SerializeField] private EndingScreen ending;

        private enum Stage { Fight, LiftComing, LiftReady, Riding, Summit, Ending }

        private Stage _stage = Stage.Fight;
        private TestPlayer _player;
        private float _spillLength = 12f;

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

        /// <summary>Спрятать заглушку логова Исатая (только на время игры, его сцена и файлы не меняются).</summary>
        private void HideFloorPlaceholders()
        {
            var scene = gameObject.scene;
            if (!scene.IsValid())
                return;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == gameObject)
                    continue;
                foreach (var objectName in hideOnFloor)
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if (t.name == objectName)
                            t.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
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
        // Победа → лифт с неба
        // =====================================================================

        private void OnBossDefeated() => StartCoroutine(LiftArrives());

        private IEnumerator LiftArrives()
        {
            _stage = Stage.LiftComing;
            yield return new WaitForSeconds(3.5f);
            GameHud.ShowHint("С неба опускается круг света — встань на него", 8f);

            liftCar.gameObject.SetActive(true);
            if (liftFloor != null)
                liftFloor.enabled = false;
            Vector3 from = liftTop + Vector3.up * 8f;
            for (float t = 0f; t < descendTime; t += Time.deltaTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / descendTime);
                liftCar.position = Vector3.Lerp(from, liftBottom, u);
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

        private IEnumerator Ride()
        {
            _stage = Stage.Riding;
            _player.InputEnabled = false;
            _player.AttachTo(liftCar);
            GameHud.ClearHint();
            int shot = TopDownCamera.PlayShot(26f, 30f, null, 7f, 0f, liftCar, Vector3.up * 2f, 0.8f);
            TopDownCamera.Shake(0.3f);
            ScreenFx.Pulse(radial: 0.08f, split: 4f, duration: 0.6f, worldCenter: liftCar.position);
            if (HeroPortrait.Exists)
                HeroPortrait.Say("Наверх… к самой вершине Башни.");

            float nextRing = 0.8f;
            for (float t = 0f; t < rideTime; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / rideTime);
                liftCar.position = Vector3.Lerp(liftBottom, liftTop, u * u * (3f - 2f * u));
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

            // За спиной героини, низко: впереди — огромная дверь
            TopDownCamera.PlayShot(12f, 12f, yaw, 0f, 46f, null, Vector3.up * 2.5f, 1.2f);
            yield return new WaitForSeconds(0.8f);
            if (HeroPortrait.Exists)
                HeroPortrait.Say("Дверь… Та самая, о которой говорил Хранитель.");
            yield return WalkTo(walkPoint.position, 0.5f, 8f);
            yield return new WaitForSeconds(0.8f);

            yield return OpenDoor();

            // В самый свет
            yield return WalkTo(standPoint.position, 0.38f, 7f);
            _player.transform.rotation = Quaternion.LookRotation(Flat(doorCenter.position - _player.transform.position).normalized);
            yield return new WaitForSeconds(1f);

            // Силуэт в проёме — низкий план сзади
            TopDownCamera.PlayShot(6f, 10f, yaw, 0f, 40f, null, Vector3.up * 2.2f, 1.6f);
            yield return new WaitForSeconds(2.8f);
            yield return PullBack();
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

            // Над Башней встаёт крест света
            Vector3 floor = new(doorCenter.position.x, standPoint.position.y, doorCenter.position.z + 1.5f);
            CrossBlast.Spawn(floor, 3.2f, new Color(4f, 3.6f, 2.4f, 1f), new Color(2.4f, 1.6f, 0.6f, 1f), glowMaterial, 70f);
            GlowFx.Orb(doorCenter.position, 10f, new Color(3f, 2.8f, 2f), 1f);

            const float duration = 3.6f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / duration);
                if (leftHinge != null) leftHinge.localRotation = Quaternion.Euler(0f, -105f * u, 0f);
                if (rightHinge != null) rightHinge.localRotation = Quaternion.Euler(0f, 105f * u, 0f);
                SetSpill(u);
                yield return null;
            }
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
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, 4000f);

            bool shown = false;
            for (float t = 0f; ; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / pullBackTime);
                float e = u < 0.5f ? 4f * u * u * u : 1f - Mathf.Pow(-2f * u + 2f, 3f) * 0.5f;
                // Отлёт назад и вверх по дуге, потом медленный облёт
                float drift = Mathf.Max(0f, t - pullBackTime) * 0.6f;
                Vector3 vista = vistaLookAt + Quaternion.Euler(0f, drift, 0f) * (vistaPosition - vistaLookAt);
                Vector3 position = Vector3.Lerp(startPosition, vista, e) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 40f;
                Vector3 look = Vector3.Lerp(startLook, vistaLookAt, Mathf.SmoothStep(0f, 1f, u));
                camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position));
                camera.fieldOfView = Mathf.Lerp(startFov, vistaFov, e);
                RenderSettings.fogDensity = Mathf.Lerp(startFog, vistaFogDensity, e);

                if (!shown && u >= 0.7f)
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
