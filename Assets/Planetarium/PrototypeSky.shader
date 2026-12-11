Shader "Planetarium/Prototype Sky"
{
    Properties
    {
        [HideInInspector] _SelectedDirection("Selected direction and visibility", Vector) = (0, 0, 1, 0)
        [HideInInspector] _StarMarkerBasis("Marker right axis and centre gap", Vector) = (1, 0, 0, 0.0052)
        [HideInInspector] _MarkerLayer("Marker layer", Float) = 0
        [HideInInspector] _CullMode("Cull mode", Float) = 1
        [HideInInspector] _MilkyWayPhoto("Milky Way panorama", 2D) = "black" {}
        [HideInInspector] _MilkyWayEnabled("Milky Way enabled", Float) = 1
        [HideInInspector] _Passthrough("Passthrough", Float) = 0
        [HideInInspector] _Grid("Horizontal grid", Float) = 0
        [HideInInspector] _GridSteps("Grid degrees per line", Vector) = (15, 10, 0, 0)
        [HideInInspector] _GroundLayer("Ground layer", Float) = 0
        [HideInInspector] _GroundOpacity("Ground opacity", Float) = 0
        [HideInInspector] _Landscape("Landscape panorama with sky mask", 2D) = "black" {}
        [HideInInspector] _ObservationNorth("Geographic north in world space", Vector) = (0, 0, 1, 0)
        [HideInInspector] _HorizonRemap("Horizon knee and height scale", Vector) = (0.034906585, 1, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-30" "RenderType" = "Transparent" }

        Pass
        {
            Name "Sky and terrain"
            Cull [_CullMode]
            ZWrite Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SkyProjection.hlsl"
            #include "SkyEnvironmentDepth.hlsl"
            #include "MilkyWayPanorama.hlsl"

            TEXTURE2D(_Landscape);
            SAMPLER(sampler_Landscape);

            float4 _ObservationSun;
            // Daylight, twilight, and the fraction of visible starlight.
            float4 _ObservationLight;

            CBUFFER_START(UnityPerMaterial)
                float4 _SelectedDirection;
                float4 _StarMarkerBasis;
                float4 _GridSteps;
                float4 _HorizonRemap;
                float4 _ObservationNorth;
                float _Passthrough, _Grid, _GroundLayer, _GroundOpacity, _MilkyWayEnabled, _MarkerLayer;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                return output;
            }

            float GridLine(float coordinate)
            {
                float dx = abs(frac(coordinate + 0.5) - 0.5);
                float width = max(fwidth(coordinate), 0.0007);
                return 1.0 - smoothstep(0.0, width * 1.2, dx);
            }

            half3 Atmosphere(float3 direction)
            {
                half day = _ObservationLight.x;
                half dusk = _ObservationLight.y;
                float height = max(0.0, direction.y);
                float horizon = exp2(-height * 6.5);
                float facingSun = saturate(dot(direction, _ObservationSun.xyz));
                float glow = pow(facingSun, 8.0);
                half3 night = lerp(half3(0.0025, 0.004, 0.014), half3(0.013, 0.025, 0.044), horizon);
                half3 blue = lerp(half3(0.061, 0.25, 0.57), half3(0.40, 0.60, 0.76), horizon);
                half3 warm = half3(0.34, 0.091, 0.036) * (horizon * (0.28 + 0.72 * glow));
                half3 sunHalo = half3(0.36, 0.22, 0.095) * (pow(facingSun, 64.0) * day);
                return lerp(night + SkyGlow(direction.y), blue, day) + warm * dusk + sunHalo;
            }

            half3 MilkyWay(float3 direction, float3 displayed)
            {
                if (_MilkyWayEnabled < 0.5 || _ObservationLight.z < 0.012)
                    return 0;
                return SampleMilkyWayPanorama(direction, displayed, _ObservationLight.z);
            }

            half4 Terrain(float3 direction, float azimuth, float altitude)
            {
                float photoAltitude = altitude + max(0.0, altitude - _HorizonRemap.x) * (_HorizonRemap.y - 1.0);
                float2 uv = float2(azimuth / TWO_PI + 0.5, photoAltitude / PI + 0.5);
                // U wraps at true south. Keep the mip footprint small across that seam.
                float2 dx = ddx(uv);
                float2 dy = ddy(uv);
                dx.x -= round(dx.x);
                dy.x -= round(dy.x);
                half4 photo = SAMPLE_TEXTURE2D_GRAD(_Landscape, sampler_Landscape, uv, dx, dy);
                half cover = photo.a * _GroundOpacity;
                clip(cover - 0.0001);

                half day = _ObservationLight.x;
                half dusk = _ObservationLight.y;
                half facingSun = saturate(dot(direction, _ObservationSun.xyz));
                half warm = dusk * (0.19 + 0.81 * facingSun);
                half3 exposure = half3(0.023, 0.032, 0.053) + day * half3(1.06, 1.02, 0.92)
                    + warm * half3(0.31, 0.167, 0.095) + dusk * half3(0.038, 0.051, 0.081);
                half3 ground = photo.rgb * exposure;
                return half4(ground * cover, cover);
            }

            float ObservationAzimuth(float3 direction)
            {
                float3 north = _ObservationNorth.xyz;
                float3 east = float3(north.z, 0.0, -north.x);
                return atan2(dot(direction, east), dot(direction, north));
            }

            half SelectionMarker(float3 direction)
            {
                if (_SelectedDirection.w <= 0.0 || dot(direction, _SelectedDirection.xyz) <= 0.0)
                    return 0.0;
                float3 offset = direction - _SelectedDirection.xyz;
                float3 right = _StarMarkerBasis.xyz;
                float3 up = cross(_SelectedDirection.xyz, right);
                float2 position = float2(dot(offset, right), dot(offset, up));
                float2 axis = abs(position);
                float2 aa = clamp(fwidth(position) * 0.5, 0.00025, 0.0016);
                float gap = _StarMarkerBasis.w;
                float extent = gap + 0.0054;
                float2 stroke = 1.0 - smoothstep(max(0.0, 0.00055 - aa), 0.00055 + aa, axis);
                float2 arm = smoothstep(gap - aa, gap + aa, axis) * (1.0 - smoothstep(extent - aa, extent + aa, axis));
                return max(stroke.x * arm.y, stroke.y * arm.x) * _SelectedDirection.w;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 displayDirection = normalize(input.positionWS - _PlanetariumCenter.xyz);
                if (_MarkerLayer > 0.5)
                {
                    half marker = SelectionMarker(displayDirection) * SkyEnvironmentVisibility(input.positionWS);
                    return half4(marker * half3(0.22, 0.52, 0.56), marker * 0.84);
                }
                if (_GroundLayer > 0.5)
                {
                    float azimuth = ObservationAzimuth(displayDirection);
                    float altitude = asin(clamp(displayDirection.y, -1.0, 1.0));
                    return Terrain(displayDirection, azimuth, altitude);
                }

                float3 direction = MapSkyDirection(displayDirection, true);
                half grid = 0;
                if (_Grid > 0.5)
                {
                    float azimuth = ObservationAzimuth(direction);
                    float altitude = asin(clamp(direction.y, -1.0, 1.0));
                    float poleFade = 1.0 - smoothstep(0.95, 0.998, abs(direction.y));
                    float2 gridCoordinate = degrees(float2(azimuth, altitude)) / _GridSteps.xy;
                    grid = max(GridLine(gridCoordinate.y), GridLine(gridCoordinate.x) * poleFade);
                }

                half3 backdrop = Atmosphere(displayDirection);
                if (_PlanetariumAir.x > 0.5 && _MilkyWayEnabled > 0.5)
                    direction = BendSky(direction, AirSample(direction.y).g);
                half3 galaxy = MilkyWay(direction, displayDirection);
                half3 marks = grid * half3(0.115, 0.065, 0.042);
                half coverage = max(grid * 0.38, max(galaxy.r, max(galaxy.g, galaxy.b)));
                half visible = SkyEnvironmentVisibility(input.positionWS);
                half immersive = 1.0 - _Passthrough;
                return half4(backdrop * immersive + (marks + galaxy) * visible, lerp(coverage * visible, 1.0, immersive));
            }
            ENDHLSL
        }
    }
}
