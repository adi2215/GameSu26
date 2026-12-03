using System.Collections;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Ворота-стена, которые уходят в пол (Open) и поднимаются обратно (Close).
    /// С пылью и тряской. Положение в сцене = закрытое.
    /// </summary>
    public class Gate : MonoBehaviour
    {
        [SerializeField] private Vector3 openOffset = new(0f, -8f, 0f);
        [SerializeField] private float duration = 1.4f;
        [SerializeField] private bool startOpen;
        [SerializeField] private float dustRadius = 4f;

        public bool IsOpen { get; private set; }

        private Vector3 _closedPosition;
        private Coroutine _routine;

        private void Awake()
        {
            _closedPosition = transform.localPosition;
            if (startOpen)
            {
                transform.localPosition = _closedPosition + openOffset;
                IsOpen = true;
            }
        }

        public void Open() => MoveTo(true);
        public void Close() => MoveTo(false);

        private void MoveTo(bool open)
        {
            if (IsOpen == open && _routine == null)
                return;

            IsOpen = open;
            if (_routine != null)
                StopCoroutine(_routine);
            _routine = StartCoroutine(MoveRoutine(open ? _closedPosition + openOffset : _closedPosition));
        }

        private IEnumerator MoveRoutine(Vector3 target)
        {
            Vector3 start = transform.localPosition;
            Vector3 groundPoint = transform.parent != null ? transform.parent.TransformPoint(_closedPosition) : _closedPosition;
            groundPoint.y = transform.position.y - transform.lossyScale.y * 0.5f;

            TopDownCamera.Shake(0.3f);
            ImpactVfx.Dust(groundPoint, dustRadius, 14);

            float time = 0f;
            while (time < duration)
            {
                time += Time.deltaTime;
                float t = Mathf.Clamp01(time / duration);
                transform.localPosition = Vector3.Lerp(start, target, t * t * (3f - 2f * t));
                yield return null;
            }

            transform.localPosition = target;
            ImpactVfx.Dust(groundPoint, dustRadius, 8);
            _routine = null;
        }
    }
}
