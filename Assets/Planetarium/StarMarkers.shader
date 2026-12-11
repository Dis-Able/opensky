Shader "Planetarium/Star Markers"
{
    Properties
    {
        [HideInInspector] _PointSprites("Marker style", Float) = 1
        [HideInInspector] _MarkerTint("Marker tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _DayVisibility("Minimum daylight visibility", Float) = 0
        [HideInInspector] _FaintStars("Lens-only faint star field", Float) = 0
        [HideInInspector] _FigureDetailZoom("Asterism detail zoom range", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FigureStrokeWidth("Figure stroke half width in radians", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" }
        Pass
        {
            Name "Stars and constellation lines"
            Cull Off
            ZWrite Off
            Blend One One, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SkyProjection.hlsl"
            #include "SkyEnvironmentDepth.hlsl"

            float4 _ObservationLight;
            // Keep in sync with DeepSkyLayer.MatchSlots, including reserved slot zero.
            #define PLANETARIUM_PHOTO_SLOTS 96
            float _PlanetariumDeepSkyPhotoVisibility[PLANETARIUM_PHOTO_SLOTS];
            CBUFFER_START(UnityPerMaterial)
                float _PointSprites;
                float _DayVisibility;
                float _FaintStars;
                float _FigureStrokeWidth;
                half4 _MarkerTint;
                float4 _FigureDetailZoom;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float3 centerOS : TEXCOORD1;
                float2 photoMatch : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 color : COLOR;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 offset = positionWS - _PlanetariumCenter.xyz;
                float radius = length(offset);
                float3 sourceDirection = offset / radius;
                float3 direction;
                half lensVisibility = 1.0;
                half3 transmission = 1.0;
                if (_PlanetariumZoom.w <= 1.0 && _PlanetariumAir.x < 0.5)
                {
                    direction = sourceDirection;
                }
                else if (_PointSprites > 0.5 && _PointSprites < 1.5)
                {
                    float3 center = TransformObjectToWorld(input.centerOS) - _PlanetariumCenter.xyz;
                    float3 centerDirection = normalize(center);
                    float3 apparent = centerDirection;
                    if (_PlanetariumAir.x > 0.5)
                    {
                        float4 air = AirSample(centerDirection.y);
                        apparent = BendSky(centerDirection, air.r);
                        transmission = AirTransmission(air);
                        half peak = max(input.color.r, max(input.color.g, input.color.b));
                        transmission *= 1.0 - _PlanetariumAir.y * (0.82 - 0.7 * saturate(peak));
                    }
                    float3 projectedCenter = MapSkyDirection(apparent, false);
                    if (_FaintStars > 0.5)
                    {
                        float depth = saturate(log2(_PlanetariumZoom.w) * 0.5);
                        float threshold = lerp(-0.12, 1.02, depth);
                        half magnitudeFade = 1.0 - smoothstep(threshold - 0.12, threshold + 0.025, input.color.a);
                        half regionFade = smoothstep(0.977, 0.996, dot(apparent, _PlanetariumZoom.xyz));
                        lensVisibility = regionFade * magnitudeFade * smoothstep(1.15, 1.85, _PlanetariumZoom.w);
                    }
                    // Rotate the sprite footprint with its center so point stars stay sharp.
                    float3 rotation = cross(centerDirection, projectedCenter);
                    float3 footprint = sourceDirection - centerDirection;
                    float3 turn = cross(rotation, footprint);
                    footprint += turn + cross(rotation, turn) / (1.0 + dot(centerDirection, projectedCenter));
                    direction = normalize(projectedCenter + footprint);
                }
                else
                {
                    direction = ProjectSkyDirection(sourceDirection);
                    if (_PointSprites > 1.5 && _PlanetariumAir.x > 0.5)
                        transmission = AirTransmission(AirSample(sourceDirection.y));
                }

                if (_FigureStrokeWidth > 0.0)
                {
                    float3 tangent = TransformObjectToWorldDir(input.centerOS);
                    float3 ahead = ProjectSkyDirection(normalize(sourceDirection + 0.003 * tangent));
                    float3 side = cross(direction, ahead);
                    side *= rsqrt(max(dot(side, side), 1e-12));
                    // Expand after projection so the lens magnifies the sky geometry, not the ink width.
                    direction = normalize(direction + side * (input.uv.x * _FigureStrokeWidth));
                }

                if (_FigureDetailZoom.x > 1.0)
                {
                    float axial = dot(sourceDirection, _PlanetariumZoom.xyz);
                    float magnification = 1.0;
                    if (axial > _PlanetariumLensGeometry.w)
                    {
                        float radius = sqrt(max(0.0, 1.0 - axial * axial)) / axial;
                        magnification = radius < 0.0001 ? _PlanetariumZoom.w : DisplayLensRadius(radius) / radius;
                    }
                    lensVisibility *= smoothstep(_FigureDetailZoom.x, _FigureDetailZoom.y, magnification);
                }

                output.positionWS = _PlanetariumCenter.xyz + radius * direction;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                float photo = input.photoMatch.x;
                float starWeight = 1.0;
                if (photo >= 1.0 && photo < PLANETARIUM_PHOTO_SLOTS)
                    starWeight -= input.photoMatch.y * _PlanetariumDeepSkyPhotoVisibility[(uint)photo];
                output.color = input.color.rgb * transmission * (starWeight * lensVisibility);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half opacity = 1.0;
                if (_FigureStrokeWidth > 0.0)
                {
                    float transverse = abs(input.uv.x);
                    float aa = clamp(0.46 * fwidth(input.uv.x), 0.035, 0.56);
                    half core = 1.0 - smoothstep(max(0.0, 0.31 - aa), 0.31 + aa, transverse);
                    half feather = 1.0 - smoothstep(0.19, 1.0, transverse);
                    half endpoint = lerp(0.42, 1.0, smoothstep(0.0015, 0.015, input.uv.y));
                    opacity = (0.82 * core + 0.18 * feather) * endpoint;
                }
                else if (_PointSprites > 0.5)
                {
                    float2 spriteCoord = input.uv * 2.0 - 1.0;
                    float distance = length(spriteCoord);
                    if (_PointSprites > 1.5)
                        opacity = 1.0 - smoothstep(0.83, 1.0, distance);
                    else
                    {
                        // Keep subpixel stars visible without a large low-contrast glow.
                        float2 footprint = fwidth(spriteCoord);
                        float edgeWidth = clamp(0.4 * max(footprint.x, footprint.y), 0.04, 0.55);
                        half core = 1.0 - smoothstep(0.32 - edgeWidth, 0.32 + edgeWidth, distance);
                        half halo = 0.095 * (1.0 - smoothstep(0.29, 0.85, distance));
                        opacity = saturate(core + halo);
                    }
                }
                half darkness = _ObservationLight.z;
                half visibility = lerp(_DayVisibility, 1.0, darkness);
                if (_FigureStrokeWidth > 0.0)
                    visibility = lerp(0.06, 1.0, darkness * darkness);
                else if (_PointSprites < 0.5)
                    visibility = lerp(0.32, 1.0, darkness);
                else if (_PointSprites < 1.5)
                    visibility *= lerp(darkness, 1.0, saturate(max(input.color.r, max(input.color.g, input.color.b))));
                half3 radiance = input.color * _MarkerTint.rgb * (opacity * visibility * SkyEnvironmentVisibility(input.positionWS));
                return half4(radiance, saturate(max(radiance.r, max(radiance.g, radiance.b))));
            }
            ENDHLSL
        }
    }
}
