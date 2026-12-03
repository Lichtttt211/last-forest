Shader "Custom/MainMenuVolumetricGodray"
{
    Properties
    {
        _BaseColor ("Beam Color", Color) = (0.56, 0.78, 0.96, 0.22)
        _CoreColor ("Core Highlight", Color) = (0.95, 0.88, 0.72, 0.28)
        _Intensity ("Intensity", Range(0, 4)) = 1.35
        _Softness ("Edge Softness", Range(0.5, 6)) = 2.4
        _TopFade ("Top Fade", Range(0.05, 0.8)) = 0.25
        _BottomFade ("Bottom Fade", Range(0.05, 0.9)) = 0.55
        _NoiseScale ("Drift Noise Scale", Float) = 3.2
        _DriftSpeed ("Drift Speed", Float) = 0.14
        _FresnelPower ("View Angle Softness", Range(0.2, 4)) = 1.4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+50"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VolumetricGodray"
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _CoreColor;
                half _Intensity;
                half _Softness;
                half _TopFade;
                half _BottomFade;
                half _NoiseScale;
                half _DriftSpeed;
                half _FresnelPower;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.worldNormal = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Smooth horizontal bell curve (0 at edges, 1 at center)
                float horiz = saturate(sin(IN.uv.x * 3.14159265));
                horiz = pow(horiz, _Softness);

                // Vertical attenuation: uv.y = 1 near canopy top, 0 near forest floor
                float topFade = smoothstep(1.0, 1.0 - _TopFade, IN.uv.y);
                float botFade = smoothstep(0.0, _BottomFade, IN.uv.y);
                float vertMask = topFade * botFade;

                // Dual-layer drifting atmospheric haze inside the shaft
                float t = _Time.y * _DriftSpeed;
                float n1 = ValueNoise(float2(IN.uv.x * _NoiseScale + t * 0.45, IN.uv.y * (_NoiseScale * 0.65) - t));
                float n2 = ValueNoise(float2(IN.uv.x * (_NoiseScale * 1.9) - t * 0.35, IN.uv.y * (_NoiseScale * 1.2) - t * 0.6));
                float mist = lerp(0.68, 1.28, n1 * 0.6 + n2 * 0.4);

                // Soft camera view angle attenuation so quads never look flat
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - IN.worldPos);
                float ndotv = abs(dot(normalize(IN.worldNormal), viewDir));
                float angleFade = pow(saturate(ndotv), _FresnelPower);

                // Distance fade near camera
                float camDist = length(_WorldSpaceCameraPos.xyz - IN.worldPos);
                float nearFade = smoothstep(2.0, 7.5, camDist);

                float alpha = horiz * vertMask * mist * angleFade * nearFade * _BaseColor.a * _Intensity;
                half3 col = lerp(_BaseColor.rgb, _CoreColor.rgb, horiz * 0.55 * saturate(IN.uv.y + 0.15));

                return half4(col * alpha, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
