Shader "Map2/Canopy Misty Crown"
{
    Properties
    {
        [MainTexture] _BaseMap("Canopy Foliage (RGB) Soft Alpha (A)", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (0.72, 0.78, 0.76, 1)
        _CanopyOpacity("Max Opacity", Range(0.1, 1.0)) = 0.96
        _AlphaBoost("Alpha Feather Curve", Range(0.4, 2.0)) = 0.78
        _SoftBlurMin("Near Softness (UV)", Range(0.0, 0.015)) = 0.0005
        _SoftBlurDepthScale("Far Softness (UV)", Range(0.0, 0.03)) = 0.0022
        _BlurStartDist("Bokeh Start Distance (m)", Float) = 15.0
        _BlurEndDist("Bokeh Full Distance (m)", Float) = 42.0
        _WindSpeed("Wind Sway Speed", Range(0, 4)) = 0.85
        _WindStrength("Wind Sway Strength (m)", Range(0, 0.6)) = 0.14

        [Header(Map2 Fog Sync)]
        _DepthFogColor("Depth Fog Color", Color) = (0.014, 0.105, 0.185, 1)
        _DepthFogHorizonColor("Depth Fog Horizon Color", Color) = (0.038, 0.37, 0.53, 1)
        _DepthFogDensity("Depth Fog Density", Range(0, 0.42)) = 0.215
        _DepthFogDistantStrength("Distant Fog Strength", Range(0, 0.80)) = 0.34
        _DepthFogStart("Depth Fog Start (m)", Range(0, 30)) = 6.0
        _BackEdgeFadeStartZ("Back Edge Fade Start Z", Float) = 42.0
        _BackEdgeFadeFullZ("Back Edge Fade Full Z", Float) = 68.0
        _AtmosphereBlend("Misty Atmosphere Softness", Range(0.0, 0.65)) = 0.06
        _FarAlphaFadeStart("Far Alpha Fade Start (m)", Float) = 36.0
        _FarAlphaFadeEnd("Far Alpha Fade End (m)", Float) = 68.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Map2MistyCanopy"
            Tags { "LightMode" = "Map2MistyCanopy" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            float _Map2MistyFogActive;

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _CanopyOpacity;
                float _AlphaBoost;
                float _SoftBlurMin;
                float _SoftBlurDepthScale;
                float _BlurStartDist;
                float _BlurEndDist;
                float _WindSpeed;
                float _WindStrength;
                float4 _DepthFogColor;
                float4 _DepthFogHorizonColor;
                float _DepthFogDensity;
                float _DepthFogDistantStrength;
                float _DepthFogStart;
                float _BackEdgeFadeStartZ;
                float _BackEdgeFadeFullZ;
                float _AtmosphereBlend;
                float _FarAlphaFadeStart;
                float _FarAlphaFadeEnd;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3  normalWS   : TEXCOORD2;
                float  eyeDepth   : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output = (Varyings)0;
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posWS = TransformObjectToWorld(input.positionOS);
                float3 rootWS = TransformObjectToWorld(float3(0, 0, 0));

                // Gentle organic breeze along outer/lower fringe of canopy
                float tipWeight = saturate(1.0 - input.uv.y * 0.85);
                tipWeight = tipWeight * tipWeight;
                float phase = rootWS.x * 0.29 + rootWS.z * 0.43 + posWS.x * 0.18;
                float t = _Time.y * _WindSpeed;
                float swayX = sin(t + phase) * _WindStrength * tipWeight;
                float swayY = sin(t * 1.27 + phase * 1.3) * _WindStrength * 0.25 * tipWeight;
                posWS += float3(swayX, swayY, 0.0);

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = input.uv;
                output.normalWS = (half3)TransformObjectToWorldNormal(input.normalOS);
                output.eyeDepth = -TransformWorldToView(posWS).z;
                return output;
            }

            // 9-tap soft bokeh blur with premultiplied RGB weighting (zero white fringe!)
            float4 SampleSoftCanopy(float2 uv, float radius)
            {
                if (radius <= 0.0002)
                {
                    return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                }

                // Aspect compensation (16:9 texture)
                float2 r = float2(radius * 0.5625, radius);

                static const float2 offsets[8] = {
                    float2( 1.000,  0.000),
                    float2(-1.000,  0.000),
                    float2( 0.000,  1.000),
                    float2( 0.000, -1.000),
                    float2( 0.707,  0.707),
                    float2(-0.707,  0.707),
                    float2( 0.707, -0.707),
                    float2(-0.707, -0.707)
                };

                float4 c0 = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                float3 rgbSum = c0.rgb * c0.a * 0.48;
                float aSum = c0.a * 0.48;
                float wSum = 0.48;

                [unroll]
                for (int i = 0; i < 8; i++)
                {
                    float w = (i < 4) ? 0.08 : 0.05;
                    float2 suv = saturate(uv + offsets[i] * r);
                    float4 s = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, suv);
                    rgbSum += s.rgb * s.a * w;
                    aSum += s.a * w;
                    wSum += w;
                }

                float finalA = aSum / wSum;
                float3 finalRgb = (aSum > 1e-4) ? (rgbSum / aSum) : c0.rgb;
                return float4(finalRgb, finalA);
            }

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float eyeDepth = max(input.eyeDepth, 0.1);
                float fogActive = saturate(_Map2MistyFogActive);

                float depthBlurT = smoothstep(_BlurStartDist, _BlurEndDist, eyeDepth);
                float blurRadius = lerp(0.0, _SoftBlurMin + _SoftBlurDepthScale * depthBlurT, fogActive);

                float4 tex = SampleSoftCanopy(input.uv, blurRadius);

                // Smooth oval safety fade at extreme UV edges so no quad edge can ever show
                float2 edgeD = min(input.uv, 1.0 - input.uv);
                float borderFade = smoothstep(0.0, 0.045, min(edgeD.x, edgeD.y));
                float alpha = pow(saturate(tex.a), _AlphaBoost) * borderFade;

                if (alpha < 0.004)
                    discard;

                // Soft woodland foliage lighting (no harsh spotlight glare)
                half3 normalWS = normalize(isFrontFace ? input.normalWS : -input.normalWS);
                normalWS = normalize(lerp(normalWS, half3(0.0h, 0.85h, -0.52h), 0.45h));
                Light mainLight = GetMainLight();
                half ndotl = saturate(dot(normalWS, mainLight.direction) * 0.5h + 0.5h);
                half3 ambient = SampleSH(normalWS) * 0.65h;
                half3 direct = mainLight.color * (ndotl * 0.50h);

                float3 baseCol = tex.rgb * _BaseColor.rgb;
                float occ = lerp(0.62, 1.0, saturate(1.0 - input.uv.y * 0.7));
                float3 litRgb = baseCol * (ambient + direct) * occ;

                if (fogActive < 0.5)
                {
                    // Clean natural Scene View rendering for easy level editing
                    return half4(litRgb, alpha * 0.94);
                }

                // Exact Map 2 Wilderness Blue Depth Fog + Aerial Perspective integration
                float3 camPos = GetCameraPositionWS();
                float3 ray = input.positionWS - camPos;
                float rayLength = max(length(ray), 0.1);
                float3 direction = ray / rayLength;

                // Darken base foliage to match Map 2's -1.25 EV wilderness exposure
                float3 color = litRgb * 0.34;

                float fogDistance = max(eyeDepth - _DepthFogStart, 0.0);
                float depthOpacity = 0.988 * (1.0 - exp(-fogDistance * _DepthFogDensity));
                color = lerp(color, _DepthFogColor.rgb, depthOpacity);

                float upperSky = smoothstep(-0.035, 0.52, direction.y);
                float3 airColor = _DepthFogHorizonColor.rgb * lerp(1.12, 0.43, upperSky);

                float airDistance = max(rayLength - 10.0, 0.0);
                float opticalDepth = airDistance * _DepthFogDensity * _DepthFogDistantStrength;
                float aerialOpacity = min(0.76, 1.0 - exp(-pow(max(opticalDepth, 0.0), 1.18)));
                float backEdgeVeil = smoothstep(_BackEdgeFadeStartZ, _BackEdgeFadeFullZ, input.positionWS.z) * 0.72;

                // Subtle edge mist dissolve without erasing leaf silhouettes
                float edgeSoftMist = (1.0 - saturate(alpha * 1.8)) * _AtmosphereBlend;
                float finalAir = saturate(max(max(aerialOpacity, backEdgeVeil), edgeSoftMist));
                color = lerp(color, airColor, finalAir);

                // Gently fade opacity on very distant crowns so they melt into the rolling blue clouds
                float farAlphaFade = 1.0 - 0.28 * smoothstep(_FarAlphaFadeStart, _FarAlphaFadeEnd, eyeDepth);
                float finalAlpha = saturate(alpha * _CanopyOpacity * farAlphaFade);

                return half4(color, finalAlpha);
            }
            ENDHLSL
        }
    }
}
