#ifndef DK_NOISE_INCLUDED
#define DK_NOISE_INCLUDED

// Value noise identical to Shader Graph's "Simple Noise" node, which the original graphs used,
// so thresholds and scales from the original materials keep their meaning.

float DKNoiseRandom(float2 uv)
{
    return frac(sin(dot(uv, float2(12.9898, 78.233))) * 43758.5453);
}

float DKValueNoise(float2 uv)
{
    float2 i = floor(uv);
    float2 f = frac(uv);
    f = f * f * (3.0 - 2.0 * f);
    float r0 = DKNoiseRandom(i);
    float r1 = DKNoiseRandom(i + float2(1.0, 0.0));
    float r2 = DKNoiseRandom(i + float2(0.0, 1.0));
    float r3 = DKNoiseRandom(i + float2(1.0, 1.0));
    return lerp(lerp(r0, r1, f.x), lerp(r2, r3, f.x), f.y);
}

// Shader Graph Simple Noise: 3 octaves, frequencies 1/2/4 of 'scale', amplitudes 0.125/0.25/0.5.
float DKSimpleNoise(float2 uv, float scale)
{
    float t = DKValueNoise(uv * scale) * 0.125;
    t += DKValueNoise(uv * (scale * 0.5)) * 0.25;
    t += DKValueNoise(uv * (scale * 0.25)) * 0.5;
    return t;
}

#endif
