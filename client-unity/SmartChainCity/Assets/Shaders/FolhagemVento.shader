// As plantas das casas modulares (Obra/CasaModular.cs), feitas de recortes de folhas: o vento move a planta toda e faz cada
// folha tremer. Os dados vêm por vértice do tools/scc-builder/src/casa/folhagem.js:
// - a normal da copa (não a do recorte), igual dos dois lados: a luz corre pela planta como por um volume;
// - a cor: a sombra de dentro da copa e a variação entre as folhas;
// - TEXCOORD1: quanto balança com a planta (0 no pé), quanto treme com a folha (0 no talo) e a fase da folha.
//
// A conta do vento é a mesma do editor (VENTO_GLSL em folhagem.js): quem mudar uma muda a outra. O jogo pode mudar a força
// com o global _ForcaVento (0 = a do material).
//
// PREMISSAS: uma brisa (até 32 cm no topo de uma árvore de 5 m); a luz que atravessa a folha contra o sol.
Shader "SmartChainCity/FolhagemVento"
{
    Properties
    {
        [MainTexture] _BaseMap ("Folhas (alfa = recorte)", 2D) = "white" {}
        [MainColor] _BaseColor ("Cor", Color) = (1, 1, 1, 1)
        _Cutoff ("Corte do alfa", Range(0, 1)) = 0.4
        _Vento ("Força do vento", Range(0, 3)) = 1
        _Ambiente ("Luz do céu na sombra", Range(1, 3)) = 1.9
        _Atravessa ("Luz que atravessa a folha", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half _Vento;
            half _Ambiente;
            half _Atravessa;
        CBUFFER_END
        float _ForcaVento;
        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        struct Entrada
        {
            float4 pos : POSITION;
            float3 nor : NORMAL;
            half4 cor : COLOR;
            float2 uv : TEXCOORD0;
            float3 vento : TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float3 ComVento(float3 p, float3 n, float3 v)
        {
            float forca = _ForcaVento > 0 ? _ForcaVento : _Vento;
            float ao = dot(p.xz, float2(0.13, 0.09));
            float rajada = 0.45 + 0.4 * sin(_Time.y * 0.8 + ao) + 0.15 * sin(_Time.y * 2.3 + ao * 2.7);
            p.xz += float2(0.8, 0.6) * (rajada * v.x * 0.32 * forca);
            float t = _Time.y * (4.0 + 2.5 * v.z) + v.z * 6.2832;
            return p + (n * sin(t) + float3(0, 0.6, 0) * sin(t * 0.7 + 1.0)) * (v.y * (0.012 + 0.028 * rajada) * forca);
        }

        half4 Folha(float2 uv)
        {
            half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
            clip(c.a - _Cutoff);
            return c;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Meio
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 mundo : TEXCOORD1;
                half3 nor : TEXCOORD2;
                half3 cor : TEXCOORD3;
                half neblina : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Meio vert(Entrada e)
            {
                Meio o = (Meio)0;
                UNITY_SETUP_INSTANCE_ID(e);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.nor = TransformObjectToWorldNormal(e.nor);
                o.mundo = ComVento(TransformObjectToWorld(e.pos.xyz), o.nor, e.vento);
                o.pos = TransformWorldToHClip(o.mundo);
                o.uv = TRANSFORM_TEX(e.uv, _BaseMap);
                o.cor = e.cor.rgb;
                o.neblina = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 frag(Meio i) : SV_Target
            {
                half3 albedo = Folha(i.uv).rgb * i.cor;
                InputData d = (InputData)0;
                d.positionWS = i.mundo;
                d.positionCS = i.pos;
                d.normalWS = normalize(i.nor);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.mundo);
                d.shadowCoord = TransformWorldToShadowCoord(i.mundo);
                d.fogCoord = i.neblina;
                // Entre as folhas a luz do céu se espalha: só com a da normal, o lado da sombra ficaria preto.
                d.bakedGI = SampleSH(lerp(d.normalWS, half3(0, 1, 0), 0.5)) * _Ambiente;
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.pos);
                d.shadowMask = half4(1, 1, 1, 1);
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.occlusion = 1;
                s.alpha = 1;
                half4 c = UniversalFragmentBlinnPhong(d, s);
                // Contra o sol, a folha acende: a luz passa por ela, mais amarela.
                Light sol = GetMainLight(d.shadowCoord);
                half contra = pow(saturate(dot(-d.viewDirectionWS, sol.direction)), 3) + 0.3 * (1 - saturate(dot(d.normalWS, sol.direction)));
                c.rgb += albedo * half3(1, 0.95, 0.55) * sol.color * (contra * _Atravessa * sol.shadowAttenuation * sol.distanceAttenuation);
                c.rgb = MixFog(c.rgb, InitializeInputDataFog(float4(i.mundo, 1), i.neblina));
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Meio { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            Meio vert(Entrada e)
            {
                Meio o;
                UNITY_SETUP_INSTANCE_ID(e);
                float3 n = TransformObjectToWorldNormal(e.nor);
                float3 p = ComVento(TransformObjectToWorld(e.pos.xyz), n, e.vento);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 luz = normalize(_LightPosition - p);
                #else
                float3 luz = _LightDirection;
                #endif
                o.pos = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, n, luz)));
                o.uv = TRANSFORM_TEX(e.uv, _BaseMap);
                return o;
            }

            half4 frag(Meio i) : SV_Target { Folha(i.uv); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Meio { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Meio vert(Entrada e)
            {
                Meio o = (Meio)0;
                UNITY_SETUP_INSTANCE_ID(e);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = TransformWorldToHClip(ComVento(TransformObjectToWorld(e.pos.xyz), TransformObjectToWorldNormal(e.nor), e.vento));
                o.uv = TRANSFORM_TEX(e.uv, _BaseMap);
                return o;
            }

            half frag(Meio i) : SV_Target { Folha(i.uv); return i.pos.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Meio { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 nor : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Meio vert(Entrada e)
            {
                Meio o = (Meio)0;
                UNITY_SETUP_INSTANCE_ID(e);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.nor = TransformObjectToWorldNormal(e.nor);
                o.pos = TransformWorldToHClip(ComVento(TransformObjectToWorld(e.pos.xyz), o.nor, e.vento));
                o.uv = TRANSFORM_TEX(e.uv, _BaseMap);
                return o;
            }

            half4 frag(Meio i) : SV_Target { Folha(i.uv); return half4(NormalizeNormalPerPixel(i.nor), 0); }
            ENDHLSL
        }
    }
    Fallback Off
}
