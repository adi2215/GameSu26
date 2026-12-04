using System.Collections;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Запуск этажа 3. Героиня, камера, HUD, музыка, свет и пост-обработка этажа лежат в выключенном корне standalone:
    ///   • сцену открыли сами (Play в редакторе) — корень включается, героиня стоит на причале лифта;
    ///   • приехали лифтом с этажа 2 (Floor03Link.ArrivingByLift) — корень удаляется: всё это привёз лифт
    ///     (CarryToNextFloor), а круг причала включается в момент прибытия (ShowDock), чтобы не мешать подъёму снизу.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class Floor03Boot : MonoBehaviour
    {
        [SerializeField] private GameObject standalone;
        [Tooltip("Круг причала — сюда приезжает лифт.")]
        [SerializeField] private GameObject dockDisc;
        [SerializeField] private float arrivalYaw = 0f;

        [Header("Тексты")]
        [SerializeField] private string title = "ЭТАЖ III";
        [SerializeField] private string subtitle = "Кольца света";
        [SerializeField] private string firstHint = "В центре яруса — святилище. Найди, куда ведёт свет";

        public float ArrivalYaw => arrivalYaw;

        private void Awake()
        {
            if (Floor03Link.ArrivingByLift)
            {
                if (standalone != null)
                    Destroy(standalone);
                if (dockDisc != null)
                    dockDisc.SetActive(false);
                return;
            }

            if (standalone != null)
                standalone.SetActive(true);
            ShowDock();
            StartCoroutine(Intro(0.6f));
        }

        public void ShowDock()
        {
            if (dockDisc != null)
                dockDisc.SetActive(true);
        }

        /// <summary>Лифт доехал — заголовок этажа.</summary>
        public void Arrived() => StartCoroutine(Intro(0.2f));

        private IEnumerator Intro(float delay)
        {
            yield return new WaitForSeconds(delay);
            ScreenFx.Pulse(radial: 0.1f, white: 0.15f, duration: 1f);
            GameHud.ShowTitle(title, subtitle, 3.5f);
            yield return new WaitForSeconds(4f);
            GameHud.ShowHint(firstHint, 6f);
        }
    }
}
