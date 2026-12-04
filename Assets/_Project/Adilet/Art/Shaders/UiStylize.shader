// Стилизация интерфейса (Adilet): IMGUI рисуется в текстуру (UiStylize.Begin/End), а этот шейдер выводит её на экран
// «под эффекты», как и мир, но читаемо:
//   • текст не пикселизуется (сетка 1:1 по умолчанию) и прозрачность не режется ступеньками — чтобы читался;
//   • глубина цвета PS1: те же уровни и матрица дизеринга, что у пост-эффекта мира (StylizedPost),
//     узор дизеринга и строк ЭЛТ — в «клетках» по 2 пикселя (на 1080p), как пиксели интерфейса в духе PS1;
//   • строки ЭЛТ, лёгкое мерцание, постоянный небольшой RGB-сдвиг;
//   • вспышки мира: RGB-сплит ударов, белый переход, импакт-кадры (значения берутся из Volume);
//   • помехи-глитч: полосы строк сдвигаются (при появлении окон и иногда сами по себе).
// Текстура — с премультиплицированной альфой (IMGUI рисует поверх прозрачного), смешивание One / OneMinusSrcAlpha.
Shader "Hidden/Adilet/UiStylize"
{
    Properties
    {
        _MainTex ("UI", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "UiStylize"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl" // LinearToSRGB / SRGBToLinear

            TEXTURE2D(_MainTex);
            SamplerState sampler_ui_point_clamp;

            float4 _UiSize;       // xy = размер экрана, z = размер пикселя интерфейса, w = время
            float4 _UiColor;      // x = уровни цвета, y = сила дизеринга, z = строки ЭЛТ, w = мерцание
            float4 _UiSplit;      // xy = RGB-сдвиг в пикселях экрана, z = глитч 0..1, w = зерно
            float4 _UiFade;       // x = белый переход, y = импакт-кадр, z = негатив, w = порог тёмного
            float4 _UiFadeColor;  // цвет перехода (линейный)
            float4 _UiImpact;     // x = порог яркого, y = размер клетки узора (дизеринг, строки ЭЛТ, полосы помех)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            // Матрица дизеринга PlayStation (как в StylizedPost)
            static const float PS1_DITHER[16] =
            {
                -4.0,  0.0, -3.0,  1.0,
                 2.0, -2.0,  3.0, -1.0,
                -3.0,  1.0, -4.0,  0.0,
                 3.0, -1.0,  2.0, -2.0
            };

            float PS1Dither(uint2 p)
            {
                return PS1_DITHER[(p.y & 3u) * 4u + (p.x & 3u)] / 8.0;
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 SampleUi(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_ui_point_clamp, uv, 0);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 size = max(_UiSize.xy, 1.0);
                float pixelSize = max(1.0, _UiSize.z);
                float patternSize = max(1.0, _UiImpact.y);
                float time = _UiSize.w;
                float2 screenPixel = floor(input.uv * size);
                float2 block = floor(screenPixel / pixelSize);
                float2 patternCell = floor(screenPixel / patternSize);

                // Глитч: некоторые полосы строк сдвигаются вбок
                float glitch = saturate(_UiSplit.z);
                float frame = floor(time * 20.0);
                float band = floor(patternCell.y / 3.0);
                if (glitch > 0.0 && Hash(float2(band, frame + _UiSplit.w)) < glitch * 0.45)
                    block.x += round((Hash(float2(band + 7.0, frame)) - 0.5) * (6.0 + 30.0 * glitch) * patternSize / pixelSize);

                float2 uv = (block + 0.5) * pixelSize / size;

                // RGB-сдвиг: красный в одну сторону, синий в другую (сильнее при глитче)
                float2 split = _UiSplit.xy / size * (1.0 + glitch * 3.0);
                half4 center = SampleUi(uv);
                half4 red = SampleUi(uv + split);
                half4 blue = SampleUi(uv - split);
                half alpha = max(center.a, max(red.a, blue.a));
                if (alpha <= 0.002)
                    return 0;

                // Из премультиплицированного — в обычный цвет
                float3 color = float3(red.r, center.g, blue.b) / max(alpha, 1e-3);

                // Белый переход мира — интерфейс тоже «засвечивается»
                color = lerp(color, _UiFadeColor.rgb, saturate(_UiFade.x));

                // Импакт-кадр: два тона, как у мира
                if (_UiFade.y > 0.0)
                {
                    float luma = dot(LinearToSRGB(saturate(color)), float3(0.299, 0.587, 0.114));
                    float ink = (luma < _UiFade.w || luma > _UiImpact.x) ? 1.0 : 0.0;
                    float paper = _UiFade.z > 0.5 ? ink : 1.0 - ink;
                    color = lerp(color, paper.xxx, _UiFade.y);
                }

                // Глубина цвета PS1 с дизерингом (в sRGB). Прозрачность не трогаем — иначе края букв рвутся
                uint2 cell = (uint2)patternCell;
                float dither = PS1Dither(cell) * _UiColor.y;
                float levels = _UiColor.x;
                if (levels >= 2.0)
                {
                    float steps = levels - 1.0;
                    float3 s = LinearToSRGB(saturate(color));
                    s = floor(s * steps + 0.5 + dither) / steps;
                    color = SRGBToLinear(saturate(s));
                }

                // Строки ЭЛТ и мерцание
                color *= 1.0 - _UiColor.z * fmod(patternCell.y, 2.0);
                color *= 1.0 + (Hash(float2(frame, 3.1)) - 0.5) * _UiColor.w;

                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
