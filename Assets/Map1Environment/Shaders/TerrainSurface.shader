Shader "Map1/Terrain Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Terrain macro color", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        [Normal] _BumpMap("Terrain macro normal", 2D) = "bump" {}
        _BumpScale("Macro normal strength", Range(0, 1)) = 0.65
        [HideInInspector] _PackedSmoothness("Smoothness in base alpha", Float) = 0
        _MetallicGlossMap("Terrain smoothness", 2D) = "black" {}
        _PathColor("Continuous dry path color", 2D) = "black" {}
        _TiledColor("Original tiled terrain color", 2D) = "gray" {}
        [Normal] _TiledNormal("Original tiled terrain normal", 2D) = "bump" {}
        _GravelDetail("Procedural gravel relief", 2D) = "gray" {}
        _CliffAlbedo("Blender rock source color", 2D) = "gray" {}
        _CliffGrain("Blender rock micro grain", 2D) = "gray" {}
        _CliffMicroOcclusion("Blender rock pore detail", 2D) = "gray" {}
        _CliffRelief("Blender rock relief", 2D) = "gray" {}
        _RockDetailAmount("Rock surface detail", Range(0, 1)) = 0.54
        _WetnessMask("Wetness mask (red mud, green water)", 2D) = "black" {}
        _TerrainExposure("Terrain exposure (EV)", Range(-1, 2)) = 0.58
        _RockFill("Rock ambient fill", Range(0, 1)) = 0.37
        _TerrainShadowFill("Terrain shadow fill", Range(0, 1)) = 0.56
        _DetailColorStrength("Detail color strength", Range(0, 1)) = 0.72
        _DetailNormalStrength("Detail normal strength", Range(0, 2)) = 0.62
        _WaterReflection("Water reflection strength", Range(0, 1)) = 0.67
        [NoScaleOffset] _PuddleSceneReflection("Puddle environment reflection", Cube) = "" {}
        [HideInInspector] _PuddleEnvironment("Use regional puddle reflection", Float) = 0
        [HideInInspector] _SeparatePuddleSurface("Use separate puddle surface", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _Cutoff("Cutoff", Float) = 0.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "TerrainForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #pragma multi_compile_fog
            #define _SPECULAR_SETUP 1
            #define _CLEARCOAT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_PathColor); SAMPLER(sampler_PathColor);
            TEXTURE2D(_TiledColor); SAMPLER(sampler_TiledColor);
            TEXTURE2D(_TiledNormal); SAMPLER(sampler_TiledNormal);
            TEXTURE2D(_GravelDetail); SAMPLER(sampler_GravelDetail);
            TEXTURE2D(_CliffAlbedo);
            TEXTURE2D(_CliffGrain);
            TEXTURE2D(_CliffMicroOcclusion);
            TEXTURE2D(_CliffRelief); SAMPLER(sampler_CliffRelief);
            TEXTURE2D(_WetnessMask); SAMPLER(sampler_WetnessMask);
            TEXTURECUBE(_PuddleSceneReflection); SAMPLER(sampler_PuddleSceneReflection);

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _BumpScale;
                half _PackedSmoothness;
                half _TerrainExposure;
                half _TerrainShadowFill;
                half _RockFill;
                half _DetailColorStrength;
                half _DetailNormalStrength;
                half _WaterReflection;
                half _PuddleEnvironment;
                half _SeparatePuddleSurface;
                half _RockDetailAmount;
                UNITY_TEXTURE_STREAMING_DEBUG_VARS;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 atlasUV : TEXCOORD0;
                float2 detailUV : TEXCOORD1;
                float4 path : TEXCOORD2;
                float2 terrainWeights : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float4 uv : TEXCOORD3;
                float4 path : TEXCOORD4;
                float4 shadowCoord : TEXCOORD5;
                half fog : TEXCOORD6;
                float3 positionOS : TEXCOORD7;
                half rock : TEXCOORD8;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = normals.normalWS;
                output.tangentWS = half4(normals.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = float4(TRANSFORM_TEX(input.atlasUV, _BaseMap), input.detailUV);
                output.path = input.path;
                output.positionOS = input.positionOS.xyz;
                output.rock = input.terrainWeights.x;
                output.shadowCoord = GetShadowCoord(position);
                output.fog = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            float3 ApplyDetailNormal(float3 normalWS, float3 positionWS, float2 uv, half3 detail)
            {
                float3 dpdx = ddx(positionWS);
                float3 dpdy = ddy(positionWS);
                float2 duvdx = ddx(uv);
                float2 duvdy = ddy(uv);
                float3 right = cross(dpdy, normalWS);
                float3 up = cross(normalWS, dpdx);
                float3 tangent = right * duvdx.x + up * duvdy.x;
                float3 bitangent = right * duvdx.y + up * duvdy.y;
                float scale = rsqrt(max(max(dot(tangent, tangent), dot(bitangent, bitangent)), 1e-12));
                return normalize(normalWS * detail.z + scale * (tangent * detail.x + bitangent * detail.y));
            }

            float GrainHash(float2 cell)
            {
                float3 p = frac(float3(cell.xyx) * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            half GrainNoise(float2 samplePosition)
            {
                float2 cell = floor(samplePosition);
                float2 f = frac(samplePosition);
                float2 blend = f * f * (3.0 - 2.0 * f);
                float row0 = lerp(GrainHash(cell), GrainHash(cell + float2(1, 0)), blend.x);
                float row1 = lerp(GrainHash(cell + float2(0, 1)), GrainHash(cell + float2(1, 1)), blend.x);
                return (half)lerp(row0, row1, blend.y);
            }

            half3 AddSoilGrain(half3 albedo, float2 position, float footprint, half blend)
            {
                half gritWeight = 1.0h - smoothstep(0.007, 0.028, footprint);
                half grainWeight = 1.0h - smoothstep(0.002, 0.010, footprint);
                half grit = (GrainNoise(position * 57.0) - 0.5h) * gritWeight;
                half grain = (GrainNoise(position * 135.0) - 0.5h) * grainWeight;
                albedo *= exp2(blend * (grit * 1.2h + grain * 0.92h));

                half chip = SAMPLE_TEXTURE2D(_GravelDetail, sampler_GravelDetail, position * 0.5).r;
                half patch = smoothstep(0.38h, 0.67h, GrainNoise(position * 1.64));
                half3 stone = albedo * 1.18h + half3(0.033h, 0.027h, 0.020h);
                half3 seam = albedo * 0.58h;
                return lerp(albedo, lerp(seam, stone, chip), blend * patch * gritWeight * 0.9h * (1.0h - _PackedSmoothness));            }


            struct RockProjection
            {
                float3 weight;
                float2 x;
                float2 y;
                float2 z;
            };

            // Match the 0.4 blend and face orientation of the authored Blender Box nodes.
            RockProjection BlenderRockProjection(float3 p, float3 normal)
            {
                float3 n = abs(normal);
                n /= max(n.x + n.y + n.z, 1e-6);
                const float edge = 0.7;
                float3 w;
                if (n.x > edge * (n.x + n.y) && n.x > edge * (n.x + n.z))
                    w = float3(1, 0, 0);
                else if (n.y > edge * (n.x + n.y) && n.y > edge * (n.y + n.z))
                    w = float3(0, 1, 0);
                else if (n.z > edge * (n.x + n.z) && n.z > edge * (n.y + n.z))
                    w = float3(0, 0, 1);
                else if (n.z < 0.3 * (n.x + n.y))
                {
                    float x = saturate((n.x / (n.x + n.y) - 0.3) / 0.4);
                    w = float3(x, 1 - x, 0);
                }
                else if (n.x < 0.3 * (n.y + n.z))
                {
                    float y = saturate((n.y / (n.y + n.z) - 0.3) / 0.4);
                    w = float3(0, y, 1 - y);
                }
                else if (n.y < 0.3 * (n.x + n.z))
                {
                    float x = saturate((n.x / (n.x + n.z) - 0.3) / 0.4);
                    w = float3(x, 0, 1 - x);
                }
                else
                    w = (1.3 * n - 0.3) / 0.4;

                RockProjection projection;
                projection.weight = w;
                projection.x = float2(normal.x < 0 ? 1 - p.y : p.y, p.z);
                projection.y = float2(normal.y > 0 ? 1 - p.x : p.x, p.z);
                projection.z = float2(normal.z > 0 ? 1 - p.y : p.y, p.x);
                return projection;
            }

            half3 BoxDetail(TEXTURE2D_PARAM(map, mapSampler), RockProjection uv, bool coarse)
            {
                if (coarse)
                    return SAMPLE_TEXTURE2D_LOD(map, mapSampler, uv.x, 4).rgb * uv.weight.x
                         + SAMPLE_TEXTURE2D_LOD(map, mapSampler, uv.y, 4).rgb * uv.weight.y
                         + SAMPLE_TEXTURE2D_LOD(map, mapSampler, uv.z, 4).rgb * uv.weight.z;

                return SAMPLE_TEXTURE2D_GRAD(map, mapSampler, uv.x, ddx(uv.x), ddy(uv.x)).rgb * uv.weight.x
                     + SAMPLE_TEXTURE2D_GRAD(map, mapSampler, uv.y, ddx(uv.y), ddy(uv.y)).rgb * uv.weight.y
                     + SAMPLE_TEXTURE2D_GRAD(map, mapSampler, uv.z, ddx(uv.z), ddy(uv.z)).rgb * uv.weight.z;
            }

            half3 PerturbRockNormal(float3 positionWS, half3 normalWS, float height, half strength)
            {
                float3 dx = ddx(positionWS);
                float3 dy = ddy(positionWS);
                float3 ux = cross(dy, normalWS);
                float3 uy = cross(normalWS, dx);
                float determinant = dot(dx, ux);
                float3 gradient = sign(determinant) * (ddx(height) * ux + ddy(height) * uy);
                half3 bumped = normalize(max(abs(determinant), 1e-9) * normalWS - gradient);
                return normalize(lerp(normalWS, bumped, strength));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 geometricNormal = normalize(input.normalWS);
                half3 worldTangent = normalize(input.tangentWS.xyz);
                half3 worldBitangent = cross(geometricNormal, worldTangent) * input.tangentWS.w;
                float distanceToEye = distance(_WorldSpaceCameraPos, input.positionWS);
                float macroMipBias = lerp(1.48, 0.0, smoothstep(6.0, 26.0, distanceToEye));
                half3 bakedNormal = UnpackNormalScale(SAMPLE_TEXTURE2D_BIAS(_BumpMap, sampler_BumpMap, input.uv.xy, macroMipBias), _BumpScale);
                half3 macroNormal = normalize(TransformTangentToWorld(
                    bakedNormal, half3x3(worldTangent, worldBitangent, geometricNormal)));

                half2 authoredWetness = SAMPLE_TEXTURE2D(_WetnessMask, sampler_WetnessMask, input.path.xy).rg;
                half terrainWetness = 1.0h - saturate(input.path.w);
                float trailX = input.path.x * 161.9243 - input.path.y * 0.0118 - 80.9228;
                half landing = smoothstep(50.55, 61.38, trailX);
                half2 wetness = authoredWetness * (1.0h - 0.91h * landing) * terrainWetness;
                half authoredRock = smoothstep(0.045h, 0.68h, saturate(input.rock));
                half rock = max(authoredRock, 1.0h - smoothstep(0.18h, 0.51h, geometricNormal.y));
                half soil = 1.0h - rock;
                half damp = saturate(wetness.r);
                half useRegionalPuddle = saturate(_PuddleEnvironment);
                half waterMask = lerp(wetness.g, authoredWetness.g * terrainWetness, useRegionalPuddle);
                half separateSurface = saturate(_SeparatePuddleSurface);
                half water = smoothstep(0.08h, 0.82h, waterMask) * (1.0h - separateSurface);
                half waterDepth = 0.0h;
                half wetMud = 0.0h;
                float2 wetnessDx = ddx(input.path.xy);
                float2 wetnessDy = ddy(input.path.xy);
                if (useRegionalPuddle * terrainWetness > 0.002h && max(authoredWetness.r, authoredWetness.g) > 0.012h)
                {
                    // Sample at an 11 cm offset to keep the wet rim local to each water mask.
                    float2 rim = 0.11 / float2(161.9243, 94.02298);
                    float2 rimX = float2(rim.x, 0);
                    float2 rimY = float2(0, rim.y);
                    half leftWater = SAMPLE_TEXTURE2D_GRAD(_WetnessMask, sampler_WetnessMask, input.path.xy - rimX, wetnessDx, wetnessDy).g;
                    half rightWater = SAMPLE_TEXTURE2D_GRAD(_WetnessMask, sampler_WetnessMask, input.path.xy + rimX, wetnessDx, wetnessDy).g;
                    half nearWater = SAMPLE_TEXTURE2D_GRAD(_WetnessMask, sampler_WetnessMask, input.path.xy - rimY, wetnessDx, wetnessDy).g;
                    half farWater = SAMPLE_TEXTURE2D_GRAD(_WetnessMask, sampler_WetnessMask, input.path.xy + rimY, wetnessDx, wetnessDy).g;
                    half outerWater = max(max(leftWater, rightWater), max(nearWater, farWater)) * terrainWetness;
                    half innerWater = min(min(leftWater, rightWater), min(nearWater, farWater)) * terrainWetness;
                    half shoreWetness = lerp(smoothstep(0.10h, 0.62h, max(waterMask, outerWater)),
                        smoothstep(0.14h, 0.78h, max(waterMask, outerWater * 0.80h)), separateSurface);
                    wetMud = useRegionalPuddle * soil * (1.0h - water) * shoreWetness;
                    waterDepth = smoothstep(0.12h, 0.79h, min(waterMask, innerWater)) * water;
                }

                half4 bakedSurface = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy);
                half3 bakedColor = bakedSurface.rgb;
                half4 pathColor = SAMPLE_TEXTURE2D_BIAS(_PathColor, sampler_PathColor, input.path.xy, 2.25);
                half path = max(smoothstep(0.006h, 0.35h, input.path.z), smoothstep(0.005h, 0.28h, max(damp, max(water, waterMask * separateSurface))));
                float3 faceNormal = normalize(cross(ddx(input.positionWS), ddy(input.positionWS)));
                half slope = smoothstep(0.26h, 0.65h, geometricNormal.y);
                half projection = smoothstep(0.23h, 0.65h, abs(faceNormal.y));
                half pathBlend = path * slope * soil;

                float2 soilPosition = input.path.xy * float2(161.9243, 94.02298);
                half soilTone = GrainNoise(soilPosition * 2.7);
                half3 packedSoil = lerp(half3(0.036h, 0.020h, 0.010h), half3(0.092h, 0.052h, 0.025h), soilTone);
                half macroWeight = projection * pathColor.a * lerp(0.27h, 1.0h, smoothstep(2.0, 11.0, distanceToEye));
                half3 trailColor = lerp(packedSoil, pathColor.rgb, macroWeight);
                half3 dryColor = lerp(bakedColor, trailColor, pathBlend * (1.0h - _PackedSmoothness));
                half detailBlend = (1.0h - smoothstep(12.0, 42.0, distanceToEye)) *
                    smoothstep(0.20h, 0.75h, geometricNormal.y);
                half tileBlend = detailBlend * soil * smoothstep(0.65h, 0.99h, abs(faceNormal.y));
                half3 tiled = SAMPLE_TEXTURE2D(_TiledColor, sampler_TiledColor, input.uv.zw).rgb;
                half3 tiledAverage = SAMPLE_TEXTURE2D_LOD(_TiledColor, sampler_TiledColor, input.uv.zw, 7).rgb;
                half3 detailContrast = clamp((tiled + 0.025h) / (tiledAverage + 0.025h), 0.47h, 1.75h);
                dryColor *= lerp(half3(1, 1, 1), detailContrast, tileBlend * _DetailColorStrength);
                dryColor *= lerp(1.0h, lerp(0.55h, 0.87h, _PackedSmoothness), pathBlend * damp);
                float footprint = max(length(ddx(soilPosition)), length(ddy(soilPosition)));
                half grainBlend = detailBlend * soil * lerp(0.31h, 1.0h, path) * (1.0h - water * 0.94h);
                if (grainBlend > 0.01h)
                    dryColor = AddSoilGrain(dryColor, soilPosition, footprint, grainBlend);
                half rockDetail = rock * (1.0h - smoothstep(8.0, 29.0, distanceToEye)) * _RockDetailAmount;
                
                float3 sourcePosition = input.positionOS.xzy;
                float3 sourceNormal = TransformWorldToObjectDir(geometricNormal).xzy;
                RockProjection rockUV = BlenderRockProjection(sourcePosition * 0.49, sourceNormal);
                RockProjection grainUV = BlenderRockProjection(sourcePosition * (0.49 * 6.5), sourceNormal);

                half3 rockColor = BoxDetail(TEXTURE2D_ARGS(_CliffAlbedo, sampler_CliffRelief), rockUV, false);
                half3 rockAverage = BoxDetail(TEXTURE2D_ARGS(_CliffAlbedo, sampler_CliffRelief), rockUV, true);
                float relief = BoxDetail(TEXTURE2D_ARGS(_CliffRelief, sampler_CliffRelief), rockUV, false).r
                            - BoxDetail(TEXTURE2D_ARGS(_CliffRelief, sampler_CliffRelief), rockUV, true).r;
                float grain = BoxDetail(TEXTURE2D_ARGS(_CliffGrain, sampler_CliffRelief), grainUV, false).r - 0.5h;
                half pores = BoxDetail(TEXTURE2D_ARGS(_CliffMicroOcclusion, sampler_CliffRelief), rockUV, false).r
                           - BoxDetail(TEXTURE2D_ARGS(_CliffMicroOcclusion, sampler_CliffRelief), rockUV, true).r;
                half3 rockRatio = clamp((rockColor + 0.035h) / (rockAverage + 0.035h), 0.58h, 1.57h);
                dryColor *= lerp(half3(1, 1, 1), rockRatio, rockDetail * 0.55h);
                dryColor *= 1.0h + pores * rockDetail * 0.41h;
                half neutral = dot(dryColor, half3(0.2126h, 0.7152h, 0.0722h));
                dryColor = lerp(dryColor, neutral.xxx, soil * 0.13h);
                half exposure = lerp(_TerrainExposure, 0.16h, rock);
                half3 groundColor = dryColor * _BaseColor.rgb * exp2(exposure);
                half3 wetTint = lerp(half3(0.62h, 0.55h, 0.47h), half3(0.72h, 0.67h, 0.60h), separateSurface);
                groundColor *= lerp(half3(1.0h, 1.0h, 1.0h), wetTint, wetMud);

                half softenMacro = lerp(0.65h * (1.0h - smoothstep(1.0, 8.0, distanceToEye)), 0.84h * (1.0h - smoothstep(6.0, 24.0, distanceToEye)), rock);
                half normalBlend = max(softenMacro, max(pathBlend, path * soil * 0.65h) * 0.92h);
                half3 groundNormal = normalize(lerp(macroNormal, geometricNormal, normalBlend));
                half3 detailNormal = UnpackNormalScale(SAMPLE_TEXTURE2D(_TiledNormal, sampler_TiledNormal, input.uv.zw),
                    tileBlend * _DetailNormalStrength);
                groundNormal = ApplyDetailNormal(groundNormal, input.positionWS, input.uv.zw, detailNormal);
                // Follow the relief and grain bump stages separately, as in Weathered Cliff Triplanar.
                groundNormal = PerturbRockNormal(input.positionWS, groundNormal, relief * 0.065, rockDetail * 0.58h);
                groundNormal = PerturbRockNormal(input.positionWS, groundNormal, grain * 0.017, rockDetail * 0.36h);

                groundNormal = normalize(lerp(groundNormal, geometricNormal, wetMud * 0.48h));
                const half3 waterNormal = half3(0, 1, 0);
                half3 normalWS = normalize(lerp(groundNormal, waterNormal, water));
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normalWS;
                lighting.viewDirectionWS = view;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    lighting.shadowCoord = input.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                lighting.fogCoord = input.fog;
                lighting.vertexLighting = VertexLighting(input.positionWS, normalWS);
                half openSky = lerp(0.88h, 1.0h, saturate(geometricNormal.y));
                half3 fill = lerp(_TerrainShadowFill, _RockFill, rock) * openSky * half3(1.0h, 0.94h, 0.85h);
                fill = lerp(fill, half3(0.35h, 0.31h, 0.26h), water);
                half ravineInterior = smoothstep(9.0, 15.0, input.positionOS.x) *
                    (1.0h - smoothstep(28.5, 35.0, input.positionOS.x)) *
                    (1.0h - smoothstep(-2.0, 6.1, input.positionOS.y));
                lighting.bakedGI = max(SampleSH(normalWS), fill) * (1.0h - 0.68h * ravineInterior);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                half bakedSmoothness = _PackedSmoothness > 0.5h ? bakedSurface.a : SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.uv.xy).a;
                half drySmoothness = lerp(min(bakedSmoothness * 0.54h, 0.27h), 0.13h, pathBlend);
                drySmoothness = lerp(drySmoothness, 0.39h, damp);
                drySmoothness = lerp(drySmoothness, lerp(0.66h, 0.56h, separateSurface), wetMud);
                SurfaceData surface = (SurfaceData)0;
                half3 oldWaterColor = lerp(groundColor, half3(0.035h, 0.029h, 0.023h), water * 0.79h);
                half3 submergedSoil = groundColor * half3(0.61h, 0.78h, 0.77h);
                half3 shallowWater = lerp(submergedSoil, half3(0.039h, 0.058h, 0.054h), waterDepth * 0.66h);
                surface.albedo = lerp(oldWaterColor, shallowWater, useRegionalPuddle * water);
                half groundSpecular = lerp(0.0035h, lerp(0.019h, 0.014h, separateSurface), wetMud);
                surface.specular = lerp(groundSpecular.xxx, half3(0.022h, 0.022h, 0.022h), water);
                surface.smoothness = lerp(drySmoothness, 0.91h, water);
                surface.normalTS = half3(0, 0, 1);
                surface.occlusion = 1.0h;
                surface.alpha = 1.0h;
                surface.clearCoatMask = max(water * 0.48h, wetMud * lerp(0.19h, 0.10h, separateSurface));
                surface.clearCoatSmoothness = 0.92h;

                SETUP_DEBUG_TEXTURE_DATA(lighting, input.uv.xy);
                half4 color = UniversalFragmentPBR(lighting, surface);
                #if defined(DEBUG_DISPLAY)
                    if (_DebugMaterialMode != DEBUGMATERIALMODE_NONE)
                        return color;
                #endif
                if (water > 0.002h)
                {
                    half3 direction = reflect(-view, waterNormal);
                    half horizon = 1.0h - smoothstep(0.0h, 0.70h, direction.y);
                    half3 reflectedSky = lerp(half3(0.065h, 0.063h, 0.060h), half3(0.19h, 0.175h, 0.150h), horizon);
                    half3 environment = GlossyEnvironmentReflection(direction, input.positionWS, 0.095h,
                        1.0h, lighting.normalizedScreenSpaceUV);
                    half environmentLuma = dot(environment, half3(0.2126h, 0.7152h, 0.0722h));
                    half3 reflection = max(reflectedSky * 0.69h, min(environmentLuma, 0.45h) * half3(1.0h, 0.98h, 0.93h));
                    half grazing = Pow4(1.0h - saturate(dot(view, waterNormal)));
                    half reflectAmount = _WaterReflection * lerp(0.21h, 0.89h, grazing);
                    if (useRegionalPuddle > 0.002h)
                    {
                        half3 captured = SAMPLE_TEXTURECUBE_LOD(_PuddleSceneReflection, sampler_PuddleSceneReflection, direction, 0.65h).rgb;
                        Light sun = GetMainLight(lighting.shadowCoord);
                        half alignment = saturate(dot(direction, sun.direction));
                        half glint = pow(alignment, 96.0h) * 0.20h + pow(alignment, 12.0h) * 0.027h;
                        captured = captured * 1.30h + sun.color * (glint * sun.shadowAttenuation);
                        reflection = lerp(reflection, captured, useRegionalPuddle);
                        reflectAmount = lerp(reflectAmount, lerp(0.31h, 0.91h, grazing), useRegionalPuddle);
                    }
                    color.rgb = lerp(color.rgb, reflection, water * reflectAmount);
                }
                color.rgb = MixFog(color.rgb, lighting.fogCoord);
                return color;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}