// O céu do street view (skybox procedural): o degradê do zênite ao horizonte, o sol com o halo, as nuvens passando
// (ruído fractal projetado num teto plano, levado pelo vento), a lua com a fase de verdade e o céu estrelado com a
// Via Láctea. As cores e a cobertura vêm do CeuCidade.cs, que acompanha a hora e o tempo (sol, nublado, chuva).
//
// PREMISSAS: lua com 2° de diâmetro (a de verdade tem 0,5°; maior para ser vista na tela do jogo), iluminada pelo
// lado direito quando crescente (hemisfério norte, como em Pittsburg); estrelas em duas camadas (muitas fracas e
// poucas fortes), cintilando; nuvens num teto plano, somem perto do horizonte.
Shader "SmartChainCity/Ceu"
{
    Properties
    {
        _CorZenite ("Zênite", Color) = (0.2, 0.42, 0.8, 1)
        _CorHorizonte ("Horizonte", Color) = (0.72, 0.83, 0.94, 1)
        _CorChao ("Abaixo do horizonte", Color) = (0.35, 0.37, 0.4, 1)
        _DirSol ("Direção do sol", Vector) = (0, 1, 0, 0)
        _CorSol ("Cor do sol", Color) = (1, 0.95, 0.85, 1)
        _DirLua ("Direção da lua", Vector) = (0, -1, 0, 0)
        _FaseLua ("Fase da lua (0 nova, 0,5 cheia)", Range(0, 1)) = 0.5
        _Estrelas ("Estrelas", Range(0, 1)) = 0
        _Cobertura ("Cobertura de nuvens", Range(0, 1)) = 0.35
        _Escuridao ("Nuvens carregadas", Range(0, 1)) = 0
        _CorNuvem ("Nuvem (lado do sol)", Color) = (1, 1, 1, 1)
        _CorSombra ("Nuvem (sombra)", Color) = (0.62, 0.66, 0.74, 1)
        _Vento ("Deslocamento das nuvens", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _CorZenite, _CorHorizonte, _CorChao, _CorSol, _CorNuvem, _CorSombra;
            float4 _DirSol, _DirLua, _Vento;
            float _FaseLua, _Estrelas, _Cobertura, _Escuridao;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            // Hashes sem seno (estáveis no WebGL).
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float3 Hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            float Ruido(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float s = 0, a = 0.5;
                for (int k = 0; k < 5; k++)
                {
                    s += a * Ruido(p);
                    p = p * 2.03 + float2(17.1, 9.7);
                    a *= 0.5;
                }
                return s / 0.97;
            }

            // Uma camada de estrelas: uma por célula (das que passam no sorteio), num ponto sorteado dentro dela.
            float Estrelas(float3 d, float escala, float limiar, float tamanho)
            {
                float3 p = d * escala;
                float3 c = floor(p);
                float3 h = Hash33(c);
                if (h.x < limiar) return 0;
                float3 centro = c + 0.2 + 0.6 * Hash33(c + 7.3);
                float dist = length(p - centro);
                float brilho = (h.x - limiar) / (1 - limiar);
                float cintila = 0.75 + 0.25 * sin(_Time.y * (2.0 + h.y * 5.0) + h.z * 60.0);
                return smoothstep(tamanho, 0, dist) * (0.35 + 1.65 * brilho * brilho) * cintila;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 sol = normalize(_DirSol.xyz);
                float3 lua = normalize(_DirLua.xyz);
                float alto = d.y;

                // Degradê do céu; abaixo do horizonte, o tom do chão distante.
                float3 cor = lerp(_CorHorizonte.rgb, _CorZenite.rgb, pow(saturate(alto), 0.45));
                cor = lerp(cor, _CorChao.rgb, saturate(-alto * 4));

                // Estrelas e a Via Láctea (só acima do horizonte, somem na névoa do horizonte).
                float acima = smoothstep(-0.02, 0.18, alto);
                if (_Estrelas > 0.001)
                {
                    float s = Estrelas(d, 260, 0.93, 0.2) * 1.6 + Estrelas(d, 90, 0.975, 0.16) * 4.5;
                    float3 tom = lerp(float3(0.75, 0.85, 1.0), float3(1.0, 0.88, 0.72), Hash33(floor(d * 90)).y);
                    float banda = exp(-pow(dot(d, normalize(float3(0.35, 0.45, 0.82))) * 5.0, 2));
                    float via = banda * Fbm(float2(atan2(d.z, d.x) * 6.0, d.y * 9.0)) * 0.09;
                    cor += (s * tom + via * float3(0.75, 0.8, 1.0)) * _Estrelas * acima;
                }

                // O sol: disco, halo largo e o brilho em volta (o halo some com o sol abaixo do horizonte).
                float cs = dot(d, sol);
                float acimaSol = smoothstep(-0.12, 0.02, sol.y);
                float halo = (pow(saturate(cs), 10) * 0.35 + pow(saturate(cs), 90) * 0.6) * acimaSol;
                float disco = smoothstep(0.99955, 0.9998, cs) * acimaSol;

                // A lua: um disco com relevo (mares escuros) e a parte iluminada pela fase.
                float3 corLua = 0;
                float discoLua = 0;
                float cl = dot(d, lua);
                if (cl > 0.995)
                {
                    float3 dir = normalize(cross(float3(0, 1, 0), lua));
                    float3 cima = cross(lua, dir);
                    const float raio = 0.0175;
                    float2 p = float2(dot(d, dir), dot(d, cima)) / raio;
                    float r2 = dot(p, p);
                    if (r2 < 1.1)
                    {
                        float3 n = float3(p, sqrt(saturate(1 - r2)));
                        float fi = _FaseLua * 6.2831853;
                        // z aponta para quem olha: nova (0) com a luz atrás, cheia (0,5) de frente, crescente pela direita.
                        float3 luz = float3(sin(fi), 0, -cos(fi));
                        float iluminada = smoothstep(-0.04, 0.12, dot(n, luz));
                        float mares = 0.72 + 0.28 * smoothstep(0.35, 0.65, Fbm(p * 2.2 + 3.1));
                        discoLua = smoothstep(1.0, 0.92, r2);
                        corLua = float3(0.96, 0.94, 0.86) * (iluminada * mares * 2.2 + 0.025) * discoLua;
                    }
                }
                float cheia = 0.5 - 0.5 * cos(_FaseLua * 6.2831853);
                float acimaLua = smoothstep(-0.05, 0.05, lua.y);
                float haloLua = pow(saturate(cl), 260) * 0.25 * cheia * acimaLua;

                // Nuvens: num teto plano, levadas pelo vento; o lado do sol mais claro e a base mais escura.
                float nuvem = 0;
                float3 corNuvem = 0;
                if (alto > 0)
                {
                    float2 uv = d.xz / (alto + 0.08) * 0.55 + _Vento.xy;
                    float n = Fbm(uv);
                    float limiar = lerp(0.78, 0.22, _Cobertura);
                    nuvem = smoothstep(limiar, limiar + 0.22, n) * smoothstep(0.0, 0.14, alto);
                    float n2 = Fbm(uv + sol.xz * 0.06);
                    float luzN = saturate((n - n2) * 5 + 0.55);
                    float grossa = saturate((n - limiar) * 2.5);
                    corNuvem = lerp(_CorSombra.rgb, _CorNuvem.rgb, luzN * (1 - 0.6 * grossa));
                    corNuvem *= lerp(1, 0.45, _Escuridao * grossa);
                    // A borda prateada contra o sol.
                    corNuvem += _CorSol.rgb * pow(saturate(cs), 12) * (1 - grossa) * 0.6 * acimaSol;
                }

                cor += corLua * (1 - nuvem);
                cor += (halo * _CorSol.rgb + haloLua * float3(0.7, 0.75, 0.9)) * (1 - nuvem * 0.7);
                cor += disco * _CorSol.rgb * 18 * (1 - nuvem);
                cor = lerp(cor, corNuvem, nuvem);
                return float4(cor, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
