// A luz dos postes no chão (o círculo iluminado pela luminária LED): um quad somado ao que já está desenhado, mais
// forte embaixo da luminária e caindo para a borda, alongado ao longo da rua (a ótica das luminárias de rua, tipo II).
// O _LuzPostes global (0 de dia, 1 à noite) vem do PostesLed.cs.
//
// PREMISSAS: luz branca neutra de LED, 4000 K; queda suave (quadrática) até a borda do quad.
Shader "SmartChainCity/PocaDeLuz"
{
    Properties
    {
        _Cor ("Cor da luz", Color) = (1, 0.93, 0.82, 1)
        _Forca ("Força", Float) = 0.38
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend One One
        Offset -2, -2
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Cor;
            float _Forca;
            float _LuzPostes;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv * 2 - 1;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float r = saturate(1 - dot(i.uv, i.uv));
                float luz = r * r * (0.35 + 0.65 * r);
                return float4(_Cor.rgb * luz * _Forca * _LuzPostes, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
