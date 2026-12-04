using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Игровой HUD (IMGUI «под эффекты», UiStylize), в стиле игры — прозрачная тень вместо плашки, светлые рамки,
    /// пиксельные иконки:
    ///   • слева сверху — имя, крупная полоса ОЗ (белая; урон оставляет красный «след», который догорает с задержкой;
    ///     при ударе рамка вспыхивает красным, при малом ОЗ полоса пульсирует), цифры;
    ///   • под ней — души (SoulBank): иконка-призрак, количество, ромбики до следующего дара и подсказка [TAB] ДАР ДУШ;
    ///   • ниже — иконки взятых улучшений (рамка цвета редкости);
    ///   • сверху по центру во время боя — полоса босса с именем, «следом» урона и отметками фаз.
    /// Прячется в катсценах, диалогах и пока открыты карточки. При ударе по героине HUD вздрагивает и «глючит».
    /// </summary>
    public class GameplayHud : MonoBehaviour
    {
        [SerializeField] private TestPlayer player;
        [SerializeField] private string heroName = "Вела";

        [Header("Босс")]
        [Tooltip("Пусто — найдётся сам (первый босс в бою: BossBrain или AngelBoss).")]
        [SerializeField] private BossBrain boss;
        [Tooltip("Имя над полосой, если босс не задаёт своё.")]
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
        private float _alpha, _soulFlash, _giftFlash;
        private bool _giftReady;
        private IBossBar _bar;
        private float _nextBossSearch;
        private int _lastSouls = -1;

        private Texture2D _fade;
        private GUIStyle _nameStyle, _numberStyle, _soulStyle, _keyStyle, _giftStyle, _bossStyle, _bossNumberStyle;
        private float _styleScale = -1f;

        private void Awake()
        {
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
            Destroy(_fade);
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

            // Дар стал доступен — короткая вспышка у [TAB]
            bool giftReady = SoulBank.CanBuy && SoulGifts.Exists;
            if (giftReady && !_giftReady)
                _giftFlash = 1f;
            _giftReady = giftReady;
            _giftFlash = Mathf.MoveTowards(_giftFlash, 0f, dt * 0.9f);

            // --- Босс (Слизень, ангел — любой IBossBar)
            if (!Exists(_bar) && boss != null)
                _bar = boss;
            if ((!Exists(_bar) || !_bar.gameObject.activeInHierarchy || !_bar.FightStarted || _bar.IsDead) &&
                Time.unscaledTime >= _nextBossSearch)
            {
                _nextBossSearch = Time.unscaledTime + 0.5f;
                var found = FindFightingBoss();
                if (found != null)
                    _bar = found;
            }
            var bar = Exists(_bar) ? _bar : null;
            bool bossActive = bar != null && bar.gameObject.activeInHierarchy && bar.FightStarted && !bar.IsDead &&
                              bar.Health != null && !GameHud.LetterboxOn;
            _bossAppear = Mathf.MoveTowards(_bossAppear, bossActive ? 1f : 0f, dt * 3f);
            if (bar != null && bar.Health != null)
            {
                float current = bar.Health.Current;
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
                _bossShown = Mathf.MoveTowards(_bossShown, current, bar.Health.Max * 3f * dt);
                if (_bossTrailDelay > 0f)
                    _bossTrailDelay -= dt;
                else
                    _bossTrail = Mathf.MoveTowards(_bossTrail, current, bar.Health.Max * 0.35f * dt);
                _bossTrail = Mathf.Max(_bossTrail, _bossShown);
            }
            _bossHit = Mathf.MoveTowards(_bossHit, 0f, dt * 4f);

            // --- Видимость: только когда героиня в игре
            bool visible = player != null && player.InputEnabled && !GameHud.LetterboxOn && !UpgradeCardsUI.IsOpen;
            _alpha = Mathf.MoveTowards(_alpha, visible ? 1f : 0f, dt * 4f);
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

            float height = 84f * s; // имя + полоса ОЗ + души

            // --- Прозрачная тень под панелью: плотнее слева, растворяется вправо (мир просвечивает)
            float plateRight = x0 + 32f * s + 330f * s + 150f * s;
            var plate = new Rect(x0 - 26f * s, y0 - 26f * s, plateRight - (x0 - 26f * s), height + 52f * s);
            Tint(new Color(panel.r, panel.g, panel.b, shadeOpacity), a);
            GUI.DrawTexture(plate, _fade, ScaleMode.StretchToFill);
            // Тонкая светлая линия сверху — тоже растворяется
            Tint(new Color(accent.r, accent.g, accent.b, 0.6f), a);
            GUI.DrawTexture(new Rect(plate.x + 14f * s, y0 - 12f * s, plate.width * 0.75f, Mathf.Max(1f, 2f * s)), _fade,
                ScaleMode.StretchToFill);

            // При ударе тень вспыхивает красным
            if (_hurt > 0.01f)
            {
                Tint(new Color(damageColor.r, damageColor.g, damageColor.b, 0.35f * _hurt), a);
                GUI.DrawTexture(plate, _fade, ScaleMode.StretchToFill);
            }

            float x1 = x0;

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
            Color barFrame = low ? Color.Lerp(accent, damageColor, 0.5f + 0.5f * Mathf.Sin(now * 7f)) : accent;
            Frame(bar, border, Color.Lerp(barFrame, damageColor, _hurt), a);
            if (_hurt > 0.01f)
                Corners(bar, 10f * s, Mathf.Max(2f, 3f * s), Color.Lerp(accent, damageColor, _hurt), a);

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
                // В стиле HUD: тёмная клавиша с тонкой светлой рамкой и «скобками» по углам (как у полосы ОЗ при ударе),
                // надпись — наклонная, белая с тёмной обводкой (как имя босса), под ней светлая черта-переливание
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 4f);
                float flashGrow = _giftFlash * _giftFlash;
                float keyW = 58f * s, keyH = 26f * s;
                float keyX = pipX + cost * 18f * s + 12f * s;
                var key = new Rect(keyX, soulY + 14f * s - keyH * 0.5f, keyW, keyH);

                Fill(key, new Color(panel.r, panel.g, panel.b, 0.9f), a);
                Fill(new Rect(key.x, key.y, key.width, Mathf.Max(1f, 2f * s)), new Color(accent.r, accent.g, accent.b, 0.35f), a);
                Frame(key, Mathf.Max(1f, 2f * s), Color.Lerp(accent, Color.white, pulse), a);
                float spread = (2f + 3f * pulse + 14f * flashGrow) * s;
                var bracket = new Rect(key.x - spread, key.y - spread, key.width + spread * 2f, key.height + spread * 2f);
                Corners(bracket, 8f * s, Mathf.Max(2f, 2.5f * s), accent, a * (0.55f + 0.45f * pulse) * (1f - 0.5f * flashGrow));
                if (_giftFlash > 0.01f)
                    Frame(bracket, Mathf.Max(1f, 2f * s), Color.white, a * _giftFlash);
                Outlined(key, Spaced("TAB"), _keyStyle, Color.white, new Color(0.02f, 0.02f, 0.05f), 1.5f * s, a);

                var label = new Rect(key.xMax + 12f * s, soulY - 1f * s, 200f * s, 30f * s);
                Outlined(label, "ДАР ДУШ", _giftStyle, Color.Lerp(accent, Color.white, 0.5f + 0.5f * pulse + _giftFlash),
                    new Color(0.02f, 0.02f, 0.05f), 2f * s, a);
                // Светлая черта под надписью: «переливается» слева направо
                float lineWidth = 118f * s;
                float sweep = Mathf.Repeat(now * 0.7f, 1.4f);
                Tint(new Color(accent.r, accent.g, accent.b, 0.35f + 0.3f * pulse), a);
                GUI.DrawTexture(new Rect(label.x, label.yMax - 2f * s, lineWidth, Mathf.Max(1f, 2f * s)), _fade, ScaleMode.StretchToFill);
                if (sweep < 1f)
                    Fill(new Rect(label.x + lineWidth * sweep, label.yMax - 3f * s, 16f * s, Mathf.Max(2f, 3f * s)), Color.white,
                        a * Mathf.Sin(sweep * Mathf.PI));
                Tint(Color.white, a);
            }

            // --- Иконки взятых улучшений
            var taken = RunUpgrades.Taken;
            if (taken.Count > 0)
            {
                float iconY = y0 + height + 14f * s;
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

        private static bool Exists(IBossBar candidate) => candidate is Object unityObject && unityObject != null;

        /// <summary>Первый босс, с которым идёт бой.</summary>
        private static IBossBar FindFightingBoss()
        {
            foreach (var candidate in FindObjectsByType<BossBrain>(FindObjectsSortMode.None))
                if (candidate.FightStarted && !candidate.IsDead)
                    return candidate;
            foreach (var candidate in FindObjectsByType<AngelBoss>(FindObjectsSortMode.None))
                if (candidate.FightStarted && !candidate.IsDead)
                    return candidate;
            return null;
        }

        private void DrawBossBar(float s, float a)
        {
            var boss = Exists(_bar) ? _bar : null;
            if (boss == null || boss.Health == null)
                return;

            float max = Mathf.Max(1f, boss.Health.Max);
            float width = Mathf.Min(760f * s, Screen.width * 0.62f);
            Vector2 shake = _bossHit > 0.01f ? Random.insideUnitCircle * 3f * s * _bossHit : Vector2.zero;
            var bar = new Rect((Screen.width - width) * 0.5f + shake.x, 52f * s - (1f - a) * 40f * s + shake.y, width, 20f * s);

            // Имя — крупно, наклонно, с обводкой; справа — цифры
            Outlined(new Rect(bar.x, bar.y - 40f * s, width, 38f * s), boss.BarTitle ?? bossName, _bossStyle, Color.white, Color.black,
                3f * s, a);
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
            _keyStyle = Make(15, FontStyle.Bold, TextAnchor.MiddleCenter);
            _giftStyle = Make(22, FontStyle.BoldAndItalic, TextAnchor.MiddleLeft);
            _bossStyle = Make(30, FontStyle.BoldAndItalic, TextAnchor.LowerLeft);
            _bossNumberStyle = Make(16, FontStyle.Bold, TextAnchor.LowerRight);
        }
    }
}
