using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Adilet
{
    /// <summary>
    /// Врата на следующий этаж. Игрок входит в зону → вспышка, белый переход, заголовок.
    /// Если задана следующая сцена — загружает её (карточки прокачки переносятся через RunUpgrades).
    /// Если нет — показывает «Продолжение следует» и даёт пройти этаж заново (Enter).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class FloorExit : MonoBehaviour
    {
        [SerializeField] private TestPlayer player;
        [Tooltip("Имя сцены из Build Settings или путь Assets/....unity (путь работает только в редакторе). Пусто — конец демо.")]
        [SerializeField] private string nextScene = "";
        [SerializeField] private string title = "ЭТАЖ II";
        [SerializeField] private string subtitle = "Продолжение следует";
        [SerializeField] private string restartHint = "Enter — пройти этаж заново";
        [Tooltip("Центр врат — для эффектов.")]
        [SerializeField] private Transform portal;

        private BoxCollider _zone;
        private bool _used;
        private bool _waitingRestart;
        private InputAction _restart;

        private void Awake()
        {
            _zone = GetComponent<BoxCollider>();
            _zone.isTrigger = true;
            _restart = TestInput.CreateButton("RestartFloor", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Gamepad>/start");
        }

        private void OnEnable() => _restart.Enable();
        private void OnDisable() => _restart.Disable();
        private void OnDestroy() => _restart?.Dispose();

        private void Start()
        {
            if (player == null)
                player = FindAnyObjectByType<TestPlayer>();
        }

        private void Update()
        {
            if (_waitingRestart && _restart.WasPressedThisFrame())
            {
                _waitingRestart = false;
                RunUpgrades.Clear();
                SoulBank.Clear();
                Time.timeScale = 1f;
                LoadScene(gameObject.scene.path, gameObject.scene.name);
                return;
            }

            if (_used || player == null || !player.InputEnabled)
                return;
            if (_zone.bounds.Contains(player.transform.position + Vector3.up * 0.5f))
                StartCoroutine(ExitRoutine());
        }

        private IEnumerator ExitRoutine()
        {
            _used = true;
            player.InputEnabled = false;
            player.Health.Invulnerable = true;
            GameHud.SetLetterbox(true);

            Vector3 center = portal != null ? portal.position : transform.position;
            ScreenFx.Pulse(radial: 0.3f, split: 12f, chromatic: 1f, motion: 1f, lens: -0.4f, duration: 1.6f, worldCenter: center);
            TopDownCamera.Shake(0.4f);
            ImpactVfx.Ring(player.transform.position, 3f, 1f);
            ImpactVfx.Hit(center, Vector3.up, Color.white, 40);

            ScreenFx.FadeWhite(1f, 1.3f);
            float wait = 0f;
            while (!ScreenFx.WhiteSettled && wait < 3f)
            {
                wait += Time.unscaledDeltaTime;
                yield return null;
            }

            GameHud.ShowTitle(title, subtitle, 5f);

            if (!string.IsNullOrEmpty(nextScene))
            {
                yield return new WaitForSeconds(2f);
                if (LoadScene(nextScene, nextScene))
                    yield break;
                Debug.LogWarning($"[FloorExit] Сцена «{nextScene}» не найдена: добавь её в Build Settings или укажи путь .unity.");
            }

            // Конца пока нет: чуть проявить мир и предложить пройти заново
            yield return new WaitForSeconds(1.5f);
            ScreenFx.FadeWhite(0.6f, 2f);
            yield return new WaitForSeconds(2.5f);
            GameHud.ShowHint(restartHint, 9999f);
            _waitingRestart = true;
        }

        private static bool LoadScene(string pathOrName, string fallbackName)
        {
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(pathOrName) && pathOrName.EndsWith(".unity"))
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(pathOrName,
                    new LoadSceneParameters(LoadSceneMode.Single));
                return true;
            }
#endif
            if (!string.IsNullOrEmpty(fallbackName) && Application.CanStreamedLevelBeLoaded(fallbackName))
            {
                SceneManager.LoadScene(fallbackName);
                return true;
            }
            return false;
        }
    }
}
