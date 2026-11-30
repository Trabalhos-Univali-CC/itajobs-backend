using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>RF04: itens e arquivos do curriculo (datas, repeticoes, tipos e tamanhos).</summary>
    public class CurriculoItensTests
    {
        private readonly ICurriculoRepository _curriculos = Substitute.For<ICurriculoRepository>();
        private readonly CurriculoService _service;
        private static readonly DateOnly Hoje = DateOnly.FromDateTime(DateTime.Today);

        public CurriculoItensTests()
        {
            _service = new CurriculoService(_curriculos, Substitute.For<ICandidatoRepository>());
            var curriculo = new Curriculo { Id = 1, IdCandidato = 5, Candidato = Fabrica.NovoCandidato(5) };
            _curriculos.GetByIdAsync(1).Returns(curriculo);
            _curriculos.GetByCandidatoAsync(5).Returns(curriculo);
            _curriculos.GetArquivosSemConteudoAsync(1).Returns([]);
            _curriculos.AddExperienciaAsync(Arg.Any<LogExperiencia>()).Returns(ci => ci.Arg<LogExperiencia>());
            _curriculos.AddHabilidadeAsync(Arg.Any<LogHabilidade>()).Returns(ci => ci.Arg<LogHabilidade>());
            _curriculos.AddFormacaoAsync(Arg.Any<LogFormacao>()).Returns(ci => ci.Arg<LogFormacao>());
            _curriculos.AddCursoAsync(Arg.Any<LogCurso>()).Returns(ci => ci.Arg<LogCurso>());
            _curriculos.AddProjetoAsync(Arg.Any<LogProjeto>()).Returns(ci => ci.Arg<LogProjeto>());
            _curriculos.AddIdiomaAsync(Arg.Any<LogIdioma>()).Returns(ci => ci.Arg<LogIdioma>());
        }

        // ---------- Dados gerais ----------

        [Fact]
        public async Task Leitura_por_id_e_por_candidato_monta_o_dto()
        {
            Assert.Equal(5, (await _service.GetByIdAsync(1))!.IdCandidato);
            Assert.Equal(1, (await _service.GetByCandidatoAsync(5))!.Id);
            Assert.Null(await _service.GetByIdAsync(99));
        }

        [Fact]
        public async Task Portfolio_precisa_ser_link_http()
        {
            await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.UpdateAsync(1, new CurriculoUpdateDTO { Portfolio = "javascript:alert(1)" }));

            var ok = await _service.UpdateAsync(1, new CurriculoUpdateDTO { Portfolio = " https://github.com/eu ", TituloProfissional = "  " });
            Assert.Equal("https://github.com/eu", ok!.Portfolio);
            Assert.Null(ok.TituloProfissional);
        }

        [Fact]
        public async Task Atualizar_curriculo_inexistente_devolve_null()
        {
            Assert.Null(await _service.UpdateAsync(99, new CurriculoUpdateDTO()));
        }

        [Fact]
        public async Task Criar_curriculo_de_candidato_inexistente_e_404()
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.CreateAsync(new CurriculoCreateDTO { IdCandidato = 99 }));
            Assert.Equal(TipoErro.NaoEncontrado, erro.Tipo);
        }

        // ---------- Experiencia ----------

        [Fact]
        public async Task Experiencia_valida_e_criada_com_texto_limpo()
        {
            var criada = await _service.AddExperienciaAsync(1, new ExperienciaCreateDTO
            {
                Cargo = " Soldador ", NomeEmpresa = " ", DataInicio = Hoje.AddYears(-2), Descricao = "  "
            });

            Assert.Equal("Soldador", criada!.Cargo);
            Assert.Null(criada.NomeEmpresa);
            Assert.Null(criada.Descricao);
        }

        [Theory]
        [InlineData(1, null)]   // inicio no futuro
        [InlineData(-10, 1)]    // fim no futuro
        [InlineData(-10, -20)]  // fim antes do inicio
        public async Task Experiencia_com_datas_invalidas_e_recusada(int inicioDias, int? fimDias)
        {
            var dto = new ExperienciaCreateDTO
            {
                Cargo = "Soldador",
                DataInicio = Hoje.AddDays(inicioDias),
                DataFim = fimDias is null ? null : Hoje.AddDays(fimDias.Value)
            };

            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.AddExperienciaAsync(1, dto));
            await _curriculos.DidNotReceive().AddExperienciaAsync(Arg.Any<LogExperiencia>());
        }

        [Fact]
        public async Task Experiencia_em_curriculo_inexistente_devolve_null()
        {
            Assert.Null(await _service.AddExperienciaAsync(99, new ExperienciaCreateDTO { Cargo = "X", DataInicio = Hoje }));
        }

        [Fact]
        public async Task Editar_e_apagar_experiencia()
        {
            var existente = new LogExperiencia { Id = 3, IdCurriculo = 1, Cargo = "Antigo", DataInicio = Hoje.AddYears(-1) };
            _curriculos.GetExperienciaAsync(1, 3).Returns(existente);

            var editada = await _service.UpdateExperienciaAsync(1, 3, new ExperienciaCreateDTO { Cargo = "Novo", DataInicio = Hoje.AddYears(-1), DataFim = Hoje });

            Assert.Equal("Novo", editada!.Cargo);
            Assert.Null(await _service.UpdateExperienciaAsync(1, 4, new ExperienciaCreateDTO { Cargo = "X", DataInicio = Hoje }));
            Assert.True(await _service.DeleteExperienciaAsync(1, 3));
            Assert.False(await _service.DeleteExperienciaAsync(1, 4));
        }

        // ---------- Habilidade ----------

        [Fact]
        public async Task Habilidade_repetida_e_409_e_vazia_e_400()
        {
            _curriculos.HabilidadeExisteAsync(1, "Solda MIG").Returns(true);

            var repetida = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.AddHabilidadeAsync(1, new HabilidadeCreateDTO { Descricao = " Solda MIG " }));
            var vazia = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.AddHabilidadeAsync(1, new HabilidadeCreateDTO { Descricao = "   " }));

            Assert.Equal(TipoErro.Conflito, repetida.Tipo);
            Assert.Equal(TipoErro.Invalido, vazia.Tipo);
        }

        [Fact]
        public async Task Habilidade_nova_e_criada_e_pode_ser_apagada()
        {
            var criada = await _service.AddHabilidadeAsync(1, new HabilidadeCreateDTO { Descricao = "Empilhadeira" });
            _curriculos.GetHabilidadeAsync(1, 2).Returns(new LogHabilidade { Id = 2, IdCurriculo = 1, Descricao = "Empilhadeira" });

            Assert.Equal("Empilhadeira", criada!.Descricao);
            Assert.Null(await _service.AddHabilidadeAsync(99, new HabilidadeCreateDTO { Descricao = "X" }));
            Assert.True(await _service.DeleteHabilidadeAsync(1, 2));
            Assert.False(await _service.DeleteHabilidadeAsync(1, 3));
        }

        // ---------- Formacao ----------

        [Fact]
        public async Task Formacao_pode_terminar_no_futuro_mas_nao_comecar()
        {
            var prevista = await _service.AddFormacaoAsync(1, new FormacaoCreateDTO
            {
                Instituicao = "SENAI", Nivel = NivelFormacao.Tecnico, DataInicio = Hoje.AddMonths(-6), DataFim = Hoje.AddYears(1)
            });
            Assert.NotNull(prevista);

            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.AddFormacaoAsync(1, new FormacaoCreateDTO
            {
                Instituicao = "SENAI", Nivel = NivelFormacao.Tecnico, DataInicio = Hoje.AddDays(1)
            }));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.AddFormacaoAsync(1, new FormacaoCreateDTO
            {
                Instituicao = "SENAI", Nivel = NivelFormacao.Tecnico, DataInicio = Hoje.AddYears(-1), DataFim = Hoje.AddYears(-2)
            }));
        }

        [Fact]
        public async Task Editar_e_apagar_formacao()
        {
            _curriculos.GetFormacaoAsync(1, 3).Returns(new LogFormacao { Id = 3, IdCurriculo = 1, Instituicao = "A", DataInicio = Hoje });
            var dto = new FormacaoCreateDTO { Instituicao = "B", Nivel = NivelFormacao.Superior, DataInicio = Hoje.AddYears(-1) };

            Assert.Equal("B", (await _service.UpdateFormacaoAsync(1, 3, dto))!.Instituicao);
            Assert.Null(await _service.UpdateFormacaoAsync(1, 4, dto));
            Assert.Null(await _service.AddFormacaoAsync(99, dto));
            Assert.True(await _service.DeleteFormacaoAsync(1, 3));
            Assert.False(await _service.DeleteFormacaoAsync(1, 4));
        }

        // ---------- Curso ----------

        [Fact]
        public async Task Curso_com_conclusao_no_futuro_e_recusado()
        {
            await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.AddCursoAsync(1, new CursoCreateDTO { Nome = "NR-34", DataConclusao = Hoje.AddDays(1) }));

            var criado = await _service.AddCursoAsync(1, new CursoCreateDTO { Nome = "NR-34", CargaHoraria = 8, DataConclusao = Hoje });
            Assert.Equal(8, criado!.CargaHoraria);
        }

        [Fact]
        public async Task Editar_e_apagar_curso()
        {
            _curriculos.GetCursoAsync(1, 3).Returns(new LogCurso { Id = 3, IdCurriculo = 1, Nome = "A" });
            var dto = new CursoCreateDTO { Nome = "B" };

            Assert.Equal("B", (await _service.UpdateCursoAsync(1, 3, dto))!.Nome);
            Assert.Null(await _service.UpdateCursoAsync(1, 4, dto));
            Assert.Null(await _service.AddCursoAsync(99, dto));
            Assert.True(await _service.DeleteCursoAsync(1, 3));
            Assert.False(await _service.DeleteCursoAsync(1, 4));
        }

        // ---------- Projeto ----------

        [Fact]
        public async Task Criar_editar_e_apagar_projeto()
        {
            var dto = new ProjetoCreateDTO { Titulo = " App de vagas ", Descricao = " " };
            var criado = await _service.AddProjetoAsync(1, dto);
            _curriculos.GetProjetoAsync(1, 3).Returns(new LogProjeto { Id = 3, IdCurriculo = 1, Titulo = "A" });

            Assert.Equal("App de vagas", criado!.Titulo);
            Assert.Null(criado.Descricao);
            Assert.Null(await _service.AddProjetoAsync(99, dto));
            Assert.Equal("App de vagas", (await _service.UpdateProjetoAsync(1, 3, dto))!.Titulo);
            Assert.Null(await _service.UpdateProjetoAsync(1, 4, dto));
            Assert.True(await _service.DeleteProjetoAsync(1, 3));
            Assert.False(await _service.DeleteProjetoAsync(1, 4));
        }

        // ---------- Idioma ----------

        [Fact]
        public async Task Idioma_repetido_e_409_e_nome_curto_e_400()
        {
            _curriculos.IdiomaExisteAsync(1, "Ingles", null).Returns(true);

            var repetido = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.AddIdiomaAsync(1, new IdiomaCreateDTO { Idioma = "Ingles", Nivel = NivelIdioma.Basico }));
            var curto = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.AddIdiomaAsync(1, new IdiomaCreateDTO { Idioma = " I ", Nivel = NivelIdioma.Basico }));

            Assert.Equal(TipoErro.Conflito, repetido.Tipo);
            Assert.Equal(TipoErro.Invalido, curto.Tipo);
        }

        [Fact]
        public async Task Editar_idioma_ignora_ele_mesmo_na_conferencia_de_repetido()
        {
            _curriculos.GetIdiomaAsync(1, 3).Returns(new LogIdioma { Id = 3, IdCurriculo = 1, Idioma = "Ingles", Nivel = NivelIdioma.Basico });

            var editado = await _service.UpdateIdiomaAsync(1, 3, new IdiomaCreateDTO { Idioma = "Ingles", Nivel = NivelIdioma.Fluente });

            Assert.Equal(NivelIdioma.Fluente, editado!.Nivel);
            await _curriculos.Received(1).IdiomaExisteAsync(1, "Ingles", 3);
        }

        [Fact]
        public async Task Criar_e_apagar_idioma()
        {
            var criado = await _service.AddIdiomaAsync(1, new IdiomaCreateDTO { Idioma = "Espanhol", Nivel = NivelIdioma.Intermediario });
            _curriculos.GetIdiomaAsync(1, 3).Returns(new LogIdioma { Id = 3, IdCurriculo = 1, Idioma = "Espanhol" });

            Assert.Equal("Espanhol", criado!.Idioma);
            Assert.Null(await _service.AddIdiomaAsync(99, new IdiomaCreateDTO { Idioma = "Espanhol", Nivel = NivelIdioma.Basico }));
            Assert.Null(await _service.UpdateIdiomaAsync(1, 4, new IdiomaCreateDTO { Idioma = "Frances", Nivel = NivelIdioma.Basico }));
            Assert.True(await _service.DeleteIdiomaAsync(1, 3));
            Assert.False(await _service.DeleteIdiomaAsync(1, 4));
        }

        // ---------- Arquivos ----------

        [Fact]
        public async Task Pdf_valido_e_salvo_com_nome_sem_pasta()
        {
            var salvo = await _service.SalvarArquivoAsync(1, TipoArquivo.Pdf, @"C:\Users\eu\curriculo.pdf", "%PDF-1.7"u8.ToArray());

            Assert.Equal("application/pdf", salvo!.ContentType);
            Assert.Equal("curriculo.pdf", salvo.Nome);
        }

        [Fact]
        public async Task Foto_png_e_salva_com_nome_padrao_quando_nao_vem_nome()
        {
            var salvo = await _service.SalvarArquivoAsync(1, TipoArquivo.Foto, "", Fabrica.Png());

            Assert.Equal("image/png", salvo!.ContentType);
            Assert.Equal("foto.png", salvo.Nome);
        }

        [Fact]
        public async Task Arquivos_invalidos_sao_recusados()
        {
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarArquivoAsync(1, TipoArquivo.Pdf, "a.pdf", []));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarArquivoAsync(1, TipoArquivo.Pdf, "a.pdf", "nao e pdf"u8.ToArray()));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarArquivoAsync(1, TipoArquivo.Foto, "a.gif", "GIF89a"u8.ToArray()));

            var pdfGrande = new byte[CurriculoService.TamanhoMaximoPdf + 1];
            "%PDF-"u8.CopyTo(pdfGrande);
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarArquivoAsync(1, TipoArquivo.Pdf, "a.pdf", pdfGrande));

            var fotoGrande = new byte[CurriculoService.TamanhoMaximoFoto + 1];
            Fabrica.Png().CopyTo(fotoGrande, 0);
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarArquivoAsync(1, TipoArquivo.Foto, "a.png", fotoGrande));

            await _curriculos.DidNotReceive().SalvarArquivoAsync(Arg.Any<CurriculoArquivo>());
        }

        [Fact]
        public async Task Arquivo_em_curriculo_inexistente_devolve_null_e_download_traz_o_conteudo()
        {
            Assert.Null(await _service.SalvarArquivoAsync(99, TipoArquivo.Pdf, "a.pdf", "%PDF-1"u8.ToArray()));

            _curriculos.GetArquivoAsync(1, TipoArquivo.Pdf).Returns(new CurriculoArquivo { Nome = "a.pdf", ContentType = "application/pdf", Conteudo = [1, 2] });
            var baixado = await _service.GetArquivoAsync(1, TipoArquivo.Pdf);

            Assert.Equal(new byte[] { 1, 2 }, baixado!.Conteudo);
            Assert.Null(await _service.GetArquivoAsync(1, TipoArquivo.Foto));
        }

        [Fact]
        public async Task Apagar_arquivo_repassa_o_resultado_do_banco()
        {
            _curriculos.DeleteArquivoAsync(1, TipoArquivo.Foto).Returns(true);

            Assert.True(await _service.DeleteArquivoAsync(1, TipoArquivo.Foto));
            Assert.False(await _service.DeleteArquivoAsync(1, TipoArquivo.Pdf));
        }

        [Fact]
        public async Task Excluir_curriculo_existente_chama_o_repositorio()
        {
            Assert.True(await _service.DeleteAsync(1));
            await _curriculos.Received(1).DeleteAsync(Arg.Is<Curriculo>(c => c.Id == 1));
        }

        [Fact]
        public async Task Acessos_de_candidato_inexistente_devolve_null()
        {
            Assert.Null(await _service.GetAcessosAsync(99));
        }
    }
}
