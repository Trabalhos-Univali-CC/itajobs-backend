using Itajobs_API.src.Models;

namespace Itajobs_API.src.DTO
{
    /// <summary>
    /// O que a API devolve de uma vaga. Leva o nome da empresa para o cliente nao
    /// precisar de uma segunda chamada.
    /// </summary>
    public class VagaDTO
    {
        public int Id { get; set; }

        public int IdEmpresa { get; set; }

        public string NomeEmpresa { get; set; } = string.Empty;

        public string Cargo { get; set; } = string.Empty;

        public string Descricao { get; set; } = string.Empty;

        /// <summary>Fixo. Os tres salarios <c>null</c> = "a combinar".</summary>
        public decimal? Salario { get; set; }

        public decimal? SalarioMinimo { get; set; }

        public decimal? SalarioMaximo { get; set; }

        public Modalidade? Modalidade { get; set; }

        public List<string> PalavrasChave { get; set; } = [];

        public TipoContrato TipoContrato { get; set; }

        public Jornada Jornada { get; set; }

        public string? Bairro { get; set; }

        public string? Requisitos { get; set; }

        /// <summary>
        /// <c>encerrada</c> se a empresa fechou a vaga ou se o prazo venceu (mesmo que a
        /// rotina de encerramento ainda nao tenha gravado).
        /// </summary>
        public StatusVaga Status { get; set; }

        public DateTime DataPublicacao { get; set; }

        /// <summary>Vencimento, em UTC (sai com "Z" no JSON).</summary>
        public DateTime ExpiraEm { get; set; }
    }
}
