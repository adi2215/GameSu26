// Мягкие частицы и следы (Adilet): дым, туман, пыль, след рывка и удара.
// Круглое мягкое пятно без текстуры (+ немного шума для дыма) или мягкая полоса для TrailRenderer.
// Режимы смешивания задаются в материале: обычная прозрачность (дым) или аддитивный (свечение).
Shader "Adilet/SoftParticle"
{
    Properties
    {
        [HDR] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _Softness ("Softness", Range(0.3, 4)) = 1.5
        _NoiseStrength ("Noise Strength", Range(0, 1)) = 0
        _NoiseScale ("Noise Scale", Range(0.5, 10)) = 3
        [ToggleUI] _TrailMode ("Trail Mode (fade across)", Float) = 0
        [ToggleUI] _Additive ("Additive", Float) = 0
        [ToggleUI] _UseVertexColor ("Use Vertex Color", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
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

        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        Cull Off

        Pass
        {
            Name "SoftParticle"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Softness;
                half _NoiseStrength;
                half _NoiseScale;
                half _TrailMode;
                half _Additive;
                half _UseVertexColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.color = input.color;
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float mask;
                if (_TrailMode > 0.5)
                {
                    // След: мягкие края поперёк полосы
                    float across = 1.0 - abs(input.uv.y * 2.0 - 1.0);
                    mask = pow(saturate(across), _Softness);
                }
                else
                {
                    // Частица: мягкий круг
                    float r = length(input.uv * 2.0 - 1.0);
                    mask = pow(saturate(1.0 - r), _Softness);
                }

                if (_NoiseStrength > 0.0)
                {
                    float2 p = input.uv * _NoiseScale + input.positionWS.xz * 0.05 + _Time.y * 0.03;
                    float n = ValueNoise(p) * 0.6 + ValueNoise(p * 2.3) * 0.4;
                    mask *= lerp(1.0, n * 1.6, _NoiseStrength);
                }

                half4 vertexColor = lerp(half4(1, 1, 1, 1), input.color, _UseVertexColor);
                half4 color = _BaseColor * vertexColor;
                color.a *= saturate(mask);

                if (_Additive > 0.5)
                {
                    color.rgb *= color.a;
                    color.rgb = MixFogColor(color.rgb, half3(0, 0, 0), input.fogFactor);
                }
                else
                {
                    color.rgb = MixFog(color.rgb, input.fogFactor);
                }

                return color;
            }
            ENDHLSL
        }
    }
}
