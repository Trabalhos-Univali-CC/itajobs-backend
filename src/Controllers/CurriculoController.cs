using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Services;

namespace Itajobs_API.src.Controllers
{
    /// <summary>
    /// Rotas de curriculo e dos itens dele (experiencias, habilidades, formacoes,
    /// cursos, projetos, idiomas) e dos arquivos (PDF e foto).
    /// </summary>
    /// <remarks>
    /// Acesso: ver e baixar arquivos, o dono, ou uma empresa se o curriculo for publico
    /// (restrito, para a empresa, responde 404 como se nao existisse); criar, alterar,
    /// apagar e mexer em itens e arquivos, so o candidato dono. Toda leitura feita por
    /// empresa fica registrada (ver <c>GET /api/candidato/{id}/curriculo/acessos</c>).
    /// </remarks>
    [ApiController]
    [Route("api/[controller]")]
    public class CurriculoController : ControllerBase
    {
        private readonly CurriculoService _service;

        public CurriculoController(CurriculoService service)
        {
            _service = service;
        }

        /// <summary>GET /api/curriculo/5</summary>
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            var curriculo = await _service.GetByIdAsync(id);
            if (curriculo is null)
            {
                return NotFound(new { mensagem = $"Curriculo {id} nao encontrado." });
            }

            var usuario = User.Usuario();
            UsuarioLogado.Exigir(usuario.EhCandidato(curriculo.IdCandidato) || usuario.EhAlgumaEmpresa);

            if (!CurriculoService.PodeLer(usuario, curriculo.IdCandidato, curriculo.Visibilidade))
            {
                return NotFound(new { mensagem = $"Curriculo {id} nao encontrado." });
            }

            await _service.RegistrarAcessoAsync(usuario, curriculo.IdCandidato, curriculo.Id, TipoAcessoCurriculo.Consulta);
            return Ok(curriculo);
        }

        /// <summary>GET /api/candidato/5/curriculo</summary>
        [HttpGet("/api/candidato/{idCandidato:int}/curriculo")]
        public async Task<IActionResult> GetByCandidato(int idCandidato)
        {
            var usuario = User.Usuario();
            UsuarioLogado.Exigir(usuario.EhCandidato(idCandidato) || usuario.EhAlgumaEmpresa);

            var curriculo = await _service.GetByCandidatoAsync(idCandidato);
            if (curriculo is null || !CurriculoService.PodeLer(usuario, idCandidato, curriculo.Visibilidade))
            {
                return NotFound(new { mensagem = $"O candidato {idCandidato} nao tem curriculo." });
            }

            await _service.RegistrarAcessoAsync(usuario, idCandidato, curriculo.Id, TipoAcessoCurriculo.Consulta);
            return Ok(curriculo);
        }

        /// <summary>
        /// GET /api/candidato/5/curriculo/acessos: as empresas que leram o curriculo (so o
        /// titular ve).
        /// </summary>
        [HttpGet("/api/candidato/{idCandidato:int}/curriculo/acessos")]
        public async Task<IActionResult> GetAcessos(int idCandidato)
        {
            UsuarioLogado.Exigir(User.Usuario().EhCandidato(idCandidato));

            var acessos = await _service.GetAcessosAsync(idCandidato);
            if (acessos is null)
            {
                return NotFound(new { mensagem = $"Candidato {idCandidato} nao encontrado." });
            }

            return Ok(acessos);
        }

