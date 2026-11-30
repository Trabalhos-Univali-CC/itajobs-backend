using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>Entrega 4 do plano: mensagem da empresa ao candidato (RF13 · RN12 · US14).</summary>
    public class MensagemServiceTests
    {
        private readonly IMensagemRepository _mensagens = Substitute.For<IMensagemRepository>();
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly IEmailService _email = Substitute.For<IEmailService>();
        private readonly MensagemService _service;
        private readonly UsuarioCandidato _candidatoSemCurriculo = Fabrica.NovoCandidato(id: 5);
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);

        public MensagemServiceTests()
        {
            _service = new MensagemService(_mensagens, _candidatos, _empresas, _email, new RelogioFalso());
            _candidatos.GetByIdAsync(5).Returns(_candidatoSemCurriculo);
            _empresas.GetByIdAsync(7).Returns(_empresa);
            _email.EnviarAsync(default!, default!, default!, default).ReturnsForAnyArgs(true);
        }

        private static MensagemCreateDTO Dto(string? chave = null) => new()
        {
            Assunto = "Entrevista",
            Mensagem = "Gostariamos de conversar sobre uma vaga.",
            ChaveIdempotencia = chave
        };

        [Fact]
        public async Task Empresa_envia_para_candidato_sem_curriculo_e_sem_candidatura()
        {
            var (mensagem, nova) = await _service.EnviarAsync(7, 5, Dto());

            Assert.True(nova);
            Assert.Equal(StatusMensagem.Enviada, mensagem.Status);
            Assert.Equal(1, mensagem.Tentativas);
            Assert.NotNull(mensagem.EnviadaEm);
            await _mensagens.Received(1).AddAsync(Arg.Is<MensagemContato>(m => m.IdEmpresa == 7 && m.IdCandidato == 5));
        }

        [Fact]
        public async Task O_email_vai_para_o_candidato_com_resposta_para_a_empresa()
        {
            await _service.EnviarAsync(7, 5, Dto());

            await _email.Received(1).EnviarAsync(
                _candidatoSemCurriculo.Contato.Email,
                "[ItaJobs] Entrevista",
                Arg.Is<string>(c => c.Contains(_empresa.Nome) && c.Contains("Gostariamos")),
                _empresa.Contato.Email);
        }

        [Fact]
        public async Task Falha_no_envio_fica_registrada_como_falhou_e_nao_como_sucesso()
        {
            _email.EnviarAsync(default!, default!, default!, default).ReturnsForAnyArgs(false);

            var (mensagem, _) = await _service.EnviarAsync(7, 5, Dto());

            Assert.Equal(StatusMensagem.Falhou, mensagem.Status);
            Assert.Null(mensagem.EnviadaEm);
            await _mensagens.Received(1).UpdateAsync(Arg.Is<MensagemContato>(m => m.Status == StatusMensagem.Falhou));
        }

        [Fact]
        public async Task Destinatario_inexistente_e_404()
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.EnviarAsync(7, 999, Dto()));

            Assert.Equal(TipoErro.NaoEncontrado, erro.Tipo);
            await _email.DidNotReceiveWithAnyArgs().EnviarAsync(default!, default!, default!, default);
        }

        [Fact]
        public async Task Assunto_ou_mensagem_so_com_espacos_sao_recusados()
        {
            var dto = new MensagemCreateDTO { Assunto = "   a   ", Mensagem = "          curta      " };

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.EnviarAsync(7, 5, dto));
            Assert.Equal(TipoErro.Invalido, erro.Tipo);
        }

        [Fact]
        public async Task Repetir_com_a_mesma_chave_depois_de_enviada_nao_reenvia()
        {
            _mensagens.GetByChaveAsync(7, "chave-123456").Returns(new MensagemContato
            {
                Id = 1, IdEmpresa = 7, IdCandidato = 5, Candidato = _candidatoSemCurriculo,
                Assunto = "Entrevista", Corpo = "Gostariamos de conversar sobre uma vaga.",
                Status = StatusMensagem.Enviada, Tentativas = 1, ChaveIdempotencia = "chave-123456"
            });

            var (mensagem, nova) = await _service.EnviarAsync(7, 5, Dto("chave-123456"));

            Assert.False(nova);
            Assert.Equal(StatusMensagem.Enviada, mensagem.Status);
            await _email.DidNotReceiveWithAnyArgs().EnviarAsync(default!, default!, default!, default);
            await _mensagens.DidNotReceive().AddAsync(Arg.Any<MensagemContato>());
        }

        [Fact]
        public async Task Repetir_depois_de_falha_reenvia_a_mesma_mensagem_sem_duplicar()
        {
            var falhou = new MensagemContato
            {
                Id = 1, IdEmpresa = 7, IdCandidato = 5, Candidato = _candidatoSemCurriculo,
                Assunto = "Entrevista", Corpo = "Gostariamos de conversar sobre uma vaga.",
                Status = StatusMensagem.Falhou, Tentativas = 1, ChaveIdempotencia = "chave-123456"
            };
            _mensagens.GetByChaveAsync(7, "chave-123456").Returns(falhou);
            _mensagens.ReservarReenvioAsync(1).Returns(true);

            var (mensagem, nova) = await _service.EnviarAsync(7, 5, Dto("chave-123456"));

            Assert.False(nova);
            Assert.Equal(StatusMensagem.Enviada, mensagem.Status);
            Assert.Equal(2, mensagem.Tentativas);
            await _mensagens.DidNotReceive().AddAsync(Arg.Any<MensagemContato>());
        }

        [Fact]
        public async Task Reenvio_ja_em_andamento_em_outra_request_e_409_e_nao_envia()
        {
            _mensagens.GetByChaveAsync(7, "chave-123456").Returns(new MensagemContato
            {
                Id = 1, IdEmpresa = 7, IdCandidato = 5, Candidato = _candidatoSemCurriculo,
                Assunto = "Entrevista", Corpo = "Gostariamos de conversar sobre uma vaga.",
                Status = StatusMensagem.Pendente, ChaveIdempotencia = "chave-123456"
            });
            _mensagens.ReservarReenvioAsync(1).Returns(false);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.EnviarAsync(7, 5, Dto("chave-123456")));

            Assert.Equal(TipoErro.Conflito, erro.Tipo);
            await _email.DidNotReceiveWithAnyArgs().EnviarAsync(default!, default!, default!, default);
        }

        [Fact]
        public async Task Mesma_chave_com_outro_conteudo_e_409()
        {
            _mensagens.GetByChaveAsync(7, "chave-123456").Returns(new MensagemContato
            {
                Id = 1, IdEmpresa = 7, IdCandidato = 5, Candidato = _candidatoSemCurriculo,
                Assunto = "Outro assunto", Corpo = "Outra mensagem qualquer.",
                Status = StatusMensagem.Enviada, ChaveIdempotencia = "chave-123456"
            });

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.EnviarAsync(7, 5, Dto("chave-123456")));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);
        }
    }
}
