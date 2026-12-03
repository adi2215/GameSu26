using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Вспышка эффектов при ударе: Volume с повышенным радиальным блюром и RGB-сплитом,
    /// вес которого резко поднимается и плавно гаснет.
    /// Вызов из любого места: HitFlashVolume.PulseAll(1f).
    /// </summary>
    [RequireComponent(typeof(Volume))]
    public class HitFlashVolume : MonoBehaviour
    {
        [Tooltip("Скорость затухания (вес в секунду).")]
        [SerializeField] private float decaySpeed = 4f;

        private static readonly List<HitFlashVolume> Instances = new();

        private Volume _volume;

        public static void PulseAll(float strength)
        {
            for (int i = 0; i < Instances.Count; i++)
                Instances[i].Pulse(strength);
        }

        public void Pulse(float strength)
        {
            _volume.weight = Mathf.Max(_volume.weight, Mathf.Clamp01(strength));
        }

        private void Awake()
        {
            _volume = GetComponent<Volume>();
            _volume.weight = 0f;
        }

        private void OnEnable() => Instances.Add(this);
        private void OnDisable() => Instances.Remove(this);

        private void Update()
        {
            if (_volume.weight > 0f)
                _volume.weight = Mathf.MoveTowards(_volume.weight, 0f, decaySpeed * Time.unscaledDeltaTime);
        }
    }
}
