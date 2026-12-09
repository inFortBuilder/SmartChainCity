// A luz dos postes no chão (o círculo iluminado pela luminária LED): um quad somado ao que já está desenhado, mais
// forte embaixo da luminária e caindo para a borda, alongado ao longo da rua (a ótica das luminárias de rua, tipo II).
// O _LuzPostes global (0 de dia, 1 à noite) vem do PostesLed.cs.
//
// Dois modos:
// - 0 (o asfalto): a malha da poça, com o uv da elipse e a força na cor do vértice (alfa; 0 fora da rua);
// - 1 (a calçada): a malha da própria calçada; a luz é a soma das elipses dos postes (_Centros, _Eixos, _N) no ponto
//   do mundo, então a borda é a da calçada de verdade.
//
// PREMISSAS: luz branca neutra de LED, 4000 K; queda suave (quadrática) até a borda do quad.
Shader "SmartChainCity/PocaDeLuz"
{
    Properties
    {
        _Cor ("Cor da luz", Color) = (1, 0.93, 0.82, 1)
        _Forca ("Força", Float) = 0.38
        _Modo ("Modo (0 poça, 1 calçada)", Float) = 0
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
            float _Modo;
            float _N;
            float4 _Centros[128];
            float4 _Eixos[128]; // (lado.x, lado.z) / semieixo ao longo da rua, (dir.x, dir.z) / semieixo para a rua

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float forca : TEXCOORD1; float3 mundo : TEXCOORD2; };

            float Queda(float2 uv)
            {
                float r = saturate(1 - dot(uv, uv));
                return r * r * (0.35 + 0.65 * r);
            }

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv * 2 - 1;
                o.forca = v.color.a;
                o.mundo = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float luz;
                if (_Modo < 0.5) luz = Queda(i.uv) * i.forca;
                else
                {
                    luz = 0;
                    for (int k = 0; k < 128; k++)
                    {
                        if (k >= (int)_N) break;
                        float2 d = i.mundo.xz - _Centros[k].xz;
                        luz += Queda(float2(dot(d, _Eixos[k].xy), dot(d, _Eixos[k].zw)));
                    }
                    luz = min(luz, 1.2);
                }
                return float4(_Cor.rgb * luz * _Forca * _LuzPostes, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
