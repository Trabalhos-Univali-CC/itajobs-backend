using Itajobs_API.src.Controllers;
using Itajobs_API.src.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>
    /// Erros de concorrencia que chegam do banco viram resposta clara, nunca 500.
    /// </summary>
    public class RegraNegocioFilterTests
    {
        private static int? Status(Exception erro)
        {
            var contexto = new ExceptionContext(
                new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
                []) { Exception = erro };

            new RegraNegocioFilter().OnException(contexto);

            return contexto.ExceptionHandled ? ((ObjectResult)contexto.Result!).StatusCode : null;
        }

        private static DbUpdateException DoPostgres(string sqlState) =>
            new("erro", new PostgresException("erro", "ERROR", "ERROR", sqlState));

        [Fact]
        public void Indice_unico_vira_409()
        {
            Assert.Equal(409, Status(DoPostgres(PostgresErrorCodes.UniqueViolation)));
        }

        [Fact]
        public void Chave_estrangeira_removida_no_meio_do_caminho_vira_409()
        {
            Assert.Equal(409, Status(DoPostgres(PostgresErrorCodes.ForeignKeyViolation)));
        }

        [Fact]
        public void Check_do_banco_vira_400()
        {
            Assert.Equal(400, Status(DoPostgres(PostgresErrorCodes.CheckViolation)));
        }

        [Fact]
        public void Conflito_de_versao_xmin_vira_409()
        {
            Assert.Equal(409, Status(new DbUpdateConcurrencyException("outra request alterou")));
        }

        [Theory]
        [InlineData(TipoErro.Invalido, 400)]
        [InlineData(TipoErro.NaoEncontrado, 404)]
        [InlineData(TipoErro.Conflito, 409)]
        [InlineData(TipoErro.Proibido, 403)]
        public void Regra_de_negocio_vira_o_status_do_tipo(TipoErro tipo, int esperado)
        {
            Assert.Equal(esperado, Status(new RegraNegocioException(tipo, "x")));
        }

        [Fact]
        public void Erro_desconhecido_nao_e_engolido()
        {
            Assert.Null(Status(new InvalidOperationException()));
        }
    }
}
