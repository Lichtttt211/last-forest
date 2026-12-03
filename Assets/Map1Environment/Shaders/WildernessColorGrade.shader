Shader "Hidden/Map1/Wilderness Color Grade"
{
    Properties
    {
        _Strength("Grade Strength", Range(0, 1)) = 0.93
        _ColdShadows("Cold Shadows", Range(0, 1)) = 0.93
        _DistanceTint("Cool Distance Tint", Range(0, 1)) = 0.88
        _Vignette("Vignette", Range(0, 0.5)) = 0.19
        _EnvironmentExposure("Environment Exposure (EV)", Range(-2, 1)) = -0.90
        [Header(Volumetric Fog)]
        _VolumetricFogColor("Volumetric Fog Color", Color) = (0.38, 0.50, 0.56, 1)
        _VolumetricFogDensity("Volumetric Fog Density", Range(0, 0.6)) = 0.23
        _VolumetricFogHeight("Fog Height (m)", Range(0.7, 3)) = 1.85
        _TrailFogReduction("Trail Fog Reduction", Range(0, 1)) = 0.89
        _WindSpeed("Wind Speed (m/s)", Range(0, 3)) = 0.85
        _WindDirection("Wind Direction (world XZ)", Vector) = (0.91, 0, 0.42, 0)
        [Header(Background Fog)]
        _BackgroundFogColor("Background Fog Color", Color) = (0.23, 0.52, 0.69, 1)
        _BackgroundFogDensity("Background Fog Density", Range(0, 0.6)) = 0.32
        _BackgroundFogSpeed("Background Fog Speed (m/s)", Range(0, 4)) = 2.12
        [NoScaleOffset] _BackgroundFogNoise("Background Fog Noise", 3D) = "white" {}
        [Header(Ravine Atmosphere)]
        _RavineFogDensity("Ravine Fog Density", Range(0, 0.2)) = 0.078
        _RavineFogColor("Ravine Fog Color", Color) = (0.10, 0.38, 0.53, 1)
        [Header(Depth Fog)]
        _DepthFogColor("Depth Fog Color", Color) = (0.025, 0.155, 0.255, 1)
        _DepthFogHorizonColor("Depth Fog Horizon Color", Color) = (0.038, 0.37, 0.53, 1)
        _DepthFogDensity("Depth Fog Density", Range(0, 0.42)) = 0.205
        _DepthFogDistantStrength("Distant Fog Strength", Range(0, 0.80)) = 0.50
        _DepthFogStart("Depth Fog Start (m)", Range(0, 30)) = 8.0
        [Header(Camera Depth of Field)]
        _CameraDofStart("Start (m)", Range(0, 30)) = 13.4
        _CameraDofEnd("End (m)", Range(1, 60)) = 30.0
        _CameraDofRadius("Max Blur Radius at 1080p (px)", Range(0, 12)) = 6.5
        [HideInInspector] _GroundHeight("Map Ground Height", 2D) = "black" {}
        [HideInInspector] _GroundBounds("Map XZ Origin and Size", Vector) = (-80, -20, 160, 68)
        [HideInInspector] _GroundHeightDecode("Ground Height Offset and Range", Vector) = (-14.5, 29, 0, 0)
        [HideInInspector] _TrailMask("Trail Mask", 2D) = "black" {}
        [HideInInspector] _TrailMapBounds("Trail world origin and size", Vector) = (-80, -20, 160, 68)
        [HideInInspector] _TrailHeightDecode("Trail height offset and range", Vector) = (-14.5, 29, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        TEXTURE2D(_TrailMask);
        SAMPLER(sampler_TrailMask);
        TEXTURE2D(_GroundHeight);
        SAMPLER(sampler_GroundHeight);
        TEXTURE3D(_BackgroundFogNoise);
        SAMPLER(sampler_BackgroundFogNoise);

        CBUFFER_START(UnityPerMaterial)
            float4 _TrailMapBounds;
            float4 _TrailHeightDecode;
            float _EnvironmentExposure;
            float _Strength;
            float _ColdShadows;
            float _DistanceTint;
            float _Vignette;
            float4 _VolumetricFogColor;
            float4 _BackgroundFogColor;
            float _BackgroundFogDensity;
            float _BackgroundFogSpeed;
            float _RavineFogDensity;
            float4 _RavineFogColor;
            float _TrailFogReduction;
            float4 _DepthFogColor;
            float4 _DepthFogHorizonColor;
            float4 _GroundBounds;
            float4 _GroundHeightDecode;
            float4 _WindDirection;
            float _VolumetricFogDensity;
            float _VolumetricFogHeight;
            float _WindSpeed;
            float _DepthFogDensity;
            float _DepthFogStart;
            float _DepthFogDistantStrength;
            float _CameraDofStart;
            float _CameraDofEnd;
            float _CameraDofRadius;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "WildernessColorGrade"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            float TrailWeight(float3 worldPosition)
            {
                float2 uv = (worldPosition.xz - _TrailMapBounds.xy) / _TrailMapBounds.zw;
                if (any(uv < 0) || any(uv > 1))
                    return 0;

                float2 route = SAMPLE_TEXTURE2D_LOD(_TrailMask, sampler_TrailMask, uv, 0).rg;
                float height = _TrailHeightDecode.x + _TrailHeightDecode.y * route.g / max(route.r, 1e-4);
                // Match the low mist to the height of the walking surface.
                float heightWeight = 1 - smoothstep(0.65, 2.10, abs(worldPosition.y - height));
                return route.r * heightWeight;
            }

            #include "WildernessFog.hlsl"

            float3 ApplyWildernessGrade(float3 scene, float distant)
            {
                // Use a perceptual curve for the palette, then return to the linear camera buffer.
                float3 perceptual = LinearToSRGB(max(scene, 0));
                float luma = Luminance(perceptual);
                float3 chroma = perceptual - luma;
                float shadow = 1 - smoothstep(0.11, 0.43, luma);
                float midtone = smoothstep(0.10, 0.32, luma) * (1 - smoothstep(0.52, 0.81, luma));
                float lit = smoothstep(0.32, 0.72, luma);
                float gradedLuma = luma * lerp(0.53, 0.89, smoothstep(0.13, 0.77, luma));

                float3 shadowBlue = float3(-0.031, 0.005, 0.048) * shadow * smoothstep(0, 0.10, luma);
                float3 coolMidtones = float3(-0.038, 0.009, 0.026) * midtone;
                float3 warmHighlights = float3(0.024, 0.016, -0.012) * lit;
                float3 foreground = gradedLuma + chroma * lerp(0.39, 0.76, lit)
                    + (shadowBlue + coolMidtones) * _ColdShadows + warmHighlights;

                float3 distanceColor = gradedLuma * float3(0.54, 1.00, 1.10)
                    + chroma * 0.17 + float3(0, 0.004, 0.012) * smoothstep(0, 0.16, luma);
                return lerp(foreground, distanceColor, distant);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);
                float2 screenUV = input.positionCS.xy / GetScaledScreenParams().xy;
                float depth = SampleSceneDepth(screenUV);
                #if UNITY_REVERSED_Z
                    float depthFromNear = 1 - depth;
                    float clipDepth = depth;
                #else
                    float depthFromNear = depth;
                    float clipDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                bool hasSurface = depthFromNear < 0.99999;
                float eyeDepth = IsPerspectiveProjection()
                    ? LinearEyeDepth(depth, _ZBufferParams)
                    : lerp(_ProjectionParams.y, _ProjectionParams.z, depthFromNear);
                float distant = _DistanceTint * (hasSurface ? smoothstep(8.0, 58.0, eyeDepth) : 1.0);

                float3 worldPosition = ComputeWorldSpacePosition(screenUV, clipDepth, UNITY_MATRIX_I_VP);
                float exposure = hasSurface ? _EnvironmentExposure : 0.0;
                float3 graded = ApplyWildernessGrade(source.rgb, distant);

                float2 fromCenter = screenUV * 2 - 1;
                float corners = smoothstep(0.40, 1.18, length(fromCenter * float2(0.86, 1.0)));
                graded *= 1 - _Vignette * corners;

                float3 color = lerp(source.rgb, SRGBToLinear(max(graded, 0)) * exp2(exposure), saturate(_Strength));
                // The terrain ends before Z=46; the authored backdrop starts beyond it.
                float backgroundScenery = hasSurface ? smoothstep(47.5, 50.5, worldPosition.z) : 0.0;
                color = lerp(color, source.rgb, backgroundScenery);
                color = ApplyWildernessFog(color, screenUV, input.positionCS.xy, worldPosition,
                    eyeDepth, hasSurface, backgroundScenery);
                return float4(color, source.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "CameraDepthOfField"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment CameraDepthOfFieldFrag

            float CameraFocusDepth(float2 uv)
            {
                float raw = SampleSceneDepth(saturate(uv));
                if (IsPerspectiveProjection())
                    return LinearEyeDepth(raw, _ZBufferParams);

                #if UNITY_REVERSED_Z
                    raw = 1.0 - raw;
                #endif
                return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
            }

            float4 CameraDepthOfFieldFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);
                float2 screenSize = GetScaledScreenParams().xy;
                float2 screenUV = input.positionCS.xy / screenSize;
                float centerDepth = CameraFocusDepth(screenUV);
                float blur = smoothstep(_CameraDofStart, max(_CameraDofStart + 0.1, _CameraDofEnd), centerDepth);
                float radius = blur * _CameraDofRadius * screenSize.y / 1080.0;
                if (radius < 0.32)
                    return source;

                const float2 disk[12] = {
                    float2(1, 0), float2(0.7071, 0.7071), float2(0, 1), float2(-0.7071, 0.7071),
                    float2(-1, 0), float2(-0.7071, -0.7071), float2(0, -1), float2(0.7071, -0.7071),
                    float2(0.462, 0.191), float2(-0.191, 0.462),
                    float2(-0.462, -0.191), float2(0.191, -0.462)
                };
                float3 result = source.rgb;
                float totalWeight = 1.0;
                [unroll]
                for (int i = 0; i < 12; i++)
                {
                    float2 offset = disk[i] * radius / screenSize;
                    float sampleDepth = CameraFocusDepth(screenUV + offset);
                    // Reject sharply focused foreground from the background blur.
                    float focusWeight = smoothstep(_CameraDofStart - 0.7, _CameraDofStart + 1.6, sampleDepth);
                    float weight = (i < 8 ? 0.31 : 0.73) * focusWeight;
                    float3 sampleColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp,
                        input.texcoord + offset * _BlitScaleBias.xy).rgb;
                    result += sampleColor * weight;
                    totalWeight += weight;
                }
                return float4(result / totalWeight, source.a);
            }
            ENDHLSL
        }
    }
}