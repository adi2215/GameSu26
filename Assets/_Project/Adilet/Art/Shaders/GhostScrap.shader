// Обрывок огонька призрака (Adilet): частица-«кусок», который отрывается от хвоста и остаётся висеть позади.
// В том же стиле, что голова: белая заливка, тонкий контур, мягкий ореол. Форма — язычок пламени остриём вверх,
// извивается и струится; у каждой частицы своя форма (StableRandom.x), растворяется к концу жизни.
// Нужные потоки вершин частиц (Ghost.cs включает их сам):
//   UV → TEXCOORD0.xy, StableRandom.x → TEXCOORD0.z, AgePercent → TEXCOORD0.w, Color → COLOR (альфа = видимость).
Shader "Adilet/GhostScrap"
{
    Properties
    {
        _Color ("Fill (alpha = плотность)", Color) = (1, 1, 1, 0.93)
        _LineColor ("Outline", Color) = (0.62, 0.66, 0.76, 1)
        _GlowColor ("Halo Color", Color) = (0.88, 0.93, 1, 1)
        _HaloStrength ("Halo", Range(0, 1)) = 0.3
        _LineWidth ("Outline Width", Range(0, 0.3)) = 0.12
        _Wobble ("Wobble", Range(0, 0.4)) = 0.15
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Pass
        {
            Name "GhostScrap"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _LineColor;
                half4 _GlowColor;
                half _HaloStrength;
                half _LineWidth;
                half _Wobble;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float4 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float4 uv : TEXCOORD0;
                float fog : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.color = input.color;
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float SMin(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / k);
                return lerp(b, a, h) - k * h * (1.0 - h);
            }

            float TaperedSegment(float2 p, float2 a, float2 b, float ra, float rb)
            {
                float2 pa = p - a;
                float2 ba = b - a;
                float h = saturate(dot(pa, ba) / dot(ba, ba));
                return length(pa - ba * h) - lerp(ra, rb, h);
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = (input.uv.xy - 0.5) * 2.0;   // -1..1
                float seed = input.uv.z * 17.0;
                float age = input.uv.w;
                float t = _Time.y * 3.0 + seed;

                // Язычок пламени остриём вверх: извивается, кончик гуляет, к концу жизни истончается
                p.x += sin(p.y * 3.5 - t) * _Wobble * (0.5 + 0.5 * p.y);
                float thin = 1.0 - 0.35 * age;
                float2 baseCenter = float2(0.0, -0.18);
                float2 tipPoint = float2(sin(seed + t * 0.5) * 0.2, 0.72);
                float d = length(p - baseCenter) - 0.5 * thin;
                d = SMin(d, TaperedSegment(p, baseCenter, tipPoint, 0.42 * thin, 0.0), 0.2);
                d += (ValueNoise(p * 3.0 + float2(seed, -t)) - 0.5) * 0.12;

                float aa = max(fwidth(d) * 1.2, 1e-4);
                float fill = saturate(0.5 - d / aa);
                float outline = saturate(0.5 + (d + _LineWidth) / aa) * fill;

                half3 color = lerp(_Color.rgb * input.color.rgb, _LineColor.rgb, outline * 0.85);
                half alpha = fill * _Color.a;

                float halo = exp(-max(d, 0.0) * 6.0) * (1.0 - fill) * _HaloStrength;
                color = lerp(_GlowColor.rgb, color, fill);
                alpha = max(alpha, halo) * input.color.a;

                color = MixFog(color, input.fog);
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
