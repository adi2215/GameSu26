using System.Collections;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Прибытие на этаж 2 — бесшовное продолжение выхода с этажа 1.
    /// Этаж 1 (FloorExit Адилета) уводит экран в белое и показывает «ЭТАЖ II»;
    /// здесь сцена стартует тоже из белого, с тем же заголовком, вспышкой у Врат за спиной героя
    /// и той же камерой (поворот 180°, как после лифта). Затем белое тает и управление возвращается.
    /// Карточки прокачки за забег применяет сам TestPlayer (applyRunUpgradesOnStart).
    /// </summary>
    public class Floor02Arrival : MonoBehaviour
    {
        [SerializeField] private TestPlayer player;
        [SerializeField] private TopDownCamera gameplayCamera;
        [Tooltip("Центр Врат за спиной героя — для вспышки.")]
        [SerializeField] private Transform portal;
        [Tooltip("Сияние в проёме Врат. Камера смотрит из-за спины героя сквозь Врата, поэтому после прибытия сияние гаснет — Врата закрываются.")]
        [SerializeField] private Transform portalLight;
        [SerializeField] private float portalCloseDuration = 0.8f;
        [SerializeField] private float cameraYaw = 180f;
        [SerializeField] private string title = "ЭТАЖ II";
        [SerializeField] private string subtitle = Floor02Link.Subtitle;
        [SerializeField] private float titleDuration = 4f;
        [SerializeField] private float fadeInDuration = 1.8f;
        [SerializeField] private string arrivalHint = "Второй этаж Башни";
        [Tooltip("Реплика Велы в мини-окошке после прибытия (как на этаже 1).")]
        [SerializeField] private string arrivalLine = "Второй этаж… Мосты расходятся во все стороны. С чего начать?";
        [SerializeField] private float arrivalLineDelay = 1.2f;

        private IEnumerator Start()
        {
            Time.timeScale = 1f;
            if (player == null)
                player = FindAnyObjectByType<TestPlayer>();
            if (gameplayCamera == null)
                gameplayCamera = FindAnyObjectByType<TopDownCamera>();

            // Кадр 1 — уже белый, как последний кадр этажа 1
            ScreenFx.SetWhite(1f);
            GameHud.SetLetterbox(true);
            GameHud.ShowTitle(title, subtitle, titleDuration);
            if (player != null)
                player.InputEnabled = false;

            TopDownCamera.SetBaseYaw(cameraYaw);
            if (gameplayCamera != null)
                gameplayCamera.SnapToTarget();

            yield return null;

            ScreenFx.FadeWhite(0f, fadeInDuration);
            Vector3 center = portal != null ? portal.position : transform.position;
            ScreenFx.Pulse(radial: 0.2f, split: 8f, chromatic: 0.8f, motion: 0.6f, duration: 1.4f, worldCenter: center);
            TopDownCamera.Shake(0.25f);
            if (portalLight != null)
                StartCoroutine(ClosePortal());
            ImpactVfx.Hit(center, Vector3.back, Color.white, 30);
            if (player != null)
                ImpactVfx.Ring(player.transform.position, 3f, 1f);

            yield return new WaitForSeconds(fadeInDuration * 0.8f);

            GameHud.SetLetterbox(false);
            if (player != null)
                player.InputEnabled = true;
            GameHud.ShowHint(arrivalHint, 5f);

            if (!string.IsNullOrEmpty(arrivalLine))
            {
                yield return new WaitForSeconds(arrivalLineDelay);
                HeroPortrait.Say(arrivalLine);
            }
        }

        private IEnumerator ClosePortal()
        {
            Vector3 scale = portalLight.localScale;
            for (float t = 0f; t < portalCloseDuration; t += Time.deltaTime)
            {
                float k = 1f - Mathf.SmoothStep(0f, 1f, t / portalCloseDuration);
                portalLight.localScale = new Vector3(scale.x * k, scale.y, scale.z);
                yield return null;
            }
            portalLight.gameObject.SetActive(false);
        }
    }
}
