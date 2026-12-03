// Полноэкранный стилизованный пост-эффект в духе PS1 (Adilet):
// 1) низкое разрешение (пикселизация; можно оставить центр чётким — переход дизерингом)
// 2) радиальный блюр + RGB-сплит
// 3) глубина цвета как у PS1: мало уровней на канал + фирменная матрица дизеринга 4x4
// 4) скринтон в самых тёмных местах: дизеринг / точки / штриховка «крестиками»
// 5) строки ЭЛТ-телевизора
// 6) белый переход: экран «засвечивается» дизерингом от центра
// 7) импакт-кадр как в аниме: картинка в два тона (+ негатив) и радиальные линии скорости
// Все узоры считаются в «виртуальных» пикселях, поэтому выглядят как настоящий пиксель-арт.
Shader "Hidden/Adilet/StylizedPost"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Blend Off Cull Off

        Pass
        {
            Name "StylizedPost"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _StylizedSize;   // xy = размер цели в пикселях, zw = 1 / размер
            float4 _PixelParams;    // x = размер пикселя, y = уровни цвета, z = сила дизеринга, w = маска пикселизации
            float4 _RadialParams;   // xy = центр, z = сила, w = количество выборок
            float4 _SplitParams;    // xy = смещение красного/синего канала в UV
            float4 _ToneParams;     // x = режим, y = размер ячейки (вирт. пикс.), z = сила, w = порог тени
            float4 _ToneParams2;    // x = маска краёв для узора
            float4 _ToneColor;      // цвет «чернил» (линейный)
            float4 _CrtParams;      // x = сила строк ЭЛТ, y = размер клетки дизеринга
            float4 _FadeParams;     // x = белый переход 0..1
            float4 _FadeColor;      // цвет перехода (линейный)
            float4 _ImpactParams;   // x = импакт-кадр 0..1, y = негатив, z = порог тёмного, w = линии скорости
            float4 _ImpactParams2;  // xy = центр линий, z = порог яркого

            static const float BAYER4[16] =
            {
                 0.0,  8.0,  2.0, 10.0,
                12.0,  4.0, 14.0,  6.0,
                 3.0, 11.0,  1.0,  9.0,
                15.0,  7.0, 13.0,  5.0
            };

            // Матрица дизеринга PlayStation (значения добавлялись к 8-битному цвету перед обрезкой до 5 бит)
            static const float PS1_DITHER[16] =
            {
                -4.0,  0.0, -3.0,  1.0,
                 2.0, -2.0,  3.0, -1.0,
                -3.0,  1.0, -4.0,  0.0,
                 3.0, -1.0,  2.0, -2.0
            };

            float Bayer4(uint2 p)
            {
                return (BAYER4[(p.y & 3u) * 4u + (p.x & 3u)] + 0.5) / 16.0;
            }

            float PS1Dither(uint2 p)
            {
                return PS1_DITHER[(p.y & 3u) * 4u + (p.x & 3u)] / 8.0; // -0.5 .. 0.375
            }

            float3 SampleSplit(float2 uv)
            {
                float r = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv + _SplitParams.xy, 0).r;
                float g = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0).g;
                float b = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv - _SplitParams.xy, 0).b;
                return float3(r, g, b);
            }

            // 0 в центре экрана, 1 у краёв (с учётом соотношения сторон)
            float EdgeFactor(float2 uv)
            {
                float aspect = _StylizedSize.x * _StylizedSize.w;
                float2 d = (uv - 0.5) * float2(aspect, 1.0);
                return smoothstep(0.2, 0.8, length(d));
            }

            // Узор «чернил»: 1 = закрасить, 0 = оставить
            float ToneInk(float2 p, float darkness)
            {
                int mode = (int)round(_ToneParams.x);
                float cell = max(2.0, _ToneParams.y);

                if (mode == 1)
                    return step(Bayer4((uint2)p), darkness);

                if (mode == 2)
                {
                    // Точки на сетке под 45°: чем темнее, тем крупнее точка
                    float2 r = float2(p.x + p.y, p.x - p.y) * (0.70710678 / cell);
                    float2 c = frac(r) - 0.5;
                    return step(length(c), sqrt(darkness) * 0.62);
                }

                // Штриховка: сначала одна диагональ, темнее — вторая («крестики»), ещё темнее — горизонталь
                float width = 0.2 + 0.25 * darkness;
                float lineA = step(frac((p.x + p.y) / cell), width) * step(0.15, darkness);
                float lineB = step(frac((p.x - p.y) / cell), width) * step(0.5, darkness);
                float lineC = step(frac(p.y / cell + 0.5), width * 0.8) * step(0.8, darkness);
                return saturate(lineA + lineB + lineC);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 screenUV = input.texcoord;
                float2 screenPixel = floor(screenUV * _StylizedSize.xy);
                float edge = EdgeFactor(screenUV);

                // Виртуальная сетка (низкое разрешение)
                float pixelSize = max(1.0, _PixelParams.x);
                float2 blockCount = _StylizedSize.xy / pixelSize;
                float2 block = floor(screenUV * blockCount);
                float2 virtualPixel = pixelSize > 1.0 ? block : screenPixel;

                // 1. Пикселизация с маской: граница чёткой и пиксельной зоны тоже дизерингом
                float2 uv = screenUV;
                if (pixelSize > 1.0)
                {
                    float amount = lerp(1.0, edge, saturate(_PixelParams.w));
                    if (amount > Bayer4((uint2)block))
                        uv = (block + 0.5) / blockCount;
                }

                // 2. Радиальный блюр (к центру) + RGB-сплит
                float3 color;
                int samples = (int)_RadialParams.w;
                if (_RadialParams.z > 0.0001 && samples > 1)
                {
                    float2 toCenter = _RadialParams.xy - uv;
                    color = 0;
                    [loop]
                    for (int i = 0; i < samples; i++)
                    {
                        float t = i / (float)(samples - 1);
                        color += SampleSplit(uv + toCenter * (_RadialParams.z * t));
                    }
                    color /= samples;
                }
                else
                {
                    color = SampleSplit(uv);
                }

                // 3. Глубина цвета PS1: дизеринг 4x4 на виртуальных пикселях, потом обрезка уровней (в sRGB)
                float levels = _PixelParams.y;
                if (levels >= 2.0)
                {
                    float steps = levels - 1.0;
                    uint2 ditherCell = (uint2)floor(virtualPixel / max(1.0, _CrtParams.y));
                    float3 s = LinearToSRGB(saturate(color));
                    s = floor(s * steps + 0.5 + PS1Dither(ditherCell) * _PixelParams.z) / steps;
                    color = SRGBToLinear(saturate(s));
                }

                // 4. Скринтон в тенях
                if (_ToneParams.x > 0.5 && _ToneParams.z > 0.0)
                {
                    float luma = dot(LinearToSRGB(saturate(color)), float3(0.299, 0.587, 0.114));
                    float threshold = max(0.001, _ToneParams.w);
                    float darkness = saturate((threshold - luma) / threshold);
                    float mask = lerp(1.0, edge, saturate(_ToneParams2.x));
                    float ink = ToneInk(virtualPixel, darkness) * _ToneParams.z * mask;
                    color = lerp(color, _ToneColor.rgb, ink);
                }

                // 7. Импакт-кадр: тёмное и самое яркое (вспышки, лазер) — «чернила», остальное — «бумага»
                float impact = _ImpactParams.x;
                if (impact > 0.0)
                {
                    float luma = dot(LinearToSRGB(saturate(color)), float3(0.299, 0.587, 0.114));
                    float ink = (luma < _ImpactParams.z || luma > _ImpactParams2.z) ? 1.0 : 0.0;

                    // Линии скорости: лучи от центра удара, у каждого своя толщина и начало
                    if (_ImpactParams.w > 0.0)
                    {
                        float aspect = _StylizedSize.x * _StylizedSize.w;
                        float2 puv = pixelSize > 1.0 ? (block + 0.5) / blockCount : screenUV;
                        float2 d = (puv - _ImpactParams2.xy) * float2(aspect, 1.0);
                        float rays = (atan2(d.y, d.x) / 6.2831853 + 0.5) * 140.0;
                        float id = floor(rays);
                        float h = frac(sin(id * 12.9898) * 43758.5453);
                        float h2 = frac(sin(id * 78.233) * 12543.123);
                        float width = 0.12 + 0.4 * h;
                        float start = 0.25 + 0.45 * h2;
                        float lineMask = step(frac(rays), width) * step(start, length(d)) * step(0.35, h);
                        ink = max(ink, lineMask * _ImpactParams.w);
                    }

                    float paper = _ImpactParams.y > 0.5 ? ink : 1.0 - ink;
                    color = lerp(color, paper.xxx, impact);
                }

                // 5. Строки ЭЛТ: нижняя часть каждой виртуальной строки темнее
                if (_CrtParams.x > 0.0)
                {
                    float rowPhase = pixelSize > 1.0 ? frac(screenUV.y * blockCount.y) : frac(screenPixel.y * 0.5);
                    color *= 1.0 - _CrtParams.x * step(rowPhase, 0.4);
                }

                // 6. Белый переход: пиксели белеют от центра к краям с узором дизеринга
                float fade = _FadeParams.x;
                if (fade > 0.0)
                {
                    float aspect = _StylizedSize.x * _StylizedSize.w;
                    float radius = length((screenUV - 0.5) * float2(aspect, 1.0));
                    float pattern = Bayer4((uint2)virtualPixel) * 0.3 + saturate(radius * 1.2) * 0.7;
                    float cover = step(pattern, fade * 1.35 - 0.05);
                    color = lerp(color + fade * 0.6, _FadeColor.rgb, max(cover, fade * fade * fade));
                }

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
