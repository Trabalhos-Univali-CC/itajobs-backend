using System.ComponentModel.DataAnnotations;
using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>
    /// Entrega 2 do plano: validade das vagas (RF05, RF07, RF09, RF10 · RN08, RN09 · TS06).
    /// </summary>
    public class VagaPrazoTests
    {
        private readonly IVagaRepository _vagas = Substitute.For<IVagaRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly RelogioFalso _relogio = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);
        private readonly VagaService _service;

        public VagaPrazoTests()
        {
            _service = new VagaService(_vagas, _empresas, _relogio);
            _empresas.GetByIdAsync(7).Returns(_empresa);
            // Como o repositorio real: devolve a vaga com a empresa carregada.
            _vagas.CreateAsync(Arg.Any<Vaga>()).Returns(ci => { var v = ci.Arg<Vaga>(); v.Empresa = _empresa; return v; });
        }

        private static VagaCreateDTO NovaVagaDTO(int? prazoDias) => new()
        {
            IdEmpresa = 7,
            Cargo = "Soldador",
            Descricao = "Solda naval",
            TipoContrato = TipoContrato.Clt,
            Jornada = Jornada.Integral,
            PrazoDias = prazoDias
        };

        private static List<ValidationResult> Validar(object dto)
        {
            var erros = new List<ValidationResult>();
            Validator.TryValidateObject(dto, new ValidationContext(dto), erros, validateAllProperties: true);
            return erros;
        }

        // ---------- Regra do instante de vencimento ----------

        [Fact]
        public void Vaga_aberta_antes_do_vencimento_conta_como_aberta()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddSeconds(1));
            Assert.Equal(StatusVaga.Aberta, vaga.StatusEm(_relogio.AgoraUtc));
            Assert.False(vaga.VencidaEm(_relogio.AgoraUtc));
        }

        [Fact]
        public void No_instante_exato_do_vencimento_a_vaga_conta_como_encerrada()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc);
            Assert.True(vaga.VencidaEm(_relogio.AgoraUtc));
            Assert.Equal(StatusVaga.Encerrada, vaga.StatusEm(_relogio.AgoraUtc));
        }

        [Fact]
        public void Vaga_fechada_a_mao_continua_encerrada_mesmo_dentro_do_prazo()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(10), StatusVaga.Encerrada);
            Assert.Equal(StatusVaga.Encerrada, vaga.StatusEm(_relogio.AgoraUtc));
        }

        // ---------- prazoDias: 1 a 90 ----------

        [Theory]
        [InlineData(1)]
        [InlineData(30)]
        [InlineData(90)]
        public void PrazoDias_de_1_a_90_e_aceito(int dias)
        {
            Assert.Empty(Validar(NovaVagaDTO(dias)));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(91)]
        public void PrazoDias_zero_negativo_ou_acima_de_90_e_recusado(int dias)
        {
            var erros = Validar(NovaVagaDTO(dias));
            Assert.Contains(erros, e => e.MemberNames.Contains(nameof(VagaCreateDTO.PrazoDias)));
        }

        [Fact]
        public async Task Criar_calcula_o_vencimento_no_servidor_a_partir_do_prazo()
        {
            var criada = await _service.CreateAsync(NovaVagaDTO(1));

            Assert.Equal(_relogio.AgoraUtc.AddDays(1), criada.ExpiraEm);
            Assert.Equal(DateTimeKind.Utc, criada.ExpiraEm.Kind);
            Assert.Equal(StatusVaga.Aberta, criada.Status);
        }

        [Fact]
        public async Task Criar_com_90_dias_vence_em_90_dias()
        {
            var criada = await _service.CreateAsync(NovaVagaDTO(90));
            Assert.Equal(_relogio.AgoraUtc.AddDays(90), criada.ExpiraEm);
        }

        [Fact]
        public async Task Criar_sem_prazo_usa_o_padrao_para_nao_quebrar_o_frontend_atual()
        {
            var criada = await _service.CreateAsync(NovaVagaDTO(null));
            Assert.Equal(_relogio.AgoraUtc.AddDays(VagaService.PrazoPadraoDias), criada.ExpiraEm);
        }

        [Fact]
        public async Task Editar_preserva_o_vencimento_mesmo_com_prazoDias_no_corpo()
        {
            var vencimento = _relogio.AgoraUtc.AddDays(5);
            var vaga = Fabrica.NovaVaga(_empresa, vencimento, id: 3);
            _vagas.GetByIdAsync(3).Returns(vaga);

            var atualizada = await _service.UpdateAsync(3, NovaVagaDTO(90));

            Assert.Equal(vencimento, atualizada!.ExpiraEm);
        }

        // ---------- Reabertura e exclusao ----------

        [Fact]
        public async Task Reabrir_vaga_vencida_e_recusado_com_409()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(-1), StatusVaga.Encerrada, id: 3);
            _vagas.GetByIdAsync(3).Returns(vaga);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.AlterarStatusAsync(3, StatusVaga.Aberta));

            Assert.Equal(TipoErro.Conflito, erro.Tipo);
            await _vagas.DidNotReceive().UpdateAsync(Arg.Any<Vaga>());
        }

        [Fact]
        public async Task Reabrir_vaga_fechada_dentro_do_prazo_funciona()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(3), StatusVaga.Encerrada, id: 3);
            _vagas.GetByIdAsync(3).Returns(vaga);

            var reaberta = await _service.AlterarStatusAsync(3, StatusVaga.Aberta);

            Assert.Equal(StatusVaga.Aberta, reaberta!.Status);
        }

        [Fact]
        public async Task Excluir_antes_do_vencimento_e_recusado_com_409()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddMinutes(1), id: 3);
            _vagas.GetByIdAsync(3).Returns(vaga);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.DeleteAsync(3));

            Assert.Equal(TipoErro.Conflito, erro.Tipo);
            await _vagas.DidNotReceive().DeleteAsync(Arg.Any<Vaga>());
        }

        [Fact]
        public async Task Fechar_a_mao_nao_libera_a_exclusao_antecipada()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(2), StatusVaga.Encerrada, id: 3);
            _vagas.GetByIdAsync(3).Returns(vaga);

            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.DeleteAsync(3));
        }

        [Fact]
        public async Task Excluir_no_instante_do_vencimento_funciona()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc, id: 3);
            _vagas.GetByIdAsync(3).Returns(vaga);

            Assert.True(await _service.DeleteAsync(3));
            await _vagas.Received(1).DeleteAsync(vaga);
        }

        // ---------- Busca ----------

        [Fact]
        public async Task Busca_publica_sem_status_pede_so_as_abertas_com_o_mesmo_agora()
        {
            _vagas.GetPaginaAsync(Arg.Any<VagaFiltro>()).Returns((new List<Vaga>(), 0));

            await _service.BuscarAsync(new VagaFiltroDTO());

            await _vagas.Received(1).GetPaginaAsync(Arg.Is<VagaFiltro>(f =>
                f.Status == StatusVaga.Aberta && f.AgoraUtc == _relogio.AgoraUtc));
        }

        [Fact]
        public async Task Candidato_buscando_por_empresa_ve_so_as_abertas()
        {
            _vagas.GetPaginaAsync(Arg.Any<VagaFiltro>()).Returns((new List<Vaga>(), 0));

            await _service.BuscarAsync(new VagaFiltroDTO { IdEmpresa = 7 }, Fabrica.Candidato(1));

            await _vagas.Received(1).GetPaginaAsync(Arg.Is<VagaFiltro>(f => f.Status == StatusVaga.Aberta));
        }

        [Fact]
        public async Task Outra_empresa_buscando_por_empresa_ve_so_as_abertas()
        {
            _vagas.GetPaginaAsync(Arg.Any<VagaFiltro>()).Returns((new List<Vaga>(), 0));

            await _service.BuscarAsync(new VagaFiltroDTO { IdEmpresa = 7 }, Fabrica.Empresa(8));

            await _vagas.Received(1).GetPaginaAsync(Arg.Is<VagaFiltro>(f => f.Status == StatusVaga.Aberta));
        }

        [Fact]
        public async Task Painel_da_propria_empresa_ve_todas_inclusive_vencidas()
        {
            _vagas.GetPaginaAsync(Arg.Any<VagaFiltro>()).Returns((new List<Vaga>(), 0));

            await _service.BuscarAsync(new VagaFiltroDTO { IdEmpresa = 7 }, Fabrica.Empresa(7));

            await _vagas.Received(1).GetPaginaAsync(Arg.Is<VagaFiltro>(f => f.Status == null));
        }

        [Fact]
        public async Task Detalhe_de_vaga_vencida_mostra_encerrada_sem_esperar_a_rotina()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddSeconds(-1), id: 3);
            _vagas.GetByIdAsync(3).Returns(vaga);

            var dto = await _service.GetByIdAsync(3);

            Assert.Equal(StatusVaga.Aberta, vaga.Status); // ainda nao gravado
            Assert.Equal(StatusVaga.Encerrada, dto!.Status);
        }

        [Fact]
        public async Task Rotina_de_encerramento_usa_o_relogio_da_api()
        {
            _vagas.EncerrarVencidasAsync(Arg.Any<DateTime>()).Returns(2);

            Assert.Equal(2, await _service.EncerrarVencidasAsync());
            await _vagas.Received(1).EncerrarVencidasAsync(_relogio.AgoraUtc);
        }
    }
}
