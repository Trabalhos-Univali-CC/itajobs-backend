using Itajobs_API.src.Models;

namespace Itajobs_API.src.Repositories
{
    /// <summary>Acesso a dados de <see cref="MensagemContato"/>.</summary>
    public interface IMensagemRepository
    {
        /// <summary>A mensagem da empresa com esta chave de idempotencia, se houver.</summary>
        Task<MensagemContato?> GetByChaveAsync(int idEmpresa, string chave);

        Task AddAsync(MensagemContato mensagem);

        /// <summary>
        /// Passa de "falhou" para "pendente" num UPDATE so. <c>false</c> = outra request
        /// ja pegou o reenvio (ou a mensagem nao estava mais em falha). Evita que dois
        /// reenvios simultaneos mandem o e-mail duas vezes.
        /// </summary>
        Task<bool> ReservarReenvioAsync(int id);

        /// <summary>Grava o resultado do envio.</summary>
        Task UpdateAsync(MensagemContato mensagem);

        /// <summary>As mensagens da empresa, das mais novas para as mais antigas.</summary>
        Task<List<MensagemContato>> GetByEmpresaAsync(int idEmpresa, int limite);
    }
}
