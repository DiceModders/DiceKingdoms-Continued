using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DKRebuild.Rendering
{
    /// <summary>
    /// Three-colour gradient sky, a URP version of the HDRP Gradient Sky the original game used.
    /// It lives in volume profiles, so the game's Day/Night volumes blend it by weight like before.
    /// Applied by <see cref="GradientSkyFeature"/> (skybox colours + trilight ambient).
    /// </summary>
    [Serializable]
    [VolumeComponentMenu("Dice Kingdoms/Gradient Sky")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class GradientSky : VolumeComponent
    {
        public ColorParameter top = new ColorParameter(Color.blue, hdr: true, showAlpha: false, showEyeDropper: false);
        public ColorParameter middle = new ColorParameter(new Color(0.3f, 0.7f, 1f), hdr: true, showAlpha: false, showEyeDropper: false);
        public ColorParameter bottom = new ColorParameter(Color.white, hdr: true, showAlpha: false, showEyeDropper: false);

        [Tooltip("Sky intensity in EV, as in the HDRP original (multiplied by 2^exposure).")]
        public FloatParameter exposure = new FloatParameter(0f);

        [Tooltip("How fast the gradient moves from the middle colour to the top / bottom colour.")]
        public MinFloatParameter gradientDiffusion = new MinFloatParameter(1f, 0f);

        public bool IsActive() => active;
    }
}
