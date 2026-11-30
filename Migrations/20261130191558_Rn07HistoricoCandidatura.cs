using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Itajobs_API.Migrations
{
    /// <inheritdoc />
    public partial class Rn07HistoricoCandidatura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "ck_candidatura_status",
                table: "candidatura",
                sql: "status IN ('Recebida', 'EmAnalise', 'Aprovada', 'Recusada', 'Retirada', 'Cancelada')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_candidatura_status",
                table: "candidatura");
        }
    }
}
