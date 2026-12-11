Shader "Planetarium/DSS2 HiPS"
{
    Properties
    {
        [HideInInspector] _FineTile("HiPS tile", 2D) = "black" {}
        [HideInInspector] _CoarseTile("HiPS parent", 2D) = "black" {}
        [HideInInspector] _FineTransform("Tile UV scale and offset", Vector) = (1, 1, 0, 0)
        [HideInInspector] _CoarseTransform("Parent UV scale and offset", Vector) = (1, 1, 0, 0)
        [HideInInspector] _TileBlend("Opacity and detail mix", Vector) = (0, 0, 0, 0)
        [HideInInspector] _EdgeCoverage("Ready neighbours", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MilkyWayPhoto("Wide-field reference", 2D) = "black" {}
        [HideInInspector] _MilkyWayEnabled("Wide-field reference enabled", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-28" "RenderType" = "Transparent" }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../SkyProjection.hlsl"
            #include "../../SkyEnvironmentDepth.hlsl"
            #include "../../MilkyWayPanorama.hlsl"

            TEXTURE2D(_FineTile);
            SAMPLER(sampler_FineTile);
            TEXTURE2D(_CoarseTile);
            SAMPLER(sampler_CoarseTile);
            float4 _ObservationLight;

            CBUFFER_START(UnityPerMaterial)
                float4 _FineTransform;
                float4 _CoarseTransform;
                half4 _TileBlend;
                half4 _EdgeCoverage;
                half _MilkyWayEnabled;
            CBUFFER_END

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
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 offset = TransformObjectToWorld(input.positionOS.xyz) - _PlanetariumCenter.xyz;
                float3 projected = ProjectSkyDirection(normalize(offset));
                output.positionWS = _PlanetariumCenter.xyz + projected * length(offset);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 direction = normalize(input.positionWS - _PlanetariumCenter.xyz);
                float alignment = dot(direction, _PlanetariumZoom.xyz);
                half visibility = smoothstep(0.928, 0.975, alignment);
                half dark = _ObservationLight.z;
                half4 distances = half4(input.uv.x, 1.0 - input.uv.x, input.uv.y, 1.0 - input.uv.y);
                half4 edges = lerp(smoothstep(0.0, 0.24, distances), 1.0, _EdgeCoverage);
                half edgeFade = min(min(edges.x, edges.y), min(edges.z, edges.w));
                half alpha = 0.88 * _TileBlend.x * visibility * smoothstep(1.42, 2.45, _PlanetariumZoom.w) *
                    dark * dark * edgeFade * SkyEnvironmentVisibility(input.positionWS);
                clip(alpha - 0.001);
                half3 photo = SAMPLE_TEXTURE2D(_FineTile, sampler_FineTile, input.uv * _FineTransform.xy + _FineTransform.zw).rgb;
                if (_TileBlend.y < 0.999)
                {
                    half3 coarse = SAMPLE_TEXTURE2D(_CoarseTile, sampler_CoarseTile,
                        input.uv * _CoarseTransform.xy + _CoarseTransform.zw).rgb;
                    photo = lerp(coarse, photo, _TileBlend.y);
                }
                half3 signal = max(photo - 0.008, 0);
                half luma = dot(signal, half3(0.2126, 0.7152, 0.0722));
                half3 exposure = lerp(luma.xxx, signal, 0.44) * (0.67 / (1.0 + 2.0 * luma));
                float3 skyDirection = UnprojectSkyDirection(direction);
                half height = abs(skyDirection.y);
                half3 rise = _PlanetariumAir.x > 0.5
                    ? AirTransmission(AirSample(skyDirection.y)) * (1.0 - 0.78 * _PlanetariumAir.y)
                    : lerp(0.47, 1.0, smoothstep(0.0, 0.75, height)).xxx;
                half3 background = lerp(half3(0.0025, 0.004, 0.014), half3(0.013, 0.025, 0.044),
                    exp2(-max(0.0, direction.y) * 6.5));
                background += SkyGlow(direction.y);
                half3 field = exposure * rise;
                if (_MilkyWayEnabled > 0.5)
                {
                    half3 panorama = SampleMilkyWayPanorama(skyDirection, direction, dark);
                    field = lerp(panorama, field, lerp(0.48, 0.84, visibility));
                }
                return half4((field + background) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
