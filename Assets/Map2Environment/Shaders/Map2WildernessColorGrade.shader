Shader "Hidden/Map2/Wilderness Color Grade"
{
    Properties
    {
        [Header(Wilderness Color Grade)]
        _Strength("Grade Strength", Range(0, 1)) = 0.93
        _ColdShadows("Cold Shadows", Range(0, 1)) = 0.93
        _DistanceTint("Cool Distance Tint", Range(0, 1)) = 0.88
        _Vignette("Vignette", Range(0, 0.5)) = 0.19
        _EnvironmentExposure("Environment Exposure (EV)", Range(-2, 1)) = -1.25

        [Header(Silky Moving Background Mist)]
        _BackgroundFogColor("Background Mist Color", Color) = (0.23, 0.52, 0.69, 1)
        _BackgroundFogDensity("Background Mist Density", Range(0, 0.6)) = 0.34
        _BackgroundFogSpeed("Background Mist Speed (m/s)", Range(0, 6)) = 2.8
        _BackgroundMistScale("Mist Plume Softness Scale", Range(0.005, 0.05)) = 0.015
        _WindDirection("Wind Direction (world XZ)", Vector) = (1.0, 0, 0.0, 0)
        [NoScaleOffset] _BackgroundFogNoise("Background Fog Noise", 3D) = "white" {}

        [Header(Depth Fog and Map Edge Hide)]
        _DepthFogColor("Depth Fog Color", Color) = (0.025, 0.155, 0.255, 1)
        _DepthFogHorizonColor("Depth Fog Horizon Color", Color) = (0.038, 0.37, 0.53, 1)
        _DepthFogDensity("Depth Fog Density", Range(0, 0.42)) = 0.215
        _DepthFogDistantStrength("Distant Fog Strength", Range(0, 0.80)) = 0.50
        _DepthFogStart("Depth Fog Start (m)", Range(0, 30)) = 6.0
        _BackEdgeFadeStartZ("Back Edge Smooth Hide Start Z", Float) = 42.0
        _BackEdgeFadeFullZ("Back Edge Smooth Hide Full Z", Float) = 68.0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Map2WildernessColorGrade"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE3D(_BackgroundFogNoise);
            SAMPLER(sampler_BackgroundFogNoise);

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
                float _ColdShadows;
                float _DistanceTint;
                float _Vignette;
                float _EnvironmentExposure;
                float4 _BackgroundFogColor;
                float _BackgroundFogDensity;
                float _BackgroundFogSpeed;
                float _BackgroundMistScale;
                float4 _WindDirection;
                float4 _DepthFogColor;
                float4 _DepthFogHorizonColor;
                float _DepthFogDensity;
                float _DepthFogDistantStrength;
                float _DepthFogStart;
                float _BackEdgeFadeStartZ;
                float _BackEdgeFadeFullZ;
            CBUFFER_END

            float2 FogRayInterval(float3 origin, float3 direction, float3 boundsMin, float3 boundsMax, float rayLength)
            {
                float3 reciprocal = (2.0 * step(0.0, direction) - 1.0) / max(abs(direction), 1e-6);
                float3 a = (boundsMin - origin) * reciprocal;
                float3 b = (boundsMax - origin) * reciprocal;
                float3 entry = min(a, b);
                float3 exit = max(a, b);
                return float2(max(0.0, max(entry.x, max(entry.y, entry.z))),
                    min(rayLength, min(exit.x, min(exit.y, exit.z))));
            }

            // Unified, thick, silky cloud-like mist bank rolling continuously forward (-Z toward ridge/viewer)
            float4 IntegrateBackgroundFog(float3 origin, float3 direction, float rayLength, float2 pixel)
            {
                if (_BackgroundFogDensity <= 0.0)
                    return 0.0;

                const float bankStart = 28.0;
                const float bankEnd = 96.0;
                float3 boundsMin = float3(-260.0, -2.0, bankStart);
                float3 boundsMax = float3(420.0, 34.0, bankEnd);
                float2 interval = FogRayInterval(origin, direction, boundsMin, boundsMax, min(rayLength, 280.0));
                float lengthInBank = interval.y - interval.x;
                if (lengthInBank <= 0.0)
                    return 0.0;

                // Continuous wind drift along _WindDirection.xz (default +X = continuously moving right)
                float2 travelDir = normalize(_WindDirection.xz + float2(1e-5, 0.0));
                float time = _Time.y * _BackgroundFogSpeed;
                // Subtracting travelDir * time moves world cloud features in +travelDir (+X = right)
                float3 flowOffset = float3(travelDir.x * 1.35, 0.06, travelDir.y * 1.35) * time;
                float3 eddyOffset = float3(travelDir.x * 0.72, 0.04, travelDir.y * 0.72) * time;

                int count = clamp((int)ceil(lengthInBank / 3.4), 1, 18);
                float stepLength = lengthInBank / count;
                float jitter = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
                float3 p = origin + direction * (interval.x + stepLength * lerp(0.22, 0.78, jitter));
                float3 stride = direction * stepLength;
                float transmittance = 1.0;
                float3 accumColor = 0.0;

                float s = _BackgroundMistScale;
                // Pure Map 1 blue two-tone cloud palette (zero gray/muddy dark spots!)
                float3 bellyColor = lerp(_DepthFogHorizonColor.rgb * 1.06, _BackgroundFogColor.rgb * 0.88, 0.35);
                float3 crownColor = _BackgroundFogColor.rgb * 1.32;

                [loop]
                for (int i = 0; i < count; i++)
                {
                    // Gentle low-frequency eddy so clouds roll and swell smoothly while drifting right
                    float3 flowUV = (p - eddyOffset) * float3(s * 0.46, s * 0.72, s * 0.50) + float3(0.31, 0.18, 0.79);
                    float3 eddy = SAMPLE_TEXTURE3D_LOD(_BackgroundFogNoise, sampler_BackgroundFogNoise, flowUV, 0).rgb * 2.0 - 1.0;

                    // Two smooth broad cloud octaves: connected cumulus bank + puffy rolling cloud crowns (zero wormy noise)
                    float3 uvMain = (p - flowOffset + eddy.yzx * float3(4.5, 2.8, 4.5)) * float3(s * 0.82, s * 1.12, s * 0.82);
                    float3 uvPuff = (p - flowOffset * 1.38 + eddy.zxy * float3(3.0, 2.2, 3.0)) * float3(s * 1.48, s * 1.85, s * 1.48) + float3(0.47, 0.23, 0.61);

                    float3 smokeMain = SAMPLE_TEXTURE3D_LOD(_BackgroundFogNoise, sampler_BackgroundFogNoise, uvMain, 0).rgb;
                    float3 smokePuff = SAMPLE_TEXTURE3D_LOD(_BackgroundFogNoise, sampler_BackgroundFogNoise, uvPuff, 0).rgb;

                    // Connected continuous cloud body (0.36 base floor -> never disconnected!) + lush billowing domes
                    float mainBillow = smoothstep(0.20, 0.68, smokeMain.r);
                    float puffCrown  = smoothstep(0.28, 0.74, smokePuff.r * 0.65 + smokeMain.g * 0.35);
                    float density = lerp(0.36, 1.0, mainBillow) * (0.70 + 0.45 * puffCrown);

                    // Rolling cloud-bank silhouette: full connected mass behind ridge, fluffy billowing cumulus domes on top
                    float baseHeight = 10.2 + 3.8 * eddy.y + 3.0 * (smokeMain.r - 0.5) + 2.2 * puffCrown;
                    float topThickness = lerp(4.2, 10.8, mainBillow);
                    float bottomFade = smoothstep(-1.0, 4.2, p.y);
                    float topFade = 1.0 - smoothstep(baseHeight - 1.2, baseHeight + topThickness, p.y);
                    float vertical = bottomFade * topFade;

                    // Broad continuous depth envelope behind the ridge (Z=28..96) so clouds merge seamlessly
                    float depthBand = smoothstep(bankStart, bankStart + 14.0, p.z)
                        * (1.0 - smoothstep(bankEnd - 18.0, bankEnd, p.z));

                    float opacity = 1.0 - exp(-density * vertical * depthBand * stepLength * _BackgroundFogDensity);

                    // Pure Map 1 blue volumetric cloud shading: luminous moonlit upper puffs, rich cyan-blue lower belly
                    float domeShade = smoothstep(0.18, 0.82, smokeMain.b * 0.52 + smokePuff.b * 0.48);
                    float heightLit = smoothstep(1.5, baseHeight + topThickness * 0.55, p.y);
                    float cloudLight = saturate(domeShade * 0.68 + heightLit * 0.42 + puffCrown * 0.18 - 0.12);
                    float3 sampleColor = lerp(bellyColor, crownColor, cloudLight);

                    accumColor += transmittance * opacity * sampleColor;
                    transmittance *= 1.0 - opacity;
                    if (transmittance < 0.03)
                        break;
                    p += stride;
                }

                return float4(accumColor, 1.0 - transmittance);
            }

            // Exact Map1 ApplyWildernessGrade
            float3 ApplyWildernessGrade(float3 scene, float distant)
            {
                float3 perceptual = LinearToSRGB(max(scene, 0.0));
                float luma = Luminance(perceptual);
                float3 chroma = perceptual - luma;
                float shadow = 1.0 - smoothstep(0.11, 0.43, luma);
                float midtone = smoothstep(0.10, 0.32, luma) * (1.0 - smoothstep(0.52, 0.81, luma));
                float lit = smoothstep(0.32, 0.72, luma);
                float gradedLuma = luma * lerp(0.53, 0.89, smoothstep(0.13, 0.77, luma));

                float3 shadowBlue = float3(-0.031, 0.005, 0.048) * shadow * smoothstep(0.0, 0.10, luma);
                float3 coolMidtones = float3(-0.038, 0.009, 0.026) * midtone;
                float3 warmHighlights = float3(0.024, 0.016, -0.012) * lit;
                float3 foreground = gradedLuma + chroma * lerp(0.39, 0.76, lit)
                    + (shadowBlue + coolMidtones) * _ColdShadows + warmHighlights;

                float3 distanceColor = gradedLuma * float3(0.54, 1.00, 1.10)
                    + chroma * 0.17 + float3(0.0, 0.004, 0.012) * smoothstep(0.0, 0.16, luma);
                return lerp(foreground, distanceColor, distant);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);
                float2 screenUV = input.positionCS.xy / GetScaledScreenParams().xy;
                float depth = SampleSceneDepth(screenUV);

                #if UNITY_REVERSED_Z
                    float depthFromNear = 1.0 - depth;
                    float clipDepth = depth;
                #else
                    float depthFromNear = depth;
                    float clipDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif

                bool hasSurface = depthFromNear < 0.99999;
                float eyeDepth = IsPerspectiveProjection()
                    ? LinearEyeDepth(depth, _ZBufferParams)
                    : lerp(_ProjectionParams.y, _ProjectionParams.z, depthFromNear);

                float3 origin = GetCameraPositionWS();
                if (!IsPerspectiveProjection())
                {
                    #if UNITY_REVERSED_Z
                        const float nearClip = 1.0;
                    #else
                        const float nearClip = UNITY_NEAR_CLIP_VALUE;
                    #endif
                    origin = ComputeWorldSpacePosition(screenUV, nearClip, UNITY_MATRIX_I_VP);
                }

                float3 worldPosition = ComputeWorldSpacePosition(screenUV, clipDepth, UNITY_MATRIX_I_VP);
                float3 ray = worldPosition - origin;
                float3 direction = ray / max(length(ray), 1e-4);

                // Clamp submerged pixels (riverbed & submerged character under Y=0.04) to the actual River_Surface plane!
                // Prevents Depth Fog from stamping submerged character silhouettes through opaque murky water.
                if ((!hasSurface || worldPosition.y < 0.04) && direction.y < -0.001 && origin.y > 0.04)
                {
                    float tWater = (0.04 - origin.y) / direction.y;
                    if (tWater > 0.0 && tWater < 240.0 && (!hasSurface || tWater < length(ray)))
                    {
                        float3 waterPos = origin + direction * tWater;
                        bool inRiverBasin = (waterPos.x >= -15.0 && waterPos.x <= 52.0 && waterPos.z >= -11.0 && waterPos.z <= 186.0);
                        bool inFarHorizonLake = (waterPos.z >= 45.0 && waterPos.x >= -104.0 && waterPos.x <= 156.0 && waterPos.z <= 186.0);
                        if (inRiverBasin || inFarHorizonLake)
                        {
                            hasSurface = true;
                            worldPosition = waterPos;
                            ray = worldPosition - origin;
                            eyeDepth = -TransformWorldToView(waterPos).z;
                        }
                    }
                }

                float distant = _DistanceTint * (hasSurface ? smoothstep(8.0, 58.0, eyeDepth) : 1.0);

                // 1. Exact Map1 Wilderness Blue Color Grade + Vignette + Uniform Exposure (lighting handles trail brightness)
                float exposure = hasSurface ? _EnvironmentExposure : 0.0;
                float3 graded = ApplyWildernessGrade(source.rgb, distant);

                float2 fromCenter = screenUV * 2.0 - 1.0;
                float corners = smoothstep(0.40, 1.18, length(fromCenter * float2(0.86, 1.0)));
                graded *= 1.0 - _Vignette * corners;

                float3 color = lerp(source.rgb, SRGBToLinear(max(graded, 0.0)) * exp2(exposure), saturate(_Strength));

                // 2. Pure Map1 Distance Depth Fog + Horizon Air (zero trail mask / zero fake brush cutout)
                float rayLength = hasSurface ? length(ray) : 280.0;
                float upperSky = smoothstep(-0.035, 0.52, direction.y);
                float3 airColor = _DepthFogHorizonColor.rgb * lerp(1.12, 0.43, upperSky);

                if (!hasSurface)
                {
                    float skyFog = 1.0 - exp(-_DepthFogDensity * 19.0);
                    color = lerp(color, airColor, skyFog);
                }
                else
                {
                    float fogDistance = max(eyeDepth - _DepthFogStart, 0.0);
                    float depthOpacity = 0.988 * (1.0 - exp(-fogDistance * _DepthFogDensity));
                    color = lerp(color, _DepthFogColor.rgb, depthOpacity);

                    float airDistance = max(rayLength - 8.0, 0.0);
                    float opticalDepth = airDistance * _DepthFogDensity * _DepthFogDistantStrength;
                    float aerialOpacity = 1.0 - exp(-pow(max(opticalDepth, 0.0), 1.22));

                    // Smoothly veil the far river/back drop-off into pure blue air
                    float backEdgeVeil = smoothstep(_BackEdgeFadeStartZ, _BackEdgeFadeFullZ, worldPosition.z);
                    color = lerp(color, airColor, max(aerialOpacity, backEdgeVeil));
                }

                // 3. Unified, thick, silky Map1 blue cloud bank rolling continuously forward
                if (!hasSurface || worldPosition.z > 24.0)
                {
                    float4 bank = IntegrateBackgroundFog(origin, direction, rayLength, input.positionCS.xy);
                    color = color * (1.0 - bank.a) + bank.rgb;
                }

                return float4(color, source.a);
            }
            ENDHLSL
        }
    }
}
