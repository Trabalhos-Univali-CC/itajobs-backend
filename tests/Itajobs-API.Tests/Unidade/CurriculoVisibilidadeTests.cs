using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>Entregas 1 e 3 do plano: exclusao, visibilidade e registro de acesso (RF04, RF12 · RN06, RN13 · US13).</summary>
    public class CurriculoVisibilidadeTests
    {
        private readonly ICurriculoRepository _curriculos = Substitute.For<ICurriculoRepository>();
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly CurriculoService _service;

        public CurriculoVisibilidadeTests()
        {
            _service = new CurriculoService(_curriculos, _candidatos);
        }

        [Theory]
        [InlineData(VisibilidadeCurriculo.Publico, true)]
        [InlineData(VisibilidadeCurriculo.Restrito, true)]
        public void Titular_sempre_le_o_proprio_curriculo(VisibilidadeCurriculo visibilidade, bool esperado)
        {
            Assert.Equal(esperado, CurriculoService.PodeLer(Fabrica.Candidato(5), 5, visibilidade));
        }

        [Theory]
        [InlineData(VisibilidadeCurriculo.Publico, true)]
        [InlineData(VisibilidadeCurriculo.Restrito, false)]
        public void Empresa_le_so_curriculo_publico(VisibilidadeCurriculo visibilidade, bool esperado)
        {
            Assert.Equal(esperado, CurriculoService.PodeLer(Fabrica.Empresa(7), 5, visibilidade));
        }

        [Theory]
        [InlineData(VisibilidadeCurriculo.Publico)]
        [InlineData(VisibilidadeCurriculo.Restrito)]
        public void Outro_candidato_nunca_le(VisibilidadeCurriculo visibilidade)
        {
            Assert.False(CurriculoService.PodeLer(Fabrica.Candidato(6), 5, visibilidade));
        }

        [Fact]
        public async Task Atualizar_sem_visibilidade_mantem_a_atual_como_o_frontend_atual_envia()
        {
            var curriculo = new Curriculo { Id = 1, IdCandidato = 5, Visibilidade = VisibilidadeCurriculo.Restrito, Candidato = Fabrica.NovoCandidato(5) };
            _curriculos.GetByIdAsync(1).Returns(curriculo);
            _curriculos.GetArquivosSemConteudoAsync(1).Returns([]);

            var dto = await _service.UpdateAsync(1, new CurriculoUpdateDTO { Resumo = "Novo resumo" });

            Assert.Equal(VisibilidadeCurriculo.Restrito, dto!.Visibilidade);
            Assert.Equal("Novo resumo", dto.Resumo);
        }

        [Fact]
        public async Task Atualizar_com_visibilidade_troca_a_preferencia()
        {
            var curriculo = new Curriculo { Id = 1, IdCandidato = 5, Candidato = Fabrica.NovoCandidato(5) };
            _curriculos.GetByIdAsync(1).Returns(curriculo);
            _curriculos.GetArquivosSemConteudoAsync(1).Returns([]);

            var dto = await _service.UpdateAsync(1, new CurriculoUpdateDTO { Visibilidade = VisibilidadeCurriculo.Restrito });

            Assert.Equal(VisibilidadeCurriculo.Restrito, dto!.Visibilidade);
        }

        [Fact]
        public void Curriculo_novo_comeca_publico()
        {
            Assert.Equal(VisibilidadeCurriculo.Publico, new Curriculo().Visibilidade);
        }

        [Fact]
        public async Task Leitura_por_empresa_e_registrada_sem_conteudo()
        {
            await _service.RegistrarAcessoAsync(Fabrica.Empresa(7), idCandidato: 5, idCurriculo: 1, TipoAcessoCurriculo.Pdf);

            await _curriculos.Received(1).AddAcessoAsync(Arg.Is<CurriculoAcesso>(a =>
                a.IdEmpresa == 7 && a.IdCandidato == 5 && a.IdCurriculo == 1 && a.Tipo == TipoAcessoCurriculo.Pdf));
        }

        [Fact]
        public async Task Leitura_pelo_proprio_titular_nao_e_registrada()
        {
            await _service.RegistrarAcessoAsync(Fabrica.Candidato(5), idCandidato: 5, idCurriculo: 1, TipoAcessoCurriculo.Consulta);

            await _curriculos.DidNotReceive().AddAcessoAsync(Arg.Any<CurriculoAcesso>());
        }

        [Fact]
        public async Task Excluir_curriculo_inexistente_devolve_false_para_o_404()
        {
            Assert.False(await _service.DeleteAsync(99));
            await _curriculos.DidNotReceive().DeleteAsync(Arg.Any<Curriculo>());
        }

        [Fact]
        public async Task Recriar_curriculo_depois_de_excluir_e_permitido()
        {
            var candidato = Fabrica.NovoCandidato(5); // sem curriculo: foi excluido
            _candidatos.GetByIdAsync(5).Returns(candidato);
            _curriculos.CreateAsync(Arg.Any<Curriculo>()).Returns(ci => ci.Arg<Curriculo>());
            _curriculos.GetArquivosSemConteudoAsync(Arg.Any<int>()).Returns([]);

            var criado = await _service.CreateAsync(new CurriculoCreateDTO { IdCandidato = 5 });

            Assert.Equal(5, criado.IdCandidato);
            Assert.Equal(VisibilidadeCurriculo.Publico, criado.Visibilidade);
        }

        [Fact]
        public async Task Segundo_curriculo_para_o_mesmo_candidato_e_409()
        {
            _candidatos.GetByIdAsync(5).Returns(Fabrica.NovoCandidato(5, comCurriculo: true));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.CreateAsync(new CurriculoCreateDTO { IdCandidato = 5 }));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);
        }
    }

    /// <summary>A lista de candidatos que a empresa ve nao entrega curriculo restrito.</summary>
    public class CandidatoListagemTests
    {
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly CandidatoService _service;

        public CandidatoListagemTests()
        {
            _service = new CandidatoService(
                _candidatos,
                Substitute.For<IEmpresaRepository>(),
                new EnderecoService(Substitute.For<ICepService>()));
        }

        private UsuarioCandidato ComCurriculo(int id, VisibilidadeCurriculo visibilidade)
        {
            var candidato = Fabrica.NovoCandidato(id, comCurriculo: true);
            candidato.Curriculo!.Id = 100 + id;
            candidato.Curriculo.Visibilidade = visibilidade;
            return candidato;
        }

        [Fact]
        public async Task Empresa_ve_idCurriculo_nulo_quando_restrito_e_o_candidato_continua_na_lista()
        {
            _candidatos.GetAllAsync().Returns([
                ComCurriculo(1, VisibilidadeCurriculo.Publico),
                ComCurriculo(2, VisibilidadeCurriculo.Restrito),
                Fabrica.NovoCandidato(3)
            ]);

            var lista = await _service.GetAllAsync(paraEmpresa: true);

            Assert.Equal(3, lista.Count);
            Assert.Equal(101, lista[0].IdCurriculo);
            Assert.Null(lista[1].IdCurriculo);
            Assert.Null(lista[2].IdCurriculo);
        }

        [Fact]
        public async Task Titular_ve_o_proprio_idCurriculo_mesmo_restrito()
        {
            _candidatos.GetByIdAsync(2).Returns(ComCurriculo(2, VisibilidadeCurriculo.Restrito));

            var dto = await _service.GetByIdAsync(2, paraEmpresa: false);

            Assert.Equal(102, dto!.IdCurriculo);
        }
    }
}
