using System.Collections;
using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Гибель чёрного короля при мате: фигура раскалывается на осколки (готовые куски из SM_Chess_KingShards),
    /// осколки разлетаются от атакующей фигуры и через пару секунд уходят в пол, из короля выпадает ключ.
    /// </summary>
    public class ChessKingDeath : MonoBehaviour
    {
        [SerializeField] private GameObject model;
        [Tooltip("Неактивный объект с осколками, совмещёнными с моделью короля.")]
        [SerializeField] private Transform shards;
        [SerializeField] private ChessKey key;
        [SerializeField] private float force = 7f;
        [SerializeField] private float upForce = 5f;
        [SerializeField] private float lifetime = 2.8f;

        public bool IsDead { get; private set; }

        public void Shatter(Vector3 attackerPosition)
        {
            if (IsDead)
                return;
            IsDead = true;

            Vector3 center = transform.position + Vector3.up * 1.6f;
            Vector3 away = transform.position - attackerPosition;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;

            if (model != null)
                model.SetActive(false);
            foreach (var c in GetComponents<Collider>())
                c.enabled = false;

            var player = FindAnyObjectByType<TestPlayer>();
            var playerCollider = player != null ? player.GetComponent<Collider>() : null;

            if (shards != null)
            {
                shards.gameObject.SetActive(true);
                foreach (Transform shard in shards.GetComponentsInChildren<Transform>())
                {
                    if (!shard.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null)
                        continue;
                    var col = shard.gameObject.AddComponent<MeshCollider>();
                    col.sharedMesh = mf.sharedMesh;
                    col.convex = true;
                    if (playerCollider != null)
                        Physics.IgnoreCollision(col, playerCollider); // осколки не мешают ходить
                    var rb = shard.gameObject.AddComponent<Rigidbody>();
                    rb.mass = 2f;
                    Vector3 radial = shard.position - center;
                    radial.y = 0f;
                    radial = radial.sqrMagnitude > 0.001f ? radial.normalized : away;
                    Vector3 v = (radial * 0.6f + away * 0.8f).normalized * force * Random.Range(0.6f, 1.2f)
                                + Vector3.up * upForce * Random.Range(0.5f, 1.3f);
                    rb.linearVelocity = v;
                    rb.angularVelocity = Random.insideUnitSphere * 8f;
                }
                StartCoroutine(SinkShards());
            }

            ImpactVfx.Hit(center, Vector3.up, Color.white, 40);
            ImpactVfx.Ring(transform.position, 5f, 0.9f);
            ImpactVfx.Dust(transform.position, 2.5f, 16);
            ScreenFx.Pulse(radial: 0.25f, chromatic: 0.8f, white: 0.25f, duration: 0.7f, worldCenter: center);
            TopDownCamera.Shake(0.6f);
            GameAudio.Play(Sfx.StoneCrumble, center, 1f, 0.8f);

            if (key != null)
                key.Drop(center, transform.position);
        }

        private IEnumerator SinkShards()
        {
            yield return new WaitForSeconds(lifetime);
            var pieces = shards.GetComponentsInChildren<Rigidbody>();
            foreach (var rb in pieces)
            {
                rb.isKinematic = true;
                if (rb.TryGetComponent<Collider>(out var c))
                    c.enabled = false;
            }
            float t = 0f;
            var start = new Vector3[pieces.Length];
            for (int i = 0; i < pieces.Length; i++)
                start[i] = pieces[i].transform.localScale;
            while (t < 1f)
            {
                t += Time.deltaTime / 0.8f;
                for (int i = 0; i < pieces.Length; i++)
                {
                    pieces[i].transform.localScale = start[i] * Mathf.Max(0f, 1f - t);
                    pieces[i].transform.position += Vector3.down * (Time.deltaTime * 0.6f);
                }
                yield return null;
            }
            shards.gameObject.SetActive(false);
        }
    }
}
