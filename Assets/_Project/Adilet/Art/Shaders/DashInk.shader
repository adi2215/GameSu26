// Эффекты рывка (Adilet, DashFx): «чернила» в аниме-стиле под PS1.
//   _Mode 0 — силуэт-послеобраз: тёмная заливка + светлый ободок по френелю; вершины, смотрящие назад,
//             «размазываются» против рывка полосами (_Smear: xyz = направление рывка, w = длина, м);
//             прозрачность — дизеринг по сетке 270p (как StylizedPost), поэтому пишет глубину и не мерцает.
//   _Mode 1 — чернильный мазок (линии скорости, дуги): цвет × цвет вершин, альфа-смешивание.
//   _Mode 2 — мультяшная пыль: круг из квада (uv), двухтоновая заливка, тёмный контур, тает дизерингом.
// Смешивание, запись глубины и отсечение граней задаёт материал (DashFx создаёт три варианта).
Shader "Adilet/DashInk"
{
    Properties
    {
        _Color ("Ink / Fill", Color) = (0.03, 0.035, 0.08, 1)
        _RimColor ("Rim / Outline", Color) = (0.45, 0.9, 1, 1)
        _ShadeColor ("Puff Shade", Color) = (0.66, 0.72, 0.86, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.2
        _Fade ("Opacity", Range(0, 1)) = 1
        _Smear ("Smear (xyz = dash dir, w = length m)", Vector) = (0, 0, 1, 0)
        [Enum(Silhouette,0,Ink,1,Puff,2)] _Mode ("Mode", Float) = 0
        _PixelHeight ("Dither Grid Height (px)", Float) = 270
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "DashInk"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            ZTest LEqual
            Cull [_Cull]
            // Совпав с героиней (первый кадр рывка), послеобраз уступает ей
            Offset 1, 2

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _RimColor;
                half4 _ShadeColor;
                half _RimPower;
                half _Fade;
                float4 _Smear;
                half _Mode;
                float _PixelHeight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
                float smear : TEXCOORD3;
            };

            float Hash11(float n)
            {
                return frac(sin(n * 12.9898) * 43758.5453);
            }

            // Байер 4×4, порог 0..1
            static const float BAYER4[16] =
            {
                 0.0,  8.0,  2.0, 10.0,
                12.0,  4.0, 14.0,  6.0,
                 3.0, 11.0,  1.0,  9.0,
                15.0,  7.0, 13.0,  5.0
            };

            float DitherThreshold(float4 positionCS)
            {
                float cell = max(1.0, _ScreenParams.y / max(1.0, _PixelHeight));
                uint2 p = (uint2)floor(positionCS.xy / cell);
                return (BAYER4[(p.y & 3u) * 4u + (p.x & 3u)] + 0.5) / 16.0;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS + float3(0.0, 0.0, 1e-5));

                float smear = 0.0;
                [branch]
                if (_Smear.w > 0.0001)
                {
                    float3 dir = normalize(_Smear.xyz + float3(0.0, 1e-5, 0.0));
                    // Назад смотрящие вершины тянутся сильнее, бока — чуть-чуть
                    float back = saturate(dot(normalWS, -dir) * 1.4 + 0.2);
                    // Горизонтальные полосы разной длины — «рваный» аниме-смаз
                    float band = Hash11(floor(positionWS.y * 9.0) + 0.37);
                    smear = back * (0.15 + 0.85 * band * band);
                    positionWS -= dir * (_Smear.w * smear);
                }

                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.color = input.color;
                output.normalWS = normalWS;
                output.viewWS = GetWorldSpaceViewDir(positionWS);
                output.smear = smear;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float threshold = DitherThreshold(input.positionCS);

                [branch]
                if (_Mode < 0.5)
                {
                    // Силуэт: чернила + светлый ободок, смазанные части прозрачнее
                    float3 n = normalize(input.normalWS + 1e-5);
                    float3 v = normalize(input.viewWS + 1e-5);
                    half rim = pow(saturate(1.0 - abs(dot(n, v))), _RimPower);
                    half3 color = lerp(_Color.rgb, _RimColor.rgb, saturate(rim * 1.5));
                    half alpha = _Fade * _Color.a * (1.0 - 0.6 * saturate(input.smear));
                    clip(alpha - threshold);
                    return half4(color, 1.0);
                }

                [branch]
                if (_Mode < 1.5)
                {
                    // Мазок: форма и сужение — в цвете вершин
                    half alpha = _Color.a * input.color.a * _Fade;
                    return half4(_Color.rgb * input.color.rgb, alpha);
                }

                // Пыль: круг, свет сверху-слева, тень снизу-справа, тёмный контур
                float2 q = input.uv * 2.0 - 1.0;
                float r = length(q);
                clip(1.0 - r);
                float lit = length(q - float2(-0.32, 0.32));
                half3 puff = lit > 0.98 ? _ShadeColor.rgb : _Color.rgb;
                puff = r > 0.84 ? _RimColor.rgb : puff;
                clip(_Fade - threshold);
                return half4(puff, 1.0);
            }
            ENDHLSL
        }
    }
}
