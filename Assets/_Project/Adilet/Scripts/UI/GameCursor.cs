using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Курсор под стиль игры (пиксель-арт, как иконки улучшений: белый, тёмный контур, голубой акцент, тень).
    /// Аппаратный курсор (Cursor.SetCursor) — без задержки, картинки рисуются кодом:
    ///   • в игре (героиня слушается) — прицел: четыре уголка и голубая точка; наведён на врага или мишень —
    ///     уголки сжимаются и краснеют (пуля полетит прямо туда); при выстреле уголки на миг разлетаются
    ///     и вспыхивают голубым («отдача»);
    ///   • в меню, паузе, диалогах, карточках, катсценах — стрелка-указатель с голубой гранью.
    /// Ставится сам при запуске игры (один на всю игру, переживает смену сцен).
    /// </summary>
    public class GameCursor : MonoBehaviour
    {
        private enum Mode { None, Pointer, Reticle, ReticleTarget, ReticleFire }

        private const int Grid = 16;
        private static readonly Color White = new(0.96f, 0.97f, 1f, 1f);
        private static readonly Color Cyan = new(0.45f, 0.88f, 1f, 1f);
        private static readonly Color Red = new(1f, 0.38f, 0.42f, 1f);
        private static readonly Color Outline = new(0.04f, 0.05f, 0.1f, 1f);
        private static readonly Color Shadow = new(0f, 0f, 0f, 0.35f);

        // Стрелка: W — белый, C — голубая грань; контур и тень дорисовываются сами. Кончик — клетка (1, 1).
        private static readonly string[] PointerMap =
        {
            "................",
            ".W..............",
            ".CW.............",
            ".CWW............",
            ".CWWW...........",
            ".CWWWW..........",
            ".CWWWWW.........",
            ".CWWWWWW........",
            ".CWWWWWWW.......",
            ".CWWWWWWWW......",
            ".CWWWWW.........",
            ".CWW.WWW........",
            ".CW...WW........",
            ".W.....WW.......",
            "........W.......",
            "................",
        };

        private static GameCursor _instance;

        private Texture2D _pointer, _reticle, _reticleTarget, _reticleFire;
        private int _scale;
        private Mode _mode = Mode.None;
        private float _fireUntil;
        private TestPlayer _player;
        private float _nextSearch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (_instance != null)
                return;
            var go = new GameObject("GameCursor");
            DontDestroyOnLoad(go);
            go.AddComponent<GameCursor>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance != this)
                return;
            _instance = null;
            Unsubscribe();
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            DestroyTextures();
        }

        private void OnApplicationFocus(bool focused)
        {
            // Windows иногда сбрасывает курсор при переключении окон — поставим заново
            if (focused)
                _mode = Mode.None;
        }

        private void Update()
        {
            if (_player == null && Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + 0.5f;
                _player = FindAnyObjectByType<TestPlayer>();
                if (_player != null)
                    _player.Shot += OnShot;
            }

            int scale = Screen.height >= 1800 ? 3 : 2;
            if (scale != _scale || _pointer == null)
            {
                _scale = scale;
                DestroyTextures();
                _pointer = Build(Paint(PointerMap), scale);
                _reticle = Build(ReticleCells(5, White, Cyan), scale);
                _reticleTarget = Build(ReticleCells(4, Red, White), scale);
                _reticleFire = Build(ReticleCells(6, Cyan, White), scale);
                _mode = Mode.None;
            }

            bool gameplay = _player != null && _player.isActiveAndEnabled && _player.InputEnabled && !_player.IsDead &&
                            !MainMenu.IsOpen && !UpgradeCardsUI.IsOpen && !GameHud.DialogueActive;
            Mode wanted = !gameplay ? Mode.Pointer
                : Time.unscaledTime < _fireUntil ? Mode.ReticleFire
                : _player.CursorOnEnemy ? Mode.ReticleTarget
                : Mode.Reticle;
            if (wanted == _mode)
                return;

            _mode = wanted;
            int center = (Grid / 2 - 1) * scale + scale / 2;
            switch (wanted)
            {
                case Mode.Pointer:
                    Cursor.SetCursor(_pointer, new Vector2(scale, scale), CursorMode.Auto);
                    break;
                case Mode.Reticle:
                    Cursor.SetCursor(_reticle, new Vector2(center, center), CursorMode.Auto);
                    break;
                case Mode.ReticleTarget:
                    Cursor.SetCursor(_reticleTarget, new Vector2(center, center), CursorMode.Auto);
                    break;
                case Mode.ReticleFire:
                    Cursor.SetCursor(_reticleFire, new Vector2(center, center), CursorMode.Auto);
                    break;
            }
        }

        private void OnShot() => _fireUntil = Time.unscaledTime + 0.09f;

        private void Unsubscribe()
        {
            if (_player != null)
                _player.Shot -= OnShot;
        }

        private void DestroyTextures()
        {
            if (_pointer != null) Destroy(_pointer);
            if (_reticle != null) Destroy(_reticle);
            if (_reticleTarget != null) Destroy(_reticleTarget);
            if (_reticleFire != null) Destroy(_reticleFire);
            _pointer = _reticle = _reticleTarget = _reticleFire = null;
        }

        // =====================================================================
        // Картинки
        // =====================================================================

        /// <summary>Карта из строк (сверху вниз) → клетки [x, y] сверху вниз.</summary>
        private static Color[,] Paint(string[] map)
        {
            var cells = new Color[Grid, Grid];
            for (int y = 0; y < Grid && y < map.Length; y++)
            for (int x = 0; x < Grid && x < map[y].Length; x++)
            {
                cells[x, y] = map[y][x] switch
                {
                    'W' => White,
                    'C' => Cyan,
                    _ => Color.clear,
                };
            }
            return cells;
        }

        /// <summary>Прицел: точка в центре (7, 7) и четыре уголка на расстоянии d.</summary>
        private static Color[,] ReticleCells(int d, Color brackets, Color dot)
        {
            var cells = new Color[Grid, Grid];
            const int c = Grid / 2 - 1;
            cells[c, c] = dot;
            foreach (int sx in new[] { -1, 1 })
            foreach (int sy in new[] { -1, 1 })
            {
                int x = c + sx * d, y = c + sy * d;
                cells[x, y] = brackets;
                for (int k = 1; k <= 2; k++)
                {
                    cells[x - sx * k, y] = brackets;
                    cells[x, y - sy * k] = brackets;
                }
            }
            return cells;
        }

        /// <summary>Клетки → текстура: тёмный контур вокруг, тень вниз-вправо, каждая клетка — scale×scale пикселей.</summary>
        private static Texture2D Build(Color[,] fill, int scale)
        {
            var cells = new Color[Grid, Grid];
            for (int x = 0; x < Grid; x++)
            for (int y = 0; y < Grid; y++)
            {
                if (fill[x, y].a > 0f)
                {
                    cells[x, y] = fill[x, y];
                    continue;
                }
                bool near = false;
                for (int dx = -1; dx <= 1 && !near; dx++)
                for (int dy = -1; dy <= 1 && !near; dy++)
                {
                    int nx = x + dx, ny = y + dy;
                    near = nx >= 0 && ny >= 0 && nx < Grid && ny < Grid && fill[nx, ny].a > 0f;
                }
                if (near)
                    cells[x, y] = Outline;
            }

            // Тень: на клетку вниз-вправо от всего нарисованного
            var shaded = (Color[,])cells.Clone();
            for (int x = 1; x < Grid; x++)
            for (int y = 1; y < Grid; y++)
                if (shaded[x, y].a <= 0f && cells[x - 1, y - 1].a > 0.5f)
                    shaded[x, y] = Shadow;

            int size = Grid * scale;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
                name = "GameCursor",
            };
            var pixels = new Color32[size * size];
            for (int x = 0; x < Grid; x++)
            for (int y = 0; y < Grid; y++)
            {
                Color32 color = shaded[x, y];
                for (int px = 0; px < scale; px++)
                for (int py = 0; py < scale; py++)
                {
                    // Строки карты идут сверху вниз, а у текстуры y — снизу вверх
                    int tx = x * scale + px;
                    int ty = size - 1 - (y * scale + py);
                    pixels[ty * size + tx] = color;
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }
    }
}
