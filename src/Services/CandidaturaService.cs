using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Utils;

namespace Itajobs_API.src.Services
{
    /// <summary>
    /// Regras da candidatura (o *:* entre vaga e candidato).
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>A vaga e o candidato precisam existir.</item>
    /// <item>O candidato so se candidata depois de criar o curriculo.</item>
    /// <item>RN07: uma candidatura por vaga e candidato ao longo do historico. Desistir (candidato)
    /// ou cancelar (empresa) nao apaga: grava "retirada"/"cancelada" com a data, a pessoa sai da
    /// selecao e nao pode se candidatar de novo a mesma vaga.</item>
    /// <item>A avaliacao da empresa continua liberada para quem se candidatou, mesmo que tenha retirado.</item>
    /// <item>Vaga encerrada ou vencida nao aceita candidatura nova, nem por acesso direto. A conferencia final e feita com a vaga travada no banco.</item>
    /// <item>A candidatura nasce "recebida"; so a empresa dona da vaga muda o status.</item>
    /// </list>
    /// </remarks>
    public class CandidaturaService
    {
        private readonly ICandidaturaRepository _repository;
        private readonly IVagaRepository _vagaRepository;
        private readonly ICandidatoRepository _candidatoRepository;
        private readonly TimeProvider _relogio;

        public CandidaturaService(
            ICandidaturaRepository repository,
            IVagaRepository vagaRepository,
            ICandidatoRepository candidatoRepository,
            TimeProvider relogio)
        {
            _repository = repository;
            _vagaRepository = vagaRepository;
            _candidatoRepository = candidatoRepository;
            _relogio = relogio;
        }

        private DateTime Agora => VagaService.AgoraUtc(_relogio);

        /// <summary>Retirada (pelo candidato) e Cancelada (pela empresa): a participacao acabou.</summary>
        public static bool Encerrada(StatusCandidatura status) =>
            status is StatusCandidatura.Retirada or StatusCandidatura.Cancelada;

        /// <summary>
        /// <c>null</c> = vaga nao encontrada. Sem <paramref name="status"/>, traz quem ainda
        /// participa da selecao; com <paramref name="historico"/>, traz tambem as retiradas e
        /// canceladas.
        /// </summary>
        public async Task<List<CandidaturaDTO>?> GetByVagaAsync(int idVaga, StatusCandidatura? status = null, bool historico = false)
        {
            if (await _vagaRepository.GetByIdAsync(idVaga) is null)
            {
                return null;
            }

            var candidaturas = await _repository.GetByVagaAsync(idVaga, status);
            if (status is null && !historico)
            {
                candidaturas = candidaturas.Where(c => !Encerrada(c.Status)).ToList();
            }

            var agora = Agora;
            return candidaturas.Select(c => ToDTO(c, agora)).ToList();
        }

        /// <summary><c>null</c> = candidato nao encontrado.</summary>
        public async Task<List<CandidaturaDTO>?> GetByCandidatoAsync(int idCandidato)
        {
            if (await _candidatoRepository.GetByIdAsync(idCandidato) is null)
            {
                return null;
            }

            var candidaturas = await _repository.GetByCandidatoAsync(idCandidato);
            var agora = Agora;
            return candidaturas.Select(c => ToDTO(c, agora)).ToList();
        }

        /// <summary><c>null</c> = vaga nao encontrada.</summary>
        public async Task<CandidaturaDTO?> CreateAsync(int idVaga, CandidaturaCreateDTO dto)
        {
            var idCandidato = dto.IdCandidato!.Value;

            var vaga = await _vagaRepository.GetByIdAsync(idVaga);
            if (vaga is null)
            {
                return null;
            }

            // Conferencia rapida; a definitiva e com a vaga travada, ao gravar.
            ConferirVagaAberta(vaga.Status, vaga.ExpiraEm);

            var candidato = await _candidatoRepository.GetByIdAsync(idCandidato);
            if (candidato is null)
            {
                throw new RegraNegocioException(TipoErro.NaoEncontrado,
                    $"Candidato {idCandidato} nao encontrado.");
            }

            if (candidato.Curriculo is null)
            {
                throw new RegraNegocioException(TipoErro.Invalido,
                    "O candidato precisa cadastrar um curriculo antes de se candidatar.");
            }

            // RN07: uma candidatura por vaga ao longo do historico. A retirada/cancelamento
            // fica gravada e tambem impede uma nova inscricao.
            if (await _repository.GetAsync(idVaga, idCandidato) is { } existente)
            {
                throw new RegraNegocioException(TipoErro.Conflito, Encerrada(existente.Status)
                    ? "O candidato ja se candidatou a esta vaga e a candidatura foi encerrada. Nao e possivel se candidatar de novo."
                    : "O candidato ja se candidatou a esta vaga.");
            }

            var candidatura = new Candidatura
            {
                IdVaga = idVaga,
                Vaga = vaga,
                IdCandidato = idCandidato,
                Candidato = candidato
            };

            var criada = await _repository.CreateAsync(candidatura, atual =>
            {
                if (atual is null)
                {
                    throw new RegraNegocioException(TipoErro.NaoEncontrado, $"Vaga {idVaga} nao encontrada.");
                }

                ConferirVagaAberta(atual.Value.Status, atual.Value.ExpiraEm);
            });
            return ToDTO(criada, Agora);
        }

