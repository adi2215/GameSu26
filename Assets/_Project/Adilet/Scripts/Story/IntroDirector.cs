using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Пролог: из белого проявляется общий план — башня вдалеке, камера медленно плывёт,
    /// заголовок. Затем белый переход, и игрок оказывается у подножия башни.
    /// Space / Esc / Enter — пропустить общий план.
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
        [SerializeField] private string title = "БАШНЯ";
        [SerializeField] private string subtitle = "Пролог";
        [SerializeField] private string arrivalHint = "Подойди к Хранителю у врат";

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

            GameHud.SetLetterbox(true);
            ScreenFx.SetWhite(1f);
            ScreenFx.FadeWhite(0f, 2.5f);

            float time = 0f;
            bool titled = false;
            while (time < vistaDuration)
            {
                time += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, time / vistaDuration);
                cameraTransform.position = Vector3.Lerp(vistaStart.position, vistaEnd.position, k);
                cameraTransform.rotation = Quaternion.LookRotation(lookTarget.position - cameraTransform.position);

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
            if (!string.IsNullOrEmpty(arrivalHint))
                GameHud.ShowHint(arrivalHint, 6f);
        }
    }
}
