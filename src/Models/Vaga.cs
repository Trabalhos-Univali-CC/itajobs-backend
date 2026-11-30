using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Itajobs_API.src.Models
{
    /// <summary>
    /// Tabela <c>vaga</c>. Lado "*" da relacao com <see cref="UsuarioEmpresa"/>.
    /// </summary>
    public class Vaga
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("id_empresa")]
        public int IdEmpresa { get; set; }

        public UsuarioEmpresa Empresa { get; set; } = null!;

        [Required]
        [MaxLength(45)]
        [Column("cargo")]
        public string Cargo { get; set; } = string.Empty;

        [Required]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        // Remuneracao: tudo nulo ("a combinar"), so Salario (fixo) ou SalarioMinimo +
        // SalarioMaximo (faixa). O banco garante com CHECK; o VagaService explica o erro.

        /// <summary>Salario fixo.</summary>
        [Column("salario", TypeName = "decimal(10,2)")]
        public decimal? Salario { get; set; }

        [Column("salario_minimo", TypeName = "decimal(10,2)")]
        public decimal? SalarioMinimo { get; set; }

        [Column("salario_maximo", TypeName = "decimal(10,2)")]
        public decimal? SalarioMaximo { get; set; }

        [Column("modalidade")]
        public Modalidade? Modalidade { get; set; }

        [Column("tipo_contrato")]
        public TipoContrato TipoContrato { get; set; }

        [Column("jornada")]
        public Jornada Jornada { get; set; }

        /// <summary>Onde e o trabalho. Sem informar, vale o bairro da empresa.</summary>
        [MaxLength(100)]
        [Column("bairro")]
        public string? Bairro { get; set; }

        [Column("requisitos")]
        public string? Requisitos { get; set; }

        /// <summary>Vaga encerrada continua visivel, mas nao aceita candidatura.</summary>
        [Column("status")]
        public StatusVaga Status { get; set; } = StatusVaga.Aberta;

        /// <summary>Preenchida pelo banco (DEFAULT CURRENT_TIMESTAMP).</summary>
        [Column("data_publicacao")]
        public DateTime DataPublicacao { get; set; }

        /// <summary>
        /// Vencimento (UTC, <c>timestamptz</c>), calculado pela API na criacao a partir do
        /// prazo em dias. A partir dele a vaga conta como encerrada, mesmo antes da rotina
        /// de encerramento gravar o status. A edicao normal nao mexe nele.
        /// </summary>
        [Column("expira_em")]
        public DateTime ExpiraEm { get; set; }

        /// <summary>
        /// Controle de concorrencia otimista: e o <c>xmin</c> do Postgres (muda a cada
        /// UPDATE da linha). Se outra request alterou a vaga entre a leitura e a gravacao,
        /// o EF recusa salvar e a API responde 409, em vez de uma sobrescrever a outra
        /// (ex.: um PUT reabrindo a vaga que acabou de ser encerrada).
        /// </summary>
        [Timestamp]
        public uint Versao { get; set; }

        /// <summary>Venceu no instante <paramref name="agoraUtc"/> (inclusive).</summary>
        public bool VencidaEm(DateTime agoraUtc) => agoraUtc >= ExpiraEm;

        /// <summary>
        /// Status que vale para o mundo: encerrada se foi fechada OU se o prazo passou,
        /// mesmo que a rotina ainda nao tenha gravado.
        /// </summary>
        public StatusVaga StatusEm(DateTime agoraUtc) =>
            Status == StatusVaga.Aberta && !VencidaEm(agoraUtc) ? StatusVaga.Aberta : StatusVaga.Encerrada;

        public List<Candidatura> Candidaturas { get; set; } = [];

        public List<VagaPalavraChave> PalavrasChave { get; set; } = [];
    }
}
