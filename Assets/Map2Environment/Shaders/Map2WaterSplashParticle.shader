Shader "Map2/Water Splash Particle"
{
    Properties
    {
        [MainTexture] _BaseMap("Particle Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (0.78, 0.91, 0.98, 1)
        _DepthFogColor("Fog Color", Color) = (0.038, 0.25, 0.38, 1)
        _FogFadeStart("Fog Start (m)", Float) = 12.0
        _FogFadeEnd("Fog End (m)", Float) = 48.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Map2WaterSplashPostGrade"
            Tags { "LightMode" = "Map2MistyCanopy" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _DepthFogColor;
                float _FogFadeStart;
                float _FogFadeEnd;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float  eyeDepth   : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 posWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(posWS);
                o.color = input.color;
                o.uv = input.uv;
                o.eyeDepth = -TransformWorldToView(posWS).z;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half4 col = tex * input.color * _BaseColor;
                if (col.a < 0.004h) discard;

                // Subtle atmospheric distance fade matched to Map 2 blue mist (never wiped out by riverbed depth!)
                half fogT = (half)saturate((input.eyeDepth - _FogFadeStart) / max(1.0, _FogFadeEnd - _FogFadeStart)) * 0.65h;
                col.rgb = lerp(col.rgb, _DepthFogColor.rgb, fogT);
                return col;
            }
            ENDHLSL
        }
    }
}
