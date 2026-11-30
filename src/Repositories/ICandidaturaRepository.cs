using Itajobs_API.src.Models;

namespace Itajobs_API.src.Repositories
{
    /// <summary>
    /// Acesso a dados de <see cref="Candidatura"/>. Toda leitura traz a vaga (com a
    /// empresa) e o candidato.
    /// </summary>
    public interface ICandidaturaRepository
    {
        /// <summary><paramref name="status"/> <c>null</c> traz todas.</summary>
        Task<List<Candidatura>> GetByVagaAsync(int idVaga, StatusCandidatura? status = null);

        Task<List<Candidatura>> GetByCandidatoAsync(int idCandidato);

        Task<Candidatura?> GetAsync(int idVaga, int idCandidato);

        /// <summary>Se o candidato ja se candidatou a alguma vaga da empresa.</summary>
        Task<bool> CandidatouNaEmpresaAsync(int idCandidato, int idEmpresa);

        /// <summary>
        /// Grava a candidatura numa transacao que trava a vaga (<c>FOR SHARE</c>) e chama
        /// <paramref name="conferirVaga"/> com o status e o vencimento lidos ja com a trava
        /// (<c>null</c> = a vaga foi apagada). Se ele lancar excecao, nada e gravado.
        /// </summary>
        /// <remarks>
        /// Varias candidaturas a mesma vaga seguem em paralelo (a trava e compartilhada),
        /// mas encerrar, editar ou excluir a vaga espera a transacao terminar, e vice-versa.
        /// Assim nao entra candidatura numa vaga que acabou de ser encerrada.
        /// </remarks>
        Task<Candidatura> CreateAsync(Candidatura candidatura, Action<(StatusVaga Status, DateTime ExpiraEm)?> conferirVaga);

        Task UpdateAsync(Candidatura candidatura);

        /// <summary>
        /// Muda o status num UPDATE so, se a candidatura ainda esta ativa (nao retirada nem
        /// cancelada) e o status e outro. <c>false</c> = nada mudou.
        /// </summary>
        Task<bool> AlterarStatusSeAtivaAsync(int idVaga, int idCandidato, StatusCandidatura status, DateTime dataStatus);

        /// <summary>
        /// Grava "retirada" ou "cancelada" num UPDATE so, se ainda esta ativa. <c>false</c> =
        /// nada mudou (nao existe ou ja estava encerrada).
        /// </summary>
        Task<bool> EncerrarSeAtivaAsync(int idVaga, int idCandidato, StatusCandidatura status, DateTime dataStatus);

        Task DeleteAsync(Candidatura candidatura);
    }
}
