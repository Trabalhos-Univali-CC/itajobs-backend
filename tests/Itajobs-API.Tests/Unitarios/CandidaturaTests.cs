using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unitarios
{
    /// <summary>RF07/RF08 - candidatura: so em vaga aberta e no prazo, com curriculo, uma vez por vaga (RN07).</summary>
    public class CandidaturaTests
    {
        private readonly ICandidaturaRepository _candidaturas = Substitute.For<ICandidaturaRepository>();
        private readonly IVagaRepository _vagas = Substitute.For<IVagaRepository>();
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly RelogioFalso _relogio = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);
        private readonly UsuarioCandidato _candidato = Fabrica.NovoCandidato(id: 5, comCurriculo: true);
        private readonly CandidaturaService _service;
        private Vaga? _vaga;

        public CandidaturaTests()
        {
            _service = new CandidaturaService(_candidaturas, _vagas, _candidatos, _relogio);
            _candidatos.GetByIdAsync(5).Returns(_candidato);
            _candidatos.GetByIdAsync(6).Returns(Fabrica.NovoCandidato(id: 6));  // sem curriculo
        }

        /// <summary>
        /// Vaga 10 no "banco". O repositorio confere de novo a vaga ja travada (FOR SHARE);
        /// "statusNaTrava" simula outra requisicao fechando a vaga nesse meio tempo.
        /// </summary>
        private Vaga VagaNoBanco(double minutosParaVencer, StatusVaga status = StatusVaga.Aberta, StatusVaga? statusNaTrava = null)
        {
            var vaga = Fabrica.NovaVaga(_empresa, _relogio.AgoraUtc.AddMinutes(minutosParaVencer), status, id: 10);
            _vaga = vaga;
            _vagas.GetByIdAsync(10).Returns(vaga);
            _candidaturas.CreateAsync(Arg.Any<Candidatura>(), Arg.Any<Action<(StatusVaga Status, DateTime ExpiraEm)?>>())
                .Returns(ci =>
                {
                    ci.Arg<Action<(StatusVaga Status, DateTime ExpiraEm)?>>()((statusNaTrava ?? vaga.Status, vaga.ExpiraEm));
                    return ci.Arg<Candidatura>();
                });
            return vaga;
        }

        private Candidatura Existente(StatusCandidatura status, int idCandidato = 5) => new()
        {
            IdVaga = 10, Vaga = _vaga!, IdCandidato = idCandidato, Candidato = _candidato, Status = status
        };

        // ---------------------------------------------------------------- Candidatar

        [Theory]
        [InlineData("aberta", 201)]
        [InlineData("vence agora", 400)]          // no instante do vencimento ja esta fechada
        [InlineData("vencida", 400)]
        [InlineData("fechada pela empresa", 400)]
        [InlineData("fechada durante a inscricao", 400)]  // concorrencia: outra requisicao fechou
        public async Task Candidatar(string vaga, int esperado)
        {
            switch (vaga)
            {
                case "aberta": VagaNoBanco(60); break;
                case "vence agora": VagaNoBanco(0); break;
                case "vencida": VagaNoBanco(-60); break;
                case "fechada pela empresa": VagaNoBanco(60, StatusVaga.Encerrada); break;
                case "fechada durante a inscricao": VagaNoBanco(60, statusNaTrava: StatusVaga.Encerrada); break;
            }

            var obtido = await Api.Status(() => _service.CreateAsync(10, new CandidaturaCreateDTO { IdCandidato = 5 }), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(5, 201)]
        [InlineData(6, 400)]  // candidato sem curriculo
        public async Task CandidatarComCurriculo(int idCandidato, int esperado)
        {
            VagaNoBanco(60);

            var obtido = await Api.Status(() => _service.CreateAsync(10, new CandidaturaCreateDTO { IdCandidato = idCandidato }), 201);

            Assert.Equal(esperado, obtido);
        }

        /// <summary>RN07: uma candidatura por vaga, mesmo depois de desistir ou ser cancelado.</summary>
        [Theory]
        [InlineData(StatusCandidatura.Recebida, 409)]
        [InlineData(StatusCandidatura.Retirada, 409)]
        [InlineData(StatusCandidatura.Cancelada, 409)]
        public async Task CandidatarDeNovo(StatusCandidatura anterior, int esperado)
        {
            VagaNoBanco(60);
            _candidaturas.GetAsync(10, 5).Returns(Existente(anterior));

            var obtido = await Api.Status(() => _service.CreateAsync(10, new CandidaturaCreateDTO { IdCandidato = 5 }), 201);

            Assert.Equal(esperado, obtido);
        }

        // ---------------------------------------------------------------- Encerrar (RN07)

        [Theory]
        [InlineData("candidato", StatusCandidatura.Retirada)]   // desistiu
        [InlineData("empresa", StatusCandidatura.Cancelada)]    // a empresa cancelou
        public async Task EncerrarCandidatura(string quem, StatusCandidatura esperado)
        {
            VagaNoBanco(60);
            var usuario = quem == "candidato" ? Fabrica.Candidato(5) : Fabrica.Empresa(7);
            _candidaturas.EncerrarSeAtivaAsync(10, 5, esperado, Arg.Any<DateTime>()).Returns(true);

            Assert.True(await _service.EncerrarAsync(10, 5, usuario));

            // grava o status (nao apaga a candidatura)
            await _candidaturas.Received(1).EncerrarSeAtivaAsync(10, 5, esperado, Arg.Any<DateTime>());
        }

        [Theory]
        [InlineData("ativa", 204)]
        [InlineData("ja retirada", 204)]  // repetir o pedido responde igual
        [InlineData("inexistente", 404)]
        public async Task Desistir(string candidatura, int esperado)
        {
            VagaNoBanco(60);
            _candidaturas.EncerrarSeAtivaAsync(10, 5, StatusCandidatura.Retirada, Arg.Any<DateTime>()).Returns(candidatura == "ativa");
            if (candidatura == "ja retirada")
            {
                _candidaturas.GetAsync(10, 5).Returns(Existente(StatusCandidatura.Retirada));
            }

            var obtido = await Api.Status(() => _service.EncerrarAsync(10, 5, Fabrica.Candidato(5)), 204);

            Assert.Equal(esperado, obtido);
        }

        // ---------------------------------------------------------------- Status pela empresa

        [Theory]
        [InlineData(StatusCandidatura.Recebida, StatusCandidatura.EmAnalise, 200)]
        [InlineData(StatusCandidatura.EmAnalise, StatusCandidatura.Aprovada, 200)]
        [InlineData(StatusCandidatura.Retirada, StatusCandidatura.Aprovada, 409)]  // candidato ja desistiu
        [InlineData(StatusCandidatura.Recebida, StatusCandidatura.Retirada, 400)]  // so o candidato desiste
        [InlineData(StatusCandidatura.Recebida, StatusCandidatura.Cancelada, 400)] // cancelar e pelo DELETE
        public async Task AlterarStatus(StatusCandidatura atual, StatusCandidatura novo, int esperado)
        {
            VagaNoBanco(60);
            _candidaturas.GetAsync(10, 5).Returns(Existente(atual));

            var obtido = await Api.Status(() => _service.AlterarStatusAsync(10, 5, novo));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(false, 1)]  // lista de interessados: so quem ainda participa
        [InlineData(true, 3)]   // historico: todos
        public async Task Interessados(bool historico, int esperado)
        {
            VagaNoBanco(60);
            _candidaturas.GetByVagaAsync(10, null).Returns(
            [
                Existente(StatusCandidatura.Recebida, 5),
                Existente(StatusCandidatura.Retirada, 6),
                Existente(StatusCandidatura.Cancelada, 7)
            ]);

            var lista = await _service.GetByVagaAsync(10, historico: historico);

            Assert.Equal(esperado, lista!.Count);
        }

        [Theory]
        [InlineData(-1, StatusVaga.Encerrada)]  // vencida aparece encerrada mesmo antes da rotina rodar
        [InlineData(1, StatusVaga.Aberta)]
        public async Task HistoricoDoCandidato(int diasParaVencer, StatusVaga esperado)
        {
            var vaga = VagaNoBanco(diasParaVencer * 24 * 60);
            _candidaturas.GetByCandidatoAsync(5).Returns([new Candidatura { IdVaga = 10, Vaga = vaga, IdCandidato = 5, Candidato = _candidato }]);

            var historico = await _service.GetByCandidatoAsync(5);

            Assert.Equal(esperado, Assert.Single(historico!).StatusVaga);
        }
    }
}
