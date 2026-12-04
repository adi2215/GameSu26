using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Открывает ворота, когда все цели (кристаллы, мишени) разбиты.
    /// Камера на пару секунд отъезжает назад и показывает открывающиеся ворота.
    /// </summary>
    public class TargetGate : MonoBehaviour
    {
        [SerializeField] private Health[] targets;
        [SerializeField] private Gate gate;
        [SerializeField, TextArea(1, 3)] private string clearedHint = "Путь открыт.";
        [Tooltip("Камера отъезжает назад к воротам, когда они открываются.")]
        [SerializeField] private bool cameraPullBack = true;
        [SerializeField] private float cameraDistance = 26f;
        [SerializeField] private float cameraHold = 2.2f;

        private bool _opened;

        private void Update()
        {
            if (_opened || gate == null)
                return;

            foreach (var target in targets)
                if (target != null && target.IsAlive)
                    return;

            _opened = true;
            gate.Open();
            if (cameraPullBack)
                TopDownCamera.PullBack(cameraDistance, cameraHold, gate.transform, 32f, Vector3.zero, 1.6f);
            if (!string.IsNullOrEmpty(clearedHint))
                GameHud.ShowHint(clearedHint, 4f);
        }
    }
}
