// Dice Kingdoms sea: flat paper colours, shoreline band + foam from the scene depth under the surface,
// sea-foam flecks and a slow swell. Replaces the original HDRP "Water" graph; parameters keep their meaning
// (noise = Shader Graph Simple Noise on world XZ, offset by time * TimeScale, multiplied by Scale).
Shader "Dice Kingdoms/Water"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0, 0.5239515, 1, 1)
        _DeepColor ("Deep Color", Color) = (0, 0.2337404, 0.509434, 1)
        _FoamColor ("Foam Color", Color) = (0.7216981, 0.9467211, 1, 1)
        _ShorelineColor ("Shoreline Color", Color) = (0.09109115, 0.6841556, 0.8396226, 1)
        _ShallowDeepScale ("Shallow/Deep Scale", Float) = 1
        _ShallowDeepTimeScale ("Shallow/Deep Time Scale", Float) = 0.2
        _ShallowDeepThreshold ("Shallow/Deep Threshold", Float) = 0.5
        _SeaFoamScale ("Sea Foam Scale", Float) = 10
        _SeaFoamTimeScale ("Sea Foam Time Scale", Float) = 0.05
        _SeaFoamThreshold ("Sea Foam Threshold", Float) = 0.1
        _ShorelineFoamScale ("Shoreline Foam Scale", Float) = 1
        _ShorelineFoamTimeScale ("Shoreline Foam Time Scale", Float) = 1
        _ShorelineFoamThreshold ("Shoreline Foam Threshold (depth)", Float) = 0
        _ShorelineFoamAmplitude ("Shoreline Foam Amplitude", Float) = 0
        _ShorelineScale ("Shoreline Scale", Float) = 1
        _ShorelineTimeScale ("Shoreline Time Scale", Float) = 1
        _ShorelineThreshold ("Shoreline Threshold (depth)", Float) = 0
        _ShorelineAmplitude ("Shoreline Amplitude", Float) = 0
        _DisplacementScale ("Displacement Scale", Float) = 1
        _DisplacementTimeScale ("Displacement Time Scale", Float) = 1
        _DisplacementAmplitude ("Displacement Amplitude", Float) = 0
        _ShadowStrength ("Shadow Strength", Range(0, 1)) = 0.3
    }

    SubShader
    {
        // After the opaque pass so the camera depth texture (sea floor, islands) is available.
        Tags { "RenderType" = "Opaque" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Blend Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Include/DKNoise.hlsl"
            #include "Include/DKFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float4 _FoamColor;
                float4 _ShorelineColor;
                float _ShallowDeepScale, _ShallowDeepTimeScale, _ShallowDeepThreshold;
                float _SeaFoamScale, _SeaFoamTimeScale, _SeaFoamThreshold;
                float _ShorelineFoamScale, _ShorelineFoamTimeScale, _ShorelineFoamThreshold, _ShorelineFoamAmplitude;
                float _ShorelineScale, _ShorelineTimeScale, _ShorelineThreshold, _ShorelineAmplitude;
                float _DisplacementScale, _DisplacementTimeScale, _DisplacementAmplitude;
                float _ShadowStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Noise(float2 p, float timeScale, float scale)
            {
                return DKSimpleNoise(p + _Time.y * timeScale, scale);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS.y += (Noise(positionWS.xz, _DisplacementTimeScale, _DisplacementScale) - 0.5) * _DisplacementAmplitude;
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.positionWS.xz;

                // How far below this point of the surface the scene (sea floor, island) is.
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float3 sceneWS = ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
                float depthBelow = input.positionWS.y - sceneWS.y;

                half3 color = Noise(p, _ShallowDeepTimeScale, _ShallowDeepScale) > _ShallowDeepThreshold ? _DeepColor.rgb : _ShallowColor.rgb;

                float shoreline = _ShorelineThreshold + Noise(p, _ShorelineTimeScale, _ShorelineScale) * _ShorelineAmplitude;
                color = depthBelow < shoreline ? _ShorelineColor.rgb : color;

                bool seaFoam = Noise(p, _SeaFoamTimeScale, _SeaFoamScale) < _SeaFoamThreshold;
                float shoreFoam = _ShorelineFoamThreshold + Noise(p, _ShorelineFoamTimeScale, _ShorelineFoamScale) * _ShorelineFoamAmplitude;
                color = (seaFoam || depthBelow < shoreFoam) ? _FoamColor.rgb : color;

                // Shadows of ships and islands on the water.
                half shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.positionWS));
                color *= lerp(1.0h - (half)_ShadowStrength, 1.0h, shadow);
                return half4(DKApplyFog(color, input.positionWS), 1);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
