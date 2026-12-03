Shader "Map1/Still Puddle Water"
{
    Properties
    {
        [NoScaleOffset] _WetnessMask("Water footprint", 2D) = "black" {}
        [NoScaleOffset] _EnvironmentReflection("Local environment reflection", Cube) = "" {}
        _WaterTint("Shallow water tint", Color) = (0.24, 0.30, 0.27, 1)
        _Absorption("Water absorption", Range(0, 20)) = 8.0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" }

        Pass
        {
            Name "StillPuddle"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_WetnessMask);
            SAMPLER(sampler_WetnessMask);
            TEXTURECUBE(_EnvironmentReflection);
            SAMPLER(sampler_EnvironmentReflection);

            CBUFFER_START(UnityPerMaterial)
                half4 _WaterTint;
                float _Absorption;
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

            float2 WetnessUV(float2 worldXZ)
            {
                float v = worldXZ.y / 94.02298 + 0.5;
                return float2((worldXZ.x + 80.9228 + 0.0118 * v) / 161.9243, v);
            }

            float EyeDepth(float raw)
            {
                if (IsPerspectiveProjection())
                    return LinearEyeDepth(raw, _ZBufferParams);
                #if UNITY_REVERSED_Z
                    raw = 1 - raw;
                #endif
                return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
            }

            float2 ProjectToScreen(float4 clipPosition)
            {
                float2 p = clipPosition.xy / max(1e-4, clipPosition.w);
                #if UNITY_UV_STARTS_AT_TOP
                    p.y = -p.y;
                #endif
                return p * 0.5 + 0.5;
            }

            float4 TraceReflection(float3 origin, float3 direction)
            {
                float previousGap = -1.0;
                float previousT = 0.10;
                float2 hitUV = 0;
                float confidence = 0;
                [loop]
                for (int i = 0; i < 14; i++)
                {
                    float t = 0.15 + 0.19 * i + 0.039 * i * i;
                    float3 samplePoint = origin + direction * t;
                    float4 clipPosition = TransformWorldToHClip(samplePoint);
                    float2 uv = ProjectToScreen(clipPosition);
                    if (clipPosition.w <= 0 || any(uv <= 0.002) || any(uv >= 0.998))
                        break;

                    float raw = SampleSceneDepth(uv);
                    float rayEye = -TransformWorldToView(samplePoint).z;
                    float gap = rayEye - EyeDepth(raw);
                    if (gap > 0 && previousGap <= 0 && gap < 0.28 + t * 0.065)
                    {
                        // Refine the crossing and reject the puddle bed as a reflection hit.
                        float hitT = lerp(previousT, t, saturate(-previousGap / max(0.001, gap - previousGap)));
                        float3 hit = origin + direction * hitT;
                        hitUV = ProjectToScreen(TransformWorldToHClip(hit));
                        float rayDepth = -TransformWorldToView(hit).z;
                        float surfaceDepth = EyeDepth(SampleSceneDepth(hitUV));
                        float edge = min(min(hitUV.x, hitUV.y), min(1 - hitUV.x, 1 - hitUV.y));
                        if (hit.y > origin.y + 0.025 && abs(rayDepth - surfaceDepth) < 0.23 + hitT * 0.045)
                            confidence = smoothstep(0.005, 0.075, edge) * (1 - smoothstep(4.0, 9.0, hitT));
                        break;
                    }
                    previousGap = gap;
                    previousT = t;
                }
                return confidence > 0 ? float4(SampleSceneColor(hitUV), confidence) : 0;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float mask = SAMPLE_TEXTURE2D(_WetnessMask, sampler_WetnessMask, WetnessUV(input.positionWS.xz)).g;
                float footprint = smoothstep(0.26, 0.69, mask);
                clip(footprint - 0.004);

                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                const float3 normal = float3(0, 1, 0);
                float noV = saturate(view.y);
                float waterEyeDepth = -TransformWorldToView(input.positionWS).z;
                float2 uv = input.positionCS.xy / GetScaledScreenParams().xy;
                float gap = EyeDepth(SampleSceneDepth(uv)) - waterEyeDepth;
                float viewAxis = max(0.12, abs(TransformWorldToViewDir(view, false).z));
                float rayDepth = min(max(0, gap / viewAxis), 0.22);
                float verticalDepth = rayDepth * max(noV, 0.10);
                float shoreline = footprint * smoothstep(0.0009, 0.010, verticalDepth);
                clip(shoreline - 0.004);

                float fresnel = 0.04 + 0.96 * pow(1 - noV, 4.3);
                float absorbed = (1 - fresnel) * (1 - exp(-rayDepth * _Absorption));
                float transmit = max(0, 1 - fresnel - absorbed);
                float3 reflectionDirection = reflect(-view, normal);
                half3 reflection = SAMPLE_TEXTURECUBE_LOD(_EnvironmentReflection, sampler_EnvironmentReflection, reflectionDirection, 0.40).rgb;
                reflection *= 1.20;
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float alignment = saturate(dot(reflectionDirection, sun.direction));
                reflection += sun.color * (pow(alignment, 130) * 0.23 * sun.shadowAttenuation);

                half3 color = reflection * fresnel + _WaterTint.rgb * absorbed;
                float alpha = fresnel + absorbed;

                // Where URP exposes the opaque color, use visible scene reflections and
                // a small, steady refraction of the bed. Alpha transmission covers other cameras.
                #if !defined(SHADER_API_MOBILE)
                if (_CameraOpaqueTexture_TexelSize.z > 8 && _CameraOpaqueTexture_TexelSize.w > 8)
                {
                    if (noV < 0.88 && fresnel > 0.052)
                    {
                        float4 reflectedScene = TraceReflection(input.positionWS + normal * 0.012, reflectionDirection);
                        color += (reflectedScene.rgb - reflection) * (fresnel * reflectedScene.a * 0.76);
                    }

                    float3 transmittedDirection = refract(-view, normal, 0.7502);
                    float travel = verticalDepth / max(0.20, -transmittedDirection.y);
                    float2 bentUV = ProjectToScreen(TransformWorldToHClip(input.positionWS + transmittedDirection * travel));
                    bentUV = uv + clamp(bentUV - uv, -0.012, 0.012);
                    if (EyeDepth(SampleSceneDepth(bentUV)) > waterEyeDepth - 0.006)
                    {
                        const float refractionMix = 0.55;
                        color += SampleSceneColor(bentUV) * (transmit * refractionMix);
                        alpha += transmit * refractionMix;
                    }
                }
                #endif

                return half4(color * shoreline, alpha * shoreline);
            }
            ENDHLSL
        }
    }
}