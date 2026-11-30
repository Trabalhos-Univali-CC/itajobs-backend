using System.ComponentModel.DataAnnotations.Schema;

namespace Itajobs_API.src.Models
{
    /// <summary>
    /// Tabela <c>curriculo_acesso</c>: cada leitura de curriculo feita por uma empresa
    /// (US13). Guarda so o necessario para auditoria: quem, de quem, o que e quando.
    /// Nunca o conteudo do curriculo.
    /// </summary>
    /// <remarks>
    /// Liga ao candidato (e nao so ao curriculo) para o historico sobreviver a exclusao
    /// do curriculo: <c>id_curriculo</c> vira NULL e o registro fica. Some junto com a
    /// conta do candidato ou da empresa (ON DELETE CASCADE), por ser dado pessoal.
    /// </remarks>
    public class CurriculoAcesso
    {
        [Column("id")]
        public long Id { get; set; }

        [Column("id_candidato")]
        public int IdCandidato { get; set; }

        /// <summary>NULL depois que o candidato apaga o curriculo.</summary>
        [Column("id_curriculo")]
        public int? IdCurriculo { get; set; }

        [Column("id_empresa")]
        public int IdEmpresa { get; set; }

        public UsuarioEmpresa Empresa { get; set; } = null!;

        [Column("tipo")]
        public TipoAcessoCurriculo Tipo { get; set; }

        /// <summary>UTC (<c>timestamptz</c>), preenchido pelo banco.</summary>
        [Column("acessado_em")]
        public DateTime AcessadoEm { get; set; }
    }
}
