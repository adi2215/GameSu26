using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Открывает ворота, когда все цели (кристаллы, мишени) разбиты.
    /// </summary>
    public class TargetGate : MonoBehaviour
    {
        [SerializeField] private Health[] targets;
        [SerializeField] private Gate gate;
        [SerializeField, TextArea(1, 3)] private string clearedHint = "Путь открыт.";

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
            if (!string.IsNullOrEmpty(clearedHint))
                GameHud.ShowHint(clearedHint, 4f);
        }
    }
}
