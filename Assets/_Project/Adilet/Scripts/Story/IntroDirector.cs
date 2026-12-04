using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Пролог: из белого проявляется общий план — башня вдалеке.
    /// Если задано главное меню — камера медленно «дышит» на общем плане (башня справа от меню),
    /// пока игрок не нажмёт «Играть». Затем камера плывёт к башне, заголовок, белый переход,
    /// и героиня сама выбегает по мосту к подножию башни (камера низко сзади, потом поднимается в игровую),
    /// останавливается и говорит первую реплику в мини-окошке (HeroPortrait). Дальше управление у игрока,
    /// а призрак-проводник (GhostGuide) показывает клавиши; если его нет — просто подсказка, куда идти.
    /// Space / Esc / Enter — пропустить общий план (не меню).
    /// </summary>
    public class IntroDirector : MonoBehaviour
    {
        [SerializeField] private TestPlayer player;
        [SerializeField] private TopDownCamera gameplayCamera;

        [Header("Общий план")]
        [SerializeField] private Transform vistaStart;
        [SerializeField] private Transform vistaEnd;
        [SerializeField] private Transform lookTarget;
        [SerializeField] private float vistaDuration = 9f;
        [SerializeField] private float vistaFieldOfView = 50f;
        [Tooltip("Туман реже, чтобы башню было видно издалека.")]
        [SerializeField] private float vistaFogDensity = 0.0032f;

        [Header("Прибытие")]
        [SerializeField] private Transform arrivalPoint;
        [Tooltip("Героиня сама выбегает к точке прибытия с этого расстояния (м) по её направлению. 0 — сразу на месте.")]
        [SerializeField] private float runInDistance = 20f;
        [Tooltip("Скорость выбега (доля скорости бега).")]
        [SerializeField, Range(0.3f, 1f)] private float runInSpeed = 0.8f;
        [SerializeField] private float gameplayFogDensity = 0.007f;

        [Header("Тексты")]
        [SerializeField] private string title = "ПРОЛОГ";
        [SerializeField] private string subtitle = "У подножия Башни";

        [Header("Главное меню")]
        [Tooltip("Пусто — пролог начинается сразу, без меню.")]
        [SerializeField] private MainMenu mainMenu;
        [Tooltip("Насколько повернуть камеру влево в меню, чтобы башня была справа от пунктов.")]
        [SerializeField] private float menuYawOffset = -12f;
        [SerializeField] private string arrivalHint = "Подойди к Хранителю у врат";
        [Tooltip("Реплика героини в мини-окошке после прибытия. Пусто — без реплики.")]
        [SerializeField] private string arrivalLine = "Вот я и добралась до Башни…";
        [Tooltip("Не раньше, чем через столько секунд после начала прибытия (белая вспышка гаснет ~1.6 с) и после выбега.")]
        [SerializeField] private float arrivalLineDelay = 1.8f;

        [Tooltip("Выключи, чтобы сразу начинать у башни (удобно при разработке).")]
        [SerializeField] private bool playIntro = true;

        private InputAction _skip;

        private void Awake()
        {
            _skip = TestInput.CreateButton("SkipIntro", "<Keyboard>/escape", "<Keyboard>/space",
                "<Keyboard>/enter", "<Gamepad>/start", "<Gamepad>/buttonSouth");
        }

        private void OnEnable() => _skip.Enable();
        private void OnDisable() => _skip.Disable();
        private void OnDestroy() => _skip?.Dispose();

        private IEnumerator Start()
        {
            if (!playIntro || vistaStart == null || vistaEnd == null || lookTarget == null)
            {
                RenderSettings.fogDensity = gameplayFogDensity;
                Arrive();
                yield break;
            }

            player.InputEnabled = false;
            gameplayCamera.enabled = false;

            var camera = gameplayCamera.GetComponent<Camera>();
            var cameraTransform = camera.transform;
            camera.fieldOfView = vistaFieldOfView;
            RenderSettings.fogDensity = vistaFogDensity;

            ScreenFx.SetWhite(1f);
            ScreenFx.FadeWhite(0f, 2.5f);

            // Главное меню: камера медленно дышит на общем плане, пока не нажмут «Играть»
            Vector3 menuPosition = vistaStart.position;
            bool hadMenu = mainMenu != null && mainMenu.isActiveAndEnabled;
            if (hadMenu)
            {
                mainMenu.Open();
                float idle = 0f;
                while (!mainMenu.PlayPressed)
                {
                    idle += Time.unscaledDeltaTime;
                    menuPosition = vistaStart.position + new Vector3(
                        Mathf.Sin(idle * 0.11f) * 6f, Mathf.Sin(idle * 0.07f) * 2.5f, Mathf.Sin(idle * 0.05f) * 4f);
                    cameraTransform.position = menuPosition;
                    cameraTransform.rotation = Quaternion.LookRotation(lookTarget.position - menuPosition) *
                                               Quaternion.Euler(0f, menuYawOffset, 0f);
                    yield return null;
                }
            }

            GameHud.SetLetterbox(true);

            float time = 0f;
            bool titled = false;
            while (time < vistaDuration)
            {
                time += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, time / vistaDuration);
                // Из позы меню камера плавно уходит на путь общего плана
                float blend = hadMenu ? Mathf.SmoothStep(0f, 1f, time / 2.5f) : 1f;
                Vector3 path = Vector3.Lerp(vistaStart.position, vistaEnd.position, k);
                cameraTransform.position = Vector3.Lerp(menuPosition, path, blend);
                cameraTransform.rotation = Quaternion.LookRotation(lookTarget.position - cameraTransform.position) *
                                           Quaternion.Euler(0f, hadMenu ? menuYawOffset * (1f - blend) : 0f, 0f);

                if (!titled && time > 2f)
                {
                    titled = true;
                    GameHud.ShowTitle(title, subtitle, 5f);
                }

                if (time > 1f && _skip.WasPressedThisFrame())
                    break;

                yield return null;
            }

            // Белый переход
            ScreenFx.Pulse(radial: 0.2f, split: 6f, duration: 1.2f, worldCenter: lookTarget.position);
            ScreenFx.FadeWhite(1f, 1.1f);
            while (!ScreenFx.WhiteSettled)
                yield return null;
            yield return new WaitForSecondsRealtime(0.4f);

            RenderSettings.fogDensity = gameplayFogDensity;
            Arrive();
            ScreenFx.FadeWhite(0f, 1.6f);
        }

        private void Arrive()
        {
            Vector3 point = arrivalPoint != null ? arrivalPoint.position : player.transform.position;
            Quaternion rotation = arrivalPoint != null ? arrivalPoint.rotation : player.transform.rotation;
            Vector3 forward = rotation * Vector3.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;

            // Выбег начинается дальше по мосту
            player.Teleport(point - forward * Mathf.Max(0f, runInDistance), rotation);
            player.InputEnabled = false;

            gameplayCamera.enabled = true;
            gameplayCamera.SetTarget(player.transform);
            gameplayCamera.SnapToTarget();

            GameHud.SetLetterbox(false);
            StartCoroutine(RunInThenTalk(point, forward));
        }

        /// <summary>
        /// Героиня сама выбегает к точке прибытия (камера низко сзади-сбоку, потом поднимается в игровую),
        /// останавливается, говорит реплику; дальше — управление и проводник.
        /// </summary>
        private IEnumerator RunInThenTalk(Vector3 point, Vector3 forward)
        {
            float started = Time.unscaledTime;

            if (runInDistance > 0.5f)
            {
                float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                int shot = TopDownCamera.CutToShot(pitch: 14f, distance: 9f, yaw: yaw + 32f, yawDrift: -6f,
                    focusOffset: Vector3.up * 0.9f, sharpness: 1.6f);

                float timeout = runInDistance / 3f + 3f;
                float time = 0f;
                bool cameraRising = false;
                while (time < timeout)
                {
                    time += Time.deltaTime;
                    Vector3 to = point - player.transform.position;
                    to.y = 0f;
                    float left = Vector3.Dot(to, forward);
                    if (left <= 0.25f)
                        break;

                    // К концу притормаживает; камера заранее поднимается в игровую
                    float speed = Mathf.Lerp(0.3f, runInSpeed, Mathf.Clamp01(left / 3f));
                    player.ScriptedMove = to.normalized * speed;
                    if (!cameraRising && left < runInDistance * 0.45f)
                    {
                        cameraRising = true;
                        TopDownCamera.ClearShot(1.3f, shot);
                    }
                    yield return null;
                }

                player.ScriptedMove = null;
                if (!cameraRising)
                    TopDownCamera.ClearShot(1.3f, shot);
                ImpactVfx.Dust(player.transform.position, 0.8f, 6);
            }

            player.InputEnabled = true;

            // Реплика героини: не раньше arrivalLineDelay от начала и чуть после остановки
            if (!string.IsNullOrEmpty(arrivalLine) && HeroPortrait.Exists)
            {
                float wait = Mathf.Max(0.4f, arrivalLineDelay - (Time.unscaledTime - started));
                yield return new WaitForSecondsRealtime(wait);
                HeroPortrait.Say(arrivalLine);
                yield return null;
                while (HeroPortrait.IsTyping)
                    yield return null;
                yield return new WaitForSecondsRealtime(0.8f);
            }

            // Призрак-проводник покажет клавиши; без него — просто подсказка
            if (GhostGuide.Exists)
                GhostGuide.Begin();
            else if (!string.IsNullOrEmpty(arrivalHint))
                GameHud.ShowHint(arrivalHint, 6f);
        }
    }
}
