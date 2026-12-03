Shader "Custom/DeathIrisSpotlight"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (0, 0, 0, 1)
        _Center ("Spotlight Center (UV)", Vector) = (0.5, 0.5, 0, 0)
        _Radius ("Spotlight Radius", Float) = 1.85
        _Softness ("Edge Softness", Float) = 0.72
        _Aspect ("Aspect Ratio (W/H)", Float) = 1.777
        _Darkness ("Base Darkness", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 uv       : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _Center;
            float _Radius;
            float _Softness;
            float _Aspect;
            float _Darkness;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 diff = i.uv - _Center.xy;
                diff.x *= max(0.1, _Aspect);
                float dist = length(diff);

                // Variasi organik sangat lembut agar tepi gelap terasa seperti kabut Little Nightmares 2
                float angle = atan2(diff.y, diff.x);
                float organic = (sin(angle * 3.0 + 0.7) * 0.015 + sin(angle * 5.0 - 1.3) * 0.008) * saturate(_Radius * 1.4);

                float edge0 = _Radius - _Softness;
                float edge1 = _Radius + _Softness * 0.65;
                float mask = smoothstep(edge0, edge1, dist + organic);
                mask = pow(mask, 1.15);

                // Gabungan Porter-Duff halus antara brightness veil (_Darkness) dan sorotan (mask) — tanpa garis batas kasar
                float alpha = (1.0 - (1.0 - mask) * (1.0 - _Darkness)) * i.color.a;
                return fixed4(_Color.rgb, saturate(alpha));
            }
            ENDCG
        }
    }
}
