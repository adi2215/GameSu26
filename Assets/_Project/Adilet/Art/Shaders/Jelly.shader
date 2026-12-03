// Прозрачное желе (Adilet) для босса-слизня и его плевков:
//  - сначала рисуются задние грани (внутренность), потом передние — желе выглядит объёмным
//  - вершины колышутся (нужен меш с подразбиением, например RoundedCube)
//  - яркий ободок по краям (френель), мягкий свет, туман, PS1-дрожание вершин
//  - _WobbleAmount можно менять из кода через MaterialPropertyBlock (удары, прыжки)
Shader "Adilet/Jelly"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.6, 0.95, 1, 0.45)
        _InnerColor ("Inner Color (back faces)", Color) = (0.25, 0.55, 0.65, 0.55)
        [HDR] _RimColor ("Rim Color", Color) = (1.5, 2, 2.2, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.5
        _WobbleAmount ("Wobble", Range(0, 2)) = 0.3
        _WobbleSpeed ("Wobble Speed", Float) = 3
        _WobbleFrequency ("Wobble Frequency", Float) = 2.5
        _SnapResolution ("Vertex Snap Resolution (0 = off)", Range(0, 720)) = 270
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _InnerColor;
            half4 _RimColor;
            half _RimPower;
            half _WobbleAmount;
            float _WobbleSpeed;
            float _WobbleFrequency;
            float _SnapResolution;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 normalWS : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float fogFactor : TEXCOORD2;
        };

        float4 SnapClipPosition(float4 positionCS)
        {
            if (positionCS.w <= 0.0001 || _SnapResolution < 1.0)
                return positionCS;
            float aspect = _ScreenParams.x / max(1.0, _ScreenParams.y);
            float2 grid = float2(_SnapResolution * aspect, _SnapResolution) * 0.5;
            float2 ndc = positionCS.xy / positionCS.w;
            ndc = floor(ndc * grid + 0.5) / grid;
            positionCS.xy = ndc * positionCS.w;
            return positionCS;
        }

        Varyings JellyVert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);

            // Колыхание: сильнее наверху, слабее у основания
            float3 p = input.positionOS.xyz;
            float t = _Time.y * _WobbleSpeed;
            float wave = sin(t + p.y * _WobbleFrequency * 3.1) * 0.6
                       + sin(t * 1.7 + p.x * _WobbleFrequency * 2.3 + p.z * 1.9) * 0.4;
            float heightMask = saturate(p.y + 0.6);
            p += input.normalOS * wave * _WobbleAmount * 0.12 * heightMask;

            float3 positionWS = TransformObjectToWorld(p);
            float4 positionCS = SnapClipPosition(TransformWorldToHClip(positionWS));

            output.positionCS = positionCS;
            output.positionWS = positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.fogFactor = ComputeFogFactor(positionCS.z);
            return output;
        }
        ENDHLSL

        // Задние грани — «внутренность» желе
        Pass
        {
            Name "JellyBack"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex JellyVert
            #pragma fragment BackFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 BackFrag(Varyings input) : SV_Target
            {
                half4 color = _InnerColor;
                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }

        // Передние грани — поверхность с ободком
        Pass
        {
            Name "JellyFront"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex JellyVert
            #pragma fragment FrontFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 FrontFrag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 viewDir = normalize(GetCameraPositionWS() - input.positionWS);

                Light mainLight = GetMainLight();
                half halfLambert = saturate(dot(normal, mainLight.direction)) * 0.5 + 0.5;
                half3 lit = _BaseColor.rgb * (mainLight.color * halfLambert + SampleSH(normal) * 0.5);

                half fresnel = pow(1.0 - saturate(dot(normal, viewDir)), _RimPower);
                half3 color = lit + _RimColor.rgb * fresnel;
                half alpha = saturate(_BaseColor.a + fresnel * 0.5);

                color = MixFog(color, input.fogFactor);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
