// Skybox for the Dice Kingdoms gradient sky. Colours come from GradientSkyFeature (globals, already exposed).
Shader "Dice Kingdoms/Sky/Gradient"
{
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "Include/DKFog.hlsl" // the _DKSky globals and the fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(input.direction);
                float y = ray.y * _DKSkyDiffusion;
                float3 color = lerp(_DKSkyMiddle.rgb, _DKSkyBottom.rgb, saturate(-y));
                color = lerp(color, _DKSkyTop.rgb, saturate(y));
                return half4(DKApplyFogRay(color, ray, DK_FOG_MAX_DISTANCE), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
