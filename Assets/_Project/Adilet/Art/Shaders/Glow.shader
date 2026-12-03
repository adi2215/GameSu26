// Светящийся аддитивный материал для эффектов (Adilet): звёзды, вспышки, кольца, лазер, заряд.
// Цвет HDR (> 1 — подхватывает Bloom), цвет вершин и частиц умножается, альфа = яркость.
// _EdgePower > 0 — мягкий край по френелю: середина луча/сферы ярче, края тают.
// _ZTest = Always (8) — рисовать поверх всего (аниме-звезда перед выстрелом).
Shader "Adilet/Glow"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Texture", 2D) = "white" {}
        _Intensity ("Intensity", Float) = 1
        _EdgePower ("Soft Edge (fresnel, 0 = off)", Range(0, 8)) = 0
        _EdgeInvert ("Rim Instead Of Core", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+50"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One
            ZWrite Off
            ZTest [_ZTest]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half _Intensity;
                half _EdgePower;
                half _EdgeInvert;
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
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS + float3(0.0, 0.0, 1e-5));
                output.viewWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half4 c = _Color * input.color * tex;
                half strength = c.a;

                [branch]
                if (_EdgePower > 0.001)
                {
                    float3 n = normalize(input.normalWS + 1e-5);
                    float3 v = normalize(input.viewWS + 1e-5);
                    half facing = pow(saturate(abs(dot(n, v))), _EdgePower);
                    strength *= lerp(facing, 1.0 - facing, _EdgeInvert);
                }

                return half4(c.rgb * strength * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
