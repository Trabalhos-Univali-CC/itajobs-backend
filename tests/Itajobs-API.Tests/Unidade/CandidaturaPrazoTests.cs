using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>RF07/RF08: candidatura em vaga aberta, fechada, vencida e sem curriculo.</summary>
    public class CandidaturaPrazoTests
    {
        private readonly ICandidaturaRepository _candidaturas = Substitute.For<ICandidaturaRepository>();
        private readonly IVagaRepository _vagas = Substitute.For<IVagaRepository>();
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly RelogioFalso _relogio = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);
        private readonly UsuarioCandidato _candidato = Fabrica.NovoCandidato(id: 5, comCurriculo: true);
        private readonly CandidaturaService _service;

        public CandidaturaPrazoTests()
        {
            _service = new CandidaturaService(_candidaturas, _vagas, _candidatos, _relogio);
            _candidatos.GetByIdAsync(5).Returns(_candidato);
        }

        private void VagaNoBanco(Vaga vaga, (StatusVaga, DateTime)? lidaComTrava = null)
        {
            _vagas.GetByIdAsync(vaga.Id).Returns(vaga);
            _candidaturas.CreateAsync(Arg.Any<Candidatura>(), Arg.Any<Action<(StatusVaga Status, DateTime ExpiraEm)?>>())
                .Returns(ci =>
                {
                    // O repositorio chama a conferencia com o que leu ja com a vaga travada.
                    ci.Arg<Action<(StatusVaga Status, DateTime ExpiraEm)?>>()(lidaComTrava ?? (vaga.Status, vaga.ExpiraEm));
                    var c = ci.Arg<Candidatura>();
                    c.DataCandidatura = DateTime.Now;
                    return c;
                });
        }

        private Task<CandidaturaDTO?> Candidatar(int idVaga) =>
            _service.CreateAsync(idVaga, new CandidaturaCreateDTO { IdCandidato = 5 });

        [Fact]
        public async Task Candidatura_antes_do_vencimento_e_aceita()
        {
            VagaNoBanco(Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddMinutes(1), id: 10));

            var criada = await Candidatar(10);

            Assert.NotNull(criada);
            Assert.Equal(StatusVaga.Aberta, criada!.StatusVaga);
        }

        [Fact]
        public async Task Candidatura_no_instante_do_vencimento_e_recusada_mesmo_por_acesso_direto()
        {
            VagaNoBanco(Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc, id: 10));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => Candidatar(10));

            Assert.Equal(TipoErro.Invalido, erro.Tipo);
            Assert.Contains("prazo", erro.Message);
            await _candidaturas.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!);
        }

        [Fact]
        public async Task Candidatura_em_vaga_fechada_e_recusada()
        {
            VagaNoBanco(Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(5), StatusVaga.Encerrada, id: 10));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => Candidatar(10));
            Assert.Contains("encerrada", erro.Message);
        }

        [Fact]
        public async Task Vaga_encerrada_por_outra_request_durante_a_candidatura_e_recusada_na_conferencia_com_trava()
        {
            // Na leitura inicial a vaga estava aberta; com a trava, ja estava encerrada.
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(5), id: 10);
            VagaNoBanco(vaga, lidaComTrava: (StatusVaga.Encerrada, vaga.ExpiraEm));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => Candidatar(10));
            Assert.Contains("encerrada", erro.Message);
        }

        [Fact]
        public async Task Candidatura_duplicada_e_recusada_com_409()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(5), id: 10);
            VagaNoBanco(vaga);
            _candidaturas.GetAsync(10, 5).Returns(new Candidatura { IdVaga = 10, IdCandidato = 5, Vaga = vaga, Candidato = _candidato });

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => Candidatar(10));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);
        }

        [Fact]
        public async Task Candidato_sem_curriculo_nao_se_candidata()
        {
            var semCurriculo = Fabrica.NovoCandidato(id: 6);
            _candidatos.GetByIdAsync(6).Returns(semCurriculo);
            VagaNoBanco(Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(5), id: 10));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.CreateAsync(10, new CandidaturaCreateDTO { IdCandidato = 6 }));

            Assert.Contains("curriculo", erro.Message);
        }

        [Fact]
        public async Task Historico_mostra_vaga_vencida_como_encerrada()
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddDays(-1), id: 10);
            _candidatos.GetByIdAsync(5).Returns(_candidato);
            _candidaturas.GetByCandidatoAsync(5).Returns(
            [
                new Candidatura { IdVaga = 10, Vaga = vaga, IdCandidato = 5, Candidato = _candidato }
            ]);

            var historico = await _service.GetByCandidatoAsync(5);

            Assert.Equal(StatusVaga.Encerrada, Assert.Single(historico!).StatusVaga);
        }
    }
}
