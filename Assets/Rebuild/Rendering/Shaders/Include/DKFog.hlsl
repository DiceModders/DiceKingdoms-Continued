#ifndef DK_FOG_INCLUDED
#define DK_FOG_INCLUDED

// The original's fog: HDRP's analytic height fog (OpticalDepthHeightFog + EvaluateAtmosphericScattering, the
// OpaqueAtmosphericScattering pass), as a term at the end of every visible shader. Globals from DiceFog.cs:
// _DKFogParams = extinction (0 = no fog), base height, 1/H, H; _DKFogColor = exposed constant colour, w = 1: sky colour mode.
// One difference: HDRP samples a GGX-blurred sky cubemap (mip 6 near, mip 3 at 1000 units); here the gradient sky at full blur (mip 6 = the
// cosine-weighted average round the ray) is evaluated in closed form at every distance.

float4 _DKFogParams;
float4 _DKFogColor;
float4 _DKSkyTop;
float4 _DKSkyMiddle;
float4 _DKSkyBottom;
float _DKSkyDiffusion;

#define DK_FOG_MAX_DISTANCE 5000.0 // HDRP maxFogDistance: the distance used for the sky

float DKFogTransmittance(float startHeight, float cosZenith, float dist)
{
    float H = _DKFogParams.w, rcpH = _DKFogParams.z, baseHeight = _DKFogParams.y;
    float absZ = max(abs(cosZenith), 0.001);
    float rcpAbsZ = rcp(absZ);
    float minHeight = min(startHeight, startHeight + dist * cosZenith);
    float h = max(minHeight - baseHeight, 0.0);
    float homFogDist = clamp((baseHeight - minHeight) * rcpAbsZ, 0.0, dist);
    float expFogDist = dist - homFogDist;
    float expFogMult = exp(-h * rcpH) * (1.0 - exp(-expFogDist * absZ * rcpH)) * (rcpAbsZ * H);
    return exp(-_DKFogParams.x * (homFogDist + expFogMult));
}

// Cosine-weighted average of max(L.y, 0) over the hemisphere round a direction with the given y.
float DKHalfBlur(float y)
{
    y = clamp(y, -1.0, 1.0);
    return (sqrt(max(1.0 - y * y, 0.0)) + (PI - acos(y)) * y) * (2.0 / (3.0 * PI));
}

float3 DKFogColor(float3 ray)
{
    if (_DKFogColor.w < 0.5) return _DKFogColor.rgb;
    return _DKSkyMiddle.rgb + (_DKSkyTop.rgb - _DKSkyMiddle.rgb) * DKHalfBlur(ray.y) + (_DKSkyBottom.rgb - _DKSkyMiddle.rgb) * DKHalfBlur(-ray.y);
}

float3 DKApplyFogRay(float3 color, float3 ray, float dist)
{
    if (_DKFogParams.x <= 0.0) return color;
    return lerp(DKFogColor(ray), color, DKFogTransmittance(_WorldSpaceCameraPos.y, ray.y, dist));
}

float3 DKApplyFog(float3 color, float3 positionWS)
{
    float3 toPoint = positionWS - _WorldSpaceCameraPos;
    float dist = max(length(toPoint), 1e-4);
    return DKApplyFogRay(color, toPoint / dist, dist);
}

#endif
