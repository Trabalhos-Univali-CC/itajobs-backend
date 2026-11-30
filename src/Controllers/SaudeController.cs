using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Itajobs_API.src.Data;

namespace Itajobs_API.src.Controllers
{
    /// <summary>
    /// Verificacao de saude para monitoramento externo (RNF03: disponibilidade mensal).
    /// </summary>
    /// <remarks>
    /// Publica e sem dados: o monitor (UptimeRobot, cron, k6...) chama de minuto em minuto
    /// e conta como "no ar" so o 200, que exige a API respondendo E o banco conectado.
    /// </remarks>
    [ApiController]
    [Route("api/saude")]
    public class SaudeController : ControllerBase
    {
        private readonly AppDbContext _context;

        public SaudeController(AppDbContext context)
        {
            _context = context;
        }

        /// <summary>GET /api/saude: 200 com tudo no ar; 503 se o banco nao responde.</summary>
        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> Get(CancellationToken cancelamento)
        {
            var inicio = DateTime.UtcNow;
            bool bancoOk;
            try
            {
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
                limite.CancelAfter(TimeSpan.FromSeconds(5));
                bancoOk = await _context.Database.CanConnectAsync(limite.Token);
            }
            catch (Exception)
            {
                bancoOk = false;
            }

            Response.Headers.CacheControl = "no-store";
            var corpo = new
            {
                status = bancoOk ? "ok" : "indisponivel",
                banco = bancoOk ? "ok" : "falhou",
                tempoMs = (int)(DateTime.UtcNow - inicio).TotalMilliseconds,
                verificadoEm = inicio
            };

            return bancoOk ? Ok(corpo) : StatusCode(StatusCodes.Status503ServiceUnavailable, corpo);
        }
    }
}
