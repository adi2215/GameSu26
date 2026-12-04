using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Точки возврата этажа 2: на какой платформе героиня стояла последней — туда FallRespawn
    /// и вернёт её после падения в бездну (а не к Вратам через весь этаж).
    /// </summary>
    public class Floor02Checkpoints : MonoBehaviour
    {
        [SerializeField] private Transform[] padCenters;
        [SerializeField] private float[] padRadii;
        [SerializeField] private Transform[] checkpoints;
        [Tooltip("Насколько выше/ниже верха платформы героиня ещё считается стоящей на ней.")]
        [SerializeField] private float heightTolerance = 1.5f;

        private TestPlayer _player;
        private int _current = -1;

        private void Start() => _player = FindAnyObjectByType<TestPlayer>();

        private void Update()
        {
            if (_player == null || _player.IsHeld || _player.IsRiding)
                return;

            Vector3 p = _player.transform.position;
            for (int i = 0; i < padCenters.Length; i++)
            {
                if (i == _current || padCenters[i] == null)
                    continue;
                Vector3 c = padCenters[i].position;
                if (Mathf.Abs(p.y - c.y) > heightTolerance)
                    continue;
                if (new Vector2(p.x - c.x, p.z - c.z).magnitude > padRadii[i] - 1f)
                    continue;

                _current = i;
                FallRespawn.SetCheckpoint(checkpoints[i]);
                break;
            }
        }
    }
}
