Shader "Map2/Canopy Foliage 2D"
{
    Properties
    {
        [MainTexture] _BaseMap("Foliage Albedo (RGB) Alpha (A)", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (0.78, 0.84, 0.82, 1)
        _Cutoff("Alpha Clip Threshold", Range(0.05, 0.95)) = 0.42
        _Smoothness("Smoothness", Range(0, 1)) = 0.14
        _WindSpeed("Wind Sway Speed", Range(0, 4)) = 1.15
        _WindStrength("Wind Sway Strength (m)", Range(0, 0.6)) = 0.16
        _BacklightAmount("Soft Moonlight Rim", Range(0, 0.5)) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "AlphaTest"
            "RenderType" = "TransparentCutout"
        }

        Cull Off
        ZWrite On
        Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Cutoff;
            half _Smoothness;
            float _WindSpeed;
            float _WindStrength;
            half _BacklightAmount;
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

            // Anchor sway at the top attachment edge (uv.y == 1), droop & sway smoothly toward leaf tips (uv.y == 0)
            float tipWeight = saturate(1.0 - input.uv.y);
            tipWeight = tipWeight * tipWeight;
            float phase = rootWS.x * 0.37 + rootWS.z * 0.53 + posWS.x * 0.25;
            float t = _Time.y * _WindSpeed;
            float swayX = (sin(t + phase) * 0.7 + sin(t * 2.13 + phase * 1.7) * 0.3) * _WindStrength * tipWeight;
            float swayZ = cos(t * 0.87 + phase * 1.2) * _WindStrength * 0.55 * tipWeight;
            float swayY = sin(t * 1.41 + phase) * _WindStrength * 0.22 * tipWeight;
            posWS += float3(swayX, swayY, swayZ);

            output.positionCS = TransformWorldToHClip(posWS);
            output.positionWS = posWS;
            output.uv = input.uv;
            output.normalWS = (half3)TransformObjectToWorldNormal(input.normalOS);
            return output;
        }

        half4 SampleFoliage(float2 uv)
        {
            half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            clip(tex.a - _Cutoff);
            return tex;
        }

        half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            half4 tex = SampleFoliage(input.uv);
            half3 normalWS = normalize(isFrontFace ? input.normalWS : -input.normalWS);
            normalWS = normalize(lerp(normalWS, half3(0.0h, 0.85h, -0.52h), 0.35h));

            // Use Main Directional Light + Ambient SH only (never catch harsh glare from pathway spotlights!)
            Light mainLight = GetMainLight();
            half ndotl = saturate(dot(normalWS, mainLight.direction) * 0.5h + 0.5h);
            half3 ambient = SampleSH(normalWS) * 0.65h;
            half3 direct = mainLight.color * (ndotl * 0.55h);

            half3 baseCol = tex.rgb * _BaseColor.rgb;
            half occ = lerp(0.58h, 1.0h, saturate(1.0h - (half)input.uv.y));
            half3 finalRgb = baseCol * (ambient + direct) * occ;

            // Subtle cool moonlight edge rim on hanging leaf tips
            half tipLight = saturate(1.0h - (half)input.uv.y) * _BacklightAmount;
            finalRgb += baseCol * half3(0.14h, 0.24h, 0.32h) * tipLight;
            return half4(finalRgb, 1.0h);
        }

        half4 DepthFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            SampleFoliage(input.uv);
            return 0;
        }

        half4 DepthNormalsFrag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            SampleFoliage(input.uv);
            float3 normal = normalize(isFrontFace ? input.normalWS : -input.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(normal);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0);
            #else
                return half4(normal, 0.0);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "CanopyForward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
    }
}
