// Чёрный контур «как у Велы» (inverted hull, постоянная толщина в экранном пространстве) для любых мешей.
// Вешается ВТОРЫМ материалом на рендерер: основной материал рисует объект, этот — оболочку вокруг.
// Для гранёных (flat shaded) мешей оболочку выдавливают по сглаженной нормали из UV4 (TEXCOORD3) —
// её пишет при импорте IsatayOutlineNormals; если UV4 пустой, берётся обычная нормаль.
Shader "Isatay/Outline Hull"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (0.15, 0.12, 0.13, 1)
        _OutlineWidth ("Outline Width (0 = off)", Range(0, 0.01)) = 0.0025
        [ToggleUI] _UseSmoothNormals ("Use Smoothed Normals (UV4)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;     // доля высоты экрана; 0 = без контура
                half  _UseSmoothNormals;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float3 smoothOS   : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half   fogFactor  : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 n = v.normalOS;
                if (_UseSmoothNormals > 0.5 && dot(v.smoothOS, v.smoothOS) > 0.01)
                    n = v.smoothOS;

                float4 pCS = TransformObjectToHClip(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(n);
                float2 nCS = mul((float3x3)UNITY_MATRIX_VP, nWS).xy;
                float  len = max(length(nCS), 1e-5);
                float2 off = nCS / len * _OutlineWidth * 2.0 * pCS.w;   // постоянная толщина на экране
                off.x *= _ScreenParams.y / _ScreenParams.x;             // поправка на аспект
                pCS.xy += off;

                o.positionCS = pCS;
                o.fogFactor  = ComputeFogFactor(pCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(_OutlineWidth - 1e-6);
                return half4(MixFog(_OutlineColor.rgb, i.fogFactor), 1.0h);
            }
            ENDHLSL
        }
    }
}
