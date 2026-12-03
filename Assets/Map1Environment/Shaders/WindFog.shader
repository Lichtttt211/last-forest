Shader "Map1/Wind Fog"
{
    Properties
    {
        _FogColor("Fog Color", Color) = (0.67, 0.65, 0.61, 1)
        _Density("Fog Density", Range(0, 0.5)) = 0.10
        [HideInInspector] _GroundHeight("Map Ground Height", 2D) = "black" {}
        [HideInInspector] _GroundBounds("Map XZ Origin and Size", Vector) = (-80, -20, 160, 68)
        [HideInInspector] _GroundHeightDecode("Height Offset and Range", Vector) = (-14.5, 29, 0, 0)
        _WindSpeed("Wind Speed (m/s)", Range(0, 3)) = 0.85
        _WindDirection("Wind Direction (world XZ)", Vector) = (0.91, 0, 0.42, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }

        Pass
        {
            Name "WindFog"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Front
            ZTest Always
            ZWrite Off
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_GroundHeight);
            SAMPLER(sampler_GroundHeight);

            CBUFFER_START(UnityPerMaterial)
                half4 _FogColor;
                float4 _WindDirection;
                float4 _GroundBounds;
                float4 _GroundHeightDecode;
                float _Density;
                float _WindSpeed;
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
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            float4 HashFog(float4 seed)
            {
                float4 value = frac(seed * 0.1031 + 0.173);
                value *= value + 33.33;
                return frac(value * (value + value));
            }

            float FogNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 t = frac(p);
                t = t * t * (3 - 2 * t);
                float seed = dot(cell, float2(1, 57));
                float4 values = HashFog(seed + float4(0, 1, 57, 58));
                float2 rows = lerp(values.xz, values.yw, t.x);
                return lerp(rows.x, rows.y, t.y);
            }

            float3 SampleFogGround(float2 positionXZ)
            {
                float2 uv = (positionXZ - _GroundBounds.xy) / _GroundBounds.zw;
                return SAMPLE_TEXTURE2D_LOD(_GroundHeight, sampler_GroundHeight, uv, 0).rgb;
            }

            float DecodeFogHeight(float3 ground)
            {
                return _GroundHeightDecode.x + _GroundHeightDecode.y * (ground.r / max(ground.g, 1e-4));
            }

            float UpwindHeight(float2 positionXZ, float fallback)
            {
                float3 ground = SampleFogGround(positionXZ);
                return lerp(fallback, DecodeFogHeight(ground), smoothstep(0.30, 0.90, ground.g));
            }

            float FogAt(float3 positionWS, float2 wind, float2 crosswind)
            {
                float3 ground = SampleFogGround(positionWS.xz);
                float footprint = smoothstep(0.30, 0.90, ground.g);
                float terrainHeight = DecodeFogHeight(ground);
                float height = positionWS.y - terrainHeight;
                float slopeFade = smoothstep(0.48, 0.90, ground.b / max(ground.g, 1e-4));
                if (height <= 0.02 || height >= 1.25 || footprint * slopeFade < 0.001)
                    return 0;

                float2 drifting = positionWS.xz - wind * (_Time.y * _WindSpeed);
                float2 pattern = float2(dot(drifting, wind) * 0.43, dot(drifting, crosswind) * 0.98);
                pattern += positionWS.y * float2(0.21, 0.34);
                float large = FogNoise(pattern);
                float detail = FogNoise(pattern * 2.1 + float2(4.7, 3.2));
                float wisp = smoothstep(0.45, 0.80, large * 0.76 + detail * 0.24);
                if (wisp < 0.001)
                    return 0;

                float nearGround = UpwindHeight(positionWS.xz - wind * 1.25, terrainHeight);
                float middleGround = UpwindHeight(positionWS.xz - wind * 3.10, terrainHeight);
                float farGround = UpwindHeight(positionWS.xz - wind * 5.70, terrainHeight);

                // The low fog keeps its upstream altitude as terrain rises into it.
                float upstreamFloor = min(nearGround + 0.10, min(middleGround + 0.28, farGround + 0.58));
                float airBase = min(terrainHeight, upstreamFloor);
                float uphill = 1 - smoothstep(0.13, 0.74, terrainHeight - airBase);
                float vertical = smoothstep(0.02, 0.24, height)
                    * (1 - smoothstep(0.39, 1.16, positionWS.y - airBase));

                // Suppress reappearance immediately in the lee of an obstacle.
                float obstruction = max(nearGround - 0.10, max(middleGround - 0.31, farGround - 0.66));
                float wake = smoothstep(-0.12, 0.39, positionWS.y - obstruction);
                return wisp * footprint * slopeFade * vertical * uphill * wake;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 rayDirection = -GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 rayOrigin = GetCameraPositionWS();
                if (!IsPerspectiveProjection())
                    rayOrigin = input.positionWS + rayDirection * TransformWorldToView(input.positionWS).z;

                float3 originOS = TransformWorldToObject(rayOrigin);
                float3 directionOS = TransformWorldToObjectDir(rayDirection, false);
                // Adjacent, non-overlapping tiles integrate a continuous world-space field.
                float3 inverseDirection = (2 * step(0, directionOS) - 1) / max(abs(directionOS), 1e-6);
                float3 first = (-0.5 - originOS) * inverseDirection;
                float3 second = (0.5 - originOS) * inverseDirection;
                float3 lower = min(first, second);
                float3 upper = max(first, second);
                float entry = max(0, max(lower.x, max(lower.y, lower.z)));
                float exit = min(upper.x, min(upper.y, upper.z));

                float2 uv = input.positionCS.xy / GetScaledScreenParams().xy;
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    float depthFromNear = 1 - depth;
                #else
                    float depthFromNear = depth;
                #endif
                if (depthFromNear < 0.99999)
                {
                    // Depth texture stores view-axis depth, while the integration uses ray distance.
                    float viewDepth = IsPerspectiveProjection()
                        ? LinearEyeDepth(depth, _ZBufferParams)
                        : lerp(_ProjectionParams.y, _ProjectionParams.z, depthFromNear);
                    float viewRayZ = max(1e-4, -TransformWorldToViewDir(rayDirection, false).z);
                    exit = min(exit, viewDepth / viewRayZ);
                }
                exit = min(exit, 52.0);
                clip(exit - entry - 1e-4);

                float2 wind = _WindDirection.xz;
                wind *= rsqrt(max(dot(wind, wind), 1e-6));
                float2 crosswind = float2(-wind.y, wind.x);
                const int maxSamples = 18;
                int samples = clamp((int)ceil((exit - entry) / 0.55), 2, maxSamples);
                float stepLength = (exit - entry) / samples;
                float distanceAlongRay = entry + stepLength * 0.5;
                float3 positionWS = rayOrigin + rayDirection * distanceAlongRay;
                float3 stepWS = rayDirection * stepLength;
                float opticalDepth = 0;
                [loop]
                for (int i = 0; i < samples; i++)
                {
                    float weight = 1 - smoothstep(13.0, 52.0, distanceAlongRay);
                    opticalDepth += FogAt(positionWS, wind, crosswind) * weight;
                    positionWS += stepWS;
                    distanceAlongRay += stepLength;
                }

                half opacity = 1 - exp(-opticalDepth * stepLength * _Density);
                return half4(_FogColor.rgb * opacity, opacity);
            }
            ENDHLSL
        }
    }
}