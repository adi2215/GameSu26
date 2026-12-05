using System.Collections.Generic;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Текст «вразрядку» (IMGUI) с плавным межбуквенным интервалом.
    /// Раньше разрядку делали пробелами между буквами: при анимации их число менялось скачком (1 → 2),
    /// и надпись (например «П Р О Л О Г») резко «прыгала» по ширине. Здесь каждая буква ставится отдельно,
    /// а интервал задаётся в пикселях — без скачков.
    /// </summary>
    public static class TrackedText
    {
        private static readonly GUIContent Content = new();
        private static readonly Dictionary<(Font, int, FontStyle, char), float> Widths = new();

        /// <summary>Ширина пробела в этом стиле, пикселей.</summary>
        public static float SpaceWidth(GUIStyle style) => CharWidth(style, ' ');

        /// <summary>Интервал как у старого Spaced(text, spread): spread × 2 пробела, только плавно.</summary>
        public static float SpreadToTracking(GUIStyle style, float spread) => Mathf.Max(0f, spread) * 2f * SpaceWidth(style);

        /// <summary>Ширина строки с интервалом tracking (пикселей между соседними буквами).</summary>
        public static float Measure(GUIStyle style, string text, float tracking)
        {
            if (string.IsNullOrEmpty(text))
                return 0f;
            float width = 0f;
            foreach (char c in text)
                width += CharWidth(style, c);
            return width + tracking * (text.Length - 1);
        }

        /// <summary>Как GUI.Label(rect, Spaced(text, spread), style), только интервал меняется плавно.</summary>
        public static void Spaced(Rect rect, string text, GUIStyle style, float spread) =>
            Label(rect, text, style, SpreadToTracking(style, spread));

        /// <summary>
        /// Рисует text в rect с горизонтальным выравниванием стиля; tracking — добавочные пиксели между буквами.
        /// Перенос строк не поддерживается (это для заголовков).
        /// </summary>
        public static void Label(Rect rect, string text, GUIStyle style, float tracking)
        {
            if (string.IsNullOrEmpty(text) || style == null)
                return;

            float total = Measure(style, text, tracking);
            var alignment = style.alignment;
            int column = (int)alignment % 3; // 0 — левый край, 1 — центр, 2 — правый
            int row = (int)alignment / 3;    // 0 — верх, 1 — середина, 2 — низ

            float x = column switch
            {
                0 => rect.x + style.padding.left,
                2 => rect.xMax - style.padding.right - total,
                _ => rect.center.x - total * 0.5f
            };

            bool wrap = style.wordWrap;
            var clipping = style.clipping;
            style.alignment = row == 0 ? TextAnchor.UpperLeft : row == 2 ? TextAnchor.LowerLeft : TextAnchor.MiddleLeft;
            style.wordWrap = false;
            style.clipping = TextClipping.Overflow;
            try
            {
                float slack = Mathf.Max(8f, style.fontSize * 0.6f);
                foreach (char c in text)
                {
                    float width = CharWidth(style, c);
                    if (!char.IsWhiteSpace(c))
                    {
                        float left = Mathf.Round(x) - style.padding.left;
                        var cell = new Rect(left, rect.y, width + style.padding.horizontal + slack, rect.height);
                        Content.text = c.ToString();
                        GUI.Label(cell, Content, style);
                    }
                    x += width + tracking;
                }
            }
            finally
            {
                style.alignment = alignment;
                style.wordWrap = wrap;
                style.clipping = clipping;
                Content.text = null;
            }
        }

        private static float CharWidth(GUIStyle style, char c)
        {
            var font = style.font != null ? style.font : GUI.skin != null ? GUI.skin.font : null;
            var key = (font, style.fontSize, style.fontStyle, c);
            if (Widths.TryGetValue(key, out float width))
                return width;

            if (char.IsWhiteSpace(c))
            {
                // Пробел отдельно меряется ненадёжно — берём разницу «I I» и «II».
                Content.text = "I I";
                float with = style.CalcSize(Content).x;
                Content.text = "II";
                width = Mathf.Max(1f, with - style.CalcSize(Content).x);
            }
            else
            {
                Content.text = c.ToString();
                width = Mathf.Max(0f, style.CalcSize(Content).x - style.padding.horizontal);
            }

            Content.text = null;
            if (Widths.Count > 4096)
                Widths.Clear();
            Widths[key] = width;
            return width;
        }
    }
}
