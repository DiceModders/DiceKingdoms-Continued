using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DKRebuild.Rendering
{
    /// <summary>
    /// Pushes the blended <see cref="GradientSky"/> volume values to the skybox shader globals and the
    /// trilight ambient. Adds no render pass; it only writes when the blended values actually change.
    /// </summary>
    public sealed class GradientSkyFeature : ScriptableRendererFeature
    {
        static readonly int TopId = Shader.PropertyToID("_DKSkyTop");
        static readonly int MiddleId = Shader.PropertyToID("_DKSkyMiddle");
        static readonly int BottomId = Shader.PropertyToID("_DKSkyBottom");
        static readonly int DiffusionId = Shader.PropertyToID("_DKSkyDiffusion");

        Color _top, _middle, _bottom;
        float _diffusion = -1f;

        public override void Create() { }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var type = renderingData.cameraData.cameraType;
            if (type != CameraType.Game && type != CameraType.SceneView) return;

            DiceFog.Push(VolumeManager.instance.stack); // every camera: two globals, no pass
            Wind.Push();

            var sky = VolumeManager.instance.stack.GetComponent<GradientSky>();
            if (sky == null || !sky.IsActive()) return;

            // HDRP's gradient sky set its colours with Material.SetColor (sRGB -> linear) and multiplied the linear
            // values by the sky intensity and the camera exposure: linearise first, then expose.
            float k = Mathf.Pow(2f, sky.exposure.value) * OriginalExposure.Multiplier;
            Color top = sky.top.value.linear * k, middle = sky.middle.value.linear * k, bottom = sky.bottom.value.linear * k;
            float diffusion = sky.gradientDiffusion.value;
            if (top == _top && middle == _middle && bottom == _bottom && diffusion == _diffusion) return;

            _top = top; _middle = middle; _bottom = bottom; _diffusion = diffusion;
            // Already linear: SetGlobalVector (SetGlobalColor would linearise a second time).
            Shader.SetGlobalVector(TopId, top);
            Shader.SetGlobalVector(MiddleId, middle);
            Shader.SetGlobalVector(BottomId, bottom);
            Shader.SetGlobalFloat(DiffusionId, diffusion);

            // Static sky ambient in the original = the sky gradient; trilight colours are gamma-encoded.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = top.gamma;
            RenderSettings.ambientEquatorColor = middle.gamma;
            RenderSettings.ambientGroundColor = bottom.gamma;
        }
    }
}
