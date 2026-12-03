Shader "Map1/Grass Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Grass atlas", 2D) = "white" {}
        [Normal] _BumpMap("Normal atlas", 2D) = "bump" {}
        _BumpScale("Normal strength", Range(0, 2)) = 0.65
        _Smoothness("Smoothness", Range(0, 1)) = 0.22
        _AmbientFill("Ambient fill", Range(0, 1)) = 0.56
        _RootShade("Root Darkness", Range(0, 1)) = 0.32
        _RootShadeHeight("Root Shade Height", Range(0.1, 1)) = 0.42
        _AtlasInfluence("Atlas color influence", Range(0, 1)) = 0.35
        _ColorVariation("Grass Color Variation", Range(0, 1)) = 0.75
        _WindStrength("Wind Bend", Range(0, 0.45)) = 0.22
        _WindSpeed("Wind Speed", Range(0, 3)) = 1.0
        _WindDirection("Wind Direction (world XZ)", Vector) = (0.91, 0, 0.42, 0)
        [HideInInspector] _BaseColor("Base color", Color) = (1, 1, 1, 1)
        [HideInInspector] _Cull("Cull", Float) = 0
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _Cutoff("Cutoff", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "AlphaTest+50" }
        Cull Off
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _WindDirection;
            half _BumpScale;
            half _Smoothness;
            half _AtlasInfluence;
            half _AmbientFill;
            half _RootShade;
            half _RootShadeHeight;
            half _ColorVariation;
            half _WindStrength;
            half _WindSpeed;
            UNITY_TEXTURE_STREAMING_DEBUG_VARS;
        CBUFFER_END

        float3 GrassWindPosition(float3 positionOS, float bladeHeight, float2 anchor, out float3 bendSlope)
        {
            float time = _Time.y * _WindSpeed;
            float2 direction = _WindDirection.xz;
            direction *= rsqrt(max(dot(direction, direction), 1e-6));
            float2 crosswind = float2(-direction.y, direction.x);

            // Nearby clumps share a gust. The quicker crosswind varies across their blades.
            float mainWave = sin(dot(anchor, float2(0.93, 0.51)) - time * 1.85);
            float gust = sin(dot(anchor, float2(-0.38, 1.09)) - time * 0.93);
            float flutter = sin(time * 4.7 + dot(anchor, float2(1.72, -0.91))
                + dot(positionOS.xz, float2(6.0, 8.0)));
            float2 wind = direction * (0.41 + 0.32 * mainWave + 0.17 * gust) + crosswind * (0.12 * flutter);

            float flex = saturate(bladeHeight);
            flex *= flex;
            // Keep this maximum in sync with the instance bounds expansion.
            float2 bend = wind * (min(max(_WindStrength, 0.0), 0.45) * flex);
            float3 axisY = GetObjectToWorldMatrix()._m01_m11_m21;
            float heightWS = max(positionOS.y, 0.0) * length(axisY);
            float3 positionWS = TransformObjectToWorld(positionOS);
            positionWS.xz += bend * heightWS;
            bendSlope = float3(bend.x, 0.0, bend.y) * 2.2;
            return positionWS;
        }

        float3 GrassWindNormal(float3 normalWS, float3 bendSlope)
        {
            normalWS.y -= dot(normalWS, bendSlope);
            return normalize(normalWS);
        }
        ENDHLSL

        Pass
        {
            Name "GrassForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            // User stencil bit 3 selects grass pixels for the antialiasing pass.
            Stencil
            {
                Ref 8
                WriteMask 8
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                half fog : TEXCOORD5;
                half bladeHeight : TEXCOORD6;
                half3 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4 GrassNoiseHash(float4 seed)
            {
                float4 hash = frac(seed * 0.1031 + 0.173);
                hash *= hash + 33.33;
                return frac(hash * (hash + hash));
            }

            half3 GrassInstanceTint(float2 anchor)
            {
                float2 field = anchor * 0.7;
                float2 cell = floor(field);
                float2 weight = frac(field);
                weight = weight * weight * (3.0 - 2.0 * weight);

                float seed = dot(cell, float2(1.0, 57.0));
                float4 corners = GrassNoiseHash(seed + float4(0.0, 1.0, 57.0, 58.0));
                float2 rows = lerp(corners.xz, corners.yw, weight.x);
                float patch = lerp(rows.x, rows.y, weight.y);
                float clump = frac(dot(floor(anchor * 32.0), float2(0.754877666, 0.569840296)));
                half variation = lerp(patch, clump, 0.4);

                half3 tint = lerp(half3(0.83h, 1.12h, 0.98h), half3(1.15h, 0.99h, 0.86h), variation);
                half brightness = lerp(0.83h, 1.19h, variation);
                return lerp(half3(1, 1, 1), tint * brightness, _ColorVariation);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float2 anchor = TransformObjectToWorld(float3(0, 0, 0)).xz;
                float3 bendSlope;
                output.positionWS = GrassWindPosition(input.positionOS.xyz, input.uv.y, anchor, bendSlope);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.normalWS = GrassWindNormal(normals.normalWS, bendSlope);
                half3 tangentWS = normalize(normals.tangentWS + bendSlope * normals.tangentWS.y);
                output.tangentWS = half4(tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.bladeHeight = saturate(input.uv.y);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
                    output.shadowCoord = ComputeScreenPos(output.positionCS);
                #else
                    output.shadowCoord = TransformWorldToShadowCoord(output.positionWS);
                #endif
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.color = input.color.rgb * GrassInstanceTint(anchor);
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 atlas = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                half3 normal = normalize(input.normalWS);
                half3 tangent = normalize(input.tangentWS.xyz);
                half3 bitangent = cross(normal, tangent) * input.tangentWS.w;
                half3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, half3x3(tangent, bitangent, normal)));
                normalWS *= IS_FRONT_VFACE(face, 1.0h, -1.0h);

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
                half hemisphere = lerp(0.37h, 1.0h, saturate(normalWS.y * 0.5h + 0.5h));
                half3 fill = _AmbientFill * hemisphere * half3(1.0h, 0.94h, 0.84h);
                lighting.bakedGI = max(SampleSH(normalWS), fill);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                half rootWeight = 1.0h - smoothstep(0.0h, _RootShadeHeight, input.bladeHeight);
                half rootShade = saturate(_RootShade) * rootWeight;

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = input.color * lerp(half3(1, 1, 1), atlas, _AtlasInfluence)
                    * (1.0h - rootShade);
                surface.normalTS = normalTS;
                surface.smoothness = _Smoothness;
                surface.occlusion = 1.0h;
                surface.alpha = 1;
                SETUP_DEBUG_TEXTURE_DATA(lighting, input.uv);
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

        Pass
        {
            Name "GrassShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassShadowVertex
            #pragma fragment GrassShadowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 GrassShadowVertex(ShadowAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float2 anchor = TransformObjectToWorld(float3(0, 0, 0)).xz;
                float3 bendSlope;
                float3 world = GrassWindPosition(input.positionOS, input.uv.y, anchor, bendSlope);
                float3 normal = GrassWindNormal(TransformObjectToWorldNormal(input.normalOS), bendSlope);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirection = normalize(_LightPosition - world);
                #else
                    float3 lightDirection = _LightDirection;
                #endif
                normal = dot(normal, lightDirection) < 0 ? -normal : normal;
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world, normal, lightDirection)));
            }

            half4 GrassShadowFragment() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "GrassDepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassDepthVertex
            #pragma fragment GrassDepthFragment
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthVaryings GrassDepthVertex(DepthAttributes input)
            {
                DepthVaryings output = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float2 anchor = TransformObjectToWorld(float3(0, 0, 0)).xz;
                float3 bendSlope;
                float3 positionWS = GrassWindPosition(input.positionOS, input.uv.y, anchor, bendSlope);
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half GrassDepthFragment(DepthVaryings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}