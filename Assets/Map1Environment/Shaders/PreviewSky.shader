Shader "Map1/Preview Sky"
{
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.direction = positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float height = normalize(input.direction).y;
                float amount = saturate((height + 0.05) / 0.65);
                half3 horizon = half3(0.158732, 0.141434, 0.119280);
                half3 zenith = half3(0.031872, 0.030667, 0.028337);
                return half4(lerp(horizon, zenith, amount) * 1.308128, 1);
            }
            ENDHLSL
        }
    }
}

