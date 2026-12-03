using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Зона-триггер (проверяется по границам BoxCollider, без физики):
    /// когда игрок входит — показывает подсказку и/или ставит точку возрождения.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class TutorialZone : MonoBehaviour
    {
        [SerializeField, TextArea(1, 3)] private string hint;
        [SerializeField] private float hintDuration = 7f;
        [Tooltip("Где возрождать игрока при падении в бездну после этой зоны.")]
        [SerializeField] private Transform checkpoint;
        [SerializeField] private bool once = true;

        private BoxCollider _box;
        private TestPlayer _player;
        private bool _inside;
        private bool _used;

        private void Awake()
        {
            _box = GetComponent<BoxCollider>();
            _box.isTrigger = true;
        }

        private void Start()
        {
            _player = FindAnyObjectByType<TestPlayer>();
        }

        private void Update()
        {
            if (_player == null || (_used && once))
                return;

            bool inside = _box.bounds.Contains(_player.transform.position + Vector3.up * 0.5f);
            if (inside && !_inside)
            {
                _used = true;
                if (!string.IsNullOrEmpty(hint))
                    GameHud.ShowHint(hint, hintDuration);
                if (checkpoint != null)
                    FallRespawn.SetCheckpoint(checkpoint);
            }
            _inside = inside;
        }
    }
}
