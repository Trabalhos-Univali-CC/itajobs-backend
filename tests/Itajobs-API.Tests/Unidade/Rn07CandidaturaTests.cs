using Itajobs_API.src.Controllers;
using Itajobs_API.src.Data;
using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>
    /// RN07: uma candidatura por vaga e candidato ao longo do historico. Desistir ou cancelar
    /// encerra sem apagar e impede nova inscricao na mesma vaga.
    /// </summary>
    public class Rn07CandidaturaTests
    {
        private readonly ICandidaturaRepository _candidaturas = Substitute.For<ICandidaturaRepository>();
        private readonly IVagaRepository _vagas = Substitute.For<IVagaRepository>();
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly RelogioFalso _relogio = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);
        private readonly UsuarioCandidato _candidato = Fabrica.NovoCandidato(id: 5, comCurriculo: true);
        private readonly Vaga _vaga;
        private readonly CandidaturaService _service;

        public Rn07CandidaturaTests()
        {
            _service = new CandidaturaService(_candidaturas, _vagas, _candidatos, _relogio);
            _vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(10), id: 10);
            _vagas.GetByIdAsync(10).Returns(_vaga);
            _candidatos.GetByIdAsync(5).Returns(_candidato);
        }

        private Candidatura Candidatura(StatusCandidatura status, int idCandidato = 5) =>
            new() { IdVaga = 10, Vaga = _vaga, IdCandidato = idCandidato, Candidato = _candidato, Status = status };

        [Theory]
        [InlineData(StatusCandidatura.Retirada)]
        [InlineData(StatusCandidatura.Cancelada)]
        public async Task Depois_de_retirar_ou_ser_cancelado_nao_se_candidata_de_novo(StatusCandidatura encerrada)
        {
            _candidaturas.GetAsync(10, 5).Returns(Candidatura(encerrada));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.CreateAsync(10, new CandidaturaCreateDTO { IdCandidato = 5 }));

            Assert.Equal(TipoErro.Conflito, erro.Tipo);
            Assert.Contains("encerrada", erro.Message);
            await _candidaturas.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!);
        }

        [Fact]
        public async Task Candidato_desistindo_grava_retirada_com_data_e_nao_apaga()
        {
            _candidaturas.EncerrarSeAtivaAsync(10, 5, StatusCandidatura.Retirada, Arg.Any<DateTime>()).Returns(true);

            Assert.True(await _service.EncerrarAsync(10, 5, Fabrica.Candidato(5)));

            await _candidaturas.Received(1).EncerrarSeAtivaAsync(10, 5, StatusCandidatura.Retirada, Arg.Any<DateTime>());
            await _candidaturas.DidNotReceive().DeleteAsync(Arg.Any<Candidatura>());
        }

        [Fact]
        public async Task Empresa_dona_cancelando_grava_cancelada()
        {
            _candidaturas.EncerrarSeAtivaAsync(10, 5, StatusCandidatura.Cancelada, Arg.Any<DateTime>()).Returns(true);

            Assert.True(await _service.EncerrarAsync(10, 5, Fabrica.Empresa(7)));
            await _candidaturas.Received(1).EncerrarSeAtivaAsync(10, 5, StatusCandidatura.Cancelada, Arg.Any<DateTime>());
        }

        [Fact]
        public async Task Desistir_de_novo_responde_igual_sem_mudar_nada()
        {
            _candidaturas.EncerrarSeAtivaAsync(default, default, default, default).ReturnsForAnyArgs(false);
            _candidaturas.GetAsync(10, 5).Returns(Candidatura(StatusCandidatura.Retirada));

            Assert.True(await _service.EncerrarAsync(10, 5, Fabrica.Candidato(5)));
        }

        [Fact]
        public async Task Desistir_de_candidatura_que_nao_existe_e_404()
        {
            Assert.False(await _service.EncerrarAsync(10, 5, Fabrica.Candidato(5)));
        }

        [Theory]
        [InlineData(StatusCandidatura.Retirada)]
        [InlineData(StatusCandidatura.Cancelada)]
        public async Task Empresa_nao_encerra_pela_rota_de_status(StatusCandidatura status)
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.AlterarStatusAsync(10, 5, status));

            Assert.Equal(TipoErro.Invalido, erro.Tipo);
            await _candidaturas.DidNotReceiveWithAnyArgs().AlterarStatusSeAtivaAsync(default, default, default, default);
        }

        [Fact]
        public async Task Mudar_o_status_de_candidatura_retirada_e_409()
        {
            _candidaturas.GetAsync(10, 5).Returns(Candidatura(StatusCandidatura.Retirada));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.AlterarStatusAsync(10, 5, StatusCandidatura.Aprovada));

            Assert.Equal(TipoErro.Conflito, erro.Tipo);
        }

        [Fact]
        public async Task Mudar_o_status_de_candidatura_ativa_usa_update_condicional()
        {
            _candidaturas.GetAsync(10, 5).Returns(Candidatura(StatusCandidatura.Aprovada));

            var dto = await _service.AlterarStatusAsync(10, 5, StatusCandidatura.Aprovada);

            Assert.Equal(StatusCandidatura.Aprovada, dto!.Status);
            await _candidaturas.Received(1).AlterarStatusSeAtivaAsync(10, 5, StatusCandidatura.Aprovada, Arg.Any<DateTime>());
        }

        [Fact]
        public async Task Mudar_status_de_candidatura_inexistente_devolve_null()
        {
            Assert.Null(await _service.AlterarStatusAsync(10, 5, StatusCandidatura.EmAnalise));
        }

        [Fact]
        public async Task Interessados_da_vaga_mostram_so_quem_participa_e_o_historico_mostra_todos()
        {
            _candidaturas.GetByVagaAsync(10, null).Returns(
            [
                Candidatura(StatusCandidatura.Recebida, 5),
                Candidatura(StatusCandidatura.Retirada, 6),
                Candidatura(StatusCandidatura.Cancelada, 7)
            ]);

            Assert.Single((await _service.GetByVagaAsync(10))!);
            Assert.Equal(3, (await _service.GetByVagaAsync(10, historico: true))!.Count);
        }

        [Fact]
        public async Task Filtro_explicito_por_retirada_traz_as_retiradas()
        {
            _candidaturas.GetByVagaAsync(10, StatusCandidatura.Retirada).Returns([Candidatura(StatusCandidatura.Retirada)]);

            Assert.Single((await _service.GetByVagaAsync(10, StatusCandidatura.Retirada))!);
        }

        [Fact]
        public async Task Vaga_inexistente_nos_interessados_devolve_null()
        {
            Assert.Null(await _service.GetByVagaAsync(99));
        }

        [Fact]
        public void So_retirada_e_cancelada_encerram_a_participacao()
        {
            Assert.True(CandidaturaService.Encerrada(StatusCandidatura.Retirada));
            Assert.True(CandidaturaService.Encerrada(StatusCandidatura.Cancelada));
            Assert.False(CandidaturaService.Encerrada(StatusCandidatura.Recusada));
            Assert.False(CandidaturaService.Encerrada(StatusCandidatura.Recebida));
        }
    }

    /// <summary>RNF03: verificacao de saude para o monitor de disponibilidade.</summary>
    public class SaudeTests
    {
        [Fact]
        public async Task Sem_banco_responde_503_sem_expor_detalhes()
        {
            var opcoes = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql("Host=127.0.0.1;Port=1;Timeout=2;Pooling=false;Username=x;Password=x;Database=x")
                .Options;
            await using var contexto = new AppDbContext(opcoes);
            var controller = new SaudeController(contexto)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };

            var resposta = Assert.IsType<ObjectResult>(await controller.Get(CancellationToken.None));

            Assert.Equal(503, resposta.StatusCode);
            Assert.Contains("indisponivel", resposta.Value!.ToString());
            Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
        }
    }
}
