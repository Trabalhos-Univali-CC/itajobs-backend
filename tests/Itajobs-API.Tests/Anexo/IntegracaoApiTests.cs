// Testes do "Anexo — Codigos dos Testes" (secao 3), ajustados para o codigo real da API.
// A API sobe inteira em memoria (WebApplicationFactory), com o banco de TESTES (itajobs_testes,
// criado e apagado pela BancoFixture) e o ViaCEP de verdade (precisa de internet no cenario 3).
using System.Net;
using System.Net.Http.Json;
using Itajobs_API.src.Data;
using Itajobs_API.Tests.Banco;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Itajobs_API.Tests.Anexo;

[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Banco")]
public class IntegracaoApiTests : IAsyncLifetime
{
    private readonly BancoFixture _banco;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public IntegracaoApiTests(BancoFixture banco)
    {
        _banco = banco;
    }

    public Task InitializeAsync()
    {
        // AJUSTE: troca o banco de desenvolvimento pelo banco de testes.
        var conexao = _banco.ConexaoTestes;
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Testes");
            host.ConfigureTestServices(servicos =>
            {
                servicos.RemoveAll<DbContextOptions<AppDbContext>>();
                servicos.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                servicos.AddDbContextPool<AppDbContext>(o => o.UseNpgsql(conexao));
            });
        });
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Cenario1_RotaProtegidaSemToken_DeveRetornar401Unauthorized()
    {
        var response = await _client.GetAsync("/api/candidato");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Cenario2_ListagemPublicaDeVagas_DeveConsultarBancoERetornar200()
    {
        var response = await _client.GetAsync("/api/vaga");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Cenario3_CadastroComCepForaDeItajai_DeveIntegrarViaCepEBloquear400()
    {
        // AJUSTE: a rota de cadastro e POST /api/candidato, com sobrenome e contato separados.
        var payload = new
        {
            nome = "Teste",
            sobrenome = "Integração",
            cpf = "52998224725",
            senha = "SenhaForte@123",
            endereco = new { cep = "88330075", numero = "100" }, // AJUSTE: CEP real de Balneario Camboriu (88330-000 nao existe no ViaCEP)
            contato = new { email = $"teste_{Guid.NewGuid():N}@email.com", telefone = "47999998888" }
        };

        var response = await _client.PostAsJsonAsync("/api/candidato", payload);
        var corpo = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Itajai/SC", corpo);
    }

    [Fact]
    public async Task Cenario4_RateLimitingNoLogin_DeveBloquearApos5Tentativas()
    {
        var payload = new { email = "ataque@itajobs.com", senha = "SenhaErrada123" };
        HttpStatusCode ultimoStatus = HttpStatusCode.OK;

        for (int i = 0; i < 7; i++)
        {
            var res = await _client.PostAsJsonAsync("/api/auth/login", payload);
            ultimoStatus = res.StatusCode;
            if (ultimoStatus == HttpStatusCode.TooManyRequests) break;
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, ultimoStatus);
    }

    [Fact]
    public async Task Cenario5_TentativaDeSqlInjectionNaBusca_NaoDeveVazarDadosNemQuebrar()
    {
        // AJUSTE: o filtro de busca por texto e "cargo".
        var response = await _client.GetAsync("/api/vaga?cargo=' OR 1=1 --");
        var pagina = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, pagina.GetProperty("total").GetInt32());
    }
}