        /// <summary>
        /// A empresa muda o andamento (recebida, emAnalise, aprovada, recusada).
        /// <c>null</c> = o candidato nao se candidatou a esta vaga.
        /// </summary>
        public async Task<CandidaturaDTO?> AlterarStatusAsync(int idVaga, int idCandidato, StatusCandidatura status)
        {
            if (Encerrada(status))
            {
                throw new RegraNegocioException(TipoErro.Invalido,
                    "Para retirar ou cancelar a candidatura, use DELETE /api/vaga/{idVaga}/candidaturas/{idCandidato}.");
            }

            // UPDATE condicional: so muda se ainda esta ativa. Se o candidato retirar ao
            // mesmo tempo, a retirada nao e desfeita por um "aprovada" gravado depois.
            await _repository.AlterarStatusSeAtivaAsync(idVaga, idCandidato, status, Relogio.Agora);

            var candidatura = await _repository.GetAsync(idVaga, idCandidato);
            if (candidatura is null)
            {
                return null;
            }

            if (Encerrada(candidatura.Status))
            {
                throw new RegraNegocioException(TipoErro.Conflito,
                    "Esta candidatura foi retirada ou cancelada e nao participa mais da selecao.");
            }

            return ToDTO(candidatura, Agora);
        }

        /// <summary>
        /// Encerra a participacao, sem apagar (RN07): pelo candidato vira "retirada"; pela
        /// empresa dona da vaga, "cancelada". Repetir nao muda nada. <c>false</c> = o
        /// candidato nao se candidatou a esta vaga.
        /// </summary>
        public async Task<bool> EncerrarAsync(int idVaga, int idCandidato, UsuarioLogado quem)
        {
            var novoStatus = quem.EhCandidato(idCandidato) ? StatusCandidatura.Retirada : StatusCandidatura.Cancelada;

            if (await _repository.EncerrarSeAtivaAsync(idVaga, idCandidato, novoStatus, Relogio.Agora))
            {
                return true;
            }

            // Nada mudou: ou nao existe, ou ja estava encerrada (resposta igual a primeira vez).
            return await _repository.GetAsync(idVaga, idCandidato) is not null;
        }

        /// <summary>Recusa vaga encerrada ou com o prazo vencido agora.</summary>
        private void ConferirVagaAberta(StatusVaga status, DateTime expiraEm)
        {
            if (status == StatusVaga.Encerrada)
            {
                throw new RegraNegocioException(TipoErro.Invalido,
                    "Esta vaga esta encerrada e nao aceita mais candidaturas.");
            }

            if (Agora >= expiraEm)
            {
                throw new RegraNegocioException(TipoErro.Invalido,
                    "O prazo desta vaga terminou e ela nao aceita mais candidaturas.");
            }
        }

        private static CandidaturaDTO ToDTO(Candidatura candidatura, DateTime agoraUtc) => new()
        {
            IdVaga = candidatura.IdVaga,
            Cargo = candidatura.Vaga.Cargo,
            IdEmpresa = candidatura.Vaga.IdEmpresa,
            NomeEmpresa = candidatura.Vaga.Empresa.Nome,
            IdCandidato = candidatura.IdCandidato,
            NomeCandidato = $"{candidatura.Candidato.Nome} {candidatura.Candidato.Sobrenome}",
            DataCandidatura = candidatura.DataCandidatura,
            Status = candidatura.Status,
            DataStatus = candidatura.DataStatus,
            StatusVaga = candidatura.Vaga.StatusEm(agoraUtc)
        };
    }
}
