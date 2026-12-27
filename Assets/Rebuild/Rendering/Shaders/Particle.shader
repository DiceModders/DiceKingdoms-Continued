// Opaque paper particles (confetti, sparks, blood, conversion). Replaces the original HDRP "Particle" graph.
// Colour = particle vertex colour x Tint Color + Color Tint; emissive particles glow by Emission Factor.
Shader "Dice Kingdoms/Particle"
{
    Properties
    {
        _TintColor ("Tint Color", Color) = (1, 1, 1, 1)
        _ColorTint ("Added Color", Color) = (0, 0, 0, 0)
        _EmissionFactor ("Emission Factor", Float) = 0
        _Transmission ("Paper Transmission", Range(0, 1)) = 0.15
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "SimpleLit" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define DK_VERTEX_COLOR 1

        CBUFFER_START(UnityPerMaterial)
            float4 _TintColor;
            float4 _ColorTint;
            float _EmissionFactor;
            float _Transmission;
        CBUFFER_END

        float3 DKMotionWS(float3 positionWS, float3 positionOS) { return positionWS; }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DKPaperVertex
            #pragma fragment DKPaperFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            half DKTransmission() { return (half)_Transmission; }

            void DKSurface(float2 uv, half4 vertexColor, out half3 albedo, out half3 emission)
            {
                albedo = vertexColor.rgb * (half3)_TintColor.rgb + (half3)_ColorTint.rgb;
                emission = albedo * (half)(_EmissionFactor * 0.25);
            }

            #include "Include/DKPaperLit.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
