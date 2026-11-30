using Microsoft.EntityFrameworkCore;
using Itajobs_API.src.Data;
using Itajobs_API.src.Models;

namespace Itajobs_API.src.Repositories
{
    public class VagaRepository : IVagaRepository
    {
        private readonly AppDbContext _context;

        public VagaRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<(List<Vaga> Itens, int Total)> GetPaginaAsync(VagaFiltro filtro)
        {
            var query = _context.Vagas.AsNoTracking().AsQueryable();

            if (filtro.IdEmpresa is not null)
            {
                query = query.Where(v => v.IdEmpresa == filtro.IdEmpresa);
            }

            if (!string.IsNullOrWhiteSpace(filtro.Cargo))
            {
                // ILike: busca parcial sem diferenciar maiuscula de minuscula.
                query = query.Where(v => EF.Functions.ILike(v.Cargo, $"%{filtro.Cargo}%"));
            }

            if (!string.IsNullOrWhiteSpace(filtro.Bairro))
            {
                query = query.Where(v => v.Bairro != null && EF.Functions.ILike(v.Bairro, filtro.Bairro));
            }

            // Salario fixo ou faixa. "A combinar" (tudo nulo) nunca passa nesses filtros.
            if (filtro.SalarioMinimo is not null)
            {
                query = query.Where(v => v.Salario >= filtro.SalarioMinimo || v.SalarioMaximo >= filtro.SalarioMinimo);
            }

            if (filtro.SalarioMaximo is not null)
            {
                query = query.Where(v => v.Salario <= filtro.SalarioMaximo || v.SalarioMinimo <= filtro.SalarioMaximo);
            }

            if (filtro.Modalidade is not null)
            {
                query = query.Where(v => v.Modalidade == filtro.Modalidade);
            }

            if (!string.IsNullOrWhiteSpace(filtro.PalavraChave))
            {
                // lower(btrim(...)): mesma expressao do indice unico da tabela.
                var palavra = filtro.PalavraChave.Trim().ToLower();
                query = query.Where(v => v.PalavrasChave.Any(p => p.Descricao.ToLower() == palavra));
            }

            if (filtro.TipoContrato is not null)
            {
                query = query.Where(v => v.TipoContrato == filtro.TipoContrato);
            }

            if (filtro.Jornada is not null)
            {
                query = query.Where(v => v.Jornada == filtro.Jornada);
            }

            // O vencimento conta como encerramento, mesmo antes da rotina gravar o status.
            // Filtrado antes do Count e da paginacao, para o total bater com as paginas.
            if (filtro.Status == StatusVaga.Aberta)
            {
                query = query.Where(v => v.Status == StatusVaga.Aberta && v.ExpiraEm > filtro.AgoraUtc);
            }
            else if (filtro.Status == StatusVaga.Encerrada)
            {
                query = query.Where(v => v.Status == StatusVaga.Encerrada || v.ExpiraEm <= filtro.AgoraUtc);
            }

            var total = await query.CountAsync();

            var itens = await query
                .Include(v => v.Empresa)
                .Include(v => v.PalavrasChave.OrderBy(p => p.Id))
                .OrderByDescending(v => v.DataPublicacao).ThenByDescending(v => v.Id)
                .Skip((filtro.Pagina - 1) * filtro.TamanhoPagina)
                .Take(filtro.TamanhoPagina)
                .AsSplitQuery()
                .ToListAsync();

            return (itens, total);
        }

        public async Task<Vaga?> GetByIdAsync(int id)
        {
            return await _context.Vagas
                .Include(v => v.Empresa)
                .Include(v => v.PalavrasChave.OrderBy(p => p.Id))
                .AsSplitQuery()
                .FirstOrDefaultAsync(v => v.Id == id);
        }

        public async Task<Vaga> CreateAsync(Vaga vaga)
        {
            // DataPublicacao vem do DEFAULT do banco e o EF le de volta no insert.
            _context.Vagas.Add(vaga);
            await _context.SaveChangesAsync();

            // A empresa e lida para o Service montar o DTO com o nome dela.
            await _context.Entry(vaga).Reference(v => v.Empresa).LoadAsync();
            return vaga;
        }

        public async Task UpdateAsync(Vaga vaga)
        {
            _context.MarcarAlterado(vaga);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(Vaga vaga)
        {
            // As candidaturas saem pelo ON DELETE CASCADE do banco.
            _context.Vagas.Remove(vaga);
            await _context.SaveChangesAsync();
        }

        public async Task<DateTime?> UltimoVencimentoNoPrazoAsync(int idEmpresa, DateTime agoraUtc)
        {
            return await _context.Vagas
                .Where(v => v.IdEmpresa == idEmpresa && v.ExpiraEm > agoraUtc)
                .MaxAsync(v => (DateTime?)v.ExpiraEm);
        }

        public async Task<int> EncerrarVencidasAsync(DateTime agoraUtc)
        {
            return await _context.Vagas
                .Where(v => v.Status == StatusVaga.Aberta && v.ExpiraEm <= agoraUtc)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, StatusVaga.Encerrada));
        }
    }
}
