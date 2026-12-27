// See-through silhouette in the owner's colour for units hidden behind buildings. Drawn by the "Silhouette" Render
// Objects feature (depth test Greater + stencil, so only the hidden part and each pixel once).
Shader "Dice Kingdoms/Silhouette"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.111, 0.147, 0.206, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.75
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Silhouette"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Include/DKFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Alpha;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // Same transform order as the paper passes, so the depth test against their depth is exact.
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            // Same colour as the original's "Silhouette Object" graph: colour =
            // bytes 0-2 of the renderer's rendering layer mask / 255 (set per model by Silhouette.cs, the owner's colour,
            // used as linear values without conversion), lerp(colour, _Tint.rgb, _Tint.a), times the camera exposure
            // (HDRP pre-exposure, fixed EV100 -1), drawn over the scene as lerp(scene, colour, _Alpha).
            #define DK_ORIGINAL_EXPOSURE 1.6666667
            half4 Frag(Varyings input) : SV_Target
            {
                uint layer = GetMeshRenderingLayer();
                float3 owner = float3(layer & 255u, (layer >> 8) & 255u, (layer >> 16) & 255u) * (1.0 / 255.0);
                float3 color = lerp(owner, _Tint.rgb, _Tint.a) * DK_ORIGINAL_EXPOSURE;
                return half4(DKApplyFog(color, input.positionWS), _Alpha);
            }
            ENDHLSL
        }

        // Pass 1, drawn first by the "Silhouette Stencil" feature (depth test LessEqual, stencil Replace): marks the
        // visible pixels of the silhouette objects, so the silhouette pass skips them and a unit's own hidden parts
        // (legs, shield, far arm) are not drawn over its visible ones. Original: SilhouettePass with the
        // Hidden/Renderers/SilhouetteStencil material before the silhouette material.
        Pass
        {
            Name "SilhouetteStencil"
            ColorMask 0
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Include/DKFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Alpha;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // Same transform order as the paper passes, so the depth test against their depth is exact.
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
