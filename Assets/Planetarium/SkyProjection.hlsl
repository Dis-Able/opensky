#ifndef PLANETARIUM_SKY_PROJECTION_INCLUDED
#define PLANETARIUM_SKY_PROJECTION_INCLUDED

float4 _PlanetariumCenter;
float4 _PlanetariumZoom;
float4 _PlanetariumLensGeometry; // Core, midpoint, outer perspective radius, outer cosine.
float4 _PlanetariumLensCurve;    // Source radii at the core and midpoint, then transition curvatures.

TEXTURE2D(_PlanetariumAirTable);
SAMPLER(sampler_PlanetariumAirTable);
float4 _PlanetariumAir; // enabled, skyglow, table scale and pixel center

float4 AirSample(float y)
{
    float u = saturate(y * 0.5 + 0.5) * _PlanetariumAir.z + _PlanetariumAir.w;
    return SAMPLE_TEXTURE2D_LOD(_PlanetariumAirTable, sampler_PlanetariumAirTable, float2(u, 0.5), 0);
}

float3 BendSky(float3 direction, float angle)
{
    float3 up = float3(0, 1, 0) - direction.y * direction;
    return normalize(direction + up * (angle * rsqrt(max(dot(up, up), 1e-12))));
}

half3 AirTransmission(float4 air)
{
    return air.b * half3(1.0, lerp(1.0, air.a, 0.45), air.a);
}

half3 SkyGlow(float y)
{
    return half3(0.051, 0.036, 0.024) * _PlanetariumAir.y * (0.18 + 0.82 * exp2(-abs(y) * 4.5));
}

float SolveLensRadius(float distance, float slope, float curvature)
{
    return 2.0 * distance / (slope + sqrt(slope * slope + 4.0 * curvature * distance));
}

float DisplayLensRadius(float radius)
{
    if (radius <= _PlanetariumLensCurve.x)
        return radius * _PlanetariumZoom.w;
    if (radius <= _PlanetariumLensCurve.y)
        return _PlanetariumLensGeometry.x
            + SolveLensRadius(radius - _PlanetariumLensCurve.x, rcp(_PlanetariumZoom.w), _PlanetariumLensCurve.z);
    float outer = _PlanetariumLensGeometry.z;
    return outer - SolveLensRadius(outer - radius, 1.0, _PlanetariumLensCurve.w);
}

float SourceLensRadius(float radius)
{
    float core = _PlanetariumLensGeometry.x;
    float inverseZoom = rcp(_PlanetariumZoom.w);
    if (radius <= core)
        return radius * inverseZoom;
    if (radius <= _PlanetariumLensGeometry.y)
    {
        float offset = radius - core;
        return _PlanetariumLensCurve.x + offset * (inverseZoom + _PlanetariumLensCurve.z * offset);
    }
    float outer = _PlanetariumLensGeometry.z;
    float fromEdge = outer - radius;
    return outer - fromEdge * (1.0 + _PlanetariumLensCurve.w * fromEdge);
}

// Keep the two curves paired with SkyProjection in C# for labels and gaze hits.
float3 MapSkyDirection(float3 direction, bool inverse)
{
    float3 axis = _PlanetariumZoom.xyz;
    float axial = dot(direction, axis);
    if (_PlanetariumZoom.w <= 1.0 || axial <= _PlanetariumLensGeometry.w)
        return direction;
    float3 tangent = direction - axial * axis;
    float radius = length(tangent) / axial;
    if (radius < 0.000001)
        return direction;
    float mappedRadius = inverse ? SourceLensRadius(radius) : DisplayLensRadius(radius);
    return normalize(axis + tangent * (mappedRadius / (radius * axial)));
}

float3 ProjectSkyDirection(float3 direction)
{
    if (_PlanetariumAir.x > 0.5)
        direction = BendSky(direction, AirSample(direction.y).r);
    return MapSkyDirection(direction, false);
}

float3 UnprojectSkyDirection(float3 direction)
{
    direction = MapSkyDirection(direction, true);
    if (_PlanetariumAir.x > 0.5)
        direction = BendSky(direction, AirSample(direction.y).g);
    return direction;
}

#endif
