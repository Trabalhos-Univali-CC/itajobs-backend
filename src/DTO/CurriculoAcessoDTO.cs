using Itajobs_API.src.Models;

namespace Itajobs_API.src.DTO
{
    /// <summary>Uma leitura do curriculo por uma empresa, para o titular ver (US13).</summary>
    public class CurriculoAcessoDTO
    {
        public int IdEmpresa { get; set; }

        public string NomeEmpresa { get; set; } = string.Empty;

        /// <summary><c>consulta</c>, <c>foto</c> ou <c>pdf</c>.</summary>
        public TipoAcessoCurriculo Tipo { get; set; }

        /// <summary>UTC.</summary>
        public DateTime AcessadoEm { get; set; }
    }
}
