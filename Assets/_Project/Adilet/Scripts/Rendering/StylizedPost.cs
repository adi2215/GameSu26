using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    public enum ToneMode
    {
        Off = 0,
        Bayer = 1,      // мелкий упорядоченный дизеринг
        Halftone = 2,   // точки, как в комиксах
        Crosshatch = 3  // штриховка «крестиками», как в манге
    }

    [Serializable]
    public sealed class ToneModeParameter : VolumeParameter<ToneMode>
    {
        public ToneModeParameter(ToneMode value, bool overrideState = false) : base(value, overrideState) { }
    }

    /// <summary>
    /// Настройки стилизованного пост-эффекта (Add Override → Adilet → Stylized Post):
    /// пикселизация в низкое разрешение как у PS1 (можно только по краям), узор-скринтон в тенях (точки/штриховка),
    /// ограничение палитры, радиальный блюр и RGB-сплит.
    /// Работает вместе с StylizedPostFeature в URP Renderer.
    /// </summary>
    [Serializable, VolumeComponentMenu("Adilet/Stylized Post")]
    public sealed class StylizedPost : VolumeComponent
    {
        [Tooltip("Виртуальное разрешение по высоте, как у PS1 (240–270). 0 = использовать Pixel Size.")]
        public ClampedIntParameter targetHeight = new(0, 0, 1080);

        [Tooltip("Размер «пикселя» в пикселях экрана (если Target Height = 0). 1 = выключено.")]
        public ClampedIntParameter pixelSize = new(1, 1, 16);

        [Tooltip("0 = пикселизация по всему экрану, 1 = только по краям (центр чёткий, переход дизерингом).")]
        public ClampedFloatParameter pixelMask = new(0f, 0f, 1f);

        [Tooltip("Узор в тенях: точки, штриховка или дизеринг.")]
        public ToneModeParameter toneMode = new(ToneMode.Off);

        [Tooltip("Размер ячейки узора в пикселях.")]
        public ClampedFloatParameter toneScale = new(6f, 2f, 24f);

        [Tooltip("Насколько заметен узор.")]
        public ClampedFloatParameter toneStrength = new(0.6f, 0f, 1f);

        [Tooltip("Узор появляется там, где яркость ниже порога (0..1). Меньше = только в самых тёмных местах.")]
        public ClampedFloatParameter toneThreshold = new(0.4f, 0.01f, 1f);

        [Tooltip("0 = узор везде, 1 = только ближе к краям экрана.")]
        public ClampedFloatParameter toneEdgeMask = new(0f, 0f, 1f);

        [Tooltip("Цвет «чернил» узора.")]
        public ColorParameter toneColor = new(new Color(0.03f, 0.03f, 0.08f), false, false, true);

        [Tooltip("Уровней яркости на канал (PS1 = 32). Меньше = заметнее дизеринг. 0 = выключено.")]
        public ClampedIntParameter colorLevels = new(0, 0, 64);

        [Tooltip("Сила дизеринга PS1 (матрица 4x4 на виртуальных пикселях). Больше 1 = узор ярче.")]
        public ClampedFloatParameter ditherStrength = new(1f, 0f, 2f);

        [Tooltip("Размер клетки дизеринга в виртуальных пикселях.")]
        public ClampedIntParameter ditherScale = new(1, 1, 4);

        [Tooltip("Тёмные строки как на ЭЛТ-телевизоре.")]
        public ClampedFloatParameter scanlines = new(0f, 0f, 1f);

        [Tooltip("Сила радиального блюра к центру. 0 = выключено.")]
        public ClampedFloatParameter radialBlur = new(0f, 0f, 0.3f);

        [Tooltip("Центр радиального блюра в координатах экрана (0..1).")]
        public Vector2Parameter radialCenter = new(new Vector2(0.5f, 0.5f));

        [Tooltip("Количество выборок радиального блюра.")]
        public ClampedIntParameter radialSamples = new(8, 2, 16);

        [Tooltip("Смещение красного и синего каналов в пикселях. 0 = выключено.")]
        public ClampedFloatParameter rgbSplit = new(0f, 0f, 20f);

        [Tooltip("Направление RGB-сплита в градусах.")]
        public ClampedFloatParameter rgbSplitAngle = new(0f, 0f, 360f);

        [Tooltip("Белый переход: 0 = нет, 1 = весь экран белый. Заполняется дизерингом от центра.")]
        public ClampedFloatParameter whiteFade = new(0f, 0f, 1f);

        [Tooltip("Цвет перехода.")]
        public ColorParameter fadeColor = new(Color.white, false, false, true);

        [Header("Импакт-кадр (аниме)")]
        [Tooltip("Картинка в два тона, как кадр удара в аниме: 0 = нет, 1 = полностью. Обычно включается на 2–4 кадра из ScreenFx.ImpactFrames.")]
        public ClampedFloatParameter impactFrame = new(0f, 0f, 1f);

        [Tooltip("Негатив: фон чёрный, герои и вспышки белые.")]
        public BoolParameter impactInvert = new(false);

        [Tooltip("Всё темнее этого — «чернила» (силуэты).")]
        public ClampedFloatParameter impactLow = new(0.35f, 0f, 1f);

        [Tooltip("Всё ярче этого — тоже «чернила» (вспышки, лазер), остальное — «бумага».")]
        public ClampedFloatParameter impactHigh = new(0.93f, 0f, 1f);

        [Tooltip("Радиальные линии скорости от центра удара.")]
        public ClampedFloatParameter impactLines = new(0.7f, 0f, 1f);

        [Tooltip("Центр линий скорости (0..1 экрана).")]
        public Vector2Parameter impactCenter = new(new Vector2(0.5f, 0.5f));

        public bool IsActive() =>
            active && (pixelSize.value > 1
                       || targetHeight.value > 0
                       || scanlines.value > 0f
                       || whiteFade.value > 0f
                       || (toneMode.value != ToneMode.Off && toneStrength.value > 0f)
                       || colorLevels.value >= 2
                       || radialBlur.value > 0f
                       || rgbSplit.value > 0f
                       || impactFrame.value > 0f);
    }
}
