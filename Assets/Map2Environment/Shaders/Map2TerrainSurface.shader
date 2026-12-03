Shader "Map2/Terrain Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Baked Color (RGB) Smoothness (A)", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        [Normal] _BumpMap("Baked Normal", 2D) = "bump" {}
        _BumpScale("Macro Normal Strength", Range(0, 2)) = 1.0
        _TiledSoilColor("Close Soil Detail Color", 2D) = "gray" {}
        [Normal] _TiledSoilNormal("Close Soil Detail Normal", 2D) = "bump" {}
        _RockAlbedo("Close Rock Detail Color", 2D) = "gray" {}
        [Normal] _RockNormal("Close Rock Detail Normal", 2D) = "bump" {}
        _DetailColorStrength("Detail Color Strength", Range(0, 1)) = 0.32
        _DetailNormalStrength("Detail Normal Strength", Range(0, 2)) = 0.50
        _RockDetailStrength("Rock Detail Strength", Range(0, 1)) = 0.45
        _SmoothnessScale("Smoothness Scale", Range(0, 2)) = 1.0
        _Exposure("Exposure (EV)", Range(-1, 2)) = 0.0
        _AmbientFill("Ambient Fill", Range(0, 1)) = 0.18
        _PathMoonlightLift("Path Soft Moonlight Lift", Range(0, 1)) = 0.24
        _PathMoonlightTint("Path Moonlight Tint", Color) = (0.80, 0.90, 1.0, 1)
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _Cutoff("Cutoff", Float) = 0.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "Map2TerrainForward"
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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_TiledSoilColor); SAMPLER(sampler_TiledSoilColor);
            TEXTURE2D(_TiledSoilNormal); SAMPLER(sampler_TiledSoilNormal);
            TEXTURE2D(_RockAlbedo); SAMPLER(sampler_RockAlbedo);
            TEXTURE2D(_RockNormal); SAMPLER(sampler_RockNormal);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _PathMoonlightTint;
                half _BumpScale;
                half _DetailColorStrength;
                half _DetailNormalStrength;
                half _RockDetailStrength;
                half _SmoothnessScale;
                half _Exposure;
                half _AmbientFill;
                half _PathMoonlightLift;
                UNITY_TEXTURE_STREAMING_DEBUG_VARS;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 bakeUV : TEXCOORD0;
                float2 detailUV : TEXCOORD1;
                float2 masks : TEXCOORD2;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float4 uv : TEXCOORD3;
                float2 masks : TEXCOORD4;
                float4 shadowCoord : TEXCOORD5;
                half fog : TEXCOORD6;
                half pathMask : TEXCOORD7;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs nrm = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = nrm.normalWS;
                output.tangentWS = half4(nrm.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = float4(TRANSFORM_TEX(input.bakeUV, _BaseMap), input.detailUV);
                output.masks = input.masks;
                output.shadowCoord = GetShadowCoord(pos);
                output.fog = ComputeFogFactor(pos.positionCS.z);
                output.pathMask = input.color.r;
                return output;
            }

            half3 SampleTriplanarColor(TEXTURE2D_PARAM(tex, samp), float3 posWS, half3 nrmWS, float scale)
            {
                half3 w = pow(abs(nrmWS), 4.0h);
                w /= max(w.x + w.y + w.z, 1e-5h);
                half3 cx = SAMPLE_TEXTURE2D(tex, samp, posWS.zy * scale).rgb;
                half3 cy = SAMPLE_TEXTURE2D(tex, samp, posWS.xz * scale).rgb;
                half3 cz = SAMPLE_TEXTURE2D(tex, samp, posWS.xy * scale).rgb;
                return cx * w.x + cy * w.y + cz * w.z;
            }

            half3 SampleTriplanarNormalWS(TEXTURE2D_PARAM(tex, samp), float3 posWS, half3 nrmWS, float scale, half strength)
            {
                half3 w = pow(abs(nrmWS), 4.0h);
                w /= max(w.x + w.y + w.z, 1e-5h);
                half3 nx = UnpackNormalScale(SAMPLE_TEXTURE2D(tex, samp, posWS.zy * scale), strength);
                half3 ny = UnpackNormalScale(SAMPLE_TEXTURE2D(tex, samp, posWS.xz * scale), strength);
                half3 nz = UnpackNormalScale(SAMPLE_TEXTURE2D(tex, samp, posWS.xy * scale), strength);

                half3 wx = half3(0.0h, nx.y, nx.x);
                half3 wy = half3(ny.x, 0.0h, ny.y);
                half3 wz = half3(nz.x, nz.y, 0.0h);
                return normalize(nrmWS + wx * w.x + wy * w.y + wz * w.z);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 baked = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy);
                half3 albedo = baked.rgb * _BaseColor.rgb * exp2(_Exposure);
                half smoothness = saturate(baked.a * _SmoothnessScale);

                half3 geoNormal = normalize(input.normalWS);
                half3 worldTangent = normalize(input.tangentWS.xyz);
                half3 worldBitangent = cross(geoNormal, worldTangent) * input.tangentWS.w;
                half3 macroNormalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv.xy), _BumpScale);
                half3 normalWS = normalize(TransformTangentToWorld(macroNormalTS, half3x3(worldTangent, worldBitangent, geoNormal)));

                float dist = distance(_WorldSpaceCameraPos, input.positionWS);
                half closeFade = 1.0h - smoothstep(10.0, 38.0, dist);
                half rockMask = max(saturate((half)input.masks.x), 1.0h - smoothstep(0.32h, 0.72h, geoNormal.y));
                half soilMask = 1.0h - rockMask;

                // Close-up micro soil detail modulation
                if (closeFade > 0.01h)
                {
                    float2 soilUV = input.positionWS.xz * 0.42;
                    half3 soilCol = SAMPLE_TEXTURE2D(_TiledSoilColor, sampler_TiledSoilColor, soilUV).rgb;
                    half3 soilAvg = SAMPLE_TEXTURE2D_LOD(_TiledSoilColor, sampler_TiledSoilColor, soilUV, 6).rgb;
                    half3 soilRatio = clamp((soilCol + 0.03h) / (soilAvg + 0.03h), 0.65h, 1.45h);
                    albedo *= lerp(half3(1, 1, 1), soilRatio, closeFade * soilMask * _DetailColorStrength);

                    half3 rockCol = SampleTriplanarColor(TEXTURE2D_ARGS(_RockAlbedo, sampler_RockAlbedo), input.positionWS, geoNormal, 0.35);
                    half rockLuma = dot(rockCol, half3(0.299h, 0.587h, 0.114h));
                    half rockContrast = clamp(rockLuma / 0.18h, 0.72h, 1.32h);
                    albedo *= lerp(1.0h, rockContrast, closeFade * rockMask * _RockDetailStrength * 0.45h);

                    half3 soilDetN = UnpackNormalScale(SAMPLE_TEXTURE2D(_TiledSoilNormal, sampler_TiledSoilNormal, soilUV), closeFade * soilMask * _DetailNormalStrength);
                    normalWS = normalize(normalWS + half3(soilDetN.x, 0.0h, soilDetN.y) * 0.55h);
                    normalWS = SampleTriplanarNormalWS(TEXTURE2D_ARGS(_RockNormal, sampler_RockNormal), input.positionWS, normalWS, 0.35, closeFade * rockMask * _RockDetailStrength * 0.55h);
                }

                // Wetness sheen boost near river bank
                half wet = saturate((half)input.masks.y);
                smoothness = max(smoothness, wet * 0.55h);

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normalWS;
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    lighting.shadowCoord = input.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                lighting.fogCoord = input.fog;
                lighting.vertexLighting = VertexLighting(input.positionWS, normalWS);
                half hemi = lerp(0.45h, 1.0h, saturate(normalWS.y * 0.5h + 0.5h));
                half pathSoft = smoothstep(0.12h, 0.72h, input.pathMask) * smoothstep(0.35h, 0.85h, geoNormal.y);
                half3 fill = _AmbientFill * hemi * half3(0.86h, 0.91h, 0.96h)
                           + (_PathMoonlightLift * pathSoft * hemi) * _PathMoonlightTint.rgb;
                lighting.bakedGI = max(SampleSH(normalWS), fill);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = 0.0h;
                surface.specular = half3(0.04h, 0.04h, 0.04h);
                surface.smoothness = smoothness;
                surface.normalTS = half3(0, 0, 1);
                surface.occlusion = 1.0h;
                surface.alpha = 1.0h;

                SETUP_DEBUG_TEXTURE_DATA(lighting, input.uv.xy);
                half4 color = UniversalFragmentPBR(lighting, surface);
                #if defined(DEBUG_DISPLAY)
                    if (_DebugMaterialMode != DEBUGMATERIALMODE_NONE)
                        return color;
                #endif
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
