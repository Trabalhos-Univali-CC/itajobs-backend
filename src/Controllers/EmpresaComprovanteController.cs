using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Itajobs_API.src.Services;

namespace Itajobs_API.src.Controllers
{
    /// <summary>
    /// Comprovante de localizacao da empresa (RN11).
    /// </summary>
    /// <remarks>
    /// Acesso: tudo so a propria empresa. O publico ve apenas o
    /// <c>localizacaoComprovada</c> no cadastro da empresa.
    /// </remarks>
    [ApiController]
    [Route("api/empresa/{idEmpresa:int}/comprovante")]
    public class EmpresaComprovanteController : ControllerBase
    {
        private const long LimiteUpload = 6 * 1024 * 1024;

        private readonly EmpresaComprovanteService _service;

        public EmpresaComprovanteController(EmpresaComprovanteService service)
        {
            _service = service;
        }

        /// <summary>GET /api/empresa/5/comprovante: dados e status da analise.</summary>
        [HttpGet]
        public async Task<IActionResult> Get(int idEmpresa)
        {
            UsuarioLogado.Exigir(User.Usuario().EhEmpresa(idEmpresa));

            var comprovante = await _service.GetAsync(idEmpresa);
            if (comprovante is null)
            {
                return NotFound(new { mensagem = "A empresa ainda nao enviou o comprovante de localizacao." });
            }

            return Ok(comprovante);
        }

        /// <summary>GET /api/empresa/5/comprovante/arquivo: o arquivo em si.</summary>
        [HttpGet("arquivo")]
        public async Task<IActionResult> Baixar(int idEmpresa)
        {
            UsuarioLogado.Exigir(User.Usuario().EhEmpresa(idEmpresa));

            var arquivo = await _service.BaixarAsync(idEmpresa);
            if (arquivo is null)
            {
                return NotFound(new { mensagem = "A empresa ainda nao enviou o comprovante de localizacao." });
            }

            Response.Headers[HeaderNames.ContentDisposition] =
                new ContentDispositionHeaderValue("inline") { FileNameStar = arquivo.Nome }.ToString();
            Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
            Response.Headers[HeaderNames.CacheControl] = "private, no-store";
            return File(arquivo.Conteudo, arquivo.ContentType);
        }

        /// <summary>
        /// PUT /api/empresa/5/comprovante, multipart/form-data com o campo <c>arquivo</c>
        /// (PDF, JPG ou PNG, ate 5 MB). Substitui o anterior.
        /// </summary>
        [HttpPut]
        [RequestSizeLimit(LimiteUpload)]
        public async Task<IActionResult> Enviar(int idEmpresa, IFormFile? arquivo)
        {
            UsuarioLogado.Exigir(User.Usuario().EhEmpresa(idEmpresa));

            if (arquivo is null)
            {
                return BadRequest(new { mensagem = "Envie o arquivo no campo \"arquivo\" (multipart/form-data)." });
            }

            using var memoria = new MemoryStream();
            await arquivo.CopyToAsync(memoria);

            var salvo = await _service.SalvarAsync(idEmpresa, arquivo.FileName, memoria.ToArray());
            if (salvo is null)
            {
                return NotFound(new { mensagem = $"Empresa {idEmpresa} nao encontrada." });
            }

            return Ok(salvo);
        }

        /// <summary>DELETE /api/empresa/5/comprovante</summary>
        [HttpDelete]
        public async Task<IActionResult> Delete(int idEmpresa)
        {
            UsuarioLogado.Exigir(User.Usuario().EhEmpresa(idEmpresa));

            if (!await _service.DeleteAsync(idEmpresa))
            {
                return NotFound(new { mensagem = "A empresa ainda nao enviou o comprovante de localizacao." });
            }

            return NoContent();
        }
    }
}
