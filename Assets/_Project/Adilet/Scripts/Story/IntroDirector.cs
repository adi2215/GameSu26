using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Пролог: из белого проявляется общий план — башня вдалеке.
    /// Если задано главное меню — камера медленно «дышит» на общем плане (башня справа от меню),
    /// пока игрок не нажмёт «Играть». Затем камера плывёт к башне, заголовок, белый переход,
    /// и игрок оказывается у подножия башни. Там героиня говорит первую реплику в мини-окошке (HeroPortrait),
    /// после неё — подсказка, куда идти.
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
        [Tooltip("Через сколько секунд после прибытия (белая вспышка гаснет ~1.6 с).")]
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
            if (arrivalPoint != null)
                player.Teleport(arrivalPoint.position, arrivalPoint.rotation);

            gameplayCamera.enabled = true;
            gameplayCamera.SetTarget(player.transform);
            gameplayCamera.SnapToTarget();

            GameHud.SetLetterbox(false);
            player.InputEnabled = true;
            StartCoroutine(ArrivalLineThenHint());
        }

        /// <summary>Героиня говорит реплику в мини-окошке; когда она напечатана — подсказка, куда идти.</summary>
        private IEnumerator ArrivalLineThenHint()
        {
            if (!string.IsNullOrEmpty(arrivalLine) && HeroPortrait.Exists)
            {
                yield return new WaitForSecondsRealtime(arrivalLineDelay);
                HeroPortrait.Say(arrivalLine);
                yield return null;
                while (HeroPortrait.IsTyping)
                    yield return null;
                yield return new WaitForSecondsRealtime(1.2f);
            }

            if (!string.IsNullOrEmpty(arrivalHint))
                GameHud.ShowHint(arrivalHint, 6f);
        }
    }
}
