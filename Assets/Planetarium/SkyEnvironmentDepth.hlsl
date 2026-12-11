#ifndef PLANETARIUM_ENVIRONMENT_DEPTH
#define PLANETARIUM_ENVIRONMENT_DEPTH
#if defined(SHADER_API_VULKAN) || defined(SHADER_API_GLES3)
TEXTURE2D_ARRAY(_EnvironmentDepthTexture);
SAMPLER(sampler_EnvironmentDepthTexture);
float4x4 _EnvironmentDepthReprojectionMatrices[2];
float4 _EnvironmentDepthZBufferParams;
float _EnvironmentOcclusionEnabled;
float _PlanetariumUseEnvironmentDepth;
#endif

half SkyEnvironmentVisibility(float3 worldPosition)
{
#if defined(SHADER_API_VULKAN) || defined(SHADER_API_GLES3)
    if (_PlanetariumUseEnvironmentDepth < 0.5 || _EnvironmentOcclusionEnabled < 0.5)
        return 1;
    uint eye = 0;
    #if defined(USING_STEREO_MATRICES)
        eye = unity_StereoEyeIndex;
    #endif
    float4 depthSpace = mul(_EnvironmentDepthReprojectionMatrices[eye], float4(worldPosition, 1));
    if (depthSpace.w <= 0)
        return 1;
    float2 uv = (depthSpace.xy / depthSpace.w + 1) * 0.5;
    if (any(uv < 0.005) || any(uv > 0.995))
        return 1;
    float deviceDepth = SAMPLE_TEXTURE2D_ARRAY(_EnvironmentDepthTexture, sampler_EnvironmentDepthTexture, uv, eye).r;
    if (deviceDepth <= 0.001 || deviceDepth >= 0.999)
        return 1;
    float depth = _EnvironmentDepthZBufferParams.x / (2 * deviceDepth - 1 + _EnvironmentDepthZBufferParams.y);
    // Limit foreground rejection to confidently measured objects close enough to the viewer.
    return smoothstep(6.5, 8.0, depth);
#else
    return 1;
#endif
}
#endif
