using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>RF01/RF02: cadastro de candidato e empresa (CPF, CNPJ, e-mail unico, CEP de Itajai).</summary>
    public class CadastroTests
    {
        private const string CpfValido = "52998224725";
        private const string CnpjValido = "11222333000181";

        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly IEmpresaComprovanteRepository _comprovantes = Substitute.For<IEmpresaComprovanteRepository>();
        private readonly ICepService _cep = Substitute.For<ICepService>();
        private readonly IVagaRepository _vagas = Substitute.For<IVagaRepository>();
        private readonly RelogioFalso _relogio = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly CandidatoService _candidatoService;
        private readonly EmpresaService _empresaService;

        public CadastroTests()
        {
            var endereco = new EnderecoService(_cep);
            _candidatoService = new CandidatoService(_candidatos, _empresas, endereco);
            _empresaService = new EmpresaService(_empresas, _candidatos, endereco, _comprovantes, _vagas, _relogio);

            _cep.ConsultarAsync(Arg.Any<string>()).Returns(ci =>
                new CepInfo(ci.Arg<string>(), "Rua Hercilio Luz", "Centro", "Itajaí", "SC", EnderecoService.CodigoIbgeItajai));
            _candidatos.CreateAsync(Arg.Any<UsuarioCandidato>()).Returns(ci => ci.Arg<UsuarioCandidato>());
            _empresas.CreateAsync(Arg.Any<UsuarioEmpresa>()).Returns(ci => ci.Arg<UsuarioEmpresa>());
        }

        private static CandidatoCreateDTO Candidato(string cpf = "529.982.247-25", string email = "Marina@Teste.com ") => new()
        {
            Nome = " Marina ",
            Sobrenome = " Deschamps ",
            Cpf = cpf,
            Senha = "senha1234",
            Endereco = new EnderecoDTO { Cep = "88301-001", Numero = " 10 " },
            Contato = new ContatoDTO { Email = email, Telefone = "47999990000" }
        };

        private static EmpresaCreateDTO Empresa(string cnpj = "11.222.333/0001-81") => new()
        {
            Nome = "Porto Pesca",
            Cnpj = cnpj,
            Senha = "senha1234",
            Endereco = new EnderecoDTO { Cep = "88302000", Numero = "20" },
            Contato = new ContatoDTO { Email = "rh@portopesca.com", Telefone = "4733330000" },
            Site = "https://portopesca.com.br",
            Linkedin = "https://www.linkedin.com/company/portopesca",
            Sobre = "   "
        };

        // ---------- Candidato ----------

        [Fact]
        public async Task Candidato_valido_e_criado_normalizado_e_com_senha_em_hash()
        {
            var criado = await _candidatoService.CreateAsync(Candidato());

            Assert.Equal(CpfValido, criado.Cpf);
            Assert.Equal("marina@teste.com", criado.Contato.Email);
            Assert.Equal("Marina", criado.Nome);
            Assert.Equal("Rua Hercilio Luz", criado.Endereco.Rua);
            await _candidatos.Received(1).CreateAsync(Arg.Is<UsuarioCandidato>(c =>
                c.SenhaHash != "senha1234" && SenhaHasher.Confere(c.SenhaHash, "senha1234")));
        }

        [Theory]
        [InlineData("529.982.247-24")]  // digito errado
        [InlineData("111.111.111-11")]  // repetido
        [InlineData("123")]             // curto
        public async Task Cpf_invalido_e_400(string cpf)
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _candidatoService.CreateAsync(Candidato(cpf)));
            Assert.Equal(TipoErro.Invalido, erro.Tipo);
        }

        [Fact]
        public async Task Cpf_repetido_e_409()
        {
            _candidatos.CpfExisteAsync(CpfValido, null).Returns(true);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _candidatoService.CreateAsync(Candidato()));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);
        }

        [Fact]
        public async Task Email_ja_usado_por_uma_empresa_e_409_para_o_candidato()
        {
            _empresas.EmailExisteAsync("marina@teste.com").Returns(true);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _candidatoService.CreateAsync(Candidato()));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);
        }

        [Fact]
        public async Task Cadastro_sem_senha_e_400()
        {
            var dto = Candidato();
            dto.Senha = " ";

            await Assert.ThrowsAsync<RegraNegocioException>(() => _candidatoService.CreateAsync(dto));
        }

        [Fact]
        public async Task Cep_de_outra_cidade_e_recusado()
        {
            _cep.ConsultarAsync(Arg.Any<string>()).Returns(new CepInfo("88010000", "Rua X", "Centro", "Florianopolis", "SC", "4205407"));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _candidatoService.CreateAsync(Candidato()));
            Assert.Contains("Itajai", erro.Message);
        }

        [Fact]
        public async Task Cep_inexistente_ou_incompleto_e_recusado()
        {
            _cep.ConsultarAsync(Arg.Any<string>()).Returns((CepInfo?)null);
            await Assert.ThrowsAsync<RegraNegocioException>(() => _candidatoService.CreateAsync(Candidato()));

            var curto = Candidato();
            curto.Endereco.Cep = "8830";
            await Assert.ThrowsAsync<RegraNegocioException>(() => _candidatoService.CreateAsync(curto));
        }

        [Fact]
        public async Task Itajai_sem_codigo_ibge_e_aceito_pelo_nome_sem_acento()
        {
            _cep.ConsultarAsync(Arg.Any<string>()).Returns(new CepInfo("88301001", "Rua X", "Centro", " Itajaí ", "sc", ""));

            Assert.NotNull(await _candidatoService.CreateAsync(Candidato()));
        }

        [Fact]
        public async Task Cep_sem_rua_exige_a_rua_no_cadastro()
        {
            _cep.ConsultarAsync(Arg.Any<string>()).Returns(new CepInfo("88300000", "", "", "Itajaí", "SC", EnderecoService.CodigoIbgeItajai));

            await Assert.ThrowsAsync<RegraNegocioException>(() => _candidatoService.CreateAsync(Candidato()));

            var comRua = Candidato();
            comRua.Endereco.Rua = "Rua Informada";
            Assert.Equal("Rua Informada", (await _candidatoService.CreateAsync(comRua)).Endereco.Rua);
        }

        [Fact]
        public async Task Atualizar_candidato_ignora_ele_mesmo_nas_conferencias()
        {
            var existente = Fabrica.NovoCandidato(5);
            _candidatos.GetByIdAsync(5).Returns(existente);

            var atualizado = await _candidatoService.UpdateAsync(5, Candidato());

            Assert.Equal(CpfValido, atualizado!.Cpf);
            await _candidatos.Received(1).CpfExisteAsync(CpfValido, 5);
            await _candidatos.Received(1).EmailExisteAsync("marina@teste.com", 5);
            Assert.Null(await _candidatoService.UpdateAsync(99, Candidato()));
        }

        [Fact]
        public async Task Apagar_candidato()
        {
            _candidatos.GetByIdAsync(5).Returns(Fabrica.NovoCandidato(5));

            Assert.True(await _candidatoService.DeleteAsync(5));
            Assert.False(await _candidatoService.DeleteAsync(99));
        }

        // ---------- Empresa ----------

        [Fact]
        public async Task Empresa_valida_e_criada_e_campos_vazios_viram_null()
        {
            var criada = await _empresaService.CreateAsync(Empresa());

            Assert.Equal(CnpjValido, criada.Cnpj);
            Assert.Null(criada.Sobre);
            Assert.False(criada.LocalizacaoComprovada);
        }

        [Fact]
        public async Task Cnpj_alfanumerico_e_aceito()
        {
            var criada = await _empresaService.CreateAsync(Empresa("12.ABC.345/01DE-35"));
            Assert.Equal("12ABC34501DE35", criada.Cnpj);
        }

        [Theory]
        [InlineData("11.222.333/0001-82")]
        [InlineData("00.000.000/0000-00")]
        [InlineData("1122")]
        public async Task Cnpj_invalido_e_400(string cnpj)
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _empresaService.CreateAsync(Empresa(cnpj)));
            Assert.Equal(TipoErro.Invalido, erro.Tipo);
        }

        [Fact]
        public async Task Cnpj_repetido_ou_email_de_candidato_e_409()
        {
            _empresas.CnpjExisteAsync(CnpjValido, null).Returns(true);
            Assert.Equal(TipoErro.Conflito, (await Assert.ThrowsAsync<RegraNegocioException>(() => _empresaService.CreateAsync(Empresa()))).Tipo);

            _empresas.CnpjExisteAsync(CnpjValido, null).Returns(false);
            _candidatos.EmailExisteAsync("rh@portopesca.com").Returns(true);
            Assert.Equal(TipoErro.Conflito, (await Assert.ThrowsAsync<RegraNegocioException>(() => _empresaService.CreateAsync(Empresa()))).Tipo);
        }

        [Theory]
        [InlineData("ftp://portopesca.com.br", null)]
        [InlineData(null, "https://www.facebook.com/portopesca")]
        [InlineData(null, "https://linkedin.com.golpe.net/x")]
        public async Task Site_e_linkedin_sao_conferidos(string? site, string? linkedin)
        {
            var dto = Empresa();
            dto.Site = site;
            dto.Linkedin = linkedin;

            await Assert.ThrowsAsync<RegraNegocioException>(() => _empresaService.CreateAsync(dto));
        }

        [Fact]
        public async Task Empresa_sem_senha_e_400()
        {
            var dto = Empresa();
            dto.Senha = null;
            await Assert.ThrowsAsync<RegraNegocioException>(() => _empresaService.CreateAsync(dto));
        }

        [Fact]
        public async Task Atualizar_e_apagar_empresa()
        {
            var existente = Fabrica.NovaEmpresa(7);
            _empresas.GetByIdAsync(7).Returns(existente);
            _comprovantes.ComprovadaAsync(7).Returns(true);

            var atualizada = await _empresaService.UpdateAsync(7, Empresa());

            Assert.Equal("Porto Pesca", atualizada!.Nome);
            Assert.True(atualizada.LocalizacaoComprovada);
            await _empresas.Received(1).CnpjExisteAsync(CnpjValido, 7);
            Assert.Null(await _empresaService.UpdateAsync(99, Empresa()));
            Assert.True(await _empresaService.DeleteAsync(7));
            Assert.False(await _empresaService.DeleteAsync(99));
        }

        [Fact]
        public async Task RN09_conta_com_vaga_no_prazo_nao_e_excluida()
        {
            _empresas.GetByIdAsync(7).Returns(Fabrica.NovaEmpresa(7));
            _vagas.UltimoVencimentoNoPrazoAsync(7, _relogio.AgoraUtc).Returns(_relogio.AgoraUtc.AddDays(10));

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _empresaService.DeleteAsync(7));

            Assert.Equal(TipoErro.Conflito, erro.Tipo);
            Assert.Contains("11/12/2026", erro.Message); // 01/12 12:00 UTC + 10 dias, no horario de Itajai
            await _empresas.DidNotReceive().DeleteAsync(Arg.Any<UsuarioEmpresa>());
        }

        [Fact]
        public async Task RN09_conta_sem_vaga_no_prazo_e_excluida()
        {
            var empresa = Fabrica.NovaEmpresa(7);
            _empresas.GetByIdAsync(7).Returns(empresa);

            Assert.True(await _empresaService.DeleteAsync(7));
            await _empresas.Received(1).DeleteAsync(empresa);
        }

        [Fact]
        public async Task Listagem_e_detalhe_marcam_localizacao_comprovada()
        {
            var a = Fabrica.NovaEmpresa(1);
            var b = Fabrica.NovaEmpresa(2);
            _empresas.GetAllAsync().Returns([a, b]);
            _empresas.GetByIdAsync(2).Returns(b);
            _comprovantes.EmpresasComprovadasAsync().Returns([2]);
            _comprovantes.ComprovadaAsync(2).Returns(true);

            var lista = await _empresaService.GetAllAsync();

            Assert.False(lista[0].LocalizacaoComprovada);
            Assert.True(lista[1].LocalizacaoComprovada);
            Assert.True((await _empresaService.GetByIdAsync(2))!.LocalizacaoComprovada);
            Assert.Null(await _empresaService.GetByIdAsync(99));
        }
    }
}
