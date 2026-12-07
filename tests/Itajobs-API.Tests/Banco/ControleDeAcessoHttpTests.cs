using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Itajobs_API.src.Data;
using Itajobs_API.src.Models;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Itajobs_API.Tests.Banco
{
    /// <summary>
    /// RNF07 / OWASP A01 (controle de acesso): a API inteira em memoria (pipeline HTTP real:
    /// JWT, filtros, controllers, banco de testes), chamada como sem sessao, candidato titular,
    /// outro candidato, empresa dona e outra empresa.
    /// </summary>
    [Collection(BancoCollection.Nome)]
    [Trait("Categoria", "Banco")]
    public class ControleDeAcessoHttpTests : IAsyncLifetime
    {
        private readonly BancoFixture _banco;
        private WebApplicationFactory<Program> _api = null!;
        private HttpClient _http = null!;

        // Contas de teste
        private UsuarioEmpresa _empresaDona = null!;
        private UsuarioEmpresa _outraEmpresa = null!;
        private UsuarioCandidato _candidato = null!;
        private UsuarioCandidato _outroCandidato = null!;
        private int _idVaga;
        private int _idCurriculo;

        public ControleDeAcessoHttpTests(BancoFixture banco)
        {
            _banco = banco;
            _banco.Relogio.Definir(DateTime.UtcNow);
        }

        public async Task InitializeAsync()
        {
            var conexao = _banco.ConexaoTestes;
            _api = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            {
                host.UseEnvironment("Testes");
                host.ConfigureTestServices(servicos =>
                {
                    // Troca o banco de desenvolvimento pelo banco de testes.
                    servicos.RemoveAll<DbContextOptions<AppDbContext>>();
                    servicos.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                    servicos.AddDbContextPool<AppDbContext>(o => o.UseNpgsql(conexao));
                    servicos.RemoveAll<ICepService>();
                    servicos.AddSingleton<ICepService>(new CepFalso());
                    servicos.RemoveAll<IEmailService>();
                    servicos.AddSingleton<IEmailService>(new EmailFalso());
                });
            });
            _http = _api.CreateClient();

            _empresaDona = await _banco.CriarEmpresaAsync();
            _outraEmpresa = await _banco.CriarEmpresaAsync();
            _candidato = await _banco.CriarCandidatoAsync();
            _outroCandidato = await _banco.CriarCandidatoAsync();
            _idVaga = (await _banco.CriarVagaAsync(_empresaDona)).Id;
            await _banco.CriarCandidaturaAsync(_idVaga, _candidato.Id);
            await using var db = _banco.NovoContexto();
            _idCurriculo = await db.Curriculos.Where(c => c.IdCandidato == _candidato.Id).Select(c => c.Id).SingleAsync();
        }

        public async Task DisposeAsync()
        {
            _http.Dispose();
            await _api.DisposeAsync();
        }

        /// <summary>Token assinado pela propria API para a conta (sem passar pelo login, que tem limite de tentativas).</summary>
        private string Token(string perfil, int id) =>
            _api.Services.GetRequiredService<TokenService>().Gerar(new UsuarioLogado(perfil, id, "Teste")).Token;

        private string? TokenDe(string quem) => quem switch
        {
            "anonimo" => null,
            "candidato" => Token(Perfis.Candidato, _candidato.Id),
            "outroCandidato" => Token(Perfis.Candidato, _outroCandidato.Id),
            "empresaDona" => Token(Perfis.Empresa, _empresaDona.Id),
            "outraEmpresa" => Token(Perfis.Empresa, _outraEmpresa.Id),
            "tokenFalso" => "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.assinatura-falsa",
            _ => throw new ArgumentException(quem)
        };

        private async Task<HttpStatusCode> Chamar(string quem, HttpMethod metodo, string rota, object? corpo = null)
        {
            rota = rota
                .Replace("{vaga}", _idVaga.ToString())
                .Replace("{curriculo}", _idCurriculo.ToString())
                .Replace("{candidato}", _candidato.Id.ToString())
                .Replace("{empresaDona}", _empresaDona.Id.ToString());

            using var request = new HttpRequestMessage(metodo, rota);
            if (TokenDe(quem) is { } token)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            if (corpo is not null)
            {
                var json = System.Text.Json.JsonSerializer.Serialize(corpo).Replace("\"{empresaDona}\"", _empresaDona.Id.ToString())
                    .Replace("\"{candidato}\"", _candidato.Id.ToString())
                    .Replace("\"{outraEmpresa}\"", _outraEmpresa.Id.ToString());
                request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            }

            using var resposta = await _http.SendAsync(request);
            return resposta.StatusCode;
        }

        private static readonly object VagaDaEmpresaDona = new
        {
            idEmpresa = "{empresaDona}", cargo = "Soldador", descricao = "Vaga", tipoContrato = "clt", jornada = "integral"
        };

        private static readonly object CandidaturaDoCandidato = new { idCandidato = "{candidato}" };

        private static readonly object Mensagem = new { assunto = "Contato", mensagem = "Mensagem de teste valida." };

        /// <summary>(quem, metodo, rota, corpo, status esperado)</summary>
        public static TheoryData<string, string, string, string?, int> Matriz => new()
        {
            // Sessao
            { "anonimo",        "GET",    "/api/auth/me",                                null, 401 },
            { "tokenFalso",     "GET",    "/api/auth/me",                                null, 401 },
            { "candidato",      "GET",    "/api/auth/me",                                null, 200 },
            { "anonimo",        "GET",    "/api/saude",                                  null, 200 },
            { "anonimo",        "GET",    "/api/vaga",                                   null, 200 },

            // RN02: so a empresa publica, e em nome dela
            { "anonimo",        "POST",   "/api/vaga",                                   "vaga", 401 },
            { "candidato",      "POST",   "/api/vaga",                                   "vaga", 403 },
            { "outraEmpresa",   "POST",   "/api/vaga",                                   "vaga", 403 },
            { "empresaDona",    "POST",   "/api/vaga",                                   "vaga", 201 },

            // RF09/RF10: so a empresa dona altera, encerra, exclui e ve os inscritos
            { "outraEmpresa",   "PUT",    "/api/vaga/{vaga}",                            "vaga", 403 },
            { "outraEmpresa",   "PUT",    "/api/vaga/{vaga}",                            "vagaDaOutra", 403 }, // CT-013 (IDOR): corpo com o proprio id
            { "outraEmpresa",   "PATCH",  "/api/vaga/{vaga}/status",                     "status", 403 },
            { "outraEmpresa",   "DELETE", "/api/vaga/{vaga}",                            null, 403 },
            { "anonimo",        "GET",    "/api/vaga/{vaga}/candidaturas",               null, 401 },
            { "candidato",      "GET",    "/api/vaga/{vaga}/candidaturas",               null, 403 },
            { "outraEmpresa",   "GET",    "/api/vaga/{vaga}/candidaturas",               null, 403 },
            { "empresaDona",    "GET",    "/api/vaga/{vaga}/candidaturas",               null, 200 },
            { "empresaDona",    "DELETE", "/api/vaga/{vaga}",                            null, 409 }, // RN09: dentro do prazo

            // RN01: candidatura so pelo proprio candidato
            { "anonimo",        "POST",   "/api/vaga/{vaga}/candidaturas",               "candidatura", 401 },
            { "outroCandidato", "POST",   "/api/vaga/{vaga}/candidaturas",               "candidatura", 403 },
            { "empresaDona",    "POST",   "/api/vaga/{vaga}/candidaturas",               "candidatura", 403 },
            { "candidato",      "POST",   "/api/vaga/{vaga}/candidaturas",               "candidatura", 409 }, // RN07: ja inscrito
            { "outroCandidato", "GET",    "/api/candidato/{candidato}/candidaturas",     null, 403 },
            { "candidato",      "GET",    "/api/candidato/{candidato}/candidaturas",     null, 200 },
            { "outroCandidato", "DELETE", "/api/vaga/{vaga}/candidaturas/{candidato}",   null, 403 },
            { "outraEmpresa",   "DELETE", "/api/vaga/{vaga}/candidaturas/{candidato}",   null, 403 },

            // RF04/RN06: curriculo e arquivos
            { "anonimo",        "GET",    "/api/curriculo/{curriculo}",                  null, 401 },
            { "outroCandidato", "GET",    "/api/curriculo/{curriculo}",                  null, 403 },
            { "outraEmpresa",   "GET",    "/api/curriculo/{curriculo}",                  null, 200 },
            { "anonimo",        "GET",    "/api/curriculo/{curriculo}/arquivos/pdf",     null, 401 },
            { "outroCandidato", "GET",    "/api/curriculo/{curriculo}/arquivos/pdf",     null, 403 },
            { "outroCandidato", "DELETE", "/api/curriculo/{curriculo}",                  null, 403 },
            { "empresaDona",    "DELETE", "/api/curriculo/{curriculo}",                  null, 403 },
            { "outraEmpresa",   "GET",    "/api/candidato/{candidato}/curriculo/acessos", null, 403 },

            // Contas
            { "candidato",      "GET",    "/api/candidato",                              null, 403 },
            { "empresaDona",    "GET",    "/api/candidato",                              null, 200 },
            { "outroCandidato", "PUT",    "/api/candidato/{candidato}",                  "cadastro", 403 },
            { "outraEmpresa",   "DELETE", "/api/empresa/{empresaDona}",                  null, 403 },

            // RF13: mensagem
            { "anonimo",        "POST",   "/api/candidato/{candidato}/mensagens",        "mensagem", 401 },
            { "outroCandidato", "POST",   "/api/candidato/{candidato}/mensagens",        "mensagem", 403 },
            { "empresaDona",    "POST",   "/api/candidato/{candidato}/mensagens",        "mensagem", 201 },
            { "outraEmpresa",   "GET",    "/api/empresa/{empresaDona}/mensagens",        null, 403 },

            // RN11: comprovante
            { "outraEmpresa",   "GET",    "/api/empresa/{empresaDona}/comprovante",      null, 403 },
            { "candidato",      "GET",    "/api/empresa/{empresaDona}/comprovante/arquivo", null, 403 },
        };

        [Theory]
        [MemberData(nameof(Matriz))]
        public async Task Acesso(string quem, string metodo, string rota, string? corpo, int esperado)
        {
            var dados = corpo switch
            {
                "vaga" => VagaDaEmpresaDona,
                "vagaDaOutra" => new { idEmpresa = "{outraEmpresa}", cargo = "Soldador", descricao = "Vaga", tipoContrato = "clt", jornada = "integral" },
                "candidatura" => CandidaturaDoCandidato,
                "mensagem" => Mensagem,
                "status" => new { status = "encerrada" },
                "cadastro" => new
                {
                    nome = "Outro", sobrenome = "Nome", cpf = "52998224725",
                    endereco = new { cep = "88301001", numero = "1" },
                    contato = new { email = "invasor@teste.itajobs.local", telefone = "47999990000" }
                },
                _ => null
            };

            Assert.Equal((HttpStatusCode)esperado, await Chamar(quem, new HttpMethod(metodo), rota, dados));
        }

        [Theory]
        [InlineData("' OR 1=1 --")]
        [InlineData("'; DROP TABLE vaga; --")]
        [InlineData("%' UNION SELECT senha_hash FROM usuario_candidato --")]
        public async Task SQL_injection_na_busca_nao_vaza_nem_quebra(string ataque)
        {
            using var resposta = await _http.GetAsync($"/api/vaga?cargo={Uri.EscapeDataString(ataque[..Math.Min(45, ataque.Length)])}");
            var pagina = await resposta.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();

            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
            Assert.Equal(0, pagina.GetProperty("total").GetInt32());

            await using var db = _banco.NovoContexto();
            Assert.True(await db.Vagas.AnyAsync()); // a tabela continua la
        }

        [Fact]
        public async Task Erro_de_banco_nao_vira_500_com_detalhes()
        {
            // Vaga com faixa salarial invalida passa do DTO e e barrada pela regra (400), sem stack trace.
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/vaga");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(Perfis.Empresa, _empresaDona.Id));
            request.Content = JsonContent.Create(new
            {
                idEmpresa = _empresaDona.Id, cargo = "Soldador", descricao = "x", tipoContrato = "clt", jornada = "integral",
                salarioMinimo = 3000, salarioMaximo = 1000
            });

            using var resposta = await _http.SendAsync(request);
            var texto = await resposta.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            Assert.DoesNotContain("Exception", texto);
            Assert.DoesNotContain("Npgsql", texto);
        }
    }
}
