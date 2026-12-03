Shader "Map2/Tree Impostor 2D"
{
    Properties
    {
        [MainTexture] _BaseMap("Impostor Albedo (RGB) Alpha (A)", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _NormalMap("Impostor View Normal", 2D) = "bump" {}
        _NormalStrength("Normal Strength", Range(0, 1.5)) = 1.0
        _Smoothness("Smoothness", Range(0, 1)) = 0.22
        _Cutoff("Alpha Clip Threshold", Range(0.05, 0.95)) = 0.45
        [Toggle] _FaceCamera("Cylindrical Billboard (Y)", Float) = 1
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

        TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _NormalStrength;
            half _Smoothness;
            half _Cutoff;
            half _FaceCamera;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            half3  rightWS    : TEXCOORD2;
            half3  forwardWS  : TEXCOORD3;
            half   flipSign   : TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            Varyings output = (Varyings)0;
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            float3 positionWS = TransformObjectToWorld(input.positionOS);
            float3 forwardWS = normalize(TransformObjectToWorldDir(float3(0, 0, -1), false));
            float3 rightWS = normalize(TransformObjectToWorldDir(float3(1, 0, 0), false));
            float flip = GetOddNegativeScale();

            if (_FaceCamera > 0.5)
            {
                float3 towardCamera = IsPerspectiveProjection()
                    ? (GetCameraPositionWS() - origin)
                    : GetWorldSpaceViewDir(origin);
                towardCamera.y = 0.0;
                float lenSq = dot(towardCamera, towardCamera);
                forwardWS = lenSq > 1e-5 ? towardCamera * rsqrt(lenSq) : float3(0, 0, -1);
                // Right vector facing camera in Unity left-handed coordinates: cross(towardCamera, up) = +X
                rightWS = normalize(cross(forwardWS, float3(0, 1, 0)));

                float width = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                float height = length(TransformObjectToWorldDir(float3(0, 1, 0), false));
                positionWS = origin
                    + rightWS * (input.positionOS.x * width * flip)
                    + float3(0, input.positionOS.y * height, 0);
            }

            output.positionCS = TransformWorldToHClip(positionWS);
            output.positionWS = positionWS;
            output.uv = input.uv;
            output.rightWS = (half3)rightWS;
            output.forwardWS = (half3)forwardWS;
            output.flipSign = (half)flip;
            return output;
        }

        half4 SampleCutout(float2 uv)
        {
            half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            clip(tex.a - _Cutoff);
            return tex;
        }

        half3 ComputeImpostorNormalWS(Varyings input)
        {
            half3 nEnc = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv).rgb * 2.0h - 1.0h;
            nEnc.xy *= _NormalStrength;
            // Flip horizontal normal when billboard is mirrored via negative scale.x
            nEnc.x *= input.flipSign;
            nEnc.z = max(nEnc.z, 0.15h);
            nEnc = normalize(nEnc);

            half3 rWS = normalize(input.rightWS);
            half3 fWS = normalize(input.forwardWS);
            half3 uWS = half3(0.0h, 1.0h, 0.0h);
            return normalize(rWS * nEnc.x + uWS * nEnc.y + fWS * nEnc.z);
        }

        half4 Frag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            half4 albedoTex = SampleCutout(input.uv);
            half3 normalWS = ComputeImpostorNormalWS(input);

            InputData inputData = (InputData)0;
            inputData.positionWS = input.positionWS;
            inputData.normalWS = normalWS;
            inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
            inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            inputData.fogCoord = 0;
            inputData.vertexLighting = half3(0, 0, 0);
            inputData.bakedGI = SampleSH(normalWS);
            inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
            inputData.shadowMask = half4(1, 1, 1, 1);

            SurfaceData surfaceData = (SurfaceData)0;
            surfaceData.albedo = albedoTex.rgb * _BaseColor.rgb;
            surfaceData.metallic = 0.0h;
            surfaceData.specular = half3(0, 0, 0);
            surfaceData.smoothness = _Smoothness;
            surfaceData.normalTS = half3(0, 0, 1);
            surfaceData.occlusion = 1.0h;
            surfaceData.emission = half3(0, 0, 0);
            surfaceData.alpha = 1.0h;

            return UniversalFragmentPBR(inputData, surfaceData);
        }

        half4 DepthFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            SampleCutout(input.uv);
            return 0;
        }

        half4 DepthNormalsFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            SampleCutout(input.uv);
            float3 normal = ComputeImpostorNormalWS(input);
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
            Name "ImpostorForward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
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
