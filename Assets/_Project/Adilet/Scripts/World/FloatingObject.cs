using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Парящий объект: медленно покачивается вверх-вниз и вращается.
    /// Для обломков, колонн и колец мегаструктуры вокруг арены.
    /// </summary>
    public class FloatingObject : MonoBehaviour
    {
        [SerializeField] private float bobHeight = 0.5f;
        [SerializeField] private float bobSpeed = 0.3f;
        [Tooltip("Вращение в градусах в секунду вокруг собственных осей.")]
        [SerializeField] private Vector3 rotationSpeed = new(0f, 5f, 0f);
        [Tooltip("Сдвиг фазы покачивания. Меньше 0 = случайный.")]
        [SerializeField] private float phase = -1f;

        private Vector3 _basePosition;
        private float _phase;

        private void Awake()
        {
            _basePosition = transform.localPosition;
            _phase = phase >= 0f ? phase : Random.value * 100f;
        }

        private void Update()
        {
            float t = Time.time * bobSpeed + _phase;
            transform.localPosition = _basePosition + Vector3.up * (Mathf.Sin(t) * bobHeight);

            if (rotationSpeed.sqrMagnitude > 0f)
                transform.Rotate(rotationSpeed * Time.deltaTime, Space.Self);
        }
    }
}
