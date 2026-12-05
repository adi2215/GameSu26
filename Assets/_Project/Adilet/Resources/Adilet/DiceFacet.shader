// Кости «Броска судьбы» (SoulDiceRoll): грани с текстурой, свет — свой, из пространства камеры (не зависит от сцены),
// ступенчатое освещение в духе PS1, холодный ободок по краю и вспышка. Лежит в Resources — чтобы попал в билд
// (Shader.Find находит его и в игре).
Shader "Adilet/DiceFacet"
{
    Properties
    {
        _BaseMap ("Faces", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _LightDir ("Light Direction (view space)", Vector) = (-0.45, 0.65, 0.6, 0)
        _Ambient ("Ambient", Range(0, 1)) = 0.38
        _Steps ("Light Steps", Range(2, 12)) = 5
        _RimColor ("Rim Color", Color) = (0.65, 0.85, 1, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
        _RimStrength ("Rim Strength", Range(0, 2)) = 0.55
        _Flash ("Flash", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "DiceFacet"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _LightDir;
                half _Ambient;
                half _Steps;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                half _Flash;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalVS : TEXCOORD1;
                float3 viewVS : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 positionVS = TransformWorldToView(positionWS);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.normalVS = mul((float3x3)UNITY_MATRIX_V, normalWS);
                output.viewVS = -positionVS; // от точки к камере
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                float3 n = normalize(input.normalVS);
                float3 l = normalize(_LightDir.xyz);
                float3 v = normalize(input.viewVS);

                half diffuse = saturate(dot(n, l));
                half lit = _Ambient + (1.0h - _Ambient) * diffuse;
                lit = floor(lit * _Steps + 0.5h) / _Steps; // ступеньки, как на PS1

                half3 h = normalize(l + v);
                half spec = pow(saturate(dot(n, h)), 24.0h) * 0.35h;
                half rim = pow(1.0h - saturate(dot(n, v)), _RimPower) * _RimStrength;

                half3 color = albedo.rgb * lit + spec + _RimColor.rgb * rim;
                color = lerp(color, half3(0.92h, 0.97h, 1.0h), _Flash);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }
}
