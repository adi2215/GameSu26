// Мягкий свет (аддитивно, без записи глубины): пятно света на полу и лучи из проёма.
// UV: u — поперёк (0..1, края гаснут), v — вдоль (0 у источника, 1 — свет полностью погас).
// Яркость = _Color * _Intensity * (1-v)^_Falloff * edge(u) * (1 - лёгкий шум); туман учитывается.
Shader "Isatay/Light Spill"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 0.96, 0.88, 1)
        _Intensity ("Intensity", Float) = 1
        _Falloff ("Falloff Along (power)", Float) = 1.6
        _Edge ("Edge Softness (power)", Float) = 0.7
        _NearFade ("Fade-in At Source (0..1)", Float) = 0.04
        _Noise ("Dust Noise", Range(0, 1)) = 0.15
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "LightSpill"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half  _Intensity;
                half  _Falloff;
                half  _Edge;
                half  _NearFade;
                half  _Noise;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half4  color      : COLOR;
                half   fogFactor  : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float along = saturate(i.uv.y);
                float across = saturate(i.uv.x);
                half falloff = pow(1.0 - along, _Falloff) * smoothstep(0.0, max(_NearFade, 1e-3), along);
                half edge = pow(saturate(sin(across * 3.14159265)), _Edge);
                // крупная «пыль в луче» — ячейки по 35 см в мире, медленно мерцают
                float3 cell = floor(i.positionWS / 0.35);
                half dust = 1.0 - _Noise * Hash(cell + floor(_Time.y * 2.0));
                half3 color = _Color.rgb * _Intensity * falloff * edge * dust * i.color.rgb * i.color.a;
                color = MixFogColor(color, half3(0, 0, 0), i.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }
}
