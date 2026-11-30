// Números no formato brasileiro (1.234,50). No navegador (WebGL) os dados de cultura podem não vir no build: aí vale
// um formato com o mesmo ponto e a mesma vírgula.
using System.Globalization;

namespace SmartChainCity.Servicos
{
    public static class Formato
    {
        public static readonly CultureInfo Br = Criar();

        static CultureInfo Criar()
        {
            try { return new CultureInfo("pt-BR"); }
            catch (CultureNotFoundException)
            {
                var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                c.NumberFormat.NumberDecimalSeparator = ",";
                c.NumberFormat.NumberGroupSeparator = ".";
                return c;
            }
        }
    }
}
