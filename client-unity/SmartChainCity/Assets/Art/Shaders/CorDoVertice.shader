// Sem luz, com a cor do vértice vezes a cor do material: as linhas e o preenchimento dos lotes de Pittsburg e o
// contorno do lote escolhido (como o LineBasicMaterial com vertexColors do mapa web). Sem a tag de pipeline, o URP
// desenha o passe como "SRPDefaultUnlit".
Shader "SmartChainCity/CorDoVertice"
{
    Properties
    {
        _Color ("Cor", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Origem", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destino", Float) = 0
        [Enum(Off, 0, On, 1)] _ZWrite ("Escreve profundidade", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Faces", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color * _Color; return o; }
            fixed4 frag (v2f i) : SV_Target { return i.color; }
            ENDCG
        }
    }
}
