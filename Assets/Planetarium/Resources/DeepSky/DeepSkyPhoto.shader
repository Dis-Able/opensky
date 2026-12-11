Shader "Planetarium/Deep Sky Photo"
{
    Properties
    {
        [HideInInspector] _Photo("Sky photograph", 2D) = "black" {}
        [HideInInspector] _DetailPhoto("Detail photograph", 2D) = "black" {}
        [HideInInspector] _PlateSettings("Visibility, aperture, zoom, detail mix", Vector) = (1, 0, 0, 0)
        [HideInInspector] _PlateTone("Exposure and colour", Vector) = (1, 0.64, 0, 0)
        [HideInInspector] _PlateBlack("Photographic black level and floor", Vector) = (0, 0, 0, 0.002)
        [HideInInspector] _ClusterA("First member centre and inverse radii", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ClusterB("Second member centre and inverse radii", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-25" "RenderType" = "Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One One, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../SkyProjection.hlsl"
            #include "../../SkyEnvironmentDepth.hlsl"

            TEXTURE2D(_Photo);
            SAMPLER(sampler_Photo);
            TEXTURE2D(_DetailPhoto);
            SAMPLER(sampler_DetailPhoto);
            CBUFFER_START(UnityPerMaterial)
                half4 _PlateSettings;
                half4 _PlateTone;
                half4 _PlateBlack;
                float4 _ClusterA;
                float4 _ClusterB;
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
                half3 transmission : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 offset = TransformObjectToWorld(input.positionOS.xyz) - _PlanetariumCenter.xyz;
                float3 direction = ProjectSkyDirection(normalize(offset));
                output.positionWS = _PlanetariumCenter.xyz + direction * length(offset);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                output.transmission = 1.0;
                if (_PlanetariumAir.x > 0.5)
                    output.transmission = AirTransmission(AirSample(normalize(offset).y));
                return output;
            }

            float ClusterHalo(float2 uv, float4 region)
            {
                if (region.z <= 0.0)
                    return 0.0;
                return 1.0 - smoothstep(0.67, 1.50, length((uv - region.xy) * region.zw));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 coord = abs(input.uv * 2.0 - 1.0);
                float edge = lerp(max(coord.x, coord.y), length(coord), _PlateSettings.y);
                half weight = (1.0 - smoothstep(0.56, 0.995, edge)) * _PlateSettings.x;
                if (_ClusterA.z > 0.0)
                    weight *= lerp(0.17, 1.0, max(ClusterHalo(input.uv, _ClusterA), ClusterHalo(input.uv, _ClusterB)));
                half3 photo = SAMPLE_TEXTURE2D(_Photo, sampler_Photo, input.uv).rgb;
                if (_PlateSettings.w > 0.001)
                    photo = lerp(photo, SAMPLE_TEXTURE2D(_DetailPhoto, sampler_DetailPhoto, input.uv).rgb, _PlateSettings.w);
                // Work in linear light. Roll off the brightest cores before adding the highlight to the sky.
                half3 calibrated = max(photo - _PlateBlack.rgb, 0.0);
                half luma = dot(calibrated, half3(0.2126, 0.7152, 0.0722));
                half faint = smoothstep(_PlateBlack.w * 0.55, _PlateBlack.w * 3.1, luma);
                half exposed = luma * _PlateTone.x;
                half tone = exposed / (1.0 + exposed / 0.69);
                half chroma = _PlateTone.y * lerp(0.74, 1.0, smoothstep(0.025, 0.24, tone));
                chroma *= lerp(0.83, 1.0, _PlateSettings.z);
                half3 hue = lerp(half3(1.0, 1.0, 1.0), calibrated / max(luma, 0.0005), chroma);
                half3 graded = tone * hue;
                half peak = max(graded.r, max(graded.g, graded.b));
                half3 signal = (graded / max(1.0, peak / 0.78)) *
                    (faint * weight * SkyEnvironmentVisibility(input.positionWS));
                signal *= input.transmission * (1.0 - 0.68 * _PlanetariumAir.y);
                return half4(signal, saturate(max(signal.r, max(signal.g, signal.b))));
            }
            ENDHLSL
        }
    }
}
