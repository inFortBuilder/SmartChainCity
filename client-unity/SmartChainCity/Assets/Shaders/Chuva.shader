// As gotas da chuva (partículas esticadas na direção da queda): um risco fino, mais forte no meio, com a cor e o alfa
// do vértice (o sistema de partículas do CeuCidade.cs dá a cor da luz do momento).
Shader "SmartChainCity/Chuva"
{
    Properties
    {
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float meio = 1 - abs(i.uv.x * 2 - 1);
                float ponta = smoothstep(0, 0.35, i.uv.y) * smoothstep(1, 0.65, i.uv.y);
                return float4(i.color.rgb, i.color.a * meio * ponta);
            }
            ENDCG
        }
    }
    Fallback Off
}
