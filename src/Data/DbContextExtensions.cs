using Microsoft.EntityFrameworkCore;

namespace Itajobs_API.src.Data
{
    public static class DbContextExtensions
    {
        /// <summary>
        /// Prepara a gravacao de uma entidade alterada.
        /// </summary>
        /// <remarks>
        /// Se a entidade ja esta sendo acompanhada pelo contexto (lida sem
        /// <c>AsNoTracking</c>), nao faz nada: o <c>SaveChanges</c> grava so as colunas
        /// que mudaram. <c>DbSet.Update</c> marcaria como alterado o grafo inteiro que veio
        /// no <c>Include</c> (empresa da vaga, avaliacoes da empresa...) e regravaria
        /// essas linhas com os valores lidos, desfazendo o que outra request tivesse
        /// salvo nesse meio tempo (perda de atualizacao). Entidade solta (montada a mao)
        /// continua indo pelo <c>Update</c>.
        /// </remarks>
        public static void MarcarAlterado<T>(this DbContext context, T entidade) where T : class
        {
            if (context.Entry(entidade).State == EntityState.Detached)
            {
                context.Update(entidade);
            }
        }
    }
}
