Shader "Planetarium/Solar Body"
{
    Properties
    {
        _MainTex("Surface", 2D) = "white" {}
        [HideInInspector] _BodyLight("Surface-to-sun direction", Vector) = (0, 0, 1, 0)
        [HideInInspector] _BodyNorth("Body north", Vector) = (0, 1, 0, 0)
        [HideInInspector] _BodyPrime("Prime meridian", Vector) = (0, 0, 1, 0)
        [HideInInspector] _BodyEast("Body east", Vector) = (1, 0, 0, 0)
        [HideInInspector] _BodyOptions("Sun, rings, extent, mapped surface", Vector) = (0, 0, 1, 1)
        [HideInInspector] _BodyTint("Fallback color and daylight visibility", Vector) = (1, 1, 1, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-17" "RenderType"="Transparent" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../SkyProjection.hlsl"
        #include "../SkyEnvironmentDepth.hlsl"
        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        float4 _ObservationLight;
        float4 _BodyLight, _BodyNorth, _BodyPrime, _BodyEast, _BodyOptions, _BodyTint;

        half4 Surface(float2 discCoordinate)
        {
            float radius = length(discCoordinate);
            float3 normal = float3(discCoordinate, sqrt(saturate(1 - radius * radius)));
            float3 sphere = float3(dot(normal, _BodyPrime.xyz), dot(normal, _BodyNorth.xyz), dot(normal, _BodyEast.xyz));
            float2 uv = float2(atan2(sphere.z, sphere.x) / TWO_PI + 0.5, asin(clamp(sphere.y, -1, 1)) / PI + 0.5);
            half3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
            albedo = lerp(_BodyTint.rgb, albedo, _BodyOptions.w);
            half light = _BodyOptions.x > 0.5
                ? lerp(0.65, 1.28, normal.z)
                : 0.018 + 0.982 * smoothstep(-0.018, 0.08, dot(normal, _BodyLight.xyz)) *
                    sqrt(saturate(dot(normal, _BodyLight.xyz)));
            half edge = 1 - smoothstep(1 - max(fwidth(radius), 0.015), 1, radius);
            half4 disc = half4(albedo * light, edge);

            if (_BodyOptions.y > 0.5)
            {
                float3 pole = _BodyNorth.xyz;
                float z = -(discCoordinate.x * pole.x + discCoordinate.y * pole.y) /
                    (abs(pole.z) < 0.025 ? (pole.z < 0 ? -0.025 : 0.025) : pole.z);
                float ringRadius = length(float3(discCoordinate, z));
                half inner = smoothstep(1.15, 1.40, ringRadius);
                half outer = 1 - smoothstep(2.18, 2.36, ringRadius);
                float gap = (ringRadius - 1.97) * 42;
                half division = 1 - 0.74 * exp(-gap * gap);
                half ringAlpha = inner * outer * division * (0.68 + 0.17 * sin(ringRadius * 52));
                ringAlpha *= (radius > 1 || z > normal.z) ? 1 : 0;
                half ringLight = lerp(0.26, 1, sqrt(abs(dot(pole, _BodyLight.xyz))));
                half3 rings = half3(0.64, 0.51, 0.33) * ringLight;
                half alpha = ringAlpha + disc.a * (1 - ringAlpha);
                half3 rgb = (rings * ringAlpha + disc.rgb * disc.a * (1 - ringAlpha)) / max(alpha, 0.001);
                disc = half4(rgb, alpha);
            }
            return disc;
        }
        ENDHLSL
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 transmission : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 offset = TransformObjectToWorld(input.positionOS.xyz) - _PlanetariumCenter.xyz;
                output.positionWS = _PlanetariumCenter.xyz + length(offset) * ProjectSkyDirection(normalize(offset));
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                output.transmission = 1.0;
                if (_PlanetariumAir.x > 0.5)
                    output.transmission = AirTransmission(AirSample(normalize(offset).y));
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 disc = Surface((2 * input.uv - 1) * _BodyOptions.z);
                half visibility = _BodyOptions.x > 0.5 ? 1 : max(_BodyTint.a, _ObservationLight.z);
                half cover = disc.a * visibility * SkyEnvironmentVisibility(input.positionWS);
                return half4(disc.rgb * input.transmission * cover, cover);
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex VertPortrait
            #pragma fragment FragPortrait
            struct BlitAttributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct BlitVaryings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            BlitVaryings VertPortrait(BlitAttributes input)
            {
                BlitVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half4 FragPortrait(BlitVaryings input) : SV_Target
            {
                return Surface((input.uv * 2 - 1) * (_BodyOptions.z * 1.1));
            }
            ENDHLSL
        }
    }
}
