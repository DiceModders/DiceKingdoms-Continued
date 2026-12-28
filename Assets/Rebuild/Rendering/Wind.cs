using UnityEngine;

namespace DKRebuild.Rendering
{
    /// <summary>
    /// The original's wind: one wind for the whole world that turns a little and comes in
    /// gusts. It is the same for every vertex, so it is worked out once per camera here instead of in the shader (Paper.shader, _DKWind).
    /// </summary>
    public static class Wind
    {
        static readonly int WindId = Shader.PropertyToID("_DKWind");

        // The original adds the UV of each vertex to the noise (at most a hundredth of its picture); here it is the same for all.
        const float UV = 0.5f;

        public static void Push() => Shader.SetGlobalVector(WindId, At(Time.timeSinceLevelLoad));

        /// <summary>x, y: how far it moves something of full height in world x and z; z, w: the direction that flags point to.</summary>
        public static Vector4 At(float time)
        {
            float angle = (2f * Wander(time, 0.5f) - 1f) * Mathf.PI / 6f;
            float x = Mathf.Cos(angle) - Mathf.Sin(angle), z = -Mathf.Sin(angle) - Mathf.Cos(angle);
            float force = 0.1f * Wander(time + 10f, 0.2f);
            float slow = 0.07f * time + 0.01f * UV, quick = 0.28f * time + 0.1f * UV;
            return new Vector4(
                x * force + 0.2f * Gradient(slow, slow + 1f) + 0.1f * Gradient(quick, quick + 10f),
                z * force + 0.2f * Gradient(slow, slow - 1f) + 0.1f * Gradient(quick, quick - 10f),
                x * 0.70710678f, z * 0.70710678f);
        }

        // Shader Graph's Simple Noise along the diagonal: 0 to 0.875, the quickest of its three parts changes "often" times a second.
        static float Wander(float time, float often)
        {
            float sum = 0f;
            for (float weight = 0.125f; weight < 1f; weight *= 2f, often *= 0.5f)
            {
                float at = time * often, i = Mathf.Floor(at), t = at - i;
                t = t * t * (3f - 2f * t);
                sum += weight * Mathf.Lerp(Mathf.Lerp(Chance(i, i), Chance(i + 1f, i), t), Mathf.Lerp(Chance(i, i + 1f), Chance(i + 1f, i + 1f), t), t);
            }
            return sum;
        }

        static float Chance(float x, float y) => Mathf.Repeat(Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.547f, 1f);

        // Shader Graph's Gradient Noise, around 0.
        static float Gradient(float x, float y)
        {
            float ix = Mathf.Floor(x), iy = Mathf.Floor(y);
            x -= ix;
            y -= iy;
            float left = Mathf.Lerp(Corner(ix, iy, x, y), Corner(ix, iy + 1f, x, y - 1f), Fade(y));
            float right = Mathf.Lerp(Corner(ix + 1f, iy, x - 1f, y), Corner(ix + 1f, iy + 1f, x - 1f, y - 1f), Fade(y));
            return Mathf.Lerp(left, right, Fade(x));
        }

        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        static float Corner(float ix, float iy, float dx, float dy)
        {
            ix %= 289f;
            float n = (34f * ix + 1f) * ix % 289f + iy % 289f;
            n = Mathf.Repeat((34f * n + 1f) * n % 289f / 41f, 1f) * 2f - 1f;
            Vector2 way = new Vector2(n - Mathf.Floor(n + 0.5f), Mathf.Abs(n) - 0.5f).normalized;
            return way.x * dx + way.y * dy;
        }
    }
}
