using Itajobs_API.src.Models;

namespace Itajobs_API.src.Repositories
{
    /// <summary>Acesso a dados de <see cref="EmpresaComprovante"/>.</summary>
    public interface IEmpresaComprovanteRepository
    {
        /// <summary>O comprovante <b>sem</b> o conteudo.</summary>
        Task<EmpresaComprovante?> GetSemConteudoAsync(int idEmpresa);

        /// <summary>O comprovante completo, com o arquivo.</summary>
        Task<EmpresaComprovante?> GetAsync(int idEmpresa);

        /// <summary>
        /// Cria ou substitui num comando so (<c>INSERT ... ON CONFLICT</c>), voltando para
        /// "em analise". Dois envios ao mesmo tempo nao dao erro: fica o ultimo.
        /// </summary>
        Task SalvarAsync(EmpresaComprovante comprovante);

        /// <summary><c>false</c> se nao havia comprovante.</summary>
        Task<bool> DeleteAsync(int idEmpresa);

        /// <summary>Se a localizacao da empresa foi aprovada.</summary>
        Task<bool> ComprovadaAsync(int idEmpresa);

        /// <summary>Os ids das empresas com localizacao aprovada (para listagens).</summary>
        Task<HashSet<int>> EmpresasComprovadasAsync();
    }
}
