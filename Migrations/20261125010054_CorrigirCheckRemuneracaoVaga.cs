using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Itajobs_API.Migrations
{
    /// <inheritdoc />
    public partial class CorrigirCheckRemuneracaoVaga : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_vaga_remuneracao",
                table: "vaga");

            migrationBuilder.AddCheckConstraint(
                name: "ck_vaga_remuneracao",
                table: "vaga",
                sql: "(salario IS NULL AND salario_minimo IS NULL AND salario_maximo IS NULL) OR (salario IS NOT NULL AND salario > 0 AND salario_minimo IS NULL AND salario_maximo IS NULL) OR (salario IS NULL AND salario_minimo IS NOT NULL AND salario_maximo IS NOT NULL AND salario_minimo > 0 AND salario_maximo >= salario_minimo)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_vaga_remuneracao",
                table: "vaga");

            migrationBuilder.AddCheckConstraint(
                name: "ck_vaga_remuneracao",
                table: "vaga",
                sql: "(salario IS NULL AND salario_minimo IS NULL AND salario_maximo IS NULL) OR (salario > 0 AND salario_minimo IS NULL AND salario_maximo IS NULL) OR (salario IS NULL AND salario_minimo > 0 AND salario_maximo >= salario_minimo)");
        }
    }
}