        /// <summary>POST /api/curriculo</summary>
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CurriculoCreateDTO dto)
        {
            UsuarioLogado.Exigir(User.Usuario().EhCandidato(dto.IdCandidato!.Value));

            var criado = await _service.CreateAsync(dto);
            return CreatedAtAction(nameof(GetById), new { id = criado.Id }, criado);
        }

        /// <summary>PUT /api/curriculo/5 (o resumo)</summary>
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, [FromBody] CurriculoUpdateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            return Ok(await _service.UpdateAsync(id, dto));
        }

        /// <summary>DELETE /api/curriculo/5</summary>
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (!await _service.DeleteAsync(id))
            {
                return NotFound(new { mensagem = $"Curriculo {id} nao encontrado." });
            }

            return NoContent();
        }

        /// <summary>POST /api/curriculo/5/experiencias</summary>
        [HttpPost("{id:int}/experiencias")]
        public async Task<IActionResult> AddExperiencia(int id, [FromBody] ExperienciaCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var criada = await _service.AddExperienciaAsync(id, dto);
            if (criada is null)
            {
                return NotFound(new { mensagem = $"Curriculo {id} nao encontrado." });
            }

            return CreatedAtAction(nameof(GetById), new { id }, criada);
        }

        /// <summary>PUT /api/curriculo/5/experiencias/2</summary>
        [HttpPut("{id:int}/experiencias/{idExperiencia:int}")]
        public async Task<IActionResult> UpdateExperiencia(int id, int idExperiencia, [FromBody] ExperienciaCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var atualizada = await _service.UpdateExperienciaAsync(id, idExperiencia, dto);
            if (atualizada is null)
            {
                return NotFound(new { mensagem = $"Experiencia {idExperiencia} nao encontrada no curriculo {id}." });
            }

            return Ok(atualizada);
        }

        /// <summary>DELETE /api/curriculo/5/experiencias/2</summary>
        [HttpDelete("{id:int}/experiencias/{idExperiencia:int}")]
        public async Task<IActionResult> DeleteExperiencia(int id, int idExperiencia)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (!await _service.DeleteExperienciaAsync(id, idExperiencia))
            {
                return NotFound(new { mensagem = $"Experiencia {idExperiencia} nao encontrada no curriculo {id}." });
            }

            return NoContent();
        }

        /// <summary>POST /api/curriculo/5/habilidades</summary>
        [HttpPost("{id:int}/habilidades")]
        public async Task<IActionResult> AddHabilidade(int id, [FromBody] HabilidadeCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var criada = await _service.AddHabilidadeAsync(id, dto);
            if (criada is null)
            {
                return NotFound(new { mensagem = $"Curriculo {id} nao encontrado." });
            }

            return CreatedAtAction(nameof(GetById), new { id }, criada);
        }

        /// <summary>DELETE /api/curriculo/5/habilidades/3</summary>
        [HttpDelete("{id:int}/habilidades/{idHabilidade:int}")]
        public async Task<IActionResult> DeleteHabilidade(int id, int idHabilidade)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (!await _service.DeleteHabilidadeAsync(id, idHabilidade))
            {
                return NotFound(new { mensagem = $"Habilidade {idHabilidade} nao encontrada no curriculo {id}." });
            }

            return NoContent();
        }

        /// <summary>POST /api/curriculo/5/formacoes</summary>
        [HttpPost("{id:int}/formacoes")]
        public async Task<IActionResult> AddFormacao(int id, [FromBody] FormacaoCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var criada = await _service.AddFormacaoAsync(id, dto);
            return CreatedAtAction(nameof(GetById), new { id }, criada);
        }

        /// <summary>PUT /api/curriculo/5/formacoes/2</summary>
        [HttpPut("{id:int}/formacoes/{idFormacao:int}")]
        public async Task<IActionResult> UpdateFormacao(int id, int idFormacao, [FromBody] FormacaoCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var atualizada = await _service.UpdateFormacaoAsync(id, idFormacao, dto);
            if (atualizada is null)
            {
                return NotFound(new { mensagem = $"Formacao {idFormacao} nao encontrada no curriculo {id}." });
            }

            return Ok(atualizada);
        }

        /// <summary>DELETE /api/curriculo/5/formacoes/2</summary>
        [HttpDelete("{id:int}/formacoes/{idFormacao:int}")]
        public async Task<IActionResult> DeleteFormacao(int id, int idFormacao)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (!await _service.DeleteFormacaoAsync(id, idFormacao))
            {
                return NotFound(new { mensagem = $"Formacao {idFormacao} nao encontrada no curriculo {id}." });
            }

            return NoContent();
        }

        /// <summary>POST /api/curriculo/5/cursos</summary>
        [HttpPost("{id:int}/cursos")]
        public async Task<IActionResult> AddCurso(int id, [FromBody] CursoCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var criado = await _service.AddCursoAsync(id, dto);
            return CreatedAtAction(nameof(GetById), new { id }, criado);
        }

        /// <summary>PUT /api/curriculo/5/cursos/2</summary>
        [HttpPut("{id:int}/cursos/{idCurso:int}")]
        public async Task<IActionResult> UpdateCurso(int id, int idCurso, [FromBody] CursoCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var atualizado = await _service.UpdateCursoAsync(id, idCurso, dto);
            if (atualizado is null)
            {
                return NotFound(new { mensagem = $"Curso {idCurso} nao encontrado no curriculo {id}." });
            }

            return Ok(atualizado);
        }

        /// <summary>DELETE /api/curriculo/5/cursos/2</summary>
        [HttpDelete("{id:int}/cursos/{idCurso:int}")]
        public async Task<IActionResult> DeleteCurso(int id, int idCurso)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (!await _service.DeleteCursoAsync(id, idCurso))
            {
                return NotFound(new { mensagem = $"Curso {idCurso} nao encontrado no curriculo {id}." });
            }

            return NoContent();
        }

        /// <summary>POST /api/curriculo/5/projetos</summary>
        [HttpPost("{id:int}/projetos")]
        public async Task<IActionResult> AddProjeto(int id, [FromBody] ProjetoCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var criado = await _service.AddProjetoAsync(id, dto);
            return CreatedAtAction(nameof(GetById), new { id }, criado);
        }

        /// <summary>PUT /api/curriculo/5/projetos/2</summary>
        [HttpPut("{id:int}/projetos/{idProjeto:int}")]
        public async Task<IActionResult> UpdateProjeto(int id, int idProjeto, [FromBody] ProjetoCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var atualizado = await _service.UpdateProjetoAsync(id, idProjeto, dto);
            if (atualizado is null)
            {
                return NotFound(new { mensagem = $"Projeto {idProjeto} nao encontrado no curriculo {id}." });
            }

            return Ok(atualizado);
        }

        /// <summary>DELETE /api/curriculo/5/projetos/2</summary>
        [HttpDelete("{id:int}/projetos/{idProjeto:int}")]
        public async Task<IActionResult> DeleteProjeto(int id, int idProjeto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (!await _service.DeleteProjetoAsync(id, idProjeto))
            {
                return NotFound(new { mensagem = $"Projeto {idProjeto} nao encontrado no curriculo {id}." });
            }

            return NoContent();
        }

        /// <summary>POST /api/curriculo/5/idiomas</summary>
        [HttpPost("{id:int}/idiomas")]
        public async Task<IActionResult> AddIdioma(int id, [FromBody] IdiomaCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var criado = await _service.AddIdiomaAsync(id, dto);
            return CreatedAtAction(nameof(GetById), new { id }, criado);
        }

        /// <summary>PUT /api/curriculo/5/idiomas/2</summary>
        [HttpPut("{id:int}/idiomas/{idIdioma:int}")]
        public async Task<IActionResult> UpdateIdioma(int id, int idIdioma, [FromBody] IdiomaCreateDTO dto)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            var atualizado = await _service.UpdateIdiomaAsync(id, idIdioma, dto);
            if (atualizado is null)
            {
                return NotFound(new { mensagem = $"Idioma {idIdioma} nao encontrado no curriculo {id}." });
            }

            return Ok(atualizado);
        }

        /// <summary>DELETE /api/curriculo/5/idiomas/2</summary>
        [HttpDelete("{id:int}/idiomas/{idIdioma:int}")]
        public async Task<IActionResult> DeleteIdioma(int id, int idIdioma)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (!await _service.DeleteIdiomaAsync(id, idIdioma))
            {
                return NotFound(new { mensagem = $"Idioma {idIdioma} nao encontrado no curriculo {id}." });
            }

            return NoContent();
        }

        /// <summary>
        /// PUT /api/curriculo/5/arquivos/pdf (ou /foto), multipart/form-data com o campo
        /// <c>arquivo</c>. Substitui o anterior do mesmo tipo.
        /// </summary>
        [HttpPut("{id:int}/arquivos/{tipo}")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> EnviarArquivo(int id, TipoArquivo tipo, IFormFile? arquivo)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (arquivo is null)
            {
                return BadRequest(new { mensagem = "Envie o arquivo no campo \"arquivo\" (multipart/form-data)." });
            }

            using var memoria = new MemoryStream();
            await arquivo.CopyToAsync(memoria);

            return Ok(await _service.SalvarArquivoAsync(id, tipo, arquivo.FileName, memoria.ToArray()));
        }

        /// <summary>GET /api/curriculo/5/arquivos/pdf (ou /foto). Devolve o arquivo em si.</summary>
        [HttpGet("{id:int}/arquivos/{tipo}")]
        public async Task<IActionResult> BaixarArquivo(int id, TipoArquivo tipo)
        {
            var info = await _service.GetAcessoInfoAsync(id);
            if (info is null)
            {
                return NotFound(new { mensagem = $"Curriculo {id} nao encontrado." });
            }

            var usuario = User.Usuario();
            UsuarioLogado.Exigir(usuario.EhCandidato(info.IdCandidato) || usuario.EhAlgumaEmpresa);

            // Restrito: a empresa nao recebe o arquivo nem pela URL direta.
            if (!CurriculoService.PodeLer(usuario, info.IdCandidato, info.Visibilidade))
            {
                return NotFound(new { mensagem = $"Curriculo {id} nao encontrado." });
            }

            var arquivo = await _service.GetArquivoAsync(id, tipo);
            if (arquivo is null)
            {
                return NotFound(new { mensagem = $"O curriculo {id} nao tem {(tipo == TipoArquivo.Pdf ? "PDF" : "foto")}." });
            }

            await _service.RegistrarAcessoAsync(usuario, info.IdCandidato, id,
                tipo == TipoArquivo.Pdf ? TipoAcessoCurriculo.Pdf : TipoAcessoCurriculo.Foto);

            // inline: o navegador mostra o PDF/foto em vez de forcar o download.
            Response.Headers[HeaderNames.ContentDisposition] =
                new ContentDispositionHeaderValue("inline") { FileNameStar = arquivo.Nome }.ToString();
            Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
            return File(arquivo.Conteudo, arquivo.ContentType);
        }

        /// <summary>DELETE /api/curriculo/5/arquivos/pdf (ou /foto)</summary>
        [HttpDelete("{id:int}/arquivos/{tipo}")]
        public async Task<IActionResult> DeleteArquivo(int id, TipoArquivo tipo)
        {
            if (await ExigirDonoAsync(id) is { } naoEncontrado)
            {
                return naoEncontrado;
            }

            if (!await _service.DeleteArquivoAsync(id, tipo))
            {
                return NotFound(new { mensagem = $"O curriculo {id} nao tem {(tipo == TipoArquivo.Pdf ? "PDF" : "foto")}." });
            }

            return NoContent();
        }

        /// <summary>404 se o curriculo nao existe; 403 (via excecao) se e de outro candidato.</summary>
        private async Task<IActionResult?> ExigirDonoAsync(int id)
        {
            // Consulta leve: so o id do dono, sem carregar os itens do curriculo.
            var dono = await _service.GetDonoAsync(id);
            if (dono is null)
            {
                return NotFound(new { mensagem = $"Curriculo {id} nao encontrado." });
            }

            UsuarioLogado.Exigir(User.Usuario().EhCandidato(dono.Value));
            return null;
        }
    }
}
