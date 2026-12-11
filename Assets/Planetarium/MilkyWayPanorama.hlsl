#ifndef PLANETARIUM_MILKY_WAY_PANORAMA_INCLUDED
#define PLANETARIUM_MILKY_WAY_PANORAMA_INCLUDED

TEXTURE2D(_MilkyWayPhoto);
SAMPLER(sampler_MilkyWayPhoto);
float4x4 _PlanetariumWorldToEquatorial;

float MilkyWayShoulderStretch(float3 displayed)
{
    float alignment = dot(displayed, _PlanetariumZoom.xyz);
    if (_PlanetariumZoom.w <= 1.0 || alignment <= _PlanetariumLensGeometry.w)
        return 0.0;
    float r = sqrt(max(0.0, 1.0 - alignment * alignment)) / alignment;
    if (r <= _PlanetariumLensGeometry.x)
        return 0.0;
    float source = SourceLensRadius(r);
    float radial = r <= _PlanetariumLensGeometry.y
        ? rcp(_PlanetariumZoom.w) + 2.0 * _PlanetariumLensCurve.z * (r - _PlanetariumLensGeometry.x)
        : 1.0 + 2.0 * _PlanetariumLensCurve.w * (_PlanetariumLensGeometry.z - r);
    float metric = (1.0 + r * r) / (1.0 + source * source);
    float stretching = radial * r * sqrt(metric) / max(source, 0.0001);
    return smoothstep(1.25, 4.4, stretching);
}

half3 SampleMilkyWayPanorama(float3 direction, float3 displayed, half darkness)
{
    // Convert J2000 to Galactic coordinates for the panorama.
    float3 eq = mul((float3x3)_PlanetariumWorldToEquatorial, direction).xzy;
    float gx = dot(eq, float3(-0.05487556, -0.87343709, -0.48383502));
    float gy = dot(eq, float3( 0.49410943, -0.44482963,  0.74698224));
    float gz = dot(eq, float3(-0.86766615, -0.19807637,  0.45598378));
    float2 uv = float2(0.5 - atan2(gy, gx) / TWO_PI, 0.5 + asin(clamp(gz, -1, 1)) / PI);
    float2 dx = ddx(uv), dy = ddy(uv);
    dx.x -= round(dx.x);
    dy.x -= round(dy.x);

    float context = smoothstep(1.12, 3.10, _PlanetariumZoom.w);
    float shoulder = MilkyWayShoulderStretch(displayed);
    float footprint = lerp(1.65, 5.4, context) * lerp(1.0, 1.65, shoulder);
    half3 photo = SAMPLE_TEXTURE2D_GRAD(_MilkyWayPhoto, sampler_MilkyWayPhoto, uv,
        dx * footprint, dy * footprint).rgb;
    half3 signal = max(photo - 0.004, 0);
    half luma = dot(signal, half3(0.2126, 0.7152, 0.0722));
    half3 transmission = _PlanetariumAir.x > 0.5
        ? AirTransmission(AirSample(direction.y)) * (1.0 - 0.78 * _PlanetariumAir.y)
        : lerp(0.36, 1.0, smoothstep(0.0, 0.72, abs(direction.y))).xxx;
    half3 exposure = lerp(0.74, 0.25, context) * lerp(1.0, 0.52, shoulder) * darkness * darkness * transmission;
    return lerp(luma.xxx, signal, 0.78) * (exposure / (1.0 + 1.2 * luma));
}

#endif
