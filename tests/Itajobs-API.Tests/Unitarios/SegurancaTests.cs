using Itajobs_API.src.Controllers;
using Itajobs_API.src.Data;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Itajobs_API.Tests.Unitarios
{
    /// <summary>Controle de acesso, respostas de erro (nunca 500) e verificacao de saude (RNF03).</summary>
    public class SegurancaTests
    {
        [Theory]
        [InlineData("candidato", 5, "candidato", 5, true)]   // dono do recurso
        [InlineData("candidato", 5, "candidato", 6, false)]  // recurso de outro candidato
        [InlineData("empresa", 7, "empresa", 7, true)]
        [InlineData("empresa", 7, "empresa", 8, false)]      // vaga de outra empresa
        [InlineData("candidato", 7, "empresa", 7, false)]    // mesmo id, outro perfil
        public void DonoDoRecurso(string perfil, int id, string perfilDoDono, int idDoDono, bool esperado)
        {
            var usuario = new UsuarioLogado(perfil, id, "Usuario");

            var ehDono = perfilDoDono == Perfis.Candidato ? usuario.EhCandidato(idDoDono) : usuario.EhEmpresa(idDoDono);

            Assert.Equal(esperado, ehDono);
        }

        [Theory]
        [InlineData(true, 200)]
        [InlineData(false, 403)]
        public async Task ExigirPermissao(bool permitido, int esperado)
        {
            var obtido = await Api.Status(() => { UsuarioLogado.Exigir(permitido); return Task.CompletedTask; }, 200);

            Assert.Equal(esperado, obtido);
        }

        /// <summary>O que o RegraNegocioFilter devolve para cada erro (null = nao tratado, vira 500).</summary>
        [Theory]
        [InlineData("regra: dado invalido", 400)]
        [InlineData("regra: nao encontrado", 404)]
        [InlineData("regra: sem permissao", 403)]
        [InlineData("regra: conflito", 409)]
        [InlineData("banco: indice unico", 409)]          // cadastro duplicado ao mesmo tempo
        [InlineData("banco: chave estrangeira", 409)]     // registro apagado no meio do caminho
        [InlineData("banco: check", 400)]
        [InlineData("banco: versao (xmin)", 409)]         // duas edicoes ao mesmo tempo
        [InlineData("erro desconhecido", null)]
        public void RespostaDeErro(string erro, int? esperado)
        {
            Exception excecao = erro switch
            {
                "regra: dado invalido" => new RegraNegocioException(TipoErro.Invalido, "x"),
                "regra: nao encontrado" => new RegraNegocioException(TipoErro.NaoEncontrado, "x"),
                "regra: sem permissao" => new RegraNegocioException(TipoErro.Proibido, "x"),
                "regra: conflito" => new RegraNegocioException(TipoErro.Conflito, "x"),
                "banco: indice unico" => DoPostgres(PostgresErrorCodes.UniqueViolation),
                "banco: chave estrangeira" => DoPostgres(PostgresErrorCodes.ForeignKeyViolation),
                "banco: check" => DoPostgres(PostgresErrorCodes.CheckViolation),
                "banco: versao (xmin)" => new DbUpdateConcurrencyException("outra request alterou"),
                _ => new InvalidOperationException()
            };
            var contexto = new ExceptionContext(
                new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []) { Exception = excecao };

            new RegraNegocioFilter().OnException(contexto);

            var obtido = contexto.ExceptionHandled ? ((ObjectResult)contexto.Result!).StatusCode : null;
            Assert.Equal(esperado, obtido);
        }

        private static DbUpdateException DoPostgres(string sqlState) =>
            new("erro", new PostgresException("erro", "ERROR", "ERROR", sqlState));

        [Theory]
        [InlineData("fora do ar", 503)]  // sem expor detalhes do erro
        public async Task Saude(string banco, int esperado)
        {
            var opcoes = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql($"Host=127.0.0.1;Port={(banco == "fora do ar" ? 1 : 5432)};Timeout=2;Pooling=false;Username=x;Password=x;Database=x")
                .Options;
            await using var contexto = new AppDbContext(opcoes);
            var controller = new SaudeController(contexto)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };

            var resposta = Assert.IsType<ObjectResult>(await controller.Get(CancellationToken.None));

            Assert.Equal(esperado, resposta.StatusCode);
            Assert.DoesNotContain("Exception", resposta.Value!.ToString());
        }
    }
}
