Shader "Hidden/Map1/Grass Antialiasing"
{
    Properties
    {
        _Strength("Softening Strength", Range(0, 1)) = 0.8
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Grass Antialiasing"
            Cull Off
            ZWrite Off
            ZTest Always
            ColorMask RGB

            // User stencil bit 3 marks visible grass from the GrassForward pass.
            Stencil
            {
                Ref 8
                ReadMask 8
                WriteMask 0
                Comp Equal
                Pass Keep
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Strength;
            CBUFFER_END

            half3 SampleColor(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // A normalized 5x5 Gaussian (sigma = 1 px). Bilinear taps combine
                // the two outer weights on each side of the separable kernel.
                const float centerWeight = 0.40261995;
                const float sideWeight = 0.29869003;
                const float sideOffset = 1.18242552;
                float2 uv = input.texcoord;
                float2 offset = sideOffset * _BlitTexture_TexelSize.xy;
                float2 horizontal = float2(offset.x, 0);
                float2 vertical = float2(0, offset.y);
                float2 diagonal = float2(offset.x, -offset.y);

                half4 center = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                half3 right = SampleColor(uv + horizontal);
                half3 left = SampleColor(uv - horizontal);
                half3 upper = SampleColor(uv + vertical);
                half3 lower = SampleColor(uv - vertical);
                half3 axial = right + left + upper + lower;
                half3 corners = SampleColor(uv + offset) + SampleColor(uv - offset)
                    + SampleColor(uv + diagonal) + SampleColor(uv - diagonal);

                half3 filtered = center.rgb * (centerWeight * centerWeight)
                    + axial * (centerWeight * sideWeight)
                    + corners * (sideWeight * sideWeight);
                // Estimate edge contrast from the existing Gaussian taps.
                half contrast = max(abs(Luminance(right - left)), abs(Luminance(upper - lower)));
                half edge = smoothstep(0.025h, 0.18h, contrast);
                half strength = lerp(_Strength, 1.0h, 0.625h * _Strength * edge);
                return half4(lerp(center.rgb, filtered, strength), center.a);
            }
            ENDHLSL
        }
    }
}