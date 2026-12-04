using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Игровой HUD (IMGUI «под эффекты», UiStylize), в стиле игры — прозрачная тень вместо плашки, светлые рамки,
    /// пиксельные иконки:
    ///   • слева сверху — пиксельный портрет Велы (Vela_Neutral), имя, крупная полоса ОЗ (белая; урон оставляет красный «след»,
    ///     который догорает с задержкой; при малом ОЗ полоса пульсирует), цифры;
    ///   • под ней — души (SoulBank): иконка-призрак, количество, ромбики до следующего дара и подсказка [TAB] ДАР ДУШ;
    ///   • ниже — иконки взятых улучшений (рамка цвета редкости);
    ///   • сверху по центру во время боя — полоса босса с именем, «следом» урона и отметками фаз.
    /// Прячется в катсценах, диалогах и пока открыты карточки. При ударе по героине HUD вздрагивает и «глючит».
    /// </summary>
    public class GameplayHud : MonoBehaviour
    {
        [SerializeField] private TestPlayer player;
        [Tooltip("Портрет в углу (Art/Sprites/Vela_Neutral, назначает сборщик).")]
        [SerializeField] private Texture2D portrait;
        [Tooltip("Насколько приблизить портрет (1 — вся картинка). Берётся верхняя часть — лицо.")]
        [SerializeField, Range(0.5f, 1f)] private float portraitZoom = 0.86f;
        [SerializeField] private string heroName = "Вела";

        [Header("Босс")]
        [Tooltip("Пусто — найдётся сам (первый босс в бою).")]
        [SerializeField] private BossBrain boss;
        [SerializeField] private string bossName = "СЛИЗЕНЬ";

        [Header("Цвета")]
        [SerializeField] private Color accent = new(0.85f, 0.9f, 1f, 1f);
        [SerializeField] private Color panel = new(0.05f, 0.06f, 0.1f, 0.86f);
        [SerializeField] private Color healthColor = new(0.94f, 0.96f, 1f, 1f);
        [SerializeField] private Color damageColor = new(1f, 0.3f, 0.35f, 1f);
        [Tooltip("Плотность тени под панелью: слева, плавно исчезает вправо (0 — без тени).")]
        [SerializeField, Range(0f, 1f)] private float shadeOpacity = 0.45f;

        private Health _health;
        private float _shown, _trail, _trailDelay, _last = -1f, _hurt, _heal;
        private float _bossShown, _bossTrail, _bossTrailDelay, _bossLast = -1f, _bossAppear, _bossHit;
        private float _alpha, _soulFlash;
        private int _lastSouls = -1;

        private Texture2D _gradient, _fade;
        private RenderTexture _portraitMid, _portraitSmall;
        private GUIStyle _nameStyle, _numberStyle, _soulStyle, _keyStyle, _bossStyle, _bossNumberStyle;
        private float _styleScale = -1f;

        private void Awake()
        {
            _gradient = new Texture2D(1, 32, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            for (int y = 0; y < 32; y++)
                _gradient.SetPixel(0, y, Color.Lerp(new Color(0.17f, 0.19f, 0.28f), new Color(0.5f, 0.55f, 0.7f), y / 31f));
            _gradient.Apply();

            // Горизонтальная «тень»: плотная слева, плавно растворяется вправо
            _fade = new Texture2D(64, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            for (int x = 0; x < 64; x++)
            {
                float t = x / 63f;
                _fade.SetPixel(x, 0, new Color(1f, 1f, 1f, 1f - t * t * (3f - 2f * t)));
            }
            _fade.Apply();
        }

        private void OnDestroy()
        {
            Destroy(_gradient);
            Destroy(_fade);
            if (_portraitMid != null) { _portraitMid.Release(); Destroy(_portraitMid); }
            if (_portraitSmall != null) { _portraitSmall.Release(); Destroy(_portraitSmall); }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (player == null)
                player = FindAnyObjectByType<TestPlayer>();
            if (player != null && _health == null)
                _health = player.Health;

            // --- Здоровье героини: вспышка, «след» урона
            if (_health != null)
            {
                float current = _health.Current;
                if (_last < 0f)
                    _last = _shown = _trail = current;
                if (current < _last - 0.01f)
                {
                    _hurt = 1f;
                    _trailDelay = 0.45f;
                }
                else if (current > _last + 0.01f)
                {
                    _heal = 1f;
                }
                _last = current;

                _shown = Mathf.MoveTowards(_shown, current, _health.Max * 3f * dt);
                if (_trailDelay > 0f)
                    _trailDelay -= dt;
                else
                    _trail = Mathf.MoveTowards(_trail, current, _health.Max * 0.5f * dt);
                _trail = Mathf.Max(_trail, _shown);
            }
            _hurt = Mathf.MoveTowards(_hurt, 0f, dt * 2.2f);
            _heal = Mathf.MoveTowards(_heal, 0f, dt * 2f);

            // --- Души
            if (SoulBank.Souls != _lastSouls)
            {
                if (_lastSouls >= 0 && SoulBank.Souls > _lastSouls)
                    _soulFlash = 1f;
                _lastSouls = SoulBank.Souls;
            }
            _soulFlash = Mathf.MoveTowards(_soulFlash, 0f, dt * 1.8f);

            // --- Босс
            if (boss == null || !boss.gameObject.activeInHierarchy)
            {
                foreach (var candidate in FindObjectsByType<BossBrain>(FindObjectsSortMode.None))
                    if (candidate.FightStarted && !candidate.IsDead) { boss = candidate; break; }
            }
            bool bossActive = boss != null && boss.gameObject.activeInHierarchy && boss.FightStarted && !boss.IsDead &&
                              boss.Health != null && !GameHud.LetterboxOn;
            _bossAppear = Mathf.MoveTowards(_bossAppear, bossActive ? 1f : 0f, dt * 3f);
            if (boss != null && boss.Health != null)
            {
                float current = boss.Health.Current;
                if (_bossLast < 0f)
                    _bossLast = _bossShown = _bossTrail = current;
                if (current < _bossLast - 0.01f)
                {
                    _bossTrailDelay = 0.5f;
                    _bossHit = 1f;
                }
                else if (current > _bossLast + 0.01f)
                {
                    _bossTrail = current; // сброс боя
                }
                _bossLast = current;
                _bossShown = Mathf.MoveTowards(_bossShown, current, boss.Health.Max * 3f * dt);
                if (_bossTrailDelay > 0f)
                    _bossTrailDelay -= dt;
                else
                    _bossTrail = Mathf.MoveTowards(_bossTrail, current, boss.Health.Max * 0.35f * dt);
                _bossTrail = Mathf.Max(_bossTrail, _bossShown);
            }
            _bossHit = Mathf.MoveTowards(_bossHit, 0f, dt * 4f);

            // --- Видимость: только когда героиня в игре
            bool visible = player != null && player.InputEnabled && !GameHud.LetterboxOn && !UpgradeCardsUI.IsOpen;
            _alpha = Mathf.MoveTowards(_alpha, visible ? 1f : 0f, dt * 4f);
        }

        private void LateUpdate()
        {
            // Пиксельный портрет готовим до OnGUI (Blit меняет активную цель рендера)
            if (portrait == null || _portraitSmall != null)
                return;
            const int size = 40;
            _portraitMid = MakeTarget(size * 2, FilterMode.Bilinear);
            _portraitSmall = MakeTarget(size, FilterMode.Point);
            // Квадрат: по ширине — по центру, по высоте — сверху (там лицо)
            float side = portraitZoom * Mathf.Min(portrait.width, portrait.height);
            var crop = new Vector2(side / Mathf.Max(1, portrait.width), side / Mathf.Max(1, portrait.height));
            var offset = new Vector2((1f - crop.x) * 0.5f, 1f - crop.y);
            var previous = RenderTexture.active;
            Graphics.Blit(portrait, _portraitMid, crop, offset);
            Graphics.Blit(_portraitMid, _portraitSmall);
            RenderTexture.active = previous;
        }

        private static RenderTexture MakeTarget(int size, FilterMode filter)
        {
            var target = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
            {
                filterMode = filter,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            target.Create();
            return target;
        }

        // =====================================================================
        // Отрисовка
        // =====================================================================

        private void OnGUI()
        {
            if (_alpha <= 0.001f && _bossAppear <= 0.001f)
                return;

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);
            var previous = GUI.color;

            bool fx = UiStylize.Begin();
            try
            {
                if (_alpha > 0.001f)
                    DrawPlayerPanel(scale, Mathf.SmoothStep(0f, 1f, _alpha));
                if (_bossAppear > 0.001f)
                    DrawBossBar(scale, Mathf.SmoothStep(0f, 1f, _bossAppear));
            }
            finally
            {
                GUI.color = previous;
                if (fx)
                    UiStylize.End(_hurt * 0.45f);
            }
        }

        private void DrawPlayerPanel(float s, float a)
        {
            if (_health == null)
                return;

            float now = Time.unscaledTime;
            Vector2 shake = _hurt > 0.01f ? Random.insideUnitCircle * 5f * s * _hurt : Vector2.zero;
            float x0 = 26f * s + shake.x - (1f - a) * 40f * s, y0 = 24f * s + shake.y;

            float size = 84f * s;

            // --- Прозрачная тень под панелью: плотнее слева, растворяется вправо (мир просвечивает)
            float plateRight = x0 + size + 16f * s + 32f * s + 330f * s + 120f * s;
            var plate = new Rect(x0 - 26f * s, y0 - 26f * s, plateRight - (x0 - 26f * s), size + 52f * s);
            Tint(new Color(panel.r, panel.g, panel.b, shadeOpacity), a);
            GUI.DrawTexture(plate, _fade, ScaleMode.StretchToFill);
            // Тонкая светлая линия сверху — тоже растворяется
            Tint(new Color(accent.r, accent.g, accent.b, 0.6f), a);
            GUI.DrawTexture(new Rect(plate.x + 14f * s, y0 - 12f * s, plate.width * 0.75f, Mathf.Max(1f, 2f * s)), _fade,
                ScaleMode.StretchToFill);

            // --- Портрет
            var frame = new Rect(x0, y0, size, size);
            Fill(new Rect(frame.x + 5f * s, frame.y + 5f * s, size, size), new Color(0f, 0f, 0f, 0.45f), a);
            Tint(Color.white, a);
            GUI.DrawTexture(frame, _gradient, ScaleMode.StretchToFill);
            var picture = (Texture)_portraitSmall ?? portrait;
            if (picture != null)
            {
                Tint(Color.white, a);
                GUI.DrawTexture(new Rect(frame.x + 3f * s, frame.y + 3f * s, size - 6f * s, size - 6f * s), picture,
                    ScaleMode.ScaleAndCrop, true);
            }
            if (_hurt > 0.01f)
                Fill(frame, new Color(1f, 0.15f, 0.2f, 0.45f * _hurt), a);
            Frame(frame, Mathf.Max(1f, 2f * s), new Color(accent.r, accent.g, accent.b, 0.8f), a);
            Corners(frame, 14f * s, Mathf.Max(2f, 4f * s), accent, a);

            float x1 = frame.xMax + 16f * s;

            // --- Имя
            _nameStyle.normal.textColor = new Color(accent.r, accent.g, accent.b, a);
            GUI.Label(new Rect(x1, y0 - 4f * s, 300f * s, 24f * s), Spaced(heroName.ToUpperInvariant()), _nameStyle);

            // --- Полоса ОЗ
            float max = Mathf.Max(1f, _health.Max);
            float ratio = Mathf.Clamp01(_shown / max);
            bool low = _health.Current / max < 0.3f;
            var heart = new Rect(x1 - 2f * s, y0 + 22f * s, 28f * s, 28f * s);
            float beat = low ? 1f + 0.12f * Mathf.Abs(Mathf.Sin(now * 6f)) : 1f;
            var heartRect = new Rect(heart.center.x - heart.width * beat * 0.5f, heart.center.y - heart.height * beat * 0.5f,
                heart.width * beat, heart.height * beat);
            Tint(low ? Color.Lerp(Color.white, damageColor, 0.6f) : Color.white, a);
            GUI.DrawTexture(heartRect, UpgradeIcons.HeartIcon);

            var bar = new Rect(x1 + 32f * s, y0 + 25f * s, 330f * s, 22f * s);
            Fill(new Rect(bar.x + 3f * s, bar.y + 3f * s, bar.width, bar.height), new Color(0f, 0f, 0f, 0.25f), a);
            Fill(bar, new Color(0.02f, 0.02f, 0.04f, 0.45f), a);
            float border = Mathf.Max(1f, 2f * s);
            var inner = new Rect(bar.x + border + 1f, bar.y + border + 1f, bar.width - (border + 1f) * 2f, bar.height - (border + 1f) * 2f);
            Fill(new Rect(inner.x, inner.y, inner.width * Mathf.Clamp01(_trail / max), inner.height), damageColor, a);
            Color fill = healthColor;
            if (low)
                fill = Color.Lerp(healthColor, damageColor, 0.35f + 0.35f * Mathf.Sin(now * 7f));
            fill = Color.Lerp(fill, Color.white, _heal * 0.8f);
            Fill(new Rect(inner.x, inner.y, inner.width * ratio, inner.height), fill, a);
            Fill(new Rect(inner.x, inner.y, inner.width * ratio, Mathf.Max(1f, 3f * s)), new Color(1f, 1f, 1f, 0.55f), a);
            Fill(new Rect(inner.x, inner.yMax - Mathf.Max(1f, 3f * s), inner.width * ratio, Mathf.Max(1f, 3f * s)),
                new Color(0.55f, 0.6f, 0.75f, 0.5f), a);
            // Деления по 10% — видно, сколько осталось
            for (int i = 1; i < 10; i++)
                Fill(new Rect(inner.x + inner.width * i / 10f, inner.y, Mathf.Max(1f, 1f * s), inner.height),
                    new Color(0.02f, 0.02f, 0.04f, 0.35f), a);
            Frame(bar, border, low ? Color.Lerp(accent, damageColor, 0.5f + 0.5f * Mathf.Sin(now * 7f)) : accent, a);

            Outlined(new Rect(bar.x, bar.y - 1f * s, bar.width - 8f * s, bar.height), $"{Mathf.CeilToInt(_health.Current)} / {Mathf.CeilToInt(max)}",
                _numberStyle, Color.white, new Color(0.02f, 0.02f, 0.05f), 2f * s, a);

            // --- Души
            float soulY = y0 + 56f * s;
            float flash = _soulFlash;
            float iconSize = 28f * s * (1f + 0.35f * flash);
            var soulIcon = new Rect(x1 + 14f * s - iconSize * 0.5f, soulY + 14f * s - iconSize * 0.5f, iconSize, iconSize);
            Tint(Color.Lerp(Color.white, accent, 0.3f), a);
            GUI.DrawTexture(soulIcon, UpgradeIcons.Soul);
            _soulStyle.normal.textColor = Color.Lerp(Color.white, accent, flash);
            Outlined(new Rect(x1 + 32f * s, soulY, 80f * s, 28f * s), $"× {SoulBank.Souls}", _soulStyle,
                Color.Lerp(Color.white, accent, flash), new Color(0.02f, 0.02f, 0.05f), 2f * s, a);

            // Ромбики до следующего дара
            int cost = SoulBank.NextCost;
            int have = Mathf.Min(SoulBank.Souls, cost);
            float pipX = x1 + 96f * s;
            for (int i = 0; i < cost; i++)
            {
                var pip = new Rect(pipX + i * 18f * s, soulY + 8f * s, 11f * s, 11f * s);
                var matrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, pip.center);
                if (i < have)
                    Fill(pip, Color.Lerp(accent, Color.white, flash), a);
                else
                    Frame(pip, Mathf.Max(1f, 1.5f * s), new Color(accent.r, accent.g, accent.b, 0.5f), a);
                GUI.matrix = matrix;
            }

            if (SoulBank.CanBuy && SoulGifts.Exists)
            {
                float pulse = 0.7f + 0.3f * Mathf.Sin(now * 5f);
                float keyX = pipX + cost * 18f * s + 10f * s;
                var key = new Rect(keyX, soulY + 2f * s, 50f * s, 24f * s);
                Fill(key, new Color(0.92f, 0.95f, 1f, 1f), a);
                Frame(key, Mathf.Max(1f, 2f * s), accent, a);
                _keyStyle.normal.textColor = new Color(0.05f, 0.06f, 0.1f, a);
                GUI.Label(key, "TAB", _keyStyle);
                _soulStyle.normal.textColor = new Color(accent.r, accent.g, accent.b, pulse * a);
                GUI.Label(new Rect(key.xMax + 8f * s, soulY, 160f * s, 28f * s), "ДАР ДУШ", _soulStyle);
            }

            // --- Иконки взятых улучшений
            var taken = RunUpgrades.Taken;
            if (taken.Count > 0)
            {
                float iconY = frame.yMax + 14f * s;
                float icon = 32f * s;
                int shown = Mathf.Min(taken.Count, 10);
                for (int i = 0; i < shown; i++)
                {
                    var upgrade = taken[i];
                    var cell = new Rect(x0 + i * (icon + 6f * s), iconY, icon, icon);
                    Fill(cell, new Color(panel.r, panel.g, panel.b, 0.5f), a);
                    Tint(Color.white, a);
                    GUI.DrawTexture(new Rect(cell.x + 4f * s, cell.y + 4f * s, icon - 8f * s, icon - 8f * s), UpgradeIcons.For(upgrade.stat));
                    Frame(cell, Mathf.Max(1f, 2f * s), upgrade.RarityColor, a);
                }
                if (taken.Count > shown)
                {
                    _soulStyle.normal.textColor = new Color(1f, 1f, 1f, 0.8f * a);
                    GUI.Label(new Rect(x0 + shown * (icon + 6f * s), iconY, 60f * s, icon), $"+{taken.Count - shown}", _soulStyle);
                }
            }
        }

        private void DrawBossBar(float s, float a)
        {
            if (boss == null || boss.Health == null)
                return;

            float max = Mathf.Max(1f, boss.Health.Max);
            float width = Mathf.Min(760f * s, Screen.width * 0.62f);
            Vector2 shake = _bossHit > 0.01f ? Random.insideUnitCircle * 3f * s * _bossHit : Vector2.zero;
            var bar = new Rect((Screen.width - width) * 0.5f + shake.x, 52f * s - (1f - a) * 40f * s + shake.y, width, 20f * s);

            // Имя — крупно, наклонно, с обводкой; справа — цифры
            Outlined(new Rect(bar.x, bar.y - 40f * s, width, 38f * s), bossName, _bossStyle, Color.white, Color.black, 3f * s, a);
            Outlined(new Rect(bar.x, bar.y - 30f * s, width, 28f * s),
                $"{Mathf.CeilToInt(boss.Health.Current)} / {Mathf.CeilToInt(max)}", _bossNumberStyle,
                new Color(0.85f, 0.88f, 0.95f), Color.black, 2f * s, a);

            Fill(new Rect(bar.x + 3f * s, bar.y + 3f * s, bar.width, bar.height), new Color(0f, 0f, 0f, 0.25f), a);
            Fill(bar, new Color(0.02f, 0.02f, 0.04f, 0.5f), a);
            float border = Mathf.Max(1f, 2f * s);
            var inner = new Rect(bar.x + border + 1f, bar.y + border + 1f, bar.width - (border + 1f) * 2f, bar.height - (border + 1f) * 2f);
            Fill(new Rect(inner.x, inner.y, inner.width * Mathf.Clamp01(_bossTrail / max), inner.height), damageColor, a);
            float ratio = Mathf.Clamp01(_bossShown / max);
            Fill(new Rect(inner.x, inner.y, inner.width * ratio, inner.height), Color.Lerp(healthColor, Color.white, _bossHit), a);
            Fill(new Rect(inner.x, inner.y, inner.width * ratio, Mathf.Max(1f, 3f * s)), new Color(1f, 1f, 1f, 0.6f), a);
            Frame(bar, border, Color.white, a);

            // Отметки фаз
            for (int i = 1; i < boss.PhaseCount; i++)
            {
                float threshold = boss.GetPhaseThreshold(i);
                if (threshold <= 0f || threshold >= 1f)
                    continue;
                float x = inner.x + inner.width * threshold;
                Fill(new Rect(x - 1f * s, bar.y - 4f * s, Mathf.Max(2f, 3f * s), bar.height + 8f * s), Color.white, a);
                var pip = new Rect(x - 5f * s, bar.yMax + 4f * s, 10f * s, 10f * s);
                var matrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, pip.center);
                Fill(pip, boss.PhaseIndex >= i ? damageColor : Color.white, a);
                GUI.matrix = matrix;
            }
        }

        // =====================================================================
        // Помощники
        // =====================================================================

        private static void Tint(Color color, float alpha) => GUI.color = new Color(color.r, color.g, color.b, color.a * alpha);

        private static void Fill(Rect rect, Color color, float alpha)
        {
            Tint(color, alpha);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }

        private static void Frame(Rect rect, float width, Color color, float alpha)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, width), color, alpha);
            Fill(new Rect(rect.x, rect.yMax - width, rect.width, width), color, alpha);
            Fill(new Rect(rect.x, rect.y, width, rect.height), color, alpha);
            Fill(new Rect(rect.xMax - width, rect.y, width, rect.height), color, alpha);
        }

        private static void Corners(Rect rect, float length, float width, Color color, float alpha)
        {
            float h = width * 0.5f;
            Fill(new Rect(rect.x - h, rect.y - h, length, width), color, alpha);
            Fill(new Rect(rect.x - h, rect.y - h, width, length), color, alpha);
            Fill(new Rect(rect.xMax - length + h, rect.y - h, length, width), color, alpha);
            Fill(new Rect(rect.xMax - h, rect.y - h, width, length), color, alpha);
            Fill(new Rect(rect.x - h, rect.yMax - h, length, width), color, alpha);
            Fill(new Rect(rect.x - h, rect.yMax - length + h, width, length), color, alpha);
            Fill(new Rect(rect.xMax - length + h, rect.yMax - h, length, width), color, alpha);
            Fill(new Rect(rect.xMax - h, rect.yMax - length + h, width, length), color, alpha);
        }

        /// <summary>Текст с обводкой — читается и на белом мире, и на тёмной плашке.</summary>
        private static void Outlined(Rect rect, string text, GUIStyle style, Color color, Color outline, float thickness, float alpha)
        {
            GUI.color = Color.white;
            style.normal.textColor = new Color(outline.r, outline.g, outline.b, alpha);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 0.25f;
                GUI.Label(new Rect(rect.x + Mathf.Cos(angle) * thickness, rect.y + Mathf.Sin(angle) * thickness, rect.width, rect.height),
                    text, style);
            }
            style.normal.textColor = new Color(color.r, color.g, color.b, alpha);
            GUI.Label(rect, text, style);
        }

        private static string Spaced(string text) => string.Join(" ", text.ToCharArray());

        private void EnsureStyles(float scale)
        {
            if (Mathf.Approximately(_styleScale, scale) && _nameStyle != null)
                return;
            _styleScale = scale;

            GUIStyle Make(int size, FontStyle fontStyle, TextAnchor anchor)
            {
                return new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.RoundToInt(size * scale),
                    fontStyle = fontStyle,
                    alignment = anchor,
                    wordWrap = false,
                };
            }

            _nameStyle = Make(18, FontStyle.Bold, TextAnchor.MiddleLeft);
            _numberStyle = Make(16, FontStyle.Bold, TextAnchor.MiddleRight);
            _soulStyle = Make(20, FontStyle.Bold, TextAnchor.MiddleLeft);
            _keyStyle = Make(14, FontStyle.Bold, TextAnchor.MiddleCenter);
            _bossStyle = Make(30, FontStyle.BoldAndItalic, TextAnchor.LowerLeft);
            _bossNumberStyle = Make(16, FontStyle.Bold, TextAnchor.LowerRight);
        }
    }
}
