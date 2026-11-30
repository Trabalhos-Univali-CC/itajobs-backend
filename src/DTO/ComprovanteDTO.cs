using Itajobs_API.src.Models;

namespace Itajobs_API.src.DTO
{
    /// <summary>Dados do comprovante de localizacao, sem o arquivo.</summary>
    public class ComprovanteDTO
    {
        public string Nome { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;

        public int Tamanho { get; set; }

        /// <summary>UTC.</summary>
        public DateTime EnviadoEm { get; set; }

        /// <summary><c>emAnalise</c>, <c>aprovado</c> ou <c>recusado</c>.</summary>
        public StatusComprovante Status { get; set; }

        /// <summary>UTC.</summary>
        public DateTime? AnalisadoEm { get; set; }
    }
}
