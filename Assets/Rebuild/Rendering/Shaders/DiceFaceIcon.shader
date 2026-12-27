// Resource icons printed on the dice faces (SpriteRenderer, replaces Sprites-Default on the yield icons).
// The icons lie 0.0001 above the face of a 0.04 die. HDRP rendered camera-relative, URP transforms absolute
// world positions: away from the world origin the float error of the face and the icon is of the same size as
// that gap, so the face showed through the icons in flickering patches. The icon is pushed towards the camera
// in view space (after the large world -> view translation), which keeps it in front of its own face whatever
// the camera position, without moving it on screen.
Shader "Dice Kingdoms/Dice Face Icon"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _ViewDepthBias ("View Depth Bias (world units towards the camera)", Float) = 0.0005
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane"
               "CanUseSpriteAtlas" = "True" "RenderPipeline" = "UniversalPipeline" }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _ViewDepthBias;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color       : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color       : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionVS = TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz));
                // View space looks down -z: towards the camera is +z, scaled so the screen position is unchanged.
                float depth = -positionVS.z;
                float biased = max(depth - _ViewDepthBias, depth * 0.5);
                positionVS *= biased / depth;
                output.positionCS = TransformWViewToHClip(positionVS);
                output.color = input.color * _Color;
                output.uv = input.uv;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                c.rgb *= c.a;
                return c;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
