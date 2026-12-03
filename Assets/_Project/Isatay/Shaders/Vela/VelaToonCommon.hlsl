// Vela toon shading — shared code for ToonCharacter / ToonFace / ToonWeapon (URP 17, Forward and Forward+).
// All three shaders share one property layout, so the SRP Batcher can batch them together.
#ifndef VELA_TOON_COMMON_INCLUDED
#define VELA_TOON_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
TEXTURE2D(_EmissionMap);  SAMPLER(sampler_EmissionMap);

CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    half4  _BaseColor;
    half4  _ShadowTint;       // colour multiplied into the albedo on the dark side
    half   _Threshold;        // where light turns into shadow (0..1 on half-Lambert)
    half   _Softness;         // width of the light/shadow edge
    half   _ReceiveShadows;   // 0 = ignore cast shadows (useful on faces)
    half   _AmbientStrength;
    half4  _RimColor;
    half   _RimPower;
    half   _RimStrength;      // 0 = no rim
    half4  _EmissionColor;
    half   _EmissionStrength;
    half4  _OutlineColor;
    float  _OutlineWidth;     // fraction of screen height; 0 = no outline
CBUFFER_END

// ---------------------------------------------------------------- forward
struct ToonAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv         : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct ToonVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS   : TEXCOORD2;
    half   fogFactor  : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

ToonVaryings ToonVert(ToonAttributes v)
{
    ToonVaryings o = (ToonVaryings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

    VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
    VertexNormalInputs   n = GetVertexNormalInputs(v.normalOS);
    o.positionCS = p.positionCS;
    o.positionWS = p.positionWS;
    o.normalWS   = n.normalWS;
    o.uv         = TRANSFORM_TEX(v.uv, _BaseMap);
    o.fogFactor  = ComputeFogFactor(p.positionCS.z);
    return o;
}

half ToonStep(half ndl)
{
    return smoothstep(_Threshold - _Softness, _Threshold + _Softness, ndl);
}

half4 ToonFrag(ToonVaryings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

    half4  albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
    float3 N = normalize(i.normalWS);
    float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);

    // main light: half-Lambert -> hard step, cast shadows pushed into the dark band
    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
    Light  mainLight   = GetMainLight(shadowCoord);
    half   shadow      = lerp(1.0h, mainLight.shadowAttenuation, _ReceiveShadows);
    half   lit         = ToonStep(dot(N, mainLight.direction) * 0.5h + 0.5h) * shadow;
    half3  dark        = albedo.rgb * _ShadowTint.rgb;
    half3  color       = lerp(dark, albedo.rgb, lit) * mainLight.color;

    // ambient (SH / probes)
    color += SampleSH(N) * albedo.rgb * _AmbientStrength;

    // additional (point/spot) lights, also stepped
    #if defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = i.positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
        half  a = ToonStep(dot(N, l.direction) * 0.5h + 0.5h)
                * l.distanceAttenuation * lerp(1.0h, l.shadowAttenuation, _ReceiveShadows);
        color += albedo.rgb * l.color * a;
    LIGHT_LOOP_END
    #endif

    // rim, only on the lit side so it doesn't glow in shadow
    half rim = pow(saturate(1.0h - saturate(dot(N, V))), _RimPower) * _RimStrength * (0.35h + 0.65h * lit);
    color += _RimColor.rgb * rim;

    // emission
    color += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb * _EmissionStrength;

    color = MixFog(color, i.fogFactor);
    return half4(color, 1.0h);
}

// ---------------------------------------------------------------- outline (inverted hull)
struct OutlineVaryings
{
    float4 positionCS : SV_POSITION;
    half   fogFactor  : TEXCOORD0;
    UNITY_VERTEX_OUTPUT_STEREO
};

OutlineVaryings OutlineVert(ToonAttributes v)
{
    OutlineVaryings o = (OutlineVaryings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

    float4 pCS = TransformObjectToHClip(v.positionOS.xyz);
    float3 nWS = TransformObjectToWorldNormal(v.normalOS);
    float2 nCS = mul((float3x3)UNITY_MATRIX_VP, nWS).xy;
    float  len = max(length(nCS), 1e-5);
    float2 off = nCS / len * _OutlineWidth * 2.0 * pCS.w;   // constant width in screen space
    off.x *= _ScreenParams.y / _ScreenParams.x;             // aspect correction
    pCS.xy += off;

    o.positionCS = pCS;
    o.fogFactor  = ComputeFogFactor(pCS.z);
    return o;
}

half4 OutlineFrag(OutlineVaryings i) : SV_Target
{
    clip(_OutlineWidth - 1e-6);
    return half4(MixFog(_OutlineColor.rgb, i.fogFactor), 1.0h);
}

// ---------------------------------------------------------------- shadow caster
float3 _LightDirection;
float3 _LightPosition;

struct DepthVaryings
{
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

DepthVaryings ShadowVert(ToonAttributes v)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);

    float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
    float3 normalWS   = TransformObjectToWorldNormal(v.normalOS);
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
        float3 lightDir = normalize(_LightPosition - positionWS);
    #else
        float3 lightDir = _LightDirection;
    #endif
    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
    o.positionCS = ApplyShadowClamping(positionCS);
    return o;
}

// ---------------------------------------------------------------- depth only / depth normals
DepthVaryings DepthVert(ToonAttributes v)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
    return o;
}

half DepthFrag(DepthVaryings i) : SV_Target
{
    return i.positionCS.z;
}

struct DepthNormalsVaryings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS   : TEXCOORD0;
    UNITY_VERTEX_OUTPUT_STEREO
};

DepthNormalsVaryings DepthNormalsVert(ToonAttributes v)
{
    DepthNormalsVaryings o = (DepthNormalsVaryings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
    o.normalWS   = TransformObjectToWorldNormal(v.normalOS);
    return o;
}

half4 DepthNormalsFrag(DepthNormalsVaryings i) : SV_Target
{
    return half4(NormalizeNormalPerPixel(i.normalWS), 0.0h);
}

#endif
