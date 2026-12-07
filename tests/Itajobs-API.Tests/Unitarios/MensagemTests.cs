using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unitarios
{
    /// <summary>RF13 - mensagem da empresa para o candidato por e-mail, sem envio duplicado (RN12).</summary>
    public class MensagemTests
    {
        private readonly IMensagemRepository _mensagens = Substitute.For<IMensagemRepository>();
        private readonly IEmailService _email = Substitute.For<IEmailService>();
        private readonly UsuarioCandidato _candidato = Fabrica.NovoCandidato(id: 5);
        private readonly MensagemService _service;

        public MensagemTests()
        {
            var candidatos = Substitute.For<ICandidatoRepository>();
            var empresas = Substitute.For<IEmpresaRepository>();
            candidatos.GetByIdAsync(5).Returns(_candidato);
            empresas.GetByIdAsync(7).Returns(Fabrica.NovaEmpresa(id: 7));
            _email.EnviarAsync(default!, default!, default!, default).ReturnsForAnyArgs(true);
            _service = new MensagemService(_mensagens, candidatos, empresas, _email, new RelogioFalso());
        }

        private static MensagemCreateDTO Dto(string assunto = "Entrevista", string mensagem = "Gostariamos de conversar sobre uma vaga.", string? chave = null) =>
            new() { Assunto = assunto, Mensagem = mensagem, ChaveIdempotencia = chave };

        /// <summary>Como o MensagemController responde: 201 nova, 200 repetida, 502 se o e-mail falhou.</summary>
        private async Task<int> Enviar(int idCandidato, MensagemCreateDTO dto)
        {
            try
            {
                var (mensagem, nova) = await _service.EnviarAsync(7, idCandidato, dto);
                return mensagem.Status != StatusMensagem.Enviada ? 502 : nova ? 201 : 200;
            }
            catch (RegraNegocioException erro)
            {
                return Api.Codigo(erro.Tipo);
            }
        }

        [Theory]
        [InlineData("Entrevista", "Gostariamos de conversar sobre uma vaga.", 201)]
        [InlineData("   a   ", "Gostariamos de conversar sobre uma vaga.", 400)]  // assunto so com espacos
        [InlineData("Entrevista", "      curta      ", 400)]                       // mensagem curta
        public async Task EnviarMensagem(string assunto, string mensagem, int esperado)
        {
            Assert.Equal(esperado, await Enviar(5, Dto(assunto, mensagem)));
        }

        [Theory]
        [InlineData(5, 201)]    // pode ser qualquer candidato, mesmo sem curriculo ou candidatura
        [InlineData(999, 404)]
        public async Task Destinatario(int idCandidato, int esperado)
        {
            Assert.Equal(esperado, await Enviar(idCandidato, Dto()));
        }

        [Theory]
        [InlineData(true, 201)]
        [InlineData(false, 502)]  // e-mail nao saiu: fica gravada como "falhou", nunca como enviada
        public async Task FalhaNoEmail(bool emailSaiu, int esperado)
        {
            _email.EnviarAsync(default!, default!, default!, default).ReturnsForAnyArgs(emailSaiu);

            Assert.Equal(esperado, await Enviar(5, Dto()));
        }

        /// <summary>Clicar duas vezes em "enviar" (mesma chave) nao manda dois e-mails.</summary>
        [Theory]
        [InlineData(StatusMensagem.Enviada, "mesmo texto", 200, false)]   // ja foi: nao reenvia
        [InlineData(StatusMensagem.Falhou, "mesmo texto", 200, true)]     // tinha falhado: reenvia a mesma
        [InlineData(StatusMensagem.Pendente, "mesmo texto", 409, false)]  // outra requisicao esta enviando
        [InlineData(StatusMensagem.Enviada, "outro texto", 409, false)]   // chave reaproveitada com outro texto
        public async Task MesmaChave(StatusMensagem anterior, string texto, int esperado, bool reenviou)
        {
            _mensagens.GetByChaveAsync(7, "chave-123456").Returns(new MensagemContato
            {
                Id = 1, IdEmpresa = 7, IdCandidato = 5, Candidato = _candidato,
                Assunto = "Entrevista",
                Corpo = texto == "mesmo texto" ? "Gostariamos de conversar sobre uma vaga." : "Outra mensagem qualquer.",
                Status = anterior, Tentativas = 1, ChaveIdempotencia = "chave-123456"
            });
            _mensagens.ReservarReenvioAsync(1).Returns(anterior == StatusMensagem.Falhou);
            _email.ClearReceivedCalls();

            Assert.Equal(esperado, await Enviar(5, Dto(chave: "chave-123456")));
            Assert.Equal(reenviou, _email.ReceivedCalls().Any());
            await _mensagens.DidNotReceive().AddAsync(Arg.Any<MensagemContato>());  // nunca duplica
        }
    }
}
