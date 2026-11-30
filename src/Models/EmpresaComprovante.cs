using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Itajobs_API.src.Models
{
    /// <summary>
    /// Tabela <c>empresa_comprovante</c>: o comprovante de localizacao da empresa (RF02,
    /// RN11). Um por empresa (a chave e o <c>id_empresa</c>); enviar de novo substitui.
    /// So a propria empresa le o arquivo.
    /// </summary>
    public class EmpresaComprovante
    {
        [Column("id_empresa")]
        public int IdEmpresa { get; set; }

        [Required]
        [MaxLength(255)]
        [Column("nome")]
        public string Nome { get; set; } = string.Empty;

        /// <summary>application/pdf, image/jpeg ou image/png (conferido pelo conteudo).</summary>
        [Required]
        [MaxLength(100)]
        [Column("content_type")]
        public string ContentType { get; set; } = string.Empty;

        [Column("tamanho")]
        public int Tamanho { get; set; }

        [Column("conteudo")]
        public byte[] Conteudo { get; set; } = [];

        /// <summary>UTC.</summary>
        [Column("enviado_em")]
        public DateTime EnviadoEm { get; set; }

        /// <summary>Todo envio volta para "em analise". A aprovacao e manual.</summary>
        [Column("status")]
        public StatusComprovante Status { get; set; } = StatusComprovante.EmAnalise;

        /// <summary>UTC. Quando foi aprovado ou recusado.</summary>
        [Column("analisado_em")]
        public DateTime? AnalisadoEm { get; set; }
    }
}
