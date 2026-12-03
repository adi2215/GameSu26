using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Adilet
{
    /// <summary>
    /// Настройки стилизованного пост-эффекта для Volume:
    /// пикселизация, дизеринг с ограничением палитры, радиальный блюр, RGB-сплит.
    /// Добавляется в Volume Profile: Add Override → Adilet → Stylized Post.
    /// Работает только вместе с StylizedPostFeature в URP Renderer.
    /// </summary>
    [Serializable, VolumeComponentMenu("Adilet/Stylized Post")]
    public sealed class StylizedPost : VolumeComponent
    {
        [Tooltip("Размер «пикселя» в пикселях экрана. 1 = выключено.")]
        public ClampedIntParameter pixelSize = new(1, 1, 16);

        [Tooltip("Уровней яркости на канал. 0 = без ограничения палитры (и без дизеринга).")]
        public ClampedIntParameter colorLevels = new(0, 0, 64);

        [Tooltip("Сила дизеринга (матрица Байера 4x4) при ограниченной палитре.")]
        public ClampedFloatParameter ditherStrength = new(1f, 0f, 1f);

        [Tooltip("Сила радиального блюра к центру. 0 = выключено.")]
        public ClampedFloatParameter radialBlur = new(0f, 0f, 0.3f);

        [Tooltip("Центр радиального блюра в координатах экрана (0..1).")]
        public Vector2Parameter radialCenter = new(new Vector2(0.5f, 0.5f));

        [Tooltip("Количество выборок радиального блюра. Больше = мягче и дороже.")]
        public ClampedIntParameter radialSamples = new(8, 2, 16);

        [Tooltip("Смещение красного и синего каналов в пикселях. 0 = выключено.")]
        public ClampedFloatParameter rgbSplit = new(0f, 0f, 20f);

        [Tooltip("Направление RGB-сплита в градусах.")]
        public ClampedFloatParameter rgbSplitAngle = new(0f, 0f, 360f);

        public bool IsActive() =>
            active && (pixelSize.value > 1
                       || colorLevels.value >= 2
                       || radialBlur.value > 0f
                       || rgbSplit.value > 0f);
    }
}
