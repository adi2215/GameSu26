using System;
using Adilet;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Isatay
{
    /// <summary>
    /// Кусок земли Серафима: колонна из пола, глыба, плита щита. Тело — плоско-гранёная сетка
    /// (верх — плитка арены, бока — скала), можно разбить: выстрелы и удары героини (IDamageable, сторона Enemy).
    /// Простые движения — сам: «вырваться из пола», «уйти под пол», «рассыпаться»; сложные полёты ведёт SeraphEarth.
    /// </summary>
    public class EarthBlock : MonoBehaviour, IDamageable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowColorId = Shader.PropertyToID("_Color");

        private enum Motion { None, Erupt, Sink }

        /// <summary>Радиус «следа» на полу — для проверок попадания и расстановки.</summary>
        public float Radius { get; private set; }
        /// <summary>Высота тела (м).</summary>
        public float Height { get; private set; }
        /// <summary>Можно ли разбить (во время полёта глыбы — нет).</summary>
        public bool Breakable { get; set; } = true;
        /// <summary>Свечение золотых прожилок 0..1+ (щит перед тараном, глыба перед броском).</summary>
        public float Glow { get; set; }
        public Collider Collider => _collider;
        public Transform Body => _body;
        public bool Broken => _broken;

        public event Action<EarthBlock> BrokenByHit;

        public Team Team => Team.Enemy;
        public bool IsAlive => !_broken && _hp > 0f && Breakable;

        private Transform _body;
        private Renderer _renderer;
        private Renderer[] _veins;
        private Collider _collider;
        private Material _top, _side;
        private MaterialPropertyBlock _block;
        private Color _topBase = Color.white, _sideBase = Color.white;
        private float _hp, _flash, _shake;
        private bool _broken;
        private Vector3 _bodyBase;

        private Motion _motion;
        private float _motionTime, _motionLength, _sinkTimer = -1f, _sinkLength = 0.55f;
        private Vector3 _from, _to;

        /// <summary>
        /// Создать кусок. mesh — из EarthMeshes; size — масштаб сетки (x/z — радиус, y — высота);
        /// veins — сколько золотых прожилок-рун (светятся Glow).
        /// </summary>
        public static EarthBlock Create(string name, Transform parent, Mesh mesh, Vector3 size, Material top, Material side,
            Material glow, float health, int veins = 0)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var block = go.AddComponent<EarthBlock>();
            block.Build(mesh, size, top, side, glow, health, veins);
            return block;
        }

        private void Build(Mesh mesh, Vector3 size, Material top, Material side, Material glow, float health, int veins)
        {
            _hp = health;
            _top = top;
            _side = side;
            _block = new MaterialPropertyBlock();
            Radius = Mathf.Max(size.x, size.z);
            Height = size.y;

            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);
            _body.localScale = size;
            _body.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            _renderer = _body.gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterials = new[] { top, side };
            _renderer.shadowCastingMode = ShadowCastingMode.On;
            if (top != null && top.HasProperty(BaseColorId)) _topBase = top.GetColor(BaseColorId);
            if (side != null && side.HasProperty(BaseColorId)) _sideBase = side.GetColor(BaseColorId);

            // Золотые прожилки: тонкие светящиеся полосы по бокам
            _veins = new Renderer[veins];
            for (int i = 0; i < veins; i++)
            {
                var vein = GameObject.CreatePrimitive(PrimitiveType.Cube);
                vein.name = "Vein_" + i;
                Destroy(vein.GetComponent<Collider>());
                vein.transform.SetParent(_body, false);
                float a = (i + 0.35f) * Mathf.PI * 2f / veins;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                bool chunk = mesh != null && mesh.name == "EarthChunk";
                vein.transform.localPosition = chunk ? dir * 0.78f + Vector3.down * 0.42f : dir * 0.86f + Vector3.up * 0.45f;
                vein.transform.localRotation = Quaternion.LookRotation(dir) * Quaternion.Euler(0f, 0f, Random.Range(-25f, 25f));
                vein.transform.localScale = chunk ? new Vector3(0.12f, 0.75f, 0.06f) : new Vector3(0.1f, 0.6f, 0.06f);
                var r = vein.GetComponent<Renderer>();
                r.sharedMaterial = glow;
                r.shadowCastingMode = ShadowCastingMode.Off;
                _veins[i] = r;
            }
        }

        /// <summary>Твёрдое тело: капсула-колонна (по высоте) или коробка по габаритам.</summary>
        public void AddCollider(bool capsule, float shrink = 0.85f)
        {
            if (_collider != null)
                return;
            if (capsule)
            {
                var c = gameObject.AddComponent<CapsuleCollider>();
                c.radius = Radius * shrink;
                c.height = Mathf.Max(Height, c.radius * 2f);
                c.center = new Vector3(0f, Height * 0.5f, 0f);
                _collider = c;
            }
            else
            {
                var bounds = _body.GetComponent<MeshFilter>().sharedMesh.bounds;
                var c = gameObject.AddComponent<BoxCollider>();
                c.center = Vector3.Scale(bounds.center, _body.localScale);
                c.size = Vector3.Scale(bounds.size, _body.localScale) * shrink;
                _collider = c;
            }
        }

        // =====================================================================
        // Движения
        // =====================================================================

        /// <summary>Вырваться из пола: из-под пола к groundPoint (основание чуть утоплено) с перелётом.</summary>
        public void Erupt(Vector3 groundPoint, float time, float sunk = 0.15f)
        {
            _to = groundPoint + Vector3.down * sunk;
            _from = _to + Vector3.down * (Height + 0.3f);
            transform.position = _from;
            _motion = Motion.Erupt;
            GameAudio.Play(Sfx.StoneErupt, groundPoint, Mathf.Clamp(0.55f + Radius * 0.25f, 0.6f, 1f),
                Mathf.Lerp(1.15f, 0.85f, Mathf.InverseLerp(0.6f, 2.2f, Radius)));
            _motionTime = 0f;
            _motionLength = Mathf.Max(0.02f, time);
        }

        /// <summary>Постоять hold секунд (считая от вызова), потом задрожать и уйти под пол.</summary>
        public void SinkAfter(float hold, float time = 0.55f)
        {
            if (_broken || _motion == Motion.Sink)
                return;
            _sinkTimer = _sinkTimer >= 0f ? Mathf.Min(_sinkTimer, Mathf.Max(0f, hold)) : Mathf.Max(0f, hold);
            _sinkLength = Mathf.Max(0.05f, time);
        }

        /// <summary>Остановить заданные движения (полётом теперь управляет владелец).</summary>
        public void StopMotion()
        {
            _motion = Motion.None;
            _sinkTimer = -1f;
        }

        /// <summary>Повернуть и сдвинуть тело внутри куска (плита щита: верх-плитка смотрит наружу). Задать габариты для проверок.</summary>
        public void ConfigureBody(Quaternion rotation, Vector3 offset, float radius, float height)
        {
            _body.localRotation = rotation;
            _bodyBase = offset;
            _body.localPosition = offset;
            Radius = radius;
            Height = height;
        }

        public void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

        /// <summary>Сколько ударов держит (сбрасывает запас прочности).</summary>
        public void SetHealth(float health) => _hp = health;

        /// <summary>Свой коллайдер (плита щита).</summary>
        public void SetCollider(Collider collider) => _collider = collider;

        private void Update()
        {
            float dt = Time.deltaTime;
            _motionTime += dt;
            switch (_motion)
            {
                case Motion.Erupt:
                {
                    float u = Mathf.Clamp01(_motionTime / _motionLength);
                    // Резко вверх с перелётом и осадкой
                    const float back = 2.2f;
                    float e = 1f + (back + 1f) * Mathf.Pow(u - 1f, 3f) + back * Mathf.Pow(u - 1f, 2f);
                    transform.position = Vector3.LerpUnclamped(_from, _to, e);
                    if (u >= 1f)
                        _motion = Motion.None;
                    break;
                }
                case Motion.Sink:
                {
                    float u = Mathf.Clamp01(_motionTime / _sinkLength);
                    transform.position = Vector3.Lerp(_from, _to, u * u);
                    if (u >= 1f)
                        Destroy(gameObject);
                    break;
                }
            }

            // Отсчёт до ухода под пол: в конце дрожит
            if (_sinkTimer >= 0f && _motion != Motion.Sink)
            {
                _sinkTimer -= dt;
                if (_sinkTimer < 0.4f)
                    _shake = Mathf.Max(_shake, 0.07f);
                if (_sinkTimer <= 0f && _motion != Motion.Erupt)
                {
                    _motion = Motion.Sink;
                    _motionTime = 0f;
                    _from = transform.position;
                    _to = _from + Vector3.down * (Height + 0.6f);
                    if (_collider != null)
                        _collider.enabled = false;
                    ImpactVfx.Dust(_from, Radius * 0.8f, 3);
                }
            }

            // Дрожь и вспышка от попаданий
            _shake = Mathf.MoveTowards(_shake, 0f, dt * 0.6f);
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 7f);
            _body.localPosition = _bodyBase + (_shake > 0.001f ? Random.insideUnitSphere * _shake : Vector3.zero);
            ApplyColors();
        }

        private void ApplyColors()
        {
            if (_renderer == null)
                return;
            Color flash = new(1f, 0.95f, 0.85f, 1f);
            _block.Clear();
            _block.SetColor(BaseColorId, Color.Lerp(_topBase, flash, _flash));
            _renderer.SetPropertyBlock(_block, 0);
            _block.Clear();
            _block.SetColor(BaseColorId, Color.Lerp(_sideBase, flash, _flash));
            _renderer.SetPropertyBlock(_block, 1);

            if (_veins.Length == 0)
                return;
            float g = 0.35f + Glow * 1.6f + _flash * 0.8f;
            _block.Clear();
            _block.SetColor(GlowColorId, new Color(2.6f * g, 1.35f * g, 0.3f * g, 1f));
            foreach (var vein in _veins)
                if (vein != null)
                    vein.SetPropertyBlock(_block);
        }

        // =====================================================================
        // Урон
        // =====================================================================

        public void TakeDamage(in DamageInfo info)
        {
            if (!IsAlive || info.Amount <= 0f)
                return;
            _hp -= info.Amount;
            _flash = 1f;
            _shake = Mathf.Max(_shake, 0.12f);
            ImpactVfx.Hit(info.HitPoint, -info.Direction, new Color(0.75f, 0.68f, 0.55f), 8);
            if (_hp > 0f)
                GameAudio.Play(Sfx.ShieldBlock, info.HitPoint);
            if (_hp <= 0f)
            {
                BrokenByHit?.Invoke(this);
                Shatter(info.Direction);
            }
        }

        /// <summary>Рассыпаться: обломки, пыль, искры по прожилкам.</summary>
        public void Shatter(Vector3 push, float force = 1f)
        {
            if (_broken)
                return;
            _broken = true;
            Vector3 center = transform.position + transform.rotation * Vector3.Scale(_body.localScale, LocalCenter());
            int count = Mathf.Clamp(Mathf.RoundToInt(Radius * Height * 3f), 3, 14);
            GameAudio.Play(Sfx.StoneCrumble, center, Mathf.Clamp(0.45f + force * 0.35f, 0.5f, 1f));
            EarthDebris.Burst(center, count, Radius, Height, _top, _side, push, force);
            ImpactVfx.Dust(center + Vector3.down * Height * 0.4f, Radius, 5);
            if (_veins.Length > 0)
                GlowFx.Star(center, Radius * 1.6f, new Color(2.6f, 1.4f, 0.4f), 0.2f);
            Destroy(gameObject);
        }

        private Vector3 LocalCenter()
        {
            var filter = _body.GetComponent<MeshFilter>();
            return filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds.center : Vector3.zero;
        }
    }
}
