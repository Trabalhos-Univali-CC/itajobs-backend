using Microsoft.EntityFrameworkCore;
using Itajobs_API.src.Data;
using Itajobs_API.src.Models;

namespace Itajobs_API.src.Repositories
{
    public class EmpresaComprovanteRepository : IEmpresaComprovanteRepository
    {
        private readonly AppDbContext _context;

        public EmpresaComprovanteRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<EmpresaComprovante?> GetSemConteudoAsync(int idEmpresa)
        {
            return await _context.Comprovantes.AsNoTracking()
                .Where(c => c.IdEmpresa == idEmpresa)
                .Select(c => new EmpresaComprovante
                {
                    IdEmpresa = c.IdEmpresa,
                    Nome = c.Nome,
                    ContentType = c.ContentType,
                    Tamanho = c.Tamanho,
                    EnviadoEm = c.EnviadoEm,
                    Status = c.Status,
                    AnalisadoEm = c.AnalisadoEm
                })
                .FirstOrDefaultAsync();
        }

        public async Task<EmpresaComprovante?> GetAsync(int idEmpresa)
        {
            return await _context.Comprovantes.AsNoTracking()
                .FirstOrDefaultAsync(c => c.IdEmpresa == idEmpresa);
        }

        public async Task SalvarAsync(EmpresaComprovante c)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO empresa_comprovante (id_empresa, nome, content_type, tamanho, conteudo, enviado_em, status, analisado_em)
                VALUES ({c.IdEmpresa}, {c.Nome}, {c.ContentType}, {c.Tamanho}, {c.Conteudo}, {c.EnviadoEm}, 'EmAnalise', NULL)
                ON CONFLICT (id_empresa) DO UPDATE SET
                    nome = EXCLUDED.nome,
                    content_type = EXCLUDED.content_type,
                    tamanho = EXCLUDED.tamanho,
                    conteudo = EXCLUDED.conteudo,
                    enviado_em = EXCLUDED.enviado_em,
                    status = 'EmAnalise',
                    analisado_em = NULL");
        }

        public async Task<bool> DeleteAsync(int idEmpresa)
        {
            return await _context.Comprovantes
                .Where(c => c.IdEmpresa == idEmpresa)
                .ExecuteDeleteAsync() > 0;
        }

        public async Task<bool> ComprovadaAsync(int idEmpresa)
        {
            return await _context.Comprovantes
                .AnyAsync(c => c.IdEmpresa == idEmpresa && c.Status == StatusComprovante.Aprovado);
        }

        public async Task<HashSet<int>> EmpresasComprovadasAsync()
        {
            var ids = await _context.Comprovantes
                .Where(c => c.Status == StatusComprovante.Aprovado)
                .Select(c => c.IdEmpresa)
                .ToListAsync();
            return [.. ids];
        }
    }
}
