using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DKRebuild.Rendering
{
    /// <summary>
    /// The original game's HDRP fog (analytic, not volumetric) for the volume profiles; blended by the volume system like HDRP's.
    /// Defaults = HDRP's Fog defaults. Values reach the shaders through <see cref="GradientSkyFeature"/>, the formula is in
    /// Shaders/Include/DKFog.hlsl. Common Profile: mean free path 10000, sky colour. Altitude Profile (local volume round camera height 87.5-112.5,
    /// blend distance 20): constant colour, mean free path 2500, base height 100, maximum height 110.
    /// </summary>
    [Serializable]
    [VolumeComponentMenu("Dice Kingdoms/Fog")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class DiceFog : VolumeComponent
    {
        public BoolParameter enabled = new BoolParameter(false);

        [Tooltip("On: the constant colour below. Off: the blurred sky colour in the view direction.")]
        public BoolParameter constantColor = new BoolParameter(false);

        [Tooltip("Used as it is (HDRP passes it to the shader without a colour space conversion), times the exposure.")]
        public ColorParameter color = new ColorParameter(new Color(0.5f, 0.5f, 0.5f), hdr: true, showAlpha: false, showEyeDropper: true);

        public FloatParameter baseHeight = new FloatParameter(0f);
        public FloatParameter maximumHeight = new FloatParameter(50f);
        public MinFloatParameter meanFreePath = new MinFloatParameter(400f, 1f);

        static readonly int ParamsId = Shader.PropertyToID("_DKFogParams");
        static readonly int ColorId = Shader.PropertyToID("_DKFogColor");

        /// <summary>Same values as HDRP's height fog: extinction, base height, 1/H, H with H = layer depth x 0.144765.</summary>
        public Vector4 ShaderParams()
        {
            if (!active || !enabled.value) return new Vector4(0f, 0f, 1f, 1f);
            float h = Mathf.Max(0.01f, maximumHeight.value - baseHeight.value) * 0.144765f;
            return new Vector4(1f / meanFreePath.value, baseHeight.value, 1f / h, h);
        }

        /// <summary>rgb = constant colour x exposure, w = 1 for the sky colour mode.</summary>
        public Vector4 ShaderColor()
        {
            Color c = color.value;
            float k = OriginalExposure.Multiplier;
            return new Vector4(c.r * k, c.g * k, c.b * k, constantColor.value ? 0f : 1f);
        }

        internal static void Push(VolumeStack stack)
        {
            var fog = stack.GetComponent<DiceFog>();
            Shader.SetGlobalVector(ParamsId, fog != null ? fog.ShaderParams() : new Vector4(0f, 0f, 1f, 1f));
            Shader.SetGlobalVector(ColorId, fog != null ? fog.ShaderColor() : Vector4.zero);
        }
    }
}
