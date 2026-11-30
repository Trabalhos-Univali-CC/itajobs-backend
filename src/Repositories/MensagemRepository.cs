using Microsoft.EntityFrameworkCore;
using Itajobs_API.src.Data;
using Itajobs_API.src.Models;

namespace Itajobs_API.src.Repositories
{
    public class MensagemRepository : IMensagemRepository
    {
        private readonly AppDbContext _context;

        public MensagemRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<MensagemContato?> GetByChaveAsync(int idEmpresa, string chave)
        {
            return await _context.Mensagens
                .Include(m => m.Candidato)
                .FirstOrDefaultAsync(m => m.IdEmpresa == idEmpresa && m.ChaveIdempotencia == chave);
        }

        public async Task AddAsync(MensagemContato mensagem)
        {
            // CriadaEm vem do DEFAULT do banco e o EF le de volta no insert.
            _context.Mensagens.Add(mensagem);
            await _context.SaveChangesAsync();
        }

        public async Task<bool> ReservarReenvioAsync(int id)
        {
            var alteradas = await _context.Mensagens
                .Where(m => m.Id == id && m.Status == StatusMensagem.Falhou)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, StatusMensagem.Pendente));
            return alteradas == 1;
        }

        public async Task UpdateAsync(MensagemContato mensagem)
        {
            _context.MarcarAlterado(mensagem);
            await _context.SaveChangesAsync();
        }

        public async Task<List<MensagemContato>> GetByEmpresaAsync(int idEmpresa, int limite)
        {
            return await _context.Mensagens.AsNoTracking()
                .Include(m => m.Candidato)
                .Where(m => m.IdEmpresa == idEmpresa)
                .OrderByDescending(m => m.CriadaEm).ThenByDescending(m => m.Id)
                .Take(limite)
                .ToListAsync();
        }
    }
}
