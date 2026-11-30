using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Itajobs_API.Migrations
{
    /// <summary>
    /// Etapa 2 do vencimento das vagas: depois de conferido o preenchimento feito em
    /// <see cref="PrazoVisibilidadeMensagens"/>, <c>expira_em</c> vira obrigatorio.
    /// Sem DEFAULT de proposito: se sobrar vaga sem vencimento, o SET NOT NULL falha e
    /// a migration para, em vez de inventar uma data.
    /// </summary>
    public partial class VagaExpiraEmObrigatorio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE vaga ALTER COLUMN expira_em SET NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE vaga ALTER COLUMN expira_em DROP NOT NULL;");
        }
    }
}
