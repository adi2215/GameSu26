using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Isatay
{
    /// <summary>
    /// Обломки разбитых кусков земли: гранёные камешки разлетаются, падают, отскакивают от пола и уменьшаются.
    /// Один объект-менеджер на все обломки (без компонентов на каждом), без физики.
    /// </summary>
    public class EarthDebris : MonoBehaviour
    {
        private struct Piece
        {
            public Transform Transform;
            public Vector3 Velocity, Spin;
            public float Life, Age, Size, Floor;
        }

        private static EarthDebris _instance;
        private readonly List<Piece> _pieces = new();

        /// <summary>Пол для отскока обломков (ставит SeraphEarth).</summary>
        public static float FloorY = float.NegativeInfinity;

        public static void Burst(Vector3 center, int count, float radius, float height, Material top, Material side,
            Vector3 push, float force = 1f)
        {
            if (_instance == null)
                _instance = new GameObject("EarthDebris").AddComponent<EarthDebris>();
            push.y = 0f;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Debris");
                go.transform.SetParent(_instance.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = EarthMeshes.Prism(Random.Range(0, 6));
                var renderer = go.AddComponent<MeshRenderer>();
                // Обломок — либо кусок плитки, либо скала (сетка с двумя подсетками: верх плиткой)
                renderer.sharedMaterials = new[] { Random.value < 0.4f ? top : side, side };
                renderer.shadowCastingMode = ShadowCastingMode.Off;

                float size = Random.Range(0.18f, 0.42f) * Mathf.Clamp(radius, 0.6f, 1.6f);
                Vector3 offset = Vector3.Scale(Random.insideUnitSphere, new Vector3(radius, height * 0.5f, radius));
                go.transform.SetPositionAndRotation(center + offset, Random.rotation);
                go.transform.localScale = new Vector3(size, size * Random.Range(0.6f, 1.3f), size);

                Vector3 outward = new Vector3(offset.x, 0f, offset.z).normalized;
                Vector3 velocity = (outward * Random.Range(2f, 6f) + Vector3.up * Random.Range(3f, 8f) + push * Random.Range(2f, 5f)) * force;
                _instance._pieces.Add(new Piece
                {
                    Transform = go.transform,
                    Velocity = velocity,
                    Spin = Random.onUnitSphere * Random.Range(180f, 720f),
                    Life = Random.Range(0.9f, 1.5f),
                    Size = size,
                    Floor = float.IsNegativeInfinity(FloorY) ? center.y - height : FloorY,
                });
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = _pieces.Count - 1; i >= 0; i--)
            {
                var p = _pieces[i];
                if (p.Transform == null)
                {
                    _pieces.RemoveAt(i);
                    continue;
                }
                p.Age += dt;
                p.Velocity += Vector3.down * 22f * dt;
                Vector3 position = p.Transform.position + p.Velocity * dt;
                // Отскок от пола арены
                if (position.y < p.Floor + p.Size * 0.4f && p.Velocity.y < 0f)
                {
                    position.y = p.Floor + p.Size * 0.4f;
                    p.Velocity = new Vector3(p.Velocity.x * 0.5f, -p.Velocity.y * 0.3f, p.Velocity.z * 0.5f);
                    p.Spin *= 0.5f;
                }
                p.Transform.position = position;
                p.Transform.Rotate(p.Spin * dt, Space.World);
                float shrink = Mathf.Clamp01((p.Life - p.Age) / 0.35f);
                p.Transform.localScale = Vector3.one * p.Size * shrink;
                if (p.Age >= p.Life)
                {
                    Destroy(p.Transform.gameObject);
                    _pieces.RemoveAt(i);
                    continue;
                }
                _pieces[i] = p;
            }
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}
