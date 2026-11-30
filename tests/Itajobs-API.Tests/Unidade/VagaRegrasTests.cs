using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>RF09/RF10: remuneracao, palavras-chave, bairro e dono da vaga.</summary>
    public class VagaRegrasTests
    {
        private readonly IVagaRepository _vagas = Substitute.For<IVagaRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);
        private readonly VagaService _service;

        public VagaRegrasTests()
        {
            _service = new VagaService(_vagas, _empresas, new RelogioFalso());
            _empresas.GetByIdAsync(7).Returns(_empresa);
            _vagas.CreateAsync(Arg.Any<Vaga>()).Returns(ci => { var v = ci.Arg<Vaga>(); v.Empresa = _empresa; return v; });
        }

        private static VagaCreateDTO Dto(decimal? salario = null, decimal? minimo = null, decimal? maximo = null) => new()
        {
            IdEmpresa = 7,
            Cargo = " Soldador ",
            Descricao = " Solda naval ",
            TipoContrato = TipoContrato.Clt,
            Jornada = Jornada.Escala,
            Salario = salario,
            SalarioMinimo = minimo,
            SalarioMaximo = maximo
        };

        [Theory]
        [InlineData(null, null, null)]      // a combinar
        [InlineData(2500.0, null, null)]    // fixo
        [InlineData(null, 2000.0, 2000.0)]  // faixa com minimo = maximo
        [InlineData(null, 2000.0, 3000.0)]  // faixa
        public async Task Formas_de_remuneracao_aceitas(double? salario, double? minimo, double? maximo)
        {
            var criada = await _service.CreateAsync(Dto((decimal?)salario, (decimal?)minimo, (decimal?)maximo));
            Assert.Equal((decimal?)salario, criada.Salario);
        }

        [Theory]
        [InlineData(2500.0, 2000.0, 3000.0)]  // fixo e faixa juntos
        [InlineData(null, 2000.0, null)]      // faixa so com minimo
        [InlineData(null, null, 3000.0)]      // faixa so com maximo
        [InlineData(null, 3000.0, 2000.0)]    // maximo menor que minimo
        [InlineData(0.0, null, null)]         // fixo zero
        [InlineData(null, 0.0, 10.0)]         // minimo zero
        public async Task Formas_de_remuneracao_recusadas(double? salario, double? minimo, double? maximo)
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.CreateAsync(Dto((decimal?)salario, (decimal?)minimo, (decimal?)maximo)));

            Assert.Equal(TipoErro.Invalido, erro.Tipo);
            await _vagas.DidNotReceive().CreateAsync(Arg.Any<Vaga>());
        }

        [Fact]
        public async Task Palavras_chave_sem_espacos_vazias_e_repetidas_saem()
        {
            var dto = Dto();
            dto.PalavrasChave = [" solda ", "", "SOLDA", "naval", "   "];

            var criada = await _service.CreateAsync(dto);

            Assert.Equal(["solda", "naval"], criada.PalavrasChave);
        }

        [Fact]
        public async Task Palavra_chave_com_mais_de_100_caracteres_e_recusada()
        {
            var dto = Dto();
            dto.PalavrasChave = [new string('a', 101)];

            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.CreateAsync(dto));
        }

        [Fact]
        public async Task Sem_bairro_a_vaga_fica_no_bairro_da_empresa_e_textos_sao_limpos()
        {
            var criada = await _service.CreateAsync(Dto());

            Assert.Equal(_empresa.Endereco.Bairro, criada.Bairro);
            Assert.Equal("Soldador", criada.Cargo);
            Assert.Equal(_empresa.Nome, criada.NomeEmpresa);
        }

        [Fact]
        public async Task Empresa_inexistente_e_404()
        {
            var dto = Dto();
            dto.IdEmpresa = 99;

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.CreateAsync(dto));
            Assert.Equal(TipoErro.NaoEncontrado, erro.Tipo);
        }

        [Fact]
        public async Task Vaga_nao_pode_ser_transferida_para_outra_empresa()
        {
            _vagas.GetByIdAsync(3).Returns(Fabrica.NovaVaga(_empresa, DateTime.UtcNow.AddDays(5), id: 3));
            var dto = Dto();
            dto.IdEmpresa = 8;

            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.UpdateAsync(3, dto));
        }

        [Fact]
        public async Task Editar_troca_as_palavras_chave_pela_diferenca()
        {
            var vaga = Fabrica.NovaVaga(_empresa, DateTime.UtcNow.AddDays(5), id: 3);
            vaga.PalavrasChave = [new VagaPalavraChave { Id = 1, Descricao = "solda" }, new VagaPalavraChave { Id = 2, Descricao = "antiga" }];
            _vagas.GetByIdAsync(3).Returns(vaga);
            var dto = Dto();
            dto.PalavrasChave = ["SOLDA", "nova"];

            var editada = await _service.UpdateAsync(3, dto);

            Assert.Equal(["SOLDA", "nova"], editada!.PalavrasChave);
            Assert.Equal(1, vaga.PalavrasChave[0].Id); // a existente foi mantida (so a grafia mudou)
        }

        [Fact]
        public async Task Vaga_inexistente_devolve_null_em_editar_status_e_excluir()
        {
            Assert.Null(await _service.UpdateAsync(99, Dto()));
            Assert.Null(await _service.AlterarStatusAsync(99, StatusVaga.Encerrada));
            Assert.False(await _service.DeleteAsync(99));
            Assert.Null(await _service.GetByIdAsync(99));
        }

        [Fact]
        public async Task Filtro_com_salario_minimo_maior_que_o_maximo_e_400()
        {
            await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.BuscarAsync(new VagaFiltroDTO { SalarioMinimo = 5000, SalarioMaximo = 1000 }));
        }

        [Fact]
        public async Task Busca_repassa_os_filtros_limpos_e_monta_a_pagina()
        {
            var vaga = Fabrica.NovaVaga(_empresa, DateTime.UtcNow.AddDays(5), id: 3);
            _vagas.GetPaginaAsync(Arg.Any<VagaFiltro>()).Returns((new List<Vaga> { vaga }, 41));

            var pagina = await _service.BuscarAsync(new VagaFiltroDTO { Cargo = " solda ", PalavraChave = " naval ", TamanhoPagina = 20, Pagina = 2 });

            Assert.Single(pagina.Itens);
            Assert.Equal(41, pagina.Total);
            Assert.Equal(3, pagina.TotalPaginas);
            await _vagas.Received(1).GetPaginaAsync(Arg.Is<VagaFiltro>(f => f.Cargo == "solda" && f.PalavraChave == "naval" && f.Pagina == 2));
        }
    }
}
