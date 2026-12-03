// Полноэкранный стилизованный пост-эффект (Adilet):
// пикселизация -> радиальный блюр + RGB-сплит -> ограничение палитры с дизерингом Байера.
// Используется StylizedPostFeature, вручную на материалы не вешается.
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
            float4 _PixelParams;    // x = размер пикселя, y = уровни цвета, z = сила дизеринга
            float4 _RadialParams;   // xy = центр, z = сила, w = количество выборок
            float4 _SplitParams;    // xy = смещение красного/синего канала в UV

            static const float BAYER4[16] =
            {
                 0.0,  8.0,  2.0, 10.0,
                12.0,  4.0, 14.0,  6.0,
                 3.0, 11.0,  1.0,  9.0,
                15.0,  7.0, 13.0,  5.0
            };

            float Bayer4(uint2 p)
            {
                return (BAYER4[(p.y & 3u) * 4u + (p.x & 3u)] + 0.5) / 16.0;
            }

            float3 SampleSplit(float2 uv)
            {
                float r = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + _SplitParams.xy, 0).r;
                float g = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).g;
                float b = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv - _SplitParams.xy, 0).b;
                return float3(r, g, b);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;

                // 1. Пикселизация: все выборки берутся из центра «большого пикселя»
                float pixelSize = max(1.0, _PixelParams.x);
                float2 blockCount = _StylizedSize.xy / pixelSize;
                float2 block = floor(uv * blockCount);
                if (pixelSize > 1.0)
                    uv = (block + 0.5) / blockCount;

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

                // 3. Ограничение палитры с дизерингом (в sRGB, чтобы ступени были ровными)
                float levels = _PixelParams.y;
                if (levels >= 2.0)
                {
                    float steps = levels - 1.0;
                    float3 s = LinearToSRGB(saturate(color));
                    float dither = (Bayer4((uint2)block) - 0.5) * _PixelParams.z;
                    s = round(s * steps + dither) / steps;
                    color = SRGBToLinear(saturate(s));
                }

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
