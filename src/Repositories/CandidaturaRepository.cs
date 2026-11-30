using Microsoft.EntityFrameworkCore;
using Itajobs_API.src.Data;
using Itajobs_API.src.Models;

namespace Itajobs_API.src.Repositories
{
    public class CandidaturaRepository : ICandidaturaRepository
    {
        private readonly AppDbContext _context;

        public CandidaturaRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<Candidatura>> GetByVagaAsync(int idVaga, StatusCandidatura? status = null)
        {
            return await Completas().AsNoTracking()
                .Where(c => c.IdVaga == idVaga && (status == null || c.Status == status))
                .OrderBy(c => c.DataCandidatura)
                .ToListAsync();
        }

        public async Task<List<Candidatura>> GetByCandidatoAsync(int idCandidato)
        {
            return await Completas().AsNoTracking()
                .Where(c => c.IdCandidato == idCandidato)
                .OrderByDescending(c => c.DataCandidatura)
                .ToListAsync();
        }

        public async Task<Candidatura?> GetAsync(int idVaga, int idCandidato)
        {
            return await Completas()
                .FirstOrDefaultAsync(c => c.IdVaga == idVaga && c.IdCandidato == idCandidato);
        }

        public async Task<bool> CandidatouNaEmpresaAsync(int idCandidato, int idEmpresa)
        {
            return await _context.Candidaturas
                .AnyAsync(c => c.IdCandidato == idCandidato && c.Vaga.IdEmpresa == idEmpresa);
        }

        public async Task<Candidatura> CreateAsync(Candidatura candidatura, Action<(StatusVaga Status, DateTime ExpiraEm)?> conferirVaga)
        {
            await using var transacao = await _context.Database.BeginTransactionAsync();

            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM vaga WHERE id = {candidatura.IdVaga} FOR SHARE");

            // Leitura nova (nao a entidade ja carregada): ve o que foi gravado ate a trava.
            var vaga = await _context.Vagas.AsNoTracking()
                .Where(v => v.Id == candidatura.IdVaga)
                .Select(v => new { v.Status, v.ExpiraEm })
                .FirstOrDefaultAsync();
            conferirVaga(vaga is null ? null : (vaga.Status, vaga.ExpiraEm));

            // DataCandidatura vem do DEFAULT do banco e o EF le de volta no insert.
            _context.Candidaturas.Add(candidatura);
            await _context.SaveChangesAsync();
            await transacao.CommitAsync();
            return candidatura;
        }

        public async Task UpdateAsync(Candidatura candidatura)
        {
            _context.MarcarAlterado(candidatura);
            await _context.SaveChangesAsync();
        }

        public async Task<bool> AlterarStatusSeAtivaAsync(int idVaga, int idCandidato, StatusCandidatura status, DateTime dataStatus)
        {
            return await _context.Candidaturas
                .Where(c => c.IdVaga == idVaga && c.IdCandidato == idCandidato && c.Status != status
                    && c.Status != StatusCandidatura.Retirada && c.Status != StatusCandidatura.Cancelada)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.Status, status)
                    .SetProperty(c => c.DataStatus, dataStatus)) > 0;
        }

        public Task<bool> EncerrarSeAtivaAsync(int idVaga, int idCandidato, StatusCandidatura status, DateTime dataStatus)
        {
            return AlterarStatusSeAtivaAsync(idVaga, idCandidato, status, dataStatus);
        }

        public async Task DeleteAsync(Candidatura candidatura)
        {
            _context.Candidaturas.Remove(candidatura);
            await _context.SaveChangesAsync();
        }

        private IQueryable<Candidatura> Completas()
        {
            return _context.Candidaturas
                .Include(c => c.Vaga).ThenInclude(v => v.Empresa)
                .Include(c => c.Candidato);
        }
    }
}
