// The Dice Kingdoms paper look: palette-coloured low-poly meshes (UVs pick a cell of an 8x8 palette).
// Replaces the original HDRP graphs ColoredPaper, Windy, Flag and Sail (one shader, motion as a keyword).
// Tint colours blend over the palette colour by their alpha (0 = untinted); emission comes from a second palette.
Shader "Dice Kingdoms/Paper"
{
    Properties
    {
        [NoScaleOffset] _ColorPalette ("Color Palette", 2D) = "white" {}
        [NoScaleOffset] _EmissionPalette ("Emission Palette", 2D) = "black" {}
        // Color (sRGB, linearised): the original graphs declare Vector4 tints, but the original's own pre-rendered dice
        // icons (Dice Atlas) show the dice tints as sRGB colours (dark navy house die, dark grey sorcerer die), so the
        // graph treated them as sRGB. Do not change to Vector.
        _ColorTint ("Tint (alpha = strength)", Color) = (1, 1, 1, 0)
        _EmissionTint ("Emission Tint (alpha = strength)", Color) = (0, 0, 0, 0)
        _EmissionFactor ("Emission Factor", Float) = 0
        _Transmission ("Paper Transmission", Range(0, 1)) = 0.15
        // Stand-in for the HDRP subsurface blur (PaperProfile, 2-6 mm), which only shows on small objects: the 4 cm dice.
        // 0 = off (everything else). Used by Dice-Paper.
        _Softness ("Subsurface Softness (small objects)", Range(0, 1)) = 0

        [KeywordEnum(None, Wind, Flag, Sail)] _Motion ("Motion", Float) = 0
        [Header(Wind)]
        _WindStrength ("Wind Strength (world units)", Float) = 0.05
        _WindCurvaturePower ("Wind Curvature Power", Float) = 1
        _WindHeight ("Wind Height", Float) = 1
        [Header(Flag)]
        _WaveScale ("Wave Scale", Float) = 0.5
        _WaveAmplitude ("Wave Amplitude", Float) = 1
        _WaveTimeScale ("Wave Time Scale", Float) = 1
        _WaveRamp ("Wave Ramp", Float) = 1
        [Header(Sail)]
        _SailForward ("Sail Forward (object space)", Vector) = (0, 1, 0, 0)
        _SailOffset ("Sail Offset", Float) = 0
        _TimeScale ("Time Scale", Float) = 1
        _SpaceScale ("Space Scale", Float) = 1
        _Amplitude ("Amplitude", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "SimpleLit" "IgnoreProjector" = "True" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // OriginalExposure.Multiplier (HDRP fixed exposure EV100 -1).
        #define DK_ORIGINAL_EXPOSURE 1.6666667

        TEXTURE2D(_ColorPalette);
        TEXTURE2D(_EmissionPalette);
        // sampler_PointClamp: URP core global sampler (palette cells must not blend)

        CBUFFER_START(UnityPerMaterial)
            float4 _ColorTint;
            float4 _EmissionTint;
            float4 _SailForward;
            float _EmissionFactor;
            float _Transmission;
            float _Softness;
            float _WindStrength;
            float _WindCurvaturePower;
            float _WindHeight;
            float _WaveScale;
            float _WaveAmplitude;
            float _WaveTimeScale;
            float _WaveRamp;
            float _SailOffset;
            float _TimeScale;
            float _SpaceScale;
            float _Amplitude;
        CBUFFER_END

        // Flag cloth: the flag meshes (flag-small/medium/big, 638 vertices) hang from the pole at z = 0 out to +z
        // (0.8 / 1.3 / 1.6) in ~0.03 steps and are thin in x. One ripple per _WaveScale units of cloth (~2 on a flag),
        // moving outwards (_WaveTimeScale < 0), height growing with the distance from the pole (_WaveRamp).
        // slope = d(displacement)/dz, used to tilt the normal so the ripples are lit like cloth.
        float DKFlagWave(float3 positionOS, out float slope)
        {
            float along = max(positionOS.z, 0.0);
            float k = 6.2831853 / max(_WaveScale, 1e-3);
            float phase = along * k + _Time.y * _WaveTimeScale;
            float rampRaw = along * _WaveRamp;
            float ramp = saturate(rampRaw);
            float amplitude = _WaveAmplitude * 0.1;
            float s = sin(phase);
            slope = amplitude * (k * cos(phase) * ramp + (rampRaw < 1.0 ? s * _WaveRamp : 0.0));
            return amplitude * s * ramp;
        }

        // Normal of the moved surface (object space). Only the flag bends its cloth; everything else keeps its normal.
        float3 DKMotionNormalOS(float3 positionOS, float3 normalOS)
        {
        #if defined(_MOTION_FLAG)
            float slope;
            DKFlagWave(positionOS, slope);
            // Surface x = w(z): normal (1, 0, -dw/dz) on the +x side, mirrored on the -x side.
            return normalize(float3(normalOS.x, normalOS.y, normalOS.z - normalOS.x * slope));
        #else
            return normalOS;
        #endif
        }
        #define DK_MOTION_NORMAL

        float3 DKMotionWS(float3 positionWS, float3 positionOS)
        {
        #if defined(_MOTION_WIND)
            // Bend grows with height above the pivot; phase from the object position so neighbours differ.
            float3 originWS = GetObjectToWorldMatrix()._m03_m13_m23;
            float bend = pow(saturate(positionOS.y / max(_WindHeight, 1e-3)), _WindCurvaturePower);
            float phase = dot(originWS.xz, float2(0.37, 0.23));
            float t = _Time.y;
            float2 sway = float2(sin(t * 1.6 + phase), sin(t * 1.1 + phase * 1.7)) * _WindStrength;
            positionWS.xz += sway * bend;
        #elif defined(_MOTION_FLAG)
            // Cloth ripples travelling away from the pole (see DKFlagWave). Distance = object z, displacement = object x.
            float slope;
            positionWS += TransformObjectToWorldDir(float3(1, 0, 0), false) * DKFlagWave(positionOS, slope);
        #elif defined(_MOTION_SAIL)
            // Billow along SailForward, strongest around SailOffset height, plus a travelling flutter.
            float h = saturate(1.0 - abs(positionOS.z - _SailOffset) / max(_WindHeight, 1e-3));
            float billow = pow(h, _WindCurvaturePower);
            float flutter = sin(_Time.y * _TimeScale + dot(positionOS, 1.0) / max(_SpaceScale, 1e-3)) * 0.5 + 0.5;
            positionWS += TransformObjectToWorldDir(_SailForward.xyz, false) * billow * (0.6 + 0.4 * flutter) * _Amplitude * 0.25;
        #endif
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DKPaperVertex
            #pragma fragment DKPaperFragment

            #pragma shader_feature_local_vertex _MOTION_NONE _MOTION_WIND _MOTION_FLAG _MOTION_SAIL

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            half DKTransmission() { return (half)_Transmission; }
            #define DK_SOFTNESS _Softness

            void DKSurface(float2 uv, half4 vertexColor, out half3 albedo, out half3 emission)
            {
                // Tints blend over the palette colour by their alpha: TintColors.DEFAULT is (1,1,1,0) / (0,0,0,0)
                // (no change), building states use alpha 0.6-1 (burnt, hungry, sick, killed).
                half3 cell = SAMPLE_TEXTURE2D(_ColorPalette, sampler_PointClamp, uv).rgb;
                albedo = lerp(cell, (half3)_ColorTint.rgb, (half)_ColorTint.a);
                half3 glow = SAMPLE_TEXTURE2D(_EmissionPalette, sampler_PointClamp, uv).rgb;
                // HDRP multiplied emission by the camera exposure (fixed EV100 -1: 1 / (1.2 * 2^-1) = 1.6667).
                emission = lerp(glow, (half3)_EmissionTint.rgb, (half)_EmissionTint.a) * (half)(_EmissionFactor * DK_ORIGINAL_EXPOSURE);
            }

            #include "Include/DKPaperLit.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DKShadowVertex
            #pragma fragment DKShadowFragment
            #pragma shader_feature_local_vertex _MOTION_NONE _MOTION_WIND _MOTION_FLAG _MOTION_SAIL
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            half DKTransmission() { return 0; }
            void DKSurface(float2 uv, half4 c, out half3 a, out half3 e) { a = 0; e = 0; }
            #include "Include/DKPaperLit.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DKDepthVertex
            #pragma fragment DKDepthFragment
            #pragma shader_feature_local_vertex _MOTION_NONE _MOTION_WIND _MOTION_FLAG _MOTION_SAIL
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            half DKTransmission() { return 0; }
            void DKSurface(float2 uv, half4 c, out half3 a, out half3 e) { a = 0; e = 0; }
            #include "Include/DKPaperLit.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DKDepthVertex
            #pragma fragment DKDepthNormalsFragment
            #pragma shader_feature_local_vertex _MOTION_NONE _MOTION_WIND _MOTION_FLAG _MOTION_SAIL
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            half DKTransmission() { return 0; }
            void DKSurface(float2 uv, half4 c, out half3 a, out half3 e) { a = 0; e = 0; }
            #include "Include/DKPaperLit.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
