using Itajobs_API.src.Data;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.src.Utils;
using Itajobs_API.Tests.Apoio;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Itajobs_API.Tests.Banco
{
    /// <summary>
    /// Postgres de verdade para os testes de concorrencia: as travas, indices unicos e o
    /// xmin so existem no banco. Cria um banco separado (<c>itajobs_testes</c>) no mesmo
    /// servidor do <c>itajobs.env</c>, aplica as migrations e apaga tudo no final. O banco
    /// de desenvolvimento nao e tocado.
    /// </summary>
    public sealed class BancoFixture : IAsyncLifetime
    {
        public const string NomeBanco = "itajobs_testes";

        public RelogioFalso Relogio { get; } = new();

        public EmailFalso Email { get; } = new();

        public ServiceProvider Servicos { get; private set; } = null!;

        private string _conexaoAdmin = string.Empty;

        /// <summary>Connection string do banco de testes (para subir a API inteira nos testes HTTP).</summary>
        public string ConexaoTestes { get; private set; } = string.Empty;

        public async Task InitializeAsync()
        {
            var original = new NpgsqlConnectionStringBuilder(EnvLoader.BuildConnectionString())
            {
                // Varias requests simultaneas por teste, cada uma com a sua conexao.
                MaxPoolSize = 60,
                MinPoolSize = 0
            };

            _conexaoAdmin = new NpgsqlConnectionStringBuilder(original.ConnectionString) { Database = "postgres", Pooling = false }.ConnectionString;
            var conexaoTestes = new NpgsqlConnectionStringBuilder(original.ConnectionString) { Database = NomeBanco }.ConnectionString;
            ConexaoTestes = conexaoTestes;

            await ExecutarAdminAsync($"DROP DATABASE IF EXISTS {NomeBanco} WITH (FORCE)");
            await ExecutarAdminAsync($"CREATE DATABASE {NomeBanco}");

            var servicos = new ServiceCollection();
            servicos.AddLogging();
            servicos.AddDbContext<AppDbContext>(o => o.UseNpgsql(conexaoTestes));
            servicos.AddSingleton<TimeProvider>(Relogio);
            servicos.AddSingleton<IEmailService>(Email);
            servicos.AddSingleton<ICepService>(new CepFalso());
            servicos.AddScoped<EnderecoService>();

            servicos.AddScoped<IEmpresaRepository, EmpresaRepository>();
            servicos.AddScoped<EmpresaService>();
            servicos.AddScoped<IEmpresaImagemRepository, EmpresaImagemRepository>();
            servicos.AddScoped<EmpresaImagemService>();
            servicos.AddScoped<IEmpresaComprovanteRepository, EmpresaComprovanteRepository>();
            servicos.AddScoped<EmpresaComprovanteService>();
            servicos.AddScoped<ICandidatoRepository, CandidatoRepository>();
            servicos.AddScoped<CandidatoService>();
            servicos.AddScoped<IVagaRepository, VagaRepository>();
            servicos.AddScoped<VagaService>();
            servicos.AddScoped<ICurriculoRepository, CurriculoRepository>();
            servicos.AddScoped<CurriculoService>();
            servicos.AddScoped<ICandidaturaRepository, CandidaturaRepository>();
            servicos.AddScoped<CandidaturaService>();
            servicos.AddScoped<IAvaliacaoRepository, AvaliacaoRepository>();
            servicos.AddScoped<AvaliacaoService>();
            servicos.AddScoped<IMensagemRepository, MensagemRepository>();
            servicos.AddScoped<MensagemService>();
            Servicos = servicos.BuildServiceProvider();

            await using var escopo = Servicos.CreateAsyncScope();
            await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        }

        public async Task DisposeAsync()
        {
            await Servicos.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
            await ExecutarAdminAsync($"DROP DATABASE IF EXISTS {NomeBanco} WITH (FORCE)");
        }

        private async Task ExecutarAdminAsync(string sql)
        {
            await using var conexao = new NpgsqlConnection(_conexaoAdmin);
            await conexao.OpenAsync();
            await using var comando = new NpgsqlCommand(sql, conexao);
            await comando.ExecuteNonQueryAsync();
        }

        /// <summary>Um contexto novo, como o de uma request.</summary>
        public AppDbContext NovoContexto() => Servicos.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

        /// <summary>Roda <paramref name="acao"/> num escopo proprio, como uma request da API.</summary>
        public async Task<T> NaRequestAsync<T>(Func<IServiceProvider, Task<T>> acao)
        {
            await using var escopo = Servicos.CreateAsyncScope();
            return await acao(escopo.ServiceProvider);
        }

        /// <summary>
        /// Dispara <paramref name="quantas"/> requests ao mesmo tempo (todas esperam a mesma
        /// largada) e devolve o resultado ou a excecao de cada uma.
        /// </summary>
        public async Task<List<(T? Resultado, Exception? Erro)>> AoMesmoTempoAsync<T>(int quantas, Func<IServiceProvider, int, Task<T>> acao)
        {
            var largada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var tarefas = Enumerable.Range(0, quantas).Select(i => Task.Run(async () =>
            {
                await largada.Task;
                try
                {
                    return ((T?)await NaRequestAsync(sp => acao(sp, i)), (Exception?)null);
                }
                catch (Exception e)
                {
                    return (default(T), e);
                }
            })).ToList();

            largada.SetResult();
            return [.. await Task.WhenAll(tarefas)];
        }

        // ---------- Dados ----------

        public async Task<UsuarioEmpresa> CriarEmpresaAsync()
        {
            await using var db = NovoContexto();
            var empresa = Fabrica.NovaEmpresa();
            db.Empresas.Add(empresa);
            await db.SaveChangesAsync();
            return empresa;
        }

        public async Task<UsuarioCandidato> CriarCandidatoAsync(bool comCurriculo = true)
        {
            await using var db = NovoContexto();
            var candidato = Fabrica.NovoCandidato();
            if (comCurriculo)
            {
                candidato.Curriculo = new Curriculo { Candidato = candidato };
            }

            db.Candidatos.Add(candidato);
            await db.SaveChangesAsync();
            return candidato;
        }

        public async Task<Vaga> CriarVagaAsync(UsuarioEmpresa empresa, TimeSpan? validade = null, StatusVaga status = StatusVaga.Aberta)
        {
            await using var db = NovoContexto();
            var vaga = new Vaga
            {
                IdEmpresa = empresa.Id,
                Cargo = "Soldador",
                Descricao = "Vaga de teste",
                TipoContrato = TipoContrato.Clt,
                Jornada = Jornada.Integral,
                Status = status,
                ExpiraEm = Relogio.AgoraUtc + (validade ?? TimeSpan.FromDays(30))
            };
            db.Vagas.Add(vaga);
            await db.SaveChangesAsync();
            return vaga;
        }

        public async Task CriarCandidaturaAsync(int idVaga, int idCandidato)
        {
            await using var db = NovoContexto();
            db.Candidaturas.Add(new Candidatura { IdVaga = idVaga, IdCandidato = idCandidato });
            await db.SaveChangesAsync();
        }
    }

    [CollectionDefinition(Nome)]
    public class BancoCollection : ICollectionFixture<BancoFixture>
    {
        public const string Nome = "Banco";
    }

    /// <summary>E-mail que nao sai: conta os envios e pode demorar ou falhar de proposito.</summary>
    public class EmailFalso : IEmailService
    {
        private int _enviados;

        public int Enviados => _enviados;

        public TimeSpan Demora { get; set; } = TimeSpan.Zero;

        public bool Falhar { get; set; }

        public async Task<bool> EnviarAsync(string para, string assunto, string corpoTexto, string? responderPara = null)
        {
            await Task.Delay(Demora);
            if (Falhar)
            {
                return false;
            }

            Interlocked.Increment(ref _enviados);
            return true;
        }
    }

    /// <summary>Todo CEP e de Itajai (sem chamar o ViaCEP).</summary>
    public class CepFalso : ICepService
    {
        public Task<CepInfo?> ConsultarAsync(string cep) =>
            Task.FromResult<CepInfo?>(new CepInfo(cep, "Rua Teste", "Centro", "Itajai", "SC", EnderecoService.CodigoIbgeItajai));
    }
}
