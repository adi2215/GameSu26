using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Если игрок упал в бездну — белая вспышка и возврат на последнюю точку возрождения.
    /// Точки ставят TutorialZone (поле checkpoint) или FallRespawn.SetCheckpoint().
    /// </summary>
    public class FallRespawn : MonoBehaviour
    {
        [SerializeField] private TestPlayer player;
        [SerializeField] private Transform defaultCheckpoint;
        [SerializeField] private float killY = -15f;
        [SerializeField] private float fallDamage = 10f;

        private static Transform _checkpoint;

        public static void SetCheckpoint(Transform point) => _checkpoint = point;

        private void Awake()
        {
            _checkpoint = defaultCheckpoint;
        }

        private void Start()
        {
            if (player == null)
                player = FindAnyObjectByType<TestPlayer>();
        }

        private void Update()
        {
            if (player == null || player.IsHeld || player.transform.position.y > killY)
                return;

            Transform point = _checkpoint != null ? _checkpoint : defaultCheckpoint;
            if (point == null)
                return;

            ScreenFx.Pulse(white: 0.7f, chromatic: 0.6f, duration: 0.7f);
            player.Teleport(point.position, point.rotation);
            // Падение больно, но не смертельно
            float damage = Mathf.Min(fallDamage, player.Health.Current - 1f);
            if (damage > 0f && player.Health.IsAlive)
                player.Health.TakeDamage(new DamageInfo(damage, null, Team.Neutral, point.position, Vector3.zero));

            var camera = FindAnyObjectByType<TopDownCamera>();
            if (camera != null)
                camera.SnapToTarget();
        }
    }
}
