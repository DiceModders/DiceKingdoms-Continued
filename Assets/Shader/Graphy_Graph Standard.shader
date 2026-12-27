// Graphy graph shader (rewritten; the export only had a placeholder that drew white boxes).
// One bar per entry of GraphValues (0..1), coloured by the thresholds, faded towards the bottom,
// with the average line and the threshold lines on top. Premultiplied alpha, UI masking/stencil like UI/Default.
Shader "Graphy/Graph Standard" {
	Properties {
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_Color ("Tint", Color) = (1,1,1,1)
		[MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
		_GoodColor ("Good Color", Color) = (1,1,1,1)
		_CautionColor ("Caution Color", Color) = (1,1,1,1)
		_CriticalColor ("Critical Color", Color) = (1,1,1,1)
		_GoodThreshold ("Good Threshold", Float) = 0.5
		_CautionThreshold ("Caution Threshold", Float) = 0.25
		_StencilComp ("Stencil Comparison", Float) = 8
		_Stencil ("Stencil ID", Float) = 0
		_StencilOp ("Stencil Operation", Float) = 0
		_StencilWriteMask ("Stencil Write Mask", Float) = 255
		_StencilReadMask ("Stencil Read Mask", Float) = 255
		_ColorMask ("Color Mask", Float) = 15
	}
	SubShader {
		Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
		Stencil {
			Ref [_Stencil]
			Comp [_StencilComp]
			Pass [_StencilOp]
			ReadMask [_StencilReadMask]
			WriteMask [_StencilWriteMask]
		}
		Cull Off
		Lighting Off
		ZWrite Off
		ZTest [unity_GUIZTestMode]
		Blend One OneMinusSrcAlpha
		ColorMask [_ColorMask]

		Pass {
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#pragma multi_compile_local _ UNITY_UI_CLIP_RECT
			#include "UnityCG.cginc"
			#include "UnityUI.cginc"

			struct appdata_t {
				float4 vertex : POSITION;
				float4 color : COLOR;
				float2 texcoord : TEXCOORD0;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct v2f {
				float4 vertex : SV_POSITION;
				fixed4 color : COLOR;
				float2 texcoord : TEXCOORD0;
				float4 worldPosition : TEXCOORD1;
				UNITY_VERTEX_OUTPUT_STEREO
			};

			fixed4 _Color;
			fixed4 _GoodColor;
			fixed4 _CautionColor;
			fixed4 _CriticalColor;
			float _GoodThreshold;
			float _CautionThreshold;
			float4 _ClipRect;

			uniform float Average;
			// Array size is fixed per shader: Standard 512 (FULL mode), Mobile 128 (LIGHT mode).
			uniform float GraphValues[512];
			uniform float GraphValues_Length;

			v2f vert(appdata_t v) {
				v2f o;
				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
				o.worldPosition = v.vertex;
				o.vertex = UnityObjectToClipPos(v.vertex);
				o.texcoord = v.texcoord;
				o.color = v.color * _Color;
				return o;
			}

			fixed4 frag(v2f i) : SV_Target {
				float len = max(GraphValues_Length, 2.0);
				float x = saturate(i.texcoord.x);
				float y = saturate(i.texcoord.y);
				int index = (int)min(floor(x * len), len - 1.0);
				float value = GraphValues[index];

				fixed4 color = i.color;
				if (value > _GoodThreshold) color *= _GoodColor;
				else if (value > _CautionThreshold) color *= _CautionColor;
				else color *= _CriticalColor;

				// Bar body fades towards the bottom, the top of each bar stays solid.
				float increment = 1.0 / (len - 1.0);
				if (value - y > increment * 4.0) color.a *= y * 0.3 / max(value, 1e-4);
				if (y > value) color.a = 0;

				// Average and threshold lines.
				if (y < Average && y > Average - 0.02) color = fixed4(1, 1, 1, 1);
				if (y < _CautionThreshold && y > _CautionThreshold - 0.02) color = _CautionColor;
				if (y < _GoodThreshold && y > _GoodThreshold - 0.02) color = fixed4(_GoodColor.rgb, 0.6);

				#ifdef UNITY_UI_CLIP_RECT
				color.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
				#endif
				color.rgb *= color.a;
				return color;
			}
			ENDCG
		}
	}
}