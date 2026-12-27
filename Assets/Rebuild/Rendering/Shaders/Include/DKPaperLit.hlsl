#ifndef DK_PAPER_LIT_INCLUDED
#define DK_PAPER_LIT_INCLUDED

// Shared lit core for the Dice Kingdoms paper look (URP Forward+ / GPU Resident Drawer ready).
// The including shader defines before including this file:
//   its UnityPerMaterial CBUFFER + textures
//   float3 DKMotionWS(float3 positionWS, float3 positionOS)   vertex motion (world space)
//   void   DKSurface(float2 uv, half4 vertexColor, out half3 albedo, out half3 emission)
//   half   DKTransmission()                                    paper back-light amount
// Optional: DK_VERTEX_COLOR (particles).
//
// Lighting = URP Simple Lit without specular (matte paper) + a cheap back-light term that
// stands in for the HDRP diffusion-profile transmission the original paper material used.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "DKFog.hlsl"
#if defined(LOD_FADE_CROSSFADE)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv         : TEXCOORD0;
#if defined(DK_VERTEX_COLOR)
    half4 color       : COLOR;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float2 uv          : TEXCOORD0;
    float3 positionWS  : TEXCOORD1;
    half3 normalWS     : TEXCOORD2;
    half fogFactor     : TEXCOORD3;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD4;
#endif
    DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 5);
#if defined(DK_VERTEX_COLOR)
    half4 color        : TEXCOORD6;
#endif
#ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion : TEXCOORD7;
#endif
    float4 positionCS  : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings DKPaperVertex(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    positionWS = DKMotionWS(positionWS, input.positionOS.xyz);
    float3 normalOS = input.normalOS;
#if defined(DK_MOTION_NORMAL)
    normalOS = DKMotionNormalOS(input.positionOS.xyz, normalOS);
#endif
    half3 normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(normalOS));

    output.positionWS = positionWS;
    output.positionCS = TransformWorldToHClip(positionWS);
    output.normalWS = normalWS;
    output.uv = input.uv;
#if defined(DK_VERTEX_COLOR)
    output.color = input.color;
#endif
#if !defined(_FOG_FRAGMENT)
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
#endif
    OUTPUT_SH4(positionWS, normalWS, GetWorldSpaceNormalizeViewDir(positionWS), output.vertexSH, output.probeOcclusion);
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    output.shadowCoord = TransformWorldToShadowCoord(positionWS);
#endif
    return output;
}

void DKPaperFragment(Varyings input, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif

    half4 vertexColor = 1;
#if defined(DK_VERTEX_COLOR)
    vertexColor = input.color;
#endif
    half3 albedo, emission;
    DKSurface(input.uv, vertexColor, albedo, emission);

    InputData inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    inputData.positionCS = input.positionCS;
    inputData.normalWS = NormalizeNormalPerPixel(input.normalWS);
#if defined(DK_SOFTNESS)
    // HDRP blurred the paper's diffuse light by 2-6 mm (PaperProfile); on the 4 cm dice that rounds the bevels and
    // shades each face from its centre outwards. Cheap stand-in: bend the normal towards the object's centre
    // (no change at a face centre, more towards edges and corners). Lighting and ambient both use the bent normal.
    half soft = (half)DK_SOFTNESS;
    if (soft > 0)
    {
        half3 radial = (half3)normalize(input.positionWS - GetObjectToWorldMatrix()._m03_m13_m23);
        inputData.normalWS = normalize(lerp(inputData.normalWS, radial, soft * 0.55h));
    }
#endif
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    inputData.shadowCoord = input.shadowCoord;
#elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
#endif
    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
#if defined(_SCREEN_SPACE_IRRADIANCE)
    inputData.bakedGI = SAMPLE_GI(_ScreenSpaceIrradiance, input.positionCS.xy);
#elif !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
    inputData.bakedGI = SAMPLE_GI(input.vertexSH, GetAbsolutePositionWS(inputData.positionWS), inputData.normalWS,
                                  inputData.viewDirectionWS, input.positionCS.xy, input.probeOcclusion, inputData.shadowMask);
#else
    inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.vertexSH, inputData.normalWS);
    inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
#endif

    SurfaceData surface = (SurfaceData)0;
    surface.albedo = albedo;
    surface.emission = emission;
    surface.alpha = 1;
    surface.occlusion = 1;
    surface.normalTS = half3(0, 0, 1);

    half4 color = UniversalFragmentBlinnPhong(inputData, surface); // no _SPECULAR_COLOR -> diffuse only

    // Thin paper: some sunlight comes through faces turned away from the sun.
    Light mainLight = GetMainLight();
    half back = saturate(-dot(inputData.normalWS, mainLight.direction));
    color.rgb += albedo * mainLight.color * (back * DKTransmission());
#if defined(DK_SOFTNESS)
    if (soft > 0)
    {
        // Scattered light reaches past the shadow edge, red furthest (profile 6.4 / 3.6 / 1.9 mm): wrapped diffuse
        // minus the plain diffuse already added above, so only the terminator changes.
        Light shadowed = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
        half nl = dot(inputData.normalWS, shadowed.direction);
        half3 w = soft * half3(0.6h, 0.34h, 0.18h);
        half3 wrapped = saturate((nl + w) / (1.0h + w));
        color.rgb += albedo * shadowed.color * (shadowed.shadowAttenuation * shadowed.distanceAttenuation) * (wrapped - saturate(nl));
    }
#endif

    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    color.rgb = DKApplyFog(color.rgb, input.positionWS); // the original's faint fog
    outColor = half4(color.rgb, 1);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

// ---------------------------------------------------------------- shadow / depth passes

float3 _LightDirection;
float3 _LightPosition;

struct DepthAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct DepthVaryings
{
    float4 positionCS : SV_POSITION;
    half3 normalWS    : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

DepthVaryings DKShadowVertex(DepthAttributes input)
{
    DepthVaryings output = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    float3 positionWS = DKMotionWS(TransformObjectToWorld(input.positionOS.xyz), input.positionOS.xyz);
    float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif
    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
#if UNITY_REVERSED_Z
    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
#else
    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
#endif
    output.positionCS = positionCS;
    return output;
}

half4 DKShadowFragment(DepthVaryings input) : SV_Target
{
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    return 0;
}

DepthVaryings DKDepthVertex(DepthAttributes input)
{
    DepthVaryings output = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    float3 positionWS = DKMotionWS(TransformObjectToWorld(input.positionOS.xyz), input.positionOS.xyz);
    output.positionCS = TransformWorldToHClip(positionWS);
    output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
    return output;
}

half DKDepthFragment(DepthVaryings input) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    return input.positionCS.z;
}

void DKDepthNormalsFragment(DepthVaryings input, out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
#if defined(_GBUFFER_NORMALS_OCT)
    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
    outNormalWS = half4(PackFloat2To888(remappedOctNormalWS), 0.0);
#else
    outNormalWS = half4(normalWS, 0.0);
#endif
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
