using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Itajobs_API.Tests.Unitarios
{
    /// <summary>RF05/RF09/RF10 - vagas: prazo de 1 a 90 dias (RN08), remuneracao, exclusao (RN09) e busca.</summary>
    public class VagaTests
    {
        private readonly IVagaRepository _vagas = Substitute.For<IVagaRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly RelogioFalso _relogio = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);
        private readonly VagaService _service;

        public VagaTests()
        {
            _service = new VagaService(_vagas, _empresas, _relogio);
            _empresas.GetByIdAsync(7).Returns(_empresa);
            _vagas.CreateAsync(Arg.Any<Vaga>()).Returns(ci => { var v = ci.Arg<Vaga>(); v.Empresa = _empresa; return v; });
            _vagas.GetPaginaAsync(Arg.Any<VagaFiltro>()).Returns((new List<Vaga>(), 0));
        }

        private static VagaCreateDTO NovaVaga(int? prazoDias = null) => new()
        {
            IdEmpresa = 7,
            Cargo = "Soldador",
            Descricao = "Solda naval",
            TipoContrato = TipoContrato.Clt,
            Jornada = Jornada.Integral,
            PrazoDias = prazoDias
        };

        /// <summary>Coloca no "banco" uma vaga que vence daqui a N minutos.</summary>
        private Vaga VagaNoBanco(double minutosParaVencer, StatusVaga status = StatusVaga.Aberta)
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddMinutes(minutosParaVencer), status, id: 3);
            _vagas.GetByIdAsync(3).Returns(vaga);
            return vaga;
        }

        // ---------------------------------------------------------------- Prazo (RN08)

        [Theory]
        [InlineData(null, 201)]  // sem prazo: usa o padrao de 30 dias
        [InlineData(1, 201)]
        [InlineData(90, 201)]
        [InlineData(0, 400)]
        [InlineData(91, 400)]
        [InlineData(-5, 400)]
        public async Task PrazoDaVaga(int? prazoDias, int esperado)
        {
            var dto = NovaVaga(prazoDias);

            var obtido = Api.CorpoValido(dto) ? await Api.Status(() => _service.CreateAsync(dto), 201) : 400;

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(null, 30)]
        [InlineData(1, 1)]
        [InlineData(90, 90)]
        public async Task Vencimento(int? prazoDias, int diasEsperados)
        {
            var criada = await _service.CreateAsync(NovaVaga(prazoDias));

            Assert.Equal(_relogio.AgoraUtc.AddDays(diasEsperados), criada.ExpiraEm);  // calculado no servidor, em UTC
        }

        [Theory]
        [InlineData(1, StatusVaga.Aberta)]
        [InlineData(0, StatusVaga.Encerrada)]   // no instante exato do vencimento ja encerra
        [InlineData(-1, StatusVaga.Encerrada)]
        public void StatusNoVencimento(int segundosParaVencer, StatusVaga esperado)
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddSeconds(segundosParaVencer));

            Assert.Equal(esperado, vaga.StatusEm(_relogio.AgoraUtc));
        }

        [Theory]
        [InlineData(3, 200)]    // fechada a mao, ainda no prazo: pode reabrir
        [InlineData(-1, 409)]   // prazo acabou: nao reabre
        public async Task ReabrirVaga(int diasParaVencer, int esperado)
        {
            VagaNoBanco(diasParaVencer * 24 * 60, StatusVaga.Encerrada);

            var obtido = await Api.Status(() => _service.AlterarStatusAsync(3, StatusVaga.Aberta));

            Assert.Equal(esperado, obtido);
        }

        /// <summary>RN09: vaga so pode ser excluida depois do prazo (fechar a mao nao libera).</summary>
        [Theory]
        [InlineData(StatusVaga.Aberta, 1, 409)]
        [InlineData(StatusVaga.Encerrada, 2880, 409)]
        [InlineData(StatusVaga.Aberta, 0, 204)]
        [InlineData(StatusVaga.Aberta, -60, 204)]
        public async Task ExcluirVaga(StatusVaga status, int minutosParaVencer, int esperado)
        {
            VagaNoBanco(minutosParaVencer, status);

            var obtido = await Api.Status(() => _service.DeleteAsync(3), 204);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(7, 200)]
        [InlineData(8, 400)]  // nao pode passar a vaga para outra empresa
        public async Task EditarVaga(int idEmpresa, int esperado)
        {
            VagaNoBanco(5 * 24 * 60);
            var dto = NovaVaga();
            dto.IdEmpresa = idEmpresa;

            var obtido = await Api.Status(() => _service.UpdateAsync(3, dto));

            Assert.Equal(esperado, obtido);
        }

        // ---------------------------------------------------------------- Remuneracao e palavras-chave

        [Theory]
        [InlineData(null, null, null, 201)]      // a combinar
        [InlineData(2500.0, null, null, 201)]    // fixo
        [InlineData(null, 2000.0, 3000.0, 201)]  // faixa
        [InlineData(null, 2000.0, 2000.0, 201)]  // faixa com minimo = maximo
        [InlineData(2500.0, 2000.0, 3000.0, 400)] // fixo e faixa juntos
        [InlineData(null, 2000.0, null, 400)]    // faixa sem maximo
        [InlineData(null, 3000.0, 2000.0, 400)]  // maximo menor que minimo
        [InlineData(0.0, null, null, 400)]       // salario zero
        public async Task Salario(double? fixo, double? minimo, double? maximo, int esperado)
        {
            var dto = NovaVaga();
            dto.Salario = (decimal?)fixo;
            dto.SalarioMinimo = (decimal?)minimo;
            dto.SalarioMaximo = (decimal?)maximo;

            var obtido = await Api.Status(() => _service.CreateAsync(dto), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(" solda | SOLDA | naval |   ", "solda,naval")]  // limpa, tira vazias e repetidas
        [InlineData("empilhadeira", "empilhadeira")]
        public async Task PalavrasChave(string enviadas, string esperado)
        {
            var dto = NovaVaga();
            dto.PalavrasChave = [.. enviadas.Split('|')];

            var criada = await _service.CreateAsync(dto);

            Assert.Equal(esperado, string.Join(",", criada.PalavrasChave));
        }

        [Theory]
        [InlineData(100, 201)]
        [InlineData(101, 400)]
        public async Task TamanhoDaPalavraChave(int caracteres, int esperado)
        {
            var dto = NovaVaga();
            dto.PalavrasChave = [new string('a', caracteres)];

            var obtido = await Api.Status(() => _service.CreateAsync(dto), 201);

            Assert.Equal(esperado, obtido);
        }

        // ---------------------------------------------------------------- Busca

        [Theory]
        [InlineData("visitante", "so abertas")]
        [InlineData("candidato", "so abertas")]
        [InlineData("outra empresa", "so abertas")]
        [InlineData("a propria empresa", "todas")]  // painel da empresa ve as vencidas tambem
        public async Task BuscarVagasDaEmpresa(string quemBusca, string esperado)
        {
            UsuarioLogado? usuario = quemBusca switch
            {
                "candidato" => Fabrica.Candidato(1),
                "outra empresa" => Fabrica.Empresa(8),
                "a propria empresa" => Fabrica.Empresa(7),
                _ => null
            };

            await _service.BuscarAsync(new VagaFiltroDTO { IdEmpresa = 7 }, usuario);

            var filtro = (VagaFiltro)_vagas.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IVagaRepository.GetPaginaAsync)).GetArguments()[0]!;
            Assert.Equal(esperado, filtro.Status == StatusVaga.Aberta ? "so abertas" : "todas");
        }

        [Theory]
        [InlineData(1000, 5000, 200)]
        [InlineData(5000, 1000, 400)]  // minimo maior que o maximo
        public async Task FiltroDeSalario(int minimo, int maximo, int esperado)
        {
            var filtro = new VagaFiltroDTO { SalarioMinimo = minimo, SalarioMaximo = maximo };

            var obtido = await Api.Status(() => _service.BuscarAsync(filtro));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(41, 20, 3)]
        [InlineData(40, 20, 2)]
        [InlineData(0, 20, 0)]
        public async Task Paginacao(int totalDeVagas, int tamanhoPagina, int paginasEsperadas)
        {
            _vagas.GetPaginaAsync(Arg.Any<VagaFiltro>()).Returns((new List<Vaga>(), totalDeVagas));

            var pagina = await _service.BuscarAsync(new VagaFiltroDTO { TamanhoPagina = tamanhoPagina });

            Assert.Equal(paginasEsperadas, pagina.TotalPaginas);
        }

        // ---------------------------------------------------------------- Rotina de encerramento

        [Theory]
        [InlineData("no ar", 3)]
        [InlineData("fora do ar", 0)]  // erro no banco nao derruba a API
        public async Task EncerrarVencidas(string banco, int esperado)
        {
            if (banco == "no ar")
            {
                _vagas.EncerrarVencidasAsync(_relogio.AgoraUtc).Returns(3);
            }
            else
            {
                _vagas.EncerrarVencidasAsync(Arg.Any<DateTime>()).Returns<int>(_ => throw new TimeoutException());
            }

            var servicos = new ServiceCollection().AddScoped(_ => _service).BuildServiceProvider();
            var rotina = new EncerramentoVagasService(servicos.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<EncerramentoVagasService>.Instance, TimeSpan.FromMinutes(5));

            Assert.Equal(esperado, await rotina.RodarUmaVezAsync());
        }
    }
}
