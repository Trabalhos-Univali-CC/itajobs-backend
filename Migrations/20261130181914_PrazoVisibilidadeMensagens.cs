using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Itajobs_API.Migrations
{
    /// <inheritdoc />
    public partial class PrazoVisibilidadeMensagens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "expira_em",
                table: "vaga",
                type: "timestamp with time zone",
                nullable: true);

            // Etapa 1 do vencimento: a coluna entra anulavel e e preenchida aqui. Ela so
            // vira obrigatoria na migration seguinte (VagaExpiraEmObrigatorio), depois de
            // conferir o preenchimento.
            //  - Encerradas continuam encerradas; o vencimento fica no momento da migration
            //    (ja podem ser excluidas).
            //  - Abertas sem prazo ganham uma janela de transicao de 30 dias a partir da
            //    migration, em vez de um prazo inferido da data de publicacao (que poderia
            //    encerrar em massa anuncios antigos sem revisao).
            migrationBuilder.Sql(
                "UPDATE vaga SET expira_em = CURRENT_TIMESTAMP WHERE expira_em IS NULL AND status = 'Encerrada';");
            migrationBuilder.Sql(
                "UPDATE vaga SET expira_em = CURRENT_TIMESTAMP + interval '30 days' WHERE expira_em IS NULL;");

            // A coluna "Versao" do model e o xmin do Postgres (coluna de sistema, ja existe
            // em toda tabela). O EF gera um AddColumn para ela, que foi removido.

            // Concorrencia: habilidade e idioma repetidos no mesmo curriculo. Tira as
            // repeticoes que ja existam (fica a mais antiga) e cria o indice unico.
            migrationBuilder.Sql(
                "DELETE FROM logs_habilidades a USING logs_habilidades b"
                + " WHERE a.id_curriculo = b.id_curriculo"
                + " AND lower(btrim(a.descricao)) = lower(btrim(b.descricao)) AND a.id > b.id;");
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ux_logs_habilidades_descricao ON logs_habilidades (id_curriculo, lower(btrim(descricao)));");
            migrationBuilder.Sql(
                "DELETE FROM logs_idiomas a USING logs_idiomas b"
                + " WHERE a.id_curriculo = b.id_curriculo"
                + " AND lower(btrim(a.idioma)) = lower(btrim(b.idioma)) AND a.id > b.id;");
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ux_logs_idiomas_idioma ON logs_idiomas (id_curriculo, lower(btrim(idioma)));");

            migrationBuilder.AddColumn<string>(
                name: "visibilidade",
                table: "curriculo",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Publico");

            migrationBuilder.CreateTable(
                name: "curriculo_acesso",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_candidato = table.Column<int>(type: "integer", nullable: false),
                    id_curriculo = table.Column<int>(type: "integer", nullable: true),
                    id_empresa = table.Column<int>(type: "integer", nullable: false),
                    tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    acessado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_curriculo_acesso", x => x.id);
                    table.CheckConstraint("ck_curriculo_acesso_tipo", "tipo IN ('Consulta', 'Foto', 'Pdf')");
                    table.ForeignKey(
                        name: "FK_curriculo_acesso_curriculo_id_curriculo",
                        column: x => x.id_curriculo,
                        principalTable: "curriculo",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_curriculo_acesso_usuario_candidato_id_candidato",
                        column: x => x.id_candidato,
                        principalTable: "usuario_candidato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_curriculo_acesso_usuario_empresa_id_empresa",
                        column: x => x.id_empresa,
                        principalTable: "usuario_empresa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "empresa_comprovante",
                columns: table => new
                {
                    id_empresa = table.Column<int>(type: "integer", nullable: false),
                    nome = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    tamanho = table.Column<int>(type: "integer", nullable: false),
                    conteudo = table.Column<byte[]>(type: "bytea", nullable: false),
                    enviado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "EmAnalise"),
                    analisado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_empresa_comprovante", x => x.id_empresa);
                    table.CheckConstraint("ck_empresa_comprovante_content_type", "content_type IN ('application/pdf', 'image/jpeg', 'image/png')");
                    table.CheckConstraint("ck_empresa_comprovante_status", "status IN ('EmAnalise', 'Aprovado', 'Recusado')");
                    table.CheckConstraint("ck_empresa_comprovante_tamanho", "tamanho > 0");
                    table.ForeignKey(
                        name: "FK_empresa_comprovante_usuario_empresa_id_empresa",
                        column: x => x.id_empresa,
                        principalTable: "usuario_empresa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mensagem_contato",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_empresa = table.Column<int>(type: "integer", nullable: false),
                    id_candidato = table.Column<int>(type: "integer", nullable: false),
                    assunto = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    corpo = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    tentativas = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    chave_idempotencia = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    criada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    enviada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mensagem_contato", x => x.id);
                    table.CheckConstraint("ck_mensagem_contato_assunto", "btrim(assunto) <> ''");
                    table.CheckConstraint("ck_mensagem_contato_corpo", "btrim(corpo) <> ''");
                    table.CheckConstraint("ck_mensagem_contato_status", "status IN ('Pendente', 'Enviada', 'Falhou')");
                    table.CheckConstraint("ck_mensagem_contato_tentativas", "tentativas >= 0");
                    table.ForeignKey(
                        name: "FK_mensagem_contato_usuario_candidato_id_candidato",
                        column: x => x.id_candidato,
                        principalTable: "usuario_candidato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_mensagem_contato_usuario_empresa_id_empresa",
                        column: x => x.id_empresa,
                        principalTable: "usuario_empresa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_vaga_status_expira_em",
                table: "vaga",
                columns: new[] { "status", "expira_em" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_curriculo_visibilidade",
                table: "curriculo",
                sql: "visibilidade IN ('Publico', 'Restrito')");

            migrationBuilder.CreateIndex(
                name: "IX_curriculo_acesso_id_candidato_acessado_em",
                table: "curriculo_acesso",
                columns: new[] { "id_candidato", "acessado_em" });

            migrationBuilder.CreateIndex(
                name: "IX_curriculo_acesso_id_curriculo",
                table: "curriculo_acesso",
                column: "id_curriculo");

            migrationBuilder.CreateIndex(
                name: "IX_curriculo_acesso_id_empresa",
                table: "curriculo_acesso",
                column: "id_empresa");

            migrationBuilder.CreateIndex(
                name: "IX_mensagem_contato_id_candidato",
                table: "mensagem_contato",
                column: "id_candidato");

            migrationBuilder.CreateIndex(
                name: "IX_mensagem_contato_id_empresa_criada_em",
                table: "mensagem_contato",
                columns: new[] { "id_empresa", "criada_em" });

            migrationBuilder.CreateIndex(
                name: "ux_mensagem_contato_idempotencia",
                table: "mensagem_contato",
                columns: new[] { "id_empresa", "chave_idempotencia" },
                unique: true,
                filter: "chave_idempotencia IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_logs_habilidades_descricao;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_logs_idiomas_idioma;");

            migrationBuilder.DropTable(
                name: "curriculo_acesso");

            migrationBuilder.DropTable(
                name: "empresa_comprovante");

            migrationBuilder.DropTable(
                name: "mensagem_contato");

            migrationBuilder.DropIndex(
                name: "IX_vaga_status_expira_em",
                table: "vaga");

            migrationBuilder.DropCheckConstraint(
                name: "ck_curriculo_visibilidade",
                table: "curriculo");

            migrationBuilder.DropColumn(
                name: "expira_em",
                table: "vaga");

            migrationBuilder.DropColumn(
                name: "visibilidade",
                table: "curriculo");
        }
    }
}
