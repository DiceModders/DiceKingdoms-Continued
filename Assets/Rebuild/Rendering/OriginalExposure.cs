using UnityEngine;

namespace DKRebuild.Rendering
{
    /// <summary>
    /// The original game rendered with HDRP and a fixed exposure of EV100 = -1 (Common Profile).
    /// URP has no exposure stage, so the values that HDRP multiplied by the exposure are converted once.
    /// </summary>
    public static class OriginalExposure
    {
        public const float Ev100 = -1f;

        /// <summary>HDRP: exposure = 1 / (1.2 * 2^EV100).</summary>
        public static readonly float Multiplier = 1f / (1.2f * Mathf.Pow(2f, Ev100));

        /// <summary>HDRP directional light in lux -> URP intensity (HDRP Lambert divides by pi, URP does not).</summary>
        public static float DirectionalFromLux(float lux) => lux * Multiplier / Mathf.PI;

        /// <summary>HDRP punctual light in candela -> URP intensity (same 1/d^2 falloff).</summary>
        public static float PunctualFromCandela(float candela) => candela * Multiplier / Mathf.PI;
    }
}
