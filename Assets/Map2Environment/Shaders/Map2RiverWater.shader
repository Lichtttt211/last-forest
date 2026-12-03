Shader "Map2/River Water"
{
    Properties
    {
        [NoScaleOffset] _FlowMap("Terrain FlowMap (RG=Vel, B=Depth, A=Shore)", 2D) = "gray" {}
        [Normal] _WaveNormalMacro("Macro Wave Normal (HD)", 2D) = "bump" {}
        [Normal] _WaveNormalMicro("Micro Capillary Normal (HD)", 2D) = "bump" {}
        _CurrentFoamMap("Organic Noise & Shore Froth (G=Foam, B=PhaseNoise)", 2D) = "gray" {}

        _DeepColor("Deep River Color", Color) = (0.007, 0.022, 0.036, 1)
        _MidColor("Mid River Color", Color) = (0.016, 0.044, 0.062, 1)
        _ShallowColor("Shallow Muddy Water Color", Color) = (0.088, 0.062, 0.038, 1)
        _FoamColor("Shore Froth Color", Color) = (0.62, 0.60, 0.54, 1)

        _FlowSpeed("River Current Speed", Range(0, 3)) = 0.85
        _FlowStrength("Flow Distortion Strength", Range(0, 2)) = 0.85
        _MacroTiling("Macro Wave Tiling", Float) = 0.11
        _MidTiling("Mid Current Tiling", Float) = 0.28
        _MicroTiling("Micro Capillary Tiling (Close HD)", Float) = 0.85
        _MacroNormalStrength("Macro Normal Strength", Range(0, 2)) = 0.62
        _MidNormalStrength("Mid Normal Strength", Range(0, 2)) = 0.52
        _MicroNormalStrength("Micro Close-Up Normal Strength", Range(0, 2)) = 0.38
        _WaveHeight("Animated Swell Height", Range(0, 0.12)) = 0.028

        _Absorption("Water Absorption (Clarity)", Range(0.5, 10)) = 2.8
        _ShoreFadeDepth("Shore Soft Contact Depth", Range(0.01, 0.5)) = 0.11
        _RefractionStrength("Underwater Refraction", Range(0, 0.06)) = 0.020
        _ShoreFoamDepth("Shore Froth Depth", Range(0.02, 0.6)) = 0.20
        _ShoreFoamStrength("Shore Froth Strength", Range(0, 1)) = 0.22

        _Smoothness("Water Smoothness", Range(0.5, 1)) = 0.93
        _ReflectionStrength("Sky Reflection Strength", Range(0, 2)) = 0.90
        _SunGlintStrength("Sun Specular Sparkle", Range(0, 4)) = 1.45
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }

        Pass
        {
            Name "Map2RiverFlowMapForward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZWrite On
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_FlowMap);         SAMPLER(sampler_FlowMap);
            TEXTURE2D(_WaveNormalMacro); SAMPLER(sampler_WaveNormalMacro);
            TEXTURE2D(_WaveNormalMicro); SAMPLER(sampler_WaveNormalMicro);
            TEXTURE2D(_CurrentFoamMap);  SAMPLER(sampler_CurrentFoamMap);
            TEXTURE2D(_Map2HeightfieldTex); SAMPLER(sampler_Map2HeightfieldTex);
            float4 _Map2HeightfieldBounds;
            float _Map2HeightfieldActive;

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _MidColor;
                half4 _ShallowColor;
                half4 _FoamColor;
                float _FlowSpeed;
                float _FlowStrength;
                float _MacroTiling;
                float _MidTiling;
                float _MicroTiling;
                half _MacroNormalStrength;
                half _MidNormalStrength;
                half _MicroNormalStrength;
                float _WaveHeight;
                float _Absorption;
                float _ShoreFadeDepth;
                float _RefractionStrength;
                float _ShoreFoamDepth;
                half _ShoreFoamStrength;
                half _Smoothness;
                half _ReflectionStrength;
                half _SunGlintStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;   // FlowMap UV [0..1]
                half4 color : COLOR;     // r = shallowHint, g = bakedDepthNorm
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 flowUV : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                half fog : TEXCOORD5;
                half bakedDepth : TEXCOORD6;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float EyeDepthFromRaw(float raw)
            {
                if (IsPerspectiveProjection())
                    return LinearEyeDepth(raw, _ZBufferParams);
                #if UNITY_REVERSED_Z
                    raw = 1.0 - raw;
                #endif
                return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
            }

            // Valve SIGGRAPH 2010 (Vlachos) & Catlike Coding dual-phase flow UV advection
            float3 FlowUVW(float2 worldXZ, float2 flowVector, float2 jump, float tiling, float time, bool flowB)
            {
                float phaseOffset = flowB ? 0.5 : 0.0;
                float progress = frac(time + phaseOffset);
                float3 uvw;
                uvw.xy = worldXZ * tiling - flowVector * (progress - 0.5);
                uvw.xy += phaseOffset * float2(0.41, 0.29);
                uvw.xy += (time - progress) * jump;
                uvw.z = 1.0 - abs(1.0 - 2.0 * progress);
                return uvw;
            }

            // Reoriented Normal Mapping (RNM) blend for crisp multi-scale water normals
            half3 BlendRNM(half3 n1, half3 n2)
            {
                n1.z += 1.0h;
                n2.xy = -n2.xy;
                return normalize(n1 * dot(n1, n2) - n2 * n1.z);
            }

            // Sample a tangent-space normal map with seamless Valve dual-phase flow advection
            half3 SampleFlowNormal(TEXTURE2D_PARAM(tex, samp), float2 worldXZ, float2 flowVec, float tiling, float time, float2 jump, half strength)
            {
                float3 uvwA = FlowUVW(worldXZ, flowVec, jump, tiling, time, false);
                float3 uvwB = FlowUVW(worldXZ, flowVec, jump, tiling, time, true);
                half3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(tex, samp, uvwA.xy), strength);
                half3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(tex, samp, uvwB.xy), strength);
                return normalize(nA * (half)uvwA.z + nB * (half)uvwB.z);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float depthMeters = input.color.g * 3.0;
                // Attenuate vertical swells smoothly to zero right at the muddy bank (Crest / BoatAttack)
                float depthDamp = saturate(depthMeters * 1.4);

                float t = _Time.y * _FlowSpeed;
                // Subtle multi-directional Gerstner-like rolling swells moving downstream (-Z)
                float w1 = sin(posWS.z * 0.52 + posWS.x * 0.14 + t * 2.4);
                float w2 = sin(posWS.z * 0.95 - posWS.x * 0.32 + t * 3.1) * 0.5;
                float w3 = sin(posWS.x * 0.68 + posWS.z * 0.28 + t * 1.8) * 0.3;
                float swell = (w1 + w2 + w3) * (1.0 / 1.8);
                posWS.y += swell * _WaveHeight * depthDamp;

                // Dynamic Heightfield Water Simulation vertical displacement (ripples & wakes from character)
                if (_Map2HeightfieldActive > 0.5)
                {
                    float2 hfUV = (posWS.xz - _Map2HeightfieldBounds.xy) * _Map2HeightfieldBounds.zw;
                    if (hfUV.x >= 0.0 && hfUV.x <= 1.0 && hfUV.y >= 0.0 && hfUV.y <= 1.0)
                    {
                        // Subtle physical vertex ripple (max +-9cm, never a giant crater!)
                        float hfH = (SAMPLE_TEXTURE2D_LOD(_Map2HeightfieldTex, sampler_Map2HeightfieldTex, hfUV, 0).r - 0.5) * 0.18;
                        posWS.y += hfH;
                    }
                }

                float dWdX = (cos(posWS.z * 0.52 + posWS.x * 0.14 + t * 2.4) * 0.14
                            - cos(posWS.z * 0.95 - posWS.x * 0.32 + t * 3.1) * 0.16
                            + cos(posWS.x * 0.68 + posWS.z * 0.28 + t * 1.8) * 0.20) * (_WaveHeight * depthDamp * 0.6);
                float dWdZ = (cos(posWS.z * 0.52 + posWS.x * 0.14 + t * 2.4) * 0.52
                            + cos(posWS.z * 0.95 - posWS.x * 0.32 + t * 3.1) * 0.475
                            + cos(posWS.x * 0.68 + posWS.z * 0.28 + t * 1.8) * 0.084) * (_WaveHeight * depthDamp * 0.6);

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.normalWS = normalize(half3(-dWdX, 1.0h, -dWdZ));
                output.flowUV = input.uv;
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.shadowCoord = TransformWorldToShadowCoord(posWS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.bakedDepth = (half)depthMeters;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Jangan render bidang air sungai di area jurang/lembah kering timur (X > 65, Z < 45)
                if (input.positionWS.x > 65.0 && input.positionWS.z < 45.0)
                    discard;

                // 1. Sample Terrain-Aware FlowMap (baked directly from Terrain_Main!)
                half4 flowData = SAMPLE_TEXTURE2D(_FlowMap, sampler_FlowMap, input.flowUV);
                float2 flowVec = (flowData.rg * 2.0 - 1.0) * _FlowStrength;
                float flowMag = length(flowVec);
                float bakedDepth = flowData.b * 3.0;
                half shoreProximity = flowData.a;

                // Per-pixel organic phase jitter (Vlachos SIGGRAPH 2010) eliminates any synchronized flow pulsing!
                float phaseNoise = SAMPLE_TEXTURE2D(_CurrentFoamMap, sampler_CurrentFoamMap, input.positionWS.xz * 0.045).b;
                float t = _Time.y * _FlowSpeed + phaseNoise * 0.85;
                float distToCam = distance(_WorldSpaceCameraPos, input.positionWS);

                // 2. Multi-Scale Flow-Advected HD Wave Normals
                // Macro swells bending along riverbank
                half3 nMacro = SampleFlowNormal(TEXTURE2D_ARGS(_WaveNormalMacro, sampler_WaveNormalMacro),
                    input.positionWS.xz, flowVec * 0.65, _MacroTiling, t * 0.38, float2(0.24, 0.208), _MacroNormalStrength);

                // Mid-scale river current ripples (slightly rotated UV frame to break any axis alignment!)
                float2 rotXZ = float2(input.positionWS.x * 0.866 - input.positionWS.z * 0.5,
                                      input.positionWS.x * 0.5   + input.positionWS.z * 0.866);
                float2 rotFlow = float2(flowVec.x * 0.866 - flowVec.y * 0.5,
                                        flowVec.x * 0.5   + flowVec.y * 0.866);
                half3 nMid = SampleFlowNormal(TEXTURE2D_ARGS(_WaveNormalMacro, sampler_WaveNormalMacro),
                    rotXZ, rotFlow * 1.10, _MidTiling, t * 0.62, float2(0.21, 0.24), _MidNormalStrength);
                // Rotate mid tangent normal back to world XZ frame
                half3 nMidWorldAligned = half3(nMid.x * 0.866h + nMid.y * 0.5h,
                                               -nMid.x * 0.5h  + nMid.y * 0.866h,
                                               nMid.z);

                // Ultra-HD close-up capillary ripples flowing fast with the current (razor sharp right up close!)
                half microFade = 1.0h - smoothstep(10.0, 52.0, distToCam);
                half3 nMicro = SampleFlowNormal(TEXTURE2D_ARGS(_WaveNormalMicro, sampler_WaveNormalMicro),
                    input.positionWS.xz, flowVec * 1.45, _MicroTiling, t * 0.95, float2(0.24, 0.19), _MicroNormalStrength * microFade);

                half3 nTS = BlendRNM(BlendRNM(nMacro, nMidWorldAligned), nMicro);

                // Combine wave geometry normal with flow-advected HD normal
                half3 baseN = normalize(input.normalWS);
                half3 normalWS = normalize(half3(baseN.x + nTS.x, baseN.y * nTS.z, baseN.z + nTS.y));

                // Sample dynamic Heightfield normal perturbation (subtle realistic ripples via reflection & specular, zero gray blob!)
                half simWakeFoam = 0.0h;
                if (_Map2HeightfieldActive > 0.5)
                {
                    float2 hfUV = (input.positionWS.xz - _Map2HeightfieldBounds.xy) * _Map2HeightfieldBounds.zw;
                    if (hfUV.x >= 0.01 && hfUV.x <= 0.99 && hfUV.y >= 0.01 && hfUV.y <= 0.99)
                    {
                        half4 hfSample = SAMPLE_TEXTURE2D(_Map2HeightfieldTex, sampler_Map2HeightfieldTex, hfUV);
                        half2 hfSlope = (hfSample.gb * 2.0h - 1.0h) * 1.45h;
                        normalWS = normalize(half3(normalWS.x - hfSlope.x, normalWS.y, normalWS.z - hfSlope.y));
                        // Foam only from high-energy plunge impacts (hfSample.a), never while gently walking
                        simWakeFoam = saturate(hfSample.a * 0.45h);
                    }
                }

                // 3. True Terrain-Hugging Shoreline Depth & Underwater Refraction (Looking Through Water)
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                float waterEyeDepth = -TransformWorldToView(input.positionWS).z;
                float sceneEyeDepth = EyeDepthFromRaw(SampleSceneDepth(screenUV));
                float rayDepth = max(0.0, sceneEyeDepth - waterEyeDepth);

                // Vertical water depth from view angle + screen depth, stabilized at grazing angles by baked terrain depth
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float verticalDepth = min(rayDepth * max(0.22, abs(viewDir.y)), rayDepth);
                // Smooth shoreline contact alpha: zero hard polygon edge, hugs every mud bump!
                half shoreAlpha = smoothstep(0.0, _ShoreFadeDepth, rayDepth);

                // Refract submerged muddy riverbed cleanly without leaking foreground objects above water
                float2 refractOffset = nTS.xy * (_RefractionStrength * saturate(rayDepth * 1.8));
                float2 refractedUV = clamp(screenUV + refractOffset, 0.002, 0.998);
                float refractSceneDepth = EyeDepthFromRaw(SampleSceneDepth(refractedUV));
                bool validRefract = (refractSceneDepth > waterEyeDepth - 0.01);
                float2 bedUV = validRefract ? refractedUV : screenUV;
                float effectiveDepth = validRefract ? max(0.0, refractSceneDepth - waterEyeDepth) : rayDepth;

                half3 bedColor = SampleSceneColor(bedUV);

                // 4. Physically-Based Beer-Lambert Absorption & Murky Forest River Opacity (hides submerged objects cleanly!)
                half depthBlend = 1.0h - (half)exp(-effectiveDepth * _Absorption);
                half3 waterBody = lerp(_ShallowColor.rgb, _MidColor.rgb, smoothstep(0.0h, 0.35h, depthBlend));
                waterBody = lerp(waterBody, _DeepColor.rgb, smoothstep(0.32h, 0.85h, depthBlend));

                // Gently darken wet submerged mud right at the 0..20cm rim, then become 100% opaque murky river beyond ~35cm depth!
                half3 submergedBed = bedColor * half3(0.76h, 0.72h, 0.66h);
                half opaqueWaterT = smoothstep(0.05h, 0.88h, depthBlend);
                half3 transmitted = lerp(submergedBed, waterBody, opaqueWaterT);

                // 5. Realistic Subtle Shoreline Lapping Froth ONLY right where current brushes the mud bank
                //    (Advected by the same terrain flowmap — zero fake painted lines in mid-river!)
                float3 foamUVW_A = FlowUVW(input.positionWS.xz, flowVec * 0.7, float2(0.24, 0.21), 0.72, t * 0.55, false);
                float3 foamUVW_B = FlowUVW(input.positionWS.xz, flowVec * 0.7, float2(0.24, 0.21), 0.72, t * 0.55, true);
                half lacyFoam = SAMPLE_TEXTURE2D(_CurrentFoamMap, sampler_CurrentFoamMap, foamUVW_A.xy).g * (half)foamUVW_A.z
                              + SAMPLE_TEXTURE2D(_CurrentFoamMap, sampler_CurrentFoamMap, foamUVW_B.xy).g * (half)foamUVW_B.z;

                half shoreBand = (1.0h - smoothstep(0.0, _ShoreFoamDepth, effectiveDepth)) * smoothstep(0.015, 0.065, effectiveDepth);
                // Organic gentle lapping meniscus modulated by normal ripple slope
                half rippleCrest = saturate((1.0h - nTS.z) * 14.0h);
                half shoreFoam = smoothstep(0.46h, 0.80h, lacyFoam * (shoreBand * 1.45h + shoreBand * rippleCrest * 0.5h)) * _ShoreFoamStrength;
                half wakeFoam = saturate(simWakeFoam * lacyFoam) * 0.48h;
                shoreFoam = saturate(max(shoreFoam, wakeFoam));

                // 6. Lighting, Grazing Fresnel Sky Reflection & Crisp Specular Current Glint
                Light mainLight = GetMainLight(input.shadowCoord);
                half ndotv = saturate(dot(normalWS, viewDir));
                half fresnel = 0.02h + 0.98h * pow(1.0h - ndotv, 4.6h);

                half ndotl = saturate(dot(normalWS, mainLight.direction));
                half3 ambient = max(SampleSH(normalWS), half3(0.15h, 0.18h, 0.20h));
                half3 litWater = transmitted * (ambient + mainLight.color * (ndotl * mainLight.shadowAttenuation * 0.55h));

                // Atmospheric sky reflection matching Map1/Map2 cool blue misty wilderness horizon
                half3 reflDir = reflect(-viewDir, normalWS);
                half horizon = 1.0h - smoothstep(0.0h, 0.52h, max(reflDir.y, 0.0h));
                half3 skyRefl = lerp(half3(0.04h, 0.14h, 0.22h), half3(0.11h, 0.30h, 0.42h), horizon);
                half3 envRefl = GlossyEnvironmentReflection(reflDir, input.positionWS, 1.0h - _Smoothness, 1.0h, screenUV);
                half3 reflColor = lerp(skyRefl, max(skyRefl, envRefl), 0.35h) * _ReflectionStrength;

                // Dual-lobe sun specular sparkle across individual flowing capillary ripples
                half3 halfVec = normalize(mainLight.direction + viewDir);
                half ndoth = saturate(dot(normalWS, halfVec));
                half specSharp = pow(ndoth, 320.0h) * _SunGlintStrength;
                half specBroad = pow(ndoth, 48.0h) * (_SunGlintStrength * 0.09h);
                half3 sunSpec = mainLight.color * ((specSharp + specBroad) * mainLight.shadowAttenuation);

                // Suppress grazing reflection slightly in ultra-shallow 5cm wet film so mud stays grounded
                half reflMask = fresnel * smoothstep(0.0, 0.14, effectiveDepth) * 0.82h;
                half3 finalCol = lerp(litWater, reflColor, reflMask) + sunSpec * (1.0h - shoreFoam * 0.8h);

                half3 litFoam = _FoamColor.rgb * (ambient * 1.4h + mainLight.color * (0.45h * mainLight.shadowAttenuation));
                finalCol = lerp(finalCol, litFoam, shoreFoam);

                finalCol = MixFog(finalCol, input.fog);
                return half4(finalCol, shoreAlpha);
            }
            ENDHLSL
        }
    }
}
