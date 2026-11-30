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
    /// <item>O mesmo candidato nao se candidata duas vezes a mesma vaga.</item>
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

        /// <summary><c>null</c> = vaga nao encontrada. <paramref name="status"/> <c>null</c> traz todas.</summary>
        public async Task<List<CandidaturaDTO>?> GetByVagaAsync(int idVaga, StatusCandidatura? status = null)
        {
            if (await _vagaRepository.GetByIdAsync(idVaga) is null)
            {
                return null;
            }

            var candidaturas = await _repository.GetByVagaAsync(idVaga, status);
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

            if (await _repository.GetAsync(idVaga, idCandidato) is not null)
            {
                throw new RegraNegocioException(TipoErro.Conflito,
                    "O candidato ja se candidatou a esta vaga.");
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

        /// <summary><c>null</c> = o candidato nao se candidatou a esta vaga.</summary>
        public async Task<CandidaturaDTO?> AlterarStatusAsync(int idVaga, int idCandidato, StatusCandidatura status)
        {
            var candidatura = await _repository.GetAsync(idVaga, idCandidato);
            if (candidatura is null)
            {
                return null;
            }

            if (candidatura.Status != status)
            {
                candidatura.Status = status;
                candidatura.DataStatus = Relogio.Agora;
                await _repository.UpdateAsync(candidatura);
            }

            return ToDTO(candidatura, Agora);
        }

        public async Task<bool> DeleteAsync(int idVaga, int idCandidato)
        {
            var candidatura = await _repository.GetAsync(idVaga, idCandidato);
            if (candidatura is null)
            {
                return false;
            }

            await _repository.DeleteAsync(candidatura);
            return true;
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
