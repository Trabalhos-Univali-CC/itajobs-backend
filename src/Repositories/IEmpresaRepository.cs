using Itajobs_API.src.Models;

namespace Itajobs_API.src.Repositories
{
    /// <summary>
    /// Acesso a dados de <see cref="UsuarioEmpresa"/>. Endereco, contato e avaliacoes vem juntos
    /// em toda leitura.
    /// </summary>
    public interface IEmpresaRepository
    {
        Task<List<UsuarioEmpresa>> GetAllAsync();

        Task<UsuarioEmpresa?> GetByIdAsync(int id);

        /// <summary><paramref name="ignorarId"/> deixa a propria empresa de fora no PUT.</summary>
        /// <summary>Consulta leve: so se a empresa existe.</summary>
        Task<bool> ExisteAsync(int id);

        /// <summary>
        /// Roda <paramref name="operacao"/> numa transacao com a linha da empresa travada
        /// (<c>SELECT ... FOR UPDATE</c>): operacoes da mesma empresa passam uma de cada
        /// vez, as de empresas diferentes seguem em paralelo. Usado onde a regra depende
        /// de contar ou somar linhas (limite da galeria, media das avaliacoes), que duas
        /// requests simultaneas furariam lendo o mesmo total. Se ja houver transacao
        /// aberta, roda dentro dela.
        /// </summary>
        Task<T> ComEmpresaTravadaAsync<T>(int idEmpresa, Func<Task<T>> operacao);

        Task<bool> CnpjExisteAsync(string cnpj, int? ignorarId = null);

        /// <summary>Para o login: procura pelo e-mail do contato (ja em minusculas).</summary>
        Task<UsuarioEmpresa?> GetByEmailAsync(string email);

        /// <summary>O e-mail e unico entre empresas. <paramref name="ignorarId"/> deixa a propria empresa de fora no PUT.</summary>
        Task<bool> EmailExisteAsync(string email, int? ignorarId = null);

        Task<UsuarioEmpresa> CreateAsync(UsuarioEmpresa empresa);

        Task UpdateAsync(UsuarioEmpresa empresa);

        /// <summary>Remove a empresa com o endereco e o contato dela.</summary>
        Task DeleteAsync(UsuarioEmpresa empresa);
    }
}
