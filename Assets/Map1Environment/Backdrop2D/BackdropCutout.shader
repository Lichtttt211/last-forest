Shader "Map1/Backdrop Cutout"
{
    Properties
    {
        [NoScaleOffset] _BaseMap("Silhouette", 2D) = "white" {}
        _TintNear("Near Tint", Color) = (0.055, 0.18, 0.28, 1)
        _TintFar("Far Tint", Color) = (0.080, 0.25, 0.36, 1)
        [Header(Opaque Alpha Cutout)]
        _Cutoff("Alpha Clip Threshold", Range(0.05, 0.95)) = 0.40
        [Toggle] _FaceCamera("Face Camera on Y", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" }
        Cull Off
        ZWrite On
        Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            half4 _TintNear;
            half4 _TintFar;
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
            float2 uv : TEXCOORD0;
            half distanceBlend : TEXCOORD1;
            half3 normalWS : TEXCOORD2;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            Varyings output = (Varyings)0;
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            float3 positionWS = TransformObjectToWorld(input.positionOS);
            float3 normalWS = TransformObjectToWorldNormal(float3(0, 0, -1));
            if (_FaceCamera > 0.5)
            {
                float3 towardCamera = IsPerspectiveProjection() ? GetCameraPositionWS() - origin : GetWorldSpaceViewDir(origin);
                towardCamera.y = 0;
                float horizontalLength = dot(towardCamera, towardCamera);
                normalWS = horizontalLength > 1e-5 ? towardCamera * rsqrt(horizontalLength) : float3(0, 0, -1);
                float3 right = cross(normalWS, float3(0, 1, 0));
                float width = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                float height = length(TransformObjectToWorldDir(float3(0, 1, 0), false));
                positionWS = origin + right * (input.positionOS.x * width * GetOddNegativeScale())
                    + float3(0, input.positionOS.y * height, 0);
            }

            output.positionCS = TransformWorldToHClip(positionWS);
            output.uv = input.uv;
            output.normalWS = normalWS;
            output.distanceBlend = smoothstep(53.0, 122.0, origin.z);
            return output;
        }

        half4 SampleSilhouette(float2 uv)
        {
            half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            clip(tex.a - _Cutoff);
            return tex;
        }

        half4 Frag(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            half4 sampleColor = SampleSilhouette(input.uv);
            half luma = sqrt(max(0.0, dot(sampleColor.rgb, half3(0.2126, 0.7152, 0.0722))));
            half textureContrast = lerp(0.84, 1.12, smoothstep(0.06, 0.27, luma));
            return half4(lerp(_TintNear.rgb, _TintFar.rgb, input.distanceBlend) * textureContrast, 1);
        }

        half4 DepthFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            SampleSilhouette(input.uv);
            return 0;
        }

        half4 DepthNormalsFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            SampleSilhouette(input.uv);
            float3 normal = normalize(input.normalWS);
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
            Name "Backdrop"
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
