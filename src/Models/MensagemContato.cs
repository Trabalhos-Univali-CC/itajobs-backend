using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Itajobs_API.src.Models
{
    /// <summary>
    /// Tabela <c>mensagem_contato</c>: mensagem de uma empresa a um candidato (RF13,
    /// RN12, US14) e o resultado do envio por e-mail. Serve de auditoria.
    /// </summary>
    public class MensagemContato
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("id_empresa")]
        public int IdEmpresa { get; set; }

        public UsuarioEmpresa Empresa { get; set; } = null!;

        [Column("id_candidato")]
        public int IdCandidato { get; set; }

        public UsuarioCandidato Candidato { get; set; } = null!;

        [Required]
        [MaxLength(150)]
        [Column("assunto")]
        public string Assunto { get; set; } = string.Empty;

        [Required]
        [Column("corpo")]
        public string Corpo { get; set; } = string.Empty;

        [Column("status")]
        public StatusMensagem Status { get; set; } = StatusMensagem.Pendente;

        /// <summary>Quantas vezes o envio foi tentado.</summary>
        [Column("tentativas")]
        public int Tentativas { get; set; }

        /// <summary>
        /// Opcional, gerada pelo cliente. Repetir o envio com a mesma chave nao cria
        /// outra mensagem: devolve a ja enviada ou tenta de novo a que falhou.
        /// Unica por empresa.
        /// </summary>
        [MaxLength(100)]
        [Column("chave_idempotencia")]
        public string? ChaveIdempotencia { get; set; }

        /// <summary>UTC, preenchido pelo banco.</summary>
        [Column("criada_em")]
        public DateTime CriadaEm { get; set; }

        /// <summary>UTC. Quando o servidor de e-mail aceitou a mensagem.</summary>
        [Column("enviada_em")]
        public DateTime? EnviadaEm { get; set; }
    }
}
