using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;

namespace Itajobs_API.src.Services
{
    /// <summary>
    /// Mensagem de uma empresa a um candidato, por e-mail (RF13, RN12, US14).
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>So empresa logada envia, em nome dela mesma (o remetente vem do token).</item>
    /// <item>Qualquer candidato cadastrado recebe, sem candidatura anterior e mesmo sem curriculo.</item>
    /// <item>Toda tentativa fica gravada com o resultado (auditoria). O e-mail sai com Reply-To da empresa.</item>
    /// <item>Com <c>chaveIdempotencia</c>, repetir o envio nao duplica: a ja enviada volta como esta;
    /// a que falhou e reenviada. A mesma chave com outro conteudo e recusada.</item>
    /// </list>
    /// </remarks>
    public class MensagemService
    {
        private readonly IMensagemRepository _repository;
        private readonly ICandidatoRepository _candidatoRepository;
        private readonly IEmpresaRepository _empresaRepository;
        private readonly IEmailService _email;
        private readonly TimeProvider _relogio;

        public MensagemService(
            IMensagemRepository repository,
            ICandidatoRepository candidatoRepository,
            IEmpresaRepository empresaRepository,
            IEmailService email,
            TimeProvider relogio)
        {
            _repository = repository;
            _candidatoRepository = candidatoRepository;
            _empresaRepository = empresaRepository;
            _email = email;
            _relogio = relogio;
        }

        /// <summary>
        /// Envia (ou reenvia). <c>Nova</c> diz se a mensagem foi criada agora. Olhe o
        /// <c>Status</c> do resultado: <c>Falhou</c> quer dizer que o e-mail nao saiu.
        /// </summary>
        public async Task<(MensagemDTO Mensagem, bool Nova)> EnviarAsync(int idEmpresa, int idCandidato, MensagemCreateDTO dto)
        {
            var assunto = dto.Assunto.Trim();
            var corpo = dto.Mensagem.Trim();
            if (assunto.Length < 3 || corpo.Length < 10)
            {
                throw new RegraNegocioException(TipoErro.Invalido,
                    "Informe um assunto (3 caracteres ou mais) e uma mensagem (10 caracteres ou mais).");
            }

            var candidato = await _candidatoRepository.GetByIdAsync(idCandidato)
                ?? throw new RegraNegocioException(TipoErro.NaoEncontrado, $"Candidato {idCandidato} nao encontrado.");

            var empresa = await _empresaRepository.GetByIdAsync(idEmpresa)
                ?? throw new RegraNegocioException(TipoErro.NaoEncontrado, $"Empresa {idEmpresa} nao encontrada.");

            var chave = string.IsNullOrWhiteSpace(dto.ChaveIdempotencia) ? null : dto.ChaveIdempotencia.Trim();
            var nova = false;

            var mensagem = chave is null ? null : await _repository.GetByChaveAsync(idEmpresa, chave);
            if (mensagem is not null)
            {
                if (mensagem.IdCandidato != idCandidato || mensagem.Assunto != assunto || mensagem.Corpo != corpo)
                {
                    throw new RegraNegocioException(TipoErro.Conflito,
                        "Esta chaveIdempotencia ja foi usada em outra mensagem. Gere uma chave nova para cada mensagem.");
                }

                if (mensagem.Status == StatusMensagem.Enviada)
                {
                    return (ToDTO(mensagem), false);
                }

                if (!await _repository.ReservarReenvioAsync(mensagem.Id))
                {
                    throw new RegraNegocioException(TipoErro.Conflito,
                        "Esta mensagem ja esta sendo enviada. Aguarde e consulte o resultado.");
                }
            }
            else
            {
                mensagem = new MensagemContato
                {
                    IdEmpresa = idEmpresa,
                    IdCandidato = idCandidato,
                    Candidato = candidato,
                    Assunto = assunto,
                    Corpo = corpo,
                    Status = StatusMensagem.Pendente,
                    ChaveIdempotencia = chave
                };

                // Duas requests com a mesma chave ao mesmo tempo: a segunda bate no indice
                // unico (409) e nao envia nada.
                await _repository.AddAsync(mensagem);
                nova = true;
            }

            var enviado = await _email.EnviarAsync(
                candidato.Contato.Email,
                $"[ItaJobs] {assunto}",
                MontarCorpo(empresa, corpo),
                responderPara: empresa.Contato.Email);

            mensagem.Tentativas++;
            mensagem.Status = enviado ? StatusMensagem.Enviada : StatusMensagem.Falhou;
            if (enviado)
            {
                mensagem.EnviadaEm = VagaService.AgoraUtc(_relogio);
            }

            await _repository.UpdateAsync(mensagem);
            return (ToDTO(mensagem), nova);
        }

        /// <summary>Ate 200, das mais novas. <c>null</c> = empresa nao encontrada.</summary>
        public async Task<List<MensagemDTO>?> GetByEmpresaAsync(int idEmpresa)
        {
            if (!await _empresaRepository.ExisteAsync(idEmpresa))
            {
                return null;
            }

            var mensagens = await _repository.GetByEmpresaAsync(idEmpresa, 200);
            return mensagens.Select(ToDTO).ToList();
        }

        private static string MontarCorpo(UsuarioEmpresa empresa, string corpo) =>
            $"A empresa {empresa.Nome} enviou esta mensagem pelo ItaJobs:\n\n"
            + $"{corpo}\n\n"
            + "---\n"
            + $"Para responder, use o \"Responder\" do seu e-mail ou escreva para {empresa.Contato.Email}.";

        private static MensagemDTO ToDTO(MensagemContato mensagem) => new()
        {
            Id = mensagem.Id,
            IdEmpresa = mensagem.IdEmpresa,
            IdCandidato = mensagem.IdCandidato,
            NomeCandidato = $"{mensagem.Candidato.Nome} {mensagem.Candidato.Sobrenome}",
            Assunto = mensagem.Assunto,
            Mensagem = mensagem.Corpo,
            Status = mensagem.Status,
            Tentativas = mensagem.Tentativas,
            CriadaEm = DateTime.SpecifyKind(mensagem.CriadaEm, DateTimeKind.Utc),
            EnviadaEm = mensagem.EnviadaEm is null ? null : DateTime.SpecifyKind(mensagem.EnviadaEm.Value, DateTimeKind.Utc)
        };
    }
}
