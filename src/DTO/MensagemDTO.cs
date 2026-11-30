using System.ComponentModel.DataAnnotations;
using Itajobs_API.src.Models;

namespace Itajobs_API.src.DTO
{
    /// <summary>Corpo do <c>POST /api/candidato/{id}/mensagens</c>.</summary>
    public class MensagemCreateDTO
    {
        [Required(ErrorMessage = "Assunto e obrigatorio.")]
        [StringLength(150, MinimumLength = 3, ErrorMessage = "Assunto vai de 3 a 150 caracteres.")]
        public string Assunto { get; set; } = string.Empty;

        [Required(ErrorMessage = "Mensagem e obrigatoria.")]
        [StringLength(5000, MinimumLength = 10, ErrorMessage = "Mensagem vai de 10 a 5000 caracteres.")]
        public string Mensagem { get; set; } = string.Empty;

        /// <summary>
        /// Opcional. Um identificador gerado pelo cliente para este envio (ex.: um UUID).
        /// Repetir a request com a mesma chave nao duplica a mensagem.
        /// </summary>
        [StringLength(100, MinimumLength = 8, ErrorMessage = "ChaveIdempotencia vai de 8 a 100 caracteres.")]
        public string? ChaveIdempotencia { get; set; }
    }

    /// <summary>Uma mensagem enviada e o resultado do envio.</summary>
    public class MensagemDTO
    {
        public int Id { get; set; }

        public int IdEmpresa { get; set; }

        public int IdCandidato { get; set; }

        public string NomeCandidato { get; set; } = string.Empty;

        public string Assunto { get; set; } = string.Empty;

        public string Mensagem { get; set; } = string.Empty;

        /// <summary><c>pendente</c>, <c>enviada</c> ou <c>falhou</c>.</summary>
        public StatusMensagem Status { get; set; }

        public int Tentativas { get; set; }

        /// <summary>UTC.</summary>
        public DateTime CriadaEm { get; set; }

        /// <summary>UTC. Preenchida quando o servidor de e-mail aceitou.</summary>
        public DateTime? EnviadaEm { get; set; }
    }
}
