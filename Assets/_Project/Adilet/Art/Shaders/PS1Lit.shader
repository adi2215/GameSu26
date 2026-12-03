// PS1-шейдер для геометрии (Adilet):
//  - «дрожание» вершин: позиции привязываются к грубой сетке экрана (как у PS1 без субпикселей)
//  - аффинное наложение текстур: текстура «плывёт» на больших полигонах
//  - освещение по вершинам (Гуро): главный свет + амбиент, без попиксельного света
//  - туман и свечение (Emission) для красных трещин и глаз
//  - UV в мировых координатах: одинаковая плотность пикселей текстуры на любых кубах
//  - растворение дизерингом рядом с камерой: стены и колонны не закрывают игрока
Shader "Adilet/PS1 Lit"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 0)
        _SnapResolution ("Vertex Snap Resolution (0 = off, lower = more wobble)", Range(0, 720)) = 270
        _AffineStrength ("Affine Texture Warp", Range(0, 1)) = 0
        [ToggleUI] _WorldUV ("World Space UV", Float) = 1
        _WorldUVScale ("World UV Scale (repeats per meter)", Float) = 0.25
        _AmbientStrength ("Ambient Strength", Range(0, 2)) = 1
        _LightSteps ("Light Steps (0 = smooth)", Range(0, 8)) = 0
        _CameraFadeDistance ("Camera Fade Distance (0 = off)", Float) = 0
        _CameraFadeRange ("Camera Fade Range", Float) = 3
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            float _SnapResolution;
            half _AffineStrength;
            half _WorldUV;
            float _WorldUVScale;
            half _AmbientStrength;
            half _LightSteps;
            float _CameraFadeDistance;
            float _CameraFadeRange;
        CBUFFER_END

        static const float FADE_BAYER[16] =
        {
             0.0,  8.0,  2.0, 10.0,
            12.0,  4.0, 14.0,  6.0,
             3.0, 11.0,  1.0,  9.0,
            15.0,  7.0, 13.0,  5.0
        };

        // Близко к камере фрагменты выбрасываются по узору дизеринга (крупными клетками 2x2)
        void CameraFadeClip(float3 positionWS, float4 pixelPosition)
        {
            if (_CameraFadeDistance <= 0.0)
                return;

            float dist = distance(GetCameraPositionWS(), positionWS);
            float range = max(0.001, _CameraFadeRange);
            float fade = saturate((dist - (_CameraFadeDistance - range)) / range);
            uint2 p = (uint2)(pixelPosition.xy * 0.5);
            float threshold = (FADE_BAYER[(p.y & 3u) * 4u + (p.x & 3u)] + 0.5) / 16.0;
            clip(fade - threshold);
        }

        // Привязка вершины к грубой экранной сетке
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
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                noperspective float2 uvAffine : TEXCOORD1;
                half3 lighting : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                float3 positionWS : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = SnapClipPosition(TransformWorldToHClip(positionWS));

                // UV: из меша или из мировых координат по главной оси нормали
                float2 uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                if (_WorldUV > 0.5)
                {
                    float3 n = abs(normalWS);
                    float2 planar;
                    if (n.y >= n.x && n.y >= n.z)
                        planar = positionWS.xz;
                    else if (n.x >= n.z)
                        planar = positionWS.zy;
                    else
                        planar = positionWS.xy;
                    uv = planar * _WorldUVScale;
                }
                output.uv = uv;
                output.uvAffine = uv;

                // Освещение по вершинам (Гуро)
                Light mainLight = GetMainLight();
                half ndotl = saturate(dot(normalWS, mainLight.direction));
                if (_LightSteps > 0.5)
                    ndotl = floor(ndotl * _LightSteps + 0.5) / _LightSteps;
                half3 lighting = mainLight.color * (ndotl * mainLight.distanceAttenuation);
                lighting += SampleSH(normalWS) * _AmbientStrength;
                output.lighting = lighting;

                output.positionCS = positionCS;
                output.positionWS = positionWS;
                output.fogFactor = ComputeFogFactor(positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                CameraFadeClip(input.positionWS, input.positionCS);
                float2 uv = lerp(input.uv, input.uvAffine, _AffineStrength);
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half3 color = texel.rgb * _BaseColor.rgb * input.lighting + _EmissionColor.rgb;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            DepthVaryings DepthVert(DepthAttributes input)
            {
                DepthVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = SnapClipPosition(TransformWorldToHClip(output.positionWS));
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                CameraFadeClip(input.positionWS, input.positionCS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag
            #pragma multi_compile_instancing

            struct NormalsAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct NormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            NormalsVaryings NormalsVert(NormalsAttributes input)
            {
                NormalsVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = SnapClipPosition(TransformWorldToHClip(output.positionWS));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input) : SV_Target
            {
                CameraFadeClip(input.positionWS, input.positionCS);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
