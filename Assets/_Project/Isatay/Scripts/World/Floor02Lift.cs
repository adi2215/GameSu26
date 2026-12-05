using System.Collections;
using Adilet;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Isatay
{
    /// <summary>
    /// Лифт этажа 2 — круг в центре логова Инкубатора. Спит, пока паук жив. После победы руны загораются:
    /// встань в круг, нажми E — круг поднимается сквозь своды Башни прямо на этаж 3. Бесшовно:
    ///   • в начале подъёма сцена этажа 3 догружается рядом (additive) — она стоит в том же мире, выше (Floor03Link.FloorY);
    ///   • наверху круг лифта совпадает с кругом причала этажа 3: героиня, камера, HUD, музыка, свет и пост-обработка
    ///     (всё с меткой CarryToNextFloor) переезжают в сцену этажа 3, она становится активной, а этаж 2 выгружается.
    /// Ни белого экрана, ни загрузки — камера всё время на героине.
    /// </summary>
    public class Floor02Lift : ProximityInteractable
    {
        private enum LiftState { Locked, Ready, Riding }

        [SerializeField] private Transform car;
        [Tooltip("Огни и руны круга — загораются, когда лифт просыпается.")]
        [SerializeField] private GameObject[] sleepingLights;
        [SerializeField] private SpiderEncounter encounter;

        [Header("Подъём")]
        [SerializeField] private float speed = 7f;
        [SerializeField] private Color glowColor = new(0.7f, 0.92f, 1f);

        [Header("Тексты")]
        [SerializeField] private string readyHint = "В центре логова пробудился лифт — встань в круг и нажми E";
        [SerializeField] private string[] rideLines =
        {
            "Круг поднимается сквозь своды Башни…",
            "Наверху — свет. Третий ярус.",
        };
        [SerializeField] private string missingSceneHint = "Этаж III ещё не собран (Tools → Isatay → Build Floor 03)";

        [Tooltip("Корневые объекты, сохранённые в сцене этажа 2 (пишет билдер). Всё, что создано во время игры " +
                 "(пулы эффектов рывка, луч ульты, GlowFx…), лифт тоже перевозит на этаж 3 — иначе оно умрёт вместе с этажом 2.")]
        [SerializeField, HideInInspector] private string[] levelRoots = System.Array.Empty<string>();

        public void SetLevelRoots(string[] names) => levelRoots = names;

        private LiftState _state;
        private TestPlayer _player;
        private Transform _arrow;
        private Vector3 _arrowBase;

        protected override bool CanInteract => _state == LiftState.Ready;
        protected override Vector3 InteractionPoint => car != null ? car.position : transform.position;

        protected override void Awake()
        {
            base.Awake();
            promptText = "Подняться на этаж III";
            foreach (var go in sleepingLights)
                if (go != null)
                    go.SetActive(false);
        }

        protected override void Start()
        {
            base.Start();
            _player = Player;
        }

        protected override void Update()
        {
            if (_state == LiftState.Locked && encounter != null && encounter.Won && Player != null && Player.InputEnabled)
                Unlock();
            base.Update();
            UpdateArrow();
        }

        /// <summary>Стрелка «сюда» над кругом, как у лифта этажа 1: светится, покачивается и вращается,
        /// пока лифт ждёт героиню; прячется, когда героиня стоит в круге.</summary>
        private void UpdateArrow()
        {
            bool show = _state == LiftState.Ready && car != null && !PlayerOnCar();
            if (show && _arrow == null)
                BuildArrow();
            if (_arrow == null)
                return;
            if (_arrow.gameObject.activeSelf != show)
                _arrow.gameObject.SetActive(show);
            if (!show)
                return;
            _arrow.localPosition = _arrowBase + Vector3.up * (Mathf.Sin(Time.time * 2.2f) * 0.35f);
            _arrow.Rotate(0f, 90f * Time.deltaTime, 0f, Space.Self);
        }

        private bool PlayerOnCar()
        {
            if (Player == null)
                return false;
            Vector3 local = car.InverseTransformPoint(Player.transform.position);
            return local.y > -0.5f && local.y < 2.5f && new Vector2(local.x, local.z).magnitude <= 2.2f;
        }

        private void BuildArrow()
        {
            var root = new GameObject("ReadyArrow");
            _arrow = root.transform;
            _arrow.SetParent(car, false);
            _arrowBase = Vector3.up * 3.6f;
            _arrow.localPosition = _arrowBase;
            var material = ArrowMaterial();

            // Остриё вниз: четырёхгранная пирамида + стержень
            var head = new GameObject("Head");
            head.transform.SetParent(_arrow, false);
            head.AddComponent<MeshFilter>().sharedMesh = PyramidMesh(1.1f, 0.9f);
            head.AddComponent<MeshRenderer>().sharedMaterial = material;
            head.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);

            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(shaft.GetComponent<Collider>());
            shaft.name = "Shaft";
            shaft.transform.SetParent(_arrow, false);
            shaft.transform.localPosition = Vector3.up * 1.35f;
            shaft.transform.localScale = new Vector3(0.36f, 0.9f, 0.36f);
            shaft.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            shaft.GetComponent<Renderer>().sharedMaterial = material;
        }

        private Material ArrowMaterial()
        {
            // Берём светящийся материал рун круга — он уже есть в сцене и в билде
            foreach (var go in sleepingLights)
            {
                if (go == null)
                    continue;
                var renderer = go.GetComponentInChildren<Renderer>(true);
                if (renderer != null && renderer.sharedMaterial != null)
                    return renderer.sharedMaterial;
            }
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var material = new Material(shader);
            material.color = glowColor;
            return material;
        }

        private static Mesh PyramidMesh(float width, float height)
        {
            float h = width * 0.5f;
            var apex = Vector3.zero;                       // остриё внизу
            var a = new Vector3(-h, height, -h);
            var b = new Vector3(h, height, -h);
            var c = new Vector3(h, height, h);
            var d = new Vector3(-h, height, h);
            var mesh = new Mesh { name = "ArrowHead" };
            mesh.vertices = new[] { apex, b, a, apex, c, b, apex, d, c, apex, a, d, a, b, c, a, c, d };
            mesh.triangles = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Unlock()
        {
            if (_state != LiftState.Locked)
                return;
            _state = LiftState.Ready;
            foreach (var go in sleepingLights)
                if (go != null)
                    go.SetActive(true);
            Vector3 at = car.position + Vector3.up * 0.1f;
            GlowFx.Ring(at, Vector3.up, 0.5f, 5f, glowColor * 3f, 0.8f, thick: true);
            ImpactVfx.Dust(at, 3.5f, 14);
            TopDownCamera.Shake(0.3f);
            GameAudio.Play(Sfx.BarrierUp, at);
            GameHud.ShowHint(readyHint, 6f);
        }

        protected override void Interact()
        {
            if (_state == LiftState.Ready)
                StartCoroutine(Ride());
        }

        private IEnumerator Ride()
        {
            _player = Player;
            Floor03Link.ArrivingByLift = true;
            AsyncOperation load;
#if UNITY_EDITOR
            load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Floor03Link.ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
#else
            load = SceneManager.LoadSceneAsync(Floor03Link.SceneName, LoadSceneMode.Additive);
#endif
            if (load == null)
            {
                Floor03Link.ArrivingByLift = false;
                GameHud.ShowHint(missingSceneHint, 5f);
                yield break;
            }

            _state = LiftState.Riding;
            _player.InputEnabled = false;
            _player.Health.Invulnerable = true;
            _player.AttachTo(car);

            // Камера сбоку-снаружи (с юга, у стены яруса): не врезается в своды этажа 3
            int shot = TopDownCamera.PlayShot(pitch: 10f, distance: 16f, yaw: 0f, yawDrift: 3f, fov: 48f, sharpness: 1f);
            Vector3 start = car.position;
            GlowFx.Ring(start + Vector3.up * 0.1f, Vector3.up, 1f, 6f, glowColor * 3f, 0.7f, thick: true);
            ImpactVfx.Ring(start, 4f, 0.6f);
            TopDownCamera.Shake(0.4f);
            GameAudio.Play(Sfx.Lift);

            float height = Floor03Link.FloorY + Floor03Link.LiftCarTop - start.y; // ровно на место круга причала
            float duration = Mathf.Max(4f, height / speed * 1.4f);
            int line = 0;
            float nextDust = 0f;
            for (float time = 0f; time < duration; time += Time.deltaTime)
            {
                float k = Mathf.Clamp01(time / duration);
                // Почти доехали, а сцена ещё грузится — подождём у самого верха
                if (k > 0.94f && !load.isDone)
                {
                    time -= Time.deltaTime;
                    k = 0.94f;
                }
                float e = k * k * (3f - 2f * k);
                car.position = start + Vector3.up * (height * e);

                if (line < rideLines.Length && k >= (line + 1f) / (rideLines.Length + 1f))
                    GameHud.ShowHint(rideLines[line++], 3f);
                if (time >= nextDust)
                {
                    nextDust = time + 0.35f;
                    Vector2 o = Random.insideUnitCircle.normalized * 3.4f;
                    GlowFx.Glow(car.position + new Vector3(o.x, -0.2f, o.y), 0.6f, glowColor * 1.5f, 0.6f);
                }
                yield return null;
            }
            car.position = start + Vector3.up * height;
            while (!load.isDone)
                yield return null;

            Arrive(shot);
        }

        /// <summary>Наверху: всё, что едет дальше, — в сцену этажа 3; этаж 2 выгружается.</summary>
        private void Arrive(int shot)
        {
            var next = SceneManager.GetSceneByPath(Floor03Link.ScenePath);
            if (!next.IsValid())
                next = SceneManager.GetSceneByName(Floor03Link.SceneName);

            Floor03Boot boot = null;
            foreach (var root in next.GetRootGameObjects())
                if (root.TryGetComponent(out boot))
                    break;
            if (boot != null)
                boot.ShowDock();   // круг причала этажа 3 встаёт ровно на место нашего круга

            _player.Detach();
            // Переезжает: всё с меткой CarryToNextFloor и всё, чего не было в сохранённой сцене (создано во время игры)
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.GetComponent<CarryToNextFloor>() != null || System.Array.IndexOf(levelRoots, root.name) < 0)
                    SceneManager.MoveGameObjectToScene(root, next);
            SceneManager.SetActiveScene(next);

            TopDownCamera.SetBaseYaw(boot != null ? boot.ArrivalYaw : 0f);
            TopDownCamera.ClearShot(1.2f, shot);
            _player.Health.Invulnerable = false;
            _player.InputEnabled = true;
            Floor03Link.ArrivingByLift = false;
            if (boot != null)
                boot.Arrived();

            SceneManager.UnloadSceneAsync(gameObject.scene);
        }
    }
}
