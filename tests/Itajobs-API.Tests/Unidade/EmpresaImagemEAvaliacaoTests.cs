using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>Perfil da empresa: logo, banner e galeria.</summary>
    public class EmpresaImagemTests
    {
        private readonly IEmpresaImagemRepository _imagens = Substitute.For<IEmpresaImagemRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly EmpresaImagemService _service;

        public EmpresaImagemTests()
        {
            _service = new EmpresaImagemService(_imagens, _empresas);
            _empresas.ExisteAsync(7).Returns(true);
            // A trava da empresa so roda a operacao (a trava real e testada no Postgres).
            _empresas.ComEmpresaTravadaAsync(7, Arg.Any<Func<Task<EmpresaImagemDTO?>>>())
                .Returns(ci => ci.Arg<Func<Task<EmpresaImagemDTO?>>>()());
        }

        [Fact]
        public async Task Logo_valida_e_salva_com_url_versionada()
        {
            var salva = await _service.SalvarUnicaAsync(7, TipoImagemEmpresa.Logo, null, Fabrica.Png());

            Assert.Equal("logo.png", salva!.Nome);
            Assert.StartsWith("/api/empresa/7/imagens/logo?v=", salva.Url);
            await _imagens.Received(1).SalvarUnicaAsync(Arg.Is<EmpresaArquivo>(a => a.Tipo == TipoImagemEmpresa.Logo && a.Ordem == 0));
        }

        [Fact]
        public async Task Logo_acima_de_2_MB_banner_invalido_e_galeria_pela_rota_errada_sao_recusados()
        {
            var grande = new byte[EmpresaImagemService.TamanhoMaximoLogo + 1];
            Fabrica.Png().CopyTo(grande, 0);

            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarUnicaAsync(7, TipoImagemEmpresa.Logo, "a.png", grande));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarUnicaAsync(7, TipoImagemEmpresa.Banner, "a.gif", "GIF89a"u8.ToArray()));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarUnicaAsync(7, TipoImagemEmpresa.Banner, "a.png", []));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarUnicaAsync(7, TipoImagemEmpresa.Galeria, "a.png", Fabrica.Png()));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.BaixarUnicaAsync(7, TipoImagemEmpresa.Galeria));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.DeleteUnicaAsync(7, TipoImagemEmpresa.Galeria));
        }

        [Fact]
        public async Task Empresa_inexistente_devolve_null()
        {
            Assert.Null(await _service.SalvarUnicaAsync(99, TipoImagemEmpresa.Logo, "a.png", Fabrica.Png()));
            Assert.Null(await _service.AdicionarGaleriaAsync(99, "a.png", Fabrica.Png(), null));
            Assert.Null(await _service.ListarAsync(99));
        }

        [Fact]
        public async Task Foto_da_galeria_vai_para_o_fim_quando_nao_vem_ordem()
        {
            _imagens.MaiorOrdemGaleriaAsync(7).Returns(4);

            var foto = await _service.AdicionarGaleriaAsync(7, "galpao.png", Fabrica.Png(), null);

            Assert.Equal(5, foto!.Ordem);
            Assert.Contains("/imagens/galeria/", foto.Url);
        }

        [Fact]
        public async Task Galeria_cheia_e_ordem_negativa_sao_recusadas()
        {
            _imagens.ContarGaleriaAsync(7).Returns(EmpresaImagemService.MaximoFotosGaleria);

            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.AdicionarGaleriaAsync(7, "a.png", Fabrica.Png(), null));
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.AdicionarGaleriaAsync(7, "a.png", Fabrica.Png(), -1));
            await _imagens.DidNotReceive().AdicionarAsync(Arg.Any<EmpresaArquivo>());
        }

        [Fact]
        public async Task Listar_baixar_reordenar_e_apagar_repassam_ao_repositorio()
        {
            var logo = new EmpresaArquivo { Id = 1, IdEmpresa = 7, Tipo = TipoImagemEmpresa.Logo, Nome = "logo.png", ContentType = "image/png", Conteudo = [1] };
            _imagens.ListarSemConteudoAsync(7).Returns([logo]);
            _imagens.GetUnicaAsync(7, TipoImagemEmpresa.Logo).Returns(logo);
            _imagens.GetGaleriaAsync(7, 2).Returns(logo);
            _imagens.AlterarOrdemGaleriaAsync(7, 2, 3).Returns(true);
            _imagens.DeleteUnicaAsync(7, TipoImagemEmpresa.Banner).Returns(true);
            _imagens.DeleteGaleriaAsync(7, 2).Returns(true);

            Assert.Single((await _service.ListarAsync(7))!);
            Assert.Equal("image/png", (await _service.BaixarUnicaAsync(7, TipoImagemEmpresa.Logo))!.ContentType);
            Assert.Null(await _service.BaixarUnicaAsync(7, TipoImagemEmpresa.Banner));
            Assert.NotNull(await _service.BaixarGaleriaAsync(7, 2));
            Assert.Null(await _service.BaixarGaleriaAsync(7, 3));
            Assert.True(await _service.AlterarOrdemAsync(7, 2, 3));
            Assert.True(await _service.DeleteUnicaAsync(7, TipoImagemEmpresa.Banner));
            Assert.True(await _service.DeleteGaleriaAsync(7, 2));
        }
    }

    /// <summary>RN: avaliacao da empresa por quem se candidatou; nota = media.</summary>
    public class AvaliacaoTests
    {
        private readonly IAvaliacaoRepository _avaliacoes = Substitute.For<IAvaliacaoRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly ICandidaturaRepository _candidaturas = Substitute.For<ICandidaturaRepository>();
        private readonly AvaliacaoService _service;
        private readonly UsuarioCandidato _candidato = Fabrica.NovoCandidato(5);

        public AvaliacaoTests()
        {
            _service = new AvaliacaoService(_avaliacoes, _empresas, _candidaturas);
            _empresas.ExisteAsync(7).Returns(true);
            _empresas.GetByIdAsync(7).Returns(Fabrica.NovaEmpresa(7));
            _empresas.ComEmpresaTravadaAsync(7, Arg.Any<Func<Task<AvaliacaoDTO?>>>())
                .Returns(ci => ci.Arg<Func<Task<AvaliacaoDTO?>>>()());
            _empresas.ComEmpresaTravadaAsync(7, Arg.Any<Func<Task<bool>>>())
                .Returns(ci => ci.Arg<Func<Task<bool>>>()());
        }

        private AvaliacaoEmpresa Avaliacao(int nota) =>
            new() { IdEmpresa = 7, IdCandidato = 5, Candidato = _candidato, Nota = nota };

        [Fact]
        public async Task Quem_nunca_se_candidatou_na_empresa_nao_avalia()
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.AvaliarAsync(7, 5, new AvaliacaoCreateDTO { Nota = 5 }));

            Assert.Equal(TipoErro.Invalido, erro.Tipo);
            await _avaliacoes.DidNotReceive().CreateAsync(Arg.Any<AvaliacaoEmpresa>());
        }

        [Fact]
        public async Task Primeira_avaliacao_cria_e_recalcula_a_nota()
        {
            _candidaturas.CandidatouNaEmpresaAsync(5, 7).Returns(true);
            _avaliacoes.GetAsync(7, 5).Returns(null, Avaliacao(4));

            var dto = await _service.AvaliarAsync(7, 5, new AvaliacaoCreateDTO { Nota = 4, Comentario = "  " });

            Assert.Equal(4, dto!.Nota);
            await _avaliacoes.Received(1).CreateAsync(Arg.Is<AvaliacaoEmpresa>(a => a.Nota == 4 && a.Comentario == null));
            await _avaliacoes.Received(1).RecalcularNotaAsync(7);
        }

        [Fact]
        public async Task Avaliar_de_novo_substitui_a_anterior()
        {
            _candidaturas.CandidatouNaEmpresaAsync(5, 7).Returns(true);
            var existente = Avaliacao(2);
            _avaliacoes.GetAsync(7, 5).Returns(existente);

            await _service.AvaliarAsync(7, 5, new AvaliacaoCreateDTO { Nota = 5, Comentario = " Otima " });

            Assert.Equal(5, existente.Nota);
            Assert.Equal("Otima", existente.Comentario);
            await _avaliacoes.Received(1).UpdateAsync(existente);
            await _avaliacoes.DidNotReceive().CreateAsync(Arg.Any<AvaliacaoEmpresa>());
        }

        [Fact]
        public async Task Empresa_inexistente_devolve_null()
        {
            Assert.Null(await _service.AvaliarAsync(99, 5, new AvaliacaoCreateDTO { Nota = 3 }));
            Assert.Null(await _service.GetByEmpresaAsync(99));
        }

        [Fact]
        public async Task Apagar_avaliacao_recalcula_a_nota()
        {
            _avaliacoes.GetAsync(7, 5).Returns(Avaliacao(3));

            Assert.True(await _service.DeleteAsync(7, 5));
            await _avaliacoes.Received(1).RecalcularNotaAsync(7);
        }

        [Fact]
        public async Task Apagar_avaliacao_que_nao_existe_devolve_false_sem_recalcular()
        {
            Assert.False(await _service.DeleteAsync(7, 5));
            await _avaliacoes.DidNotReceive().RecalcularNotaAsync(Arg.Any<int>());
        }

        [Fact]
        public async Task Lista_as_avaliacoes_da_empresa()
        {
            _avaliacoes.GetByEmpresaAsync(7).Returns([Avaliacao(5)]);

            var lista = await _service.GetByEmpresaAsync(7);

            Assert.Equal(_candidato.Nome, Assert.Single(lista!).NomeCandidato);
        }
    }
}
