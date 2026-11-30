// MessagePack mínimo para o protocolo do Colyseus (o chat do bairro): escreve mapas, textos, números, booleanos e
// null; lê também listas e os formatos de número da especificação. Os textos do protocolo (o tipo da mensagem) usam
// o mesmo formato de string do MessagePack (fixstr, str8, str16, str32).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SmartChainCity.Servicos
{
    public static class MsgPack
    {
        public static void Escrever(Stream s, object v)
        {
            switch (v)
            {
                case null: s.WriteByte(0xc0); break;
                case bool b: s.WriteByte(b ? (byte)0xc3 : (byte)0xc2); break;
                case string t: Texto(s, t); break;
                case int i: Inteiro(s, i); break;
                case long l: Inteiro(s, l); break;
                case float f:
                {
                    s.WriteByte(0xca);
                    var b = BitConverter.GetBytes(f);
                    if (BitConverter.IsLittleEndian) Array.Reverse(b);
                    s.Write(b, 0, 4);
                    break;
                }
                case double d:
                {
                    if (Math.Abs(d % 1) < 1e-12 && Math.Abs(d) < 1e15) { Inteiro(s, (long)d); break; }
                    s.WriteByte(0xcb);
                    var b = BitConverter.GetBytes(d);
                    if (BitConverter.IsLittleEndian) Array.Reverse(b);
                    s.Write(b, 0, 8);
                    break;
                }
                case IDictionary m:
                {
                    if (m.Count < 16) s.WriteByte((byte)(0x80 | m.Count));
                    else { s.WriteByte(0xde); s.WriteByte((byte)(m.Count >> 8)); s.WriteByte((byte)m.Count); }
                    foreach (DictionaryEntry e in m)
                    {
                        Escrever(s, e.Key.ToString());
                        Escrever(s, e.Value);
                    }
                    break;
                }
                case IList l:
                {
                    if (l.Count < 16) s.WriteByte((byte)(0x90 | l.Count));
                    else { s.WriteByte(0xdc); s.WriteByte((byte)(l.Count >> 8)); s.WriteByte((byte)l.Count); }
                    foreach (var x in l) Escrever(s, x);
                    break;
                }
                default: Texto(s, v.ToString()); break;
            }
        }

        public static void Texto(Stream s, string t)
        {
            var b = Encoding.UTF8.GetBytes(t);
            if (b.Length < 32) s.WriteByte((byte)(0xa0 | b.Length));
            else if (b.Length < 256) { s.WriteByte(0xd9); s.WriteByte((byte)b.Length); }
            else if (b.Length < 65536) { s.WriteByte(0xda); s.WriteByte((byte)(b.Length >> 8)); s.WriteByte((byte)b.Length); }
            else { s.WriteByte(0xdb); for (var k = 3; k >= 0; k--) s.WriteByte((byte)(b.Length >> (8 * k))); }
            s.Write(b, 0, b.Length);
        }

        static void Inteiro(Stream s, long v)
        {
            if (v >= 0 && v < 128) s.WriteByte((byte)v);
            else if (v < 0 && v >= -32) s.WriteByte((byte)(0xe0 | (v + 32)));
            else
            {
                s.WriteByte(0xd3);
                for (var k = 7; k >= 0; k--) s.WriteByte((byte)(v >> (8 * k)));
            }
        }

        /// <summary>O primeiro byte em `i` é de texto (fixstr, str8, str16, str32)?</summary>
        public static bool EhTexto(byte[] b, int i) => i < b.Length && ((b[i] & 0xe0) == 0xa0 || b[i] == 0xd9 || b[i] == 0xda || b[i] == 0xdb);

        public static object Ler(byte[] b, ref int i)
        {
            var c = b[i++];
            if (c <= 0x7f) return (long)c;
            if (c >= 0xe0) return (long)(sbyte)c;
            if ((c & 0xf0) == 0x80) return Mapa(b, ref i, c & 0x0f);
            if ((c & 0xf0) == 0x90) return Lista(b, ref i, c & 0x0f);
            if ((c & 0xe0) == 0xa0) return Utf8(b, ref i, c & 0x1f);
            switch (c)
            {
                case 0xc0: return null;
                case 0xc2: return false;
                case 0xc3: return true;
                case 0xc4: { var n = b[i++]; var r = new byte[n]; Array.Copy(b, i, r, 0, n); i += n; return r; }
                case 0xc5: { var n = (int)U(b, ref i, 2); var r = new byte[n]; Array.Copy(b, i, r, 0, n); i += n; return r; }
                case 0xca: { var x = new byte[4]; Array.Copy(b, i, x, 0, 4); i += 4; if (BitConverter.IsLittleEndian) Array.Reverse(x); return (double)BitConverter.ToSingle(x, 0); }
                case 0xcb: { var x = new byte[8]; Array.Copy(b, i, x, 0, 8); i += 8; if (BitConverter.IsLittleEndian) Array.Reverse(x); return BitConverter.ToDouble(x, 0); }
                case 0xcc: return (long)U(b, ref i, 1);
                case 0xcd: return (long)U(b, ref i, 2);
                case 0xce: return (long)U(b, ref i, 4);
                case 0xcf: return (long)U(b, ref i, 8);
                case 0xd0: return (long)(sbyte)U(b, ref i, 1);
                case 0xd1: return (long)(short)U(b, ref i, 2);
                case 0xd2: return (long)(int)U(b, ref i, 4);
                case 0xd3: return (long)U(b, ref i, 8);
                case 0xd9: return Utf8(b, ref i, (int)U(b, ref i, 1));
                case 0xda: return Utf8(b, ref i, (int)U(b, ref i, 2));
                case 0xdb: return Utf8(b, ref i, (int)U(b, ref i, 4));
                case 0xdc: return Lista(b, ref i, (int)U(b, ref i, 2));
                case 0xdd: return Lista(b, ref i, (int)U(b, ref i, 4));
                case 0xde: return Mapa(b, ref i, (int)U(b, ref i, 2));
                case 0xdf: return Mapa(b, ref i, (int)U(b, ref i, 4));
                default: throw new FormatException($"MessagePack: tipo 0x{c:x2} não lido");
            }
        }

        static ulong U(byte[] b, ref int i, int n)
        {
            ulong v = 0;
            for (var k = 0; k < n; k++) v = (v << 8) | b[i++];
            return v;
        }

        static string Utf8(byte[] b, ref int i, int n)
        {
            var t = Encoding.UTF8.GetString(b, i, n);
            i += n;
            return t;
        }

        static Dictionary<string, object> Mapa(byte[] b, ref int i, int n)
        {
            var d = new Dictionary<string, object>();
            for (var k = 0; k < n; k++)
            {
                var chave = Ler(b, ref i);
                d[Convert.ToString(chave)] = Ler(b, ref i);
            }
            return d;
        }

        static List<object> Lista(byte[] b, ref int i, int n)
        {
            var l = new List<object>(n);
            for (var k = 0; k < n; k++) l.Add(Ler(b, ref i));
            return l;
        }
    }
}
