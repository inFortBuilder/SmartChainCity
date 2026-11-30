// JSON mínimo para as respostas dos serviços (o JsonUtility do Unity só lê classes fixas, e as respostas têm listas
// e objetos de forma livre). Lê para Dictionary<string, object>, List<object>, string, double, bool e null; escreve
// esses mesmos tipos (e int, long, float).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SmartChainCity.Servicos
{
    public static class Json
    {
        public static object Ler(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return null;
            var i = 0;
            var v = Valor(texto, ref i);
            return v;
        }

        static void Espaco(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        static object Valor(string s, ref int i)
        {
            Espaco(s, ref i);
            if (i >= s.Length) return null;
            switch (s[i])
            {
                case '{':
                {
                    var d = new Dictionary<string, object>();
                    i++;
                    Espaco(s, ref i);
                    if (s[i] == '}') { i++; return d; }
                    while (true)
                    {
                        Espaco(s, ref i);
                        var k = Texto(s, ref i);
                        Espaco(s, ref i);
                        i++; // ':'
                        d[k] = Valor(s, ref i);
                        Espaco(s, ref i);
                        if (s[i] == ',') { i++; continue; }
                        i++; // '}'
                        return d;
                    }
                }
                case '[':
                {
                    var l = new List<object>();
                    i++;
                    Espaco(s, ref i);
                    if (s[i] == ']') { i++; return l; }
                    while (true)
                    {
                        l.Add(Valor(s, ref i));
                        Espaco(s, ref i);
                        if (s[i] == ',') { i++; continue; }
                        i++; // ']'
                        return l;
                    }
                }
                case '"':
                    return Texto(s, ref i);
                case 't':
                    i += 4;
                    return true;
                case 'f':
                    i += 5;
                    return false;
                case 'n':
                    i += 4;
                    return null;
                default:
                {
                    var ini = i;
                    while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                    return double.Parse(s.Substring(ini, i - ini), CultureInfo.InvariantCulture);
                }
            }
        }

        static string Texto(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // '"'
            while (i < s.Length && s[i] != '"')
            {
                var c = s[i++];
                if (c != '\\') { sb.Append(c); continue; }
                var e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            i++; // '"'
            return sb.ToString();
        }

        public static string Escrever(object v)
        {
            var sb = new StringBuilder();
            Escrever(sb, v);
            return sb.ToString();
        }

        static void Escrever(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case string s:
                    sb.Append('"');
                    foreach (var c in s)
                    {
                        if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                        else if (c == '\n') sb.Append("\\n");
                        else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                    }
                    sb.Append('"');
                    break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case IDictionary d:
                {
                    sb.Append('{');
                    var primeiro = true;
                    foreach (DictionaryEntry e in d)
                    {
                        if (!primeiro) sb.Append(',');
                        primeiro = false;
                        Escrever(sb, e.Key.ToString());
                        sb.Append(':');
                        Escrever(sb, e.Value);
                    }
                    sb.Append('}');
                    break;
                }
                case IEnumerable l:
                {
                    sb.Append('[');
                    var primeiro = true;
                    foreach (var x in l)
                    {
                        if (!primeiro) sb.Append(',');
                        primeiro = false;
                        Escrever(sb, x);
                    }
                    sb.Append(']');
                    break;
                }
                case float f: sb.Append(f.ToString(CultureInfo.InvariantCulture)); break;
                case double d2: sb.Append(d2.ToString(CultureInfo.InvariantCulture)); break;
                default: sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); break;
            }
        }

        // ------------------------------------------------------------ leitura com caminho

        /// <summary>O valor no caminho ("avatars.0.name"), ou null.</summary>
        public static object Em(object raiz, string caminho)
        {
            var v = raiz;
            foreach (var parte in caminho.Split('.'))
            {
                if (v is Dictionary<string, object> d) v = d.TryGetValue(parte, out var x) ? x : null;
                else if (v is List<object> l && int.TryParse(parte, out var k)) v = k >= 0 && k < l.Count ? l[k] : null;
                else return null;
            }
            return v;
        }

        public static string Texto(object raiz, string caminho, string padrao = "") => Em(raiz, caminho) is object v ? Convert.ToString(v, CultureInfo.InvariantCulture) : padrao;

        public static double Numero(object raiz, string caminho, double padrao = 0) => Em(raiz, caminho) switch
        {
            double d => d,
            long l => l,
            int i => i,
            string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) => p,
            _ => padrao,
        };

        public static List<object> Lista(object raiz, string caminho) => Em(raiz, caminho) as List<object> ?? new List<object>();
    }
}
