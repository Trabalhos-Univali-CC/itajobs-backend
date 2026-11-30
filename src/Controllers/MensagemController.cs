using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Services;

namespace Itajobs_API.src.Controllers
{
    /// <summary>
    /// Mensagens da empresa para o candidato (RF13).
    /// </summary>
    /// <remarks>
    /// Acesso: enviar, so empresa logada (candidato recebe 403, sem login 401); ver o
    /// historico, so a propria empresa.
    /// </remarks>
    [ApiController]
    public class MensagemController : ControllerBase
    {
        private readonly MensagemService _service;

        public MensagemController(MensagemService service)
        {
            _service = service;
        }

        /// <summary>
        /// POST /api/candidato/5/mensagens. 201 enviada (200 se a chaveIdempotencia ja
        /// tinha sido enviada antes); 502 se o e-mail nao saiu (a mensagem fica gravada
        /// como "falhou" e pode ser reenviada com a mesma chave).
        /// </summary>
        [Authorize(Roles = Perfis.Empresa)]
        [HttpPost("api/candidato/{idCandidato:int}/mensagens")]
        public async Task<IActionResult> Enviar(int idCandidato, [FromBody] MensagemCreateDTO dto)
        {
            var empresa = User.Usuario();
            var (mensagem, nova) = await _service.EnviarAsync(empresa.Id, idCandidato, dto);

            if (mensagem.Status != StatusMensagem.Enviada)
            {
                return StatusCode(StatusCodes.Status502BadGateway, new
                {
                    mensagem = "Nao foi possivel entregar a mensagem agora. Tente de novo em instantes.",
                    envio = mensagem
                });
            }

            return nova ? StatusCode(StatusCodes.Status201Created, mensagem) : Ok(mensagem);
        }

        /// <summary>GET /api/empresa/5/mensagens: as mensagens enviadas pela empresa.</summary>
        [HttpGet("api/empresa/{idEmpresa:int}/mensagens")]
        public async Task<IActionResult> GetByEmpresa(int idEmpresa)
        {
            UsuarioLogado.Exigir(User.Usuario().EhEmpresa(idEmpresa));

            var mensagens = await _service.GetByEmpresaAsync(idEmpresa);
            if (mensagens is null)
            {
                return NotFound(new { mensagem = $"Empresa {idEmpresa} nao encontrada." });
            }

            return Ok(mensagens);
        }
    }
}
