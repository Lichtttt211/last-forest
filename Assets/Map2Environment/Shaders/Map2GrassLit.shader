Shader "Map2/Grass Lit"
{
    Properties
    {
        _DryTint("Dry Clump Tint", Color) = (0.175, 0.150, 0.018, 1)
        _ColorVariation("Color Variation", Range(0, 1)) = 0.85
        _Saturation("Saturation", Range(0, 1.5)) = 0.86
        _Smoothness("Smoothness", Range(0, 1)) = 0.22
        _AmbientFill("Ambient Fill", Range(0, 1)) = 0.28
        _RootShade("Root Darkness", Range(0, 1)) = 0.25
        _RootShadeHeight("Root Shade Height", Range(0.05, 1)) = 0.35
        _WindStrength("Wind Bend", Range(0, 0.45)) = 0.18
        _WindSpeed("Wind Speed", Range(0, 3)) = 1.0
        _WindDirection("Wind Direction (world XZ)", Vector) = (0.91, 0, 0.42, 0)
        [HideInInspector] _BaseColor("Base color", Color) = (1, 1, 1, 1)
        [HideInInspector] _Cull("Cull", Float) = 0
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "AlphaTest+50" }
        Cull Off
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _DryTint;
            float4 _WindDirection;
            half _ColorVariation;
            half _Saturation;
            half _Smoothness;
            half _AmbientFill;
            half _RootShade;
            half _RootShadeHeight;
            half _WindStrength;
            half _WindSpeed;
        CBUFFER_END

        float3 Map2GrassWindPosition(float3 positionOS, float bladeHeight, float2 anchor, out float3 bendSlope)
        {
            float time = _Time.y * _WindSpeed;
            float2 direction = _WindDirection.xz;
            direction *= rsqrt(max(dot(direction, direction), 1e-6));
            float2 crosswind = float2(-direction.y, direction.x);

            float mainWave = sin(dot(anchor, float2(0.78, 0.44)) - time * 1.75);
            float gust = sin(dot(anchor, float2(-0.34, 0.96)) - time * 0.88);
            float flutter = sin(time * 4.4 + dot(anchor, float2(1.55, -0.82)) + dot(positionOS.xz, float2(5.5, 7.2)));
            float2 wind = direction * (0.38 + 0.32 * mainWave + 0.18 * gust) + crosswind * (0.12 * flutter);

            float flex = saturate(bladeHeight);
            flex *= flex;
            float2 bend = wind * (min(max(_WindStrength, 0.0), 0.45) * flex);
            float3 axisY = GetObjectToWorldMatrix()._m01_m11_m21;
            float heightWS = max(positionOS.y, 0.0) * length(axisY);
            float3 positionWS = TransformObjectToWorld(positionOS);
            positionWS.xz += bend * heightWS;
            bendSlope = float3(bend.x, 0.0, bend.y) * 2.0;
            return positionWS;
        }

        float3 Map2GrassWindNormal(float3 normalWS, float3 bendSlope)
        {
            normalWS.y -= dot(normalWS, bendSlope);
            return normalize(normalWS);
        }
        ENDHLSL

        Pass
        {
            Name "Map2GrassForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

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
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 shadowCoord : TEXCOORD2;
                half fog : TEXCOORD3;
                half bladeHeight : TEXCOORD4;
                half3 color : COLOR;
                half smoothness : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash21G(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return frac(p.x * p.y);
            }

            float PatchNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21G(i);
                float b = Hash21G(i + float2(1, 0));
                float c = Hash21G(i + float2(0, 1));
                float d = Hash21G(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float2 anchor = TransformObjectToWorld(float3(0, 0, 0)).xz;
                float3 bendSlope;
                output.positionWS = Map2GrassWindPosition(input.positionOS.xyz, input.uv.y, anchor, bendSlope);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = Map2GrassWindNormal(TransformObjectToWorldNormal(input.normalOS), bendSlope);
                output.bladeHeight = saturate(input.uv.y);

                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    output.shadowCoord = ComputeScreenPos(output.positionCS);
                #else
                    output.shadowCoord = TransformWorldToShadowCoord(output.positionWS);
                #endif
                output.fog = ComputeFogFactor(output.positionCS.z);

                // Replicate Blender MAT_Grass_GPUInstanced:
                // 0.25 * worldNoise(0.28) + 0.75 * objectRandom -> dry tint mix + brightness variation + saturation 0.86
                float patchN = PatchNoise(anchor * 0.28);
                float instRand = Hash21G(floor(anchor * 16.0));
                half varMix = (half)(patchN * 0.25 + instRand * 0.75);

                half dryFac = saturate((varMix - 0.35h) / 0.50h) * 0.42h * _ColorVariation;
                half3 col = lerp(input.color.rgb, _DryTint.rgb, dryFac);
                half valScale = lerp(0.90h, 1.12h, varMix);
                col *= lerp(1.0h, valScale, _ColorVariation);

                half luma = dot(col, half3(0.2126h, 0.7152h, 0.0722h));
                col = lerp(luma.xxx, col, _Saturation);

                output.color = col;
                // Roughness 0.68..0.88 -> Smoothness 0.12..0.32
                output.smoothness = lerp(0.12h, 0.32h, (half)PatchNoise(anchor * 2.5)) * (_Smoothness / 0.22h);
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Double-sided normal flip matching DSF_DoubleSidedNormal
                half3 normalWS = normalize(input.normalWS) * IS_FRONT_VFACE(face, 1.0h, -1.0h);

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
                half hemi = lerp(0.42h, 1.0h, saturate(normalWS.y * 0.5h + 0.5h));
                half3 fill = _AmbientFill * hemi * half3(0.90h, 0.94h, 0.88h);
                lighting.bakedGI = max(SampleSH(normalWS), fill);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                half rootWeight = 1.0h - smoothstep(0.0h, _RootShadeHeight, input.bladeHeight);
                half rootShade = saturate(_RootShade) * rootWeight;

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = input.color * (1.0h - rootShade);
                surface.metallic = 0.0h;
                surface.specular = half3(0.025h, 0.025h, 0.025h);
                surface.smoothness = saturate(input.smoothness);
                surface.normalTS = half3(0, 0, 1);
                surface.occlusion = 1.0h;
                surface.alpha = 1.0h;

                half4 color = UniversalFragmentPBR(lighting, surface);
                color.rgb = MixFog(color.rgb, lighting.fogCoord);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Map2GrassShadowCaster"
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
                float3 world = Map2GrassWindPosition(input.positionOS, input.uv.y, anchor, bendSlope);
                float3 normal = Map2GrassWindNormal(TransformObjectToWorldNormal(input.normalOS), bendSlope);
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
            Name "Map2GrassDepthOnly"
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
                float3 positionWS = Map2GrassWindPosition(input.positionOS, input.uv.y, anchor, bendSlope);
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
