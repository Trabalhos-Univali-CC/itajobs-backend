using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unitarios
{
    /// <summary>RF01/RF02 - cadastro de candidato e empresa: CPF, CNPJ, CEP de Itajai, duplicidade e senha.</summary>
    public class CadastroTests
    {
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly IVagaRepository _vagas = Substitute.For<IVagaRepository>();
        private readonly ICepService _cep = Substitute.For<ICepService>();
        private readonly RelogioFalso _relogio = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly CandidatoService _candidatoService;
        private readonly EmpresaService _empresaService;

        public CadastroTests()
        {
            var endereco = new EnderecoService(_cep);
            _candidatoService = new CandidatoService(_candidatos, _empresas, endereco);
            _empresaService = new EmpresaService(_empresas, _candidatos, endereco,
                Substitute.For<IEmpresaComprovanteRepository>(), _vagas, _relogio);

            // Por padrao o CEP e de Itajai (codigo IBGE 4208203).
            _cep.ConsultarAsync(Arg.Any<string>()).Returns(ci =>
                new CepInfo(ci.Arg<string>(), "Rua Hercilio Luz", "Centro", "Itajaí", "SC", EnderecoService.CodigoIbgeItajai));
            _candidatos.CreateAsync(Arg.Any<UsuarioCandidato>()).Returns(ci => ci.Arg<UsuarioCandidato>());
            _empresas.CreateAsync(Arg.Any<UsuarioEmpresa>()).Returns(ci => ci.Arg<UsuarioEmpresa>());
        }

        private static CandidatoCreateDTO Candidato(string cpf = "529.982.247-25", string? senha = "senha1234") => new()
        {
            Nome = "Marina",
            Sobrenome = "Deschamps",
            Cpf = cpf,
            Senha = senha,
            Endereco = new EnderecoDTO { Cep = "88301-001", Numero = "10" },
            Contato = new ContatoDTO { Email = "marina@teste.com", Telefone = "47999990000" }
        };

        private static EmpresaCreateDTO Empresa(string cnpj = "11.222.333/0001-81") => new()
        {
            Nome = "Porto Pesca",
            Cnpj = cnpj,
            Senha = "senha1234",
            Endereco = new EnderecoDTO { Cep = "88302000", Numero = "20" },
            Contato = new ContatoDTO { Email = "rh@portopesca.com", Telefone = "4733330000" }
        };

        // ---------------------------------------------------------------- Documentos

        [Theory]
        [InlineData("529.982.247-25", true)]
        [InlineData("52998224725", true)]
        [InlineData("529.982.247-26", false)]   // digito verificador errado
        [InlineData("111.111.111-11", false)]   // todos iguais
        [InlineData("5299822472", false)]       // 10 digitos
        public void Cpf(string cpf, bool esperado)
        {
            Assert.Equal(esperado, Documento.CpfValido(Documento.NormalizarCpf(cpf)));
        }

        [Theory]
        [InlineData("11.222.333/0001-81", true)]
        [InlineData("12.ABC.345/01DE-35", true)]  // CNPJ alfanumerico (2026)
        [InlineData("11.222.333/0001-80", false)]
        [InlineData("00.000.000/0000-00", false)]
        [InlineData("AA.AAA.AAA/AAAA-AA", false)]
        public void Cnpj(string cnpj, bool esperado)
        {
            Assert.Equal(esperado, Documento.CnpjValido(Documento.NormalizarCnpj(cnpj)));
        }

        // ---------------------------------------------------------------- Candidato

        [Theory]
        [InlineData("529.982.247-25", "senha1234", 201)]
        [InlineData("529.982.247-24", "senha1234", 400)]  // CPF invalido
        [InlineData("123", "senha1234", 400)]             // CPF incompleto
        [InlineData("529.982.247-25", " ", 400)]          // sem senha
        public async Task CadastrarCandidato(string cpf, string senha, int esperado)
        {
            var obtido = await Api.Status(() => _candidatoService.CreateAsync(Candidato(cpf, senha)), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("nenhum", 201)]
        [InlineData("CPF ja cadastrado", 409)]
        [InlineData("e-mail de uma empresa", 409)]
        public async Task CandidatoDuplicado(string jaExiste, int esperado)
        {
            _candidatos.CpfExisteAsync("52998224725", null).Returns(jaExiste == "CPF ja cadastrado");
            _empresas.EmailExisteAsync("marina@teste.com").Returns(jaExiste == "e-mail de uma empresa");

            var obtido = await Api.Status(() => _candidatoService.CreateAsync(Candidato()), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("88301-001", "Itajaí", "4208203", 201)]
        [InlineData("88301-001", " Itajaí ", "", 201)]                 // sem IBGE: aceito pelo nome
        [InlineData("88330-075", "Balneário Camboriú", "4202008", 400)]
        [InlineData("99999-999", null, null, 400)]                    // CEP que nao existe
        [InlineData("8830", "Itajaí", "4208203", 400)]                // CEP incompleto
        public async Task CepDoCadastro(string cep, string? cidade, string? ibge, int esperado)
        {
            _cep.ConsultarAsync(Arg.Any<string>())
                .Returns(cidade is null ? null : new CepInfo("00000000", "Rua X", "Centro", cidade, "SC", ibge!));
            var dto = Candidato();
            dto.Endereco.Cep = cep;

            var obtido = await Api.Status(() => _candidatoService.CreateAsync(dto), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("senha1234", true)]
        [InlineData("Senha1234", false)]
        [InlineData("", false)]
        public void ConferirSenha(string digitada, bool esperado)
        {
            var hash = SenhaHasher.Gerar("senha1234");

            Assert.NotEqual("senha1234", hash);                         // nunca guarda a senha pura
            Assert.NotEqual(hash, SenhaHasher.Gerar("senha1234"));      // sal diferente a cada cadastro
            Assert.Equal(esperado, SenhaHasher.Confere(hash, digitada));
        }

        // ---------------------------------------------------------------- Empresa

        [Theory]
        [InlineData("11.222.333/0001-81", 201)]
        [InlineData("12.ABC.345/01DE-35", 201)]
        [InlineData("11.222.333/0001-82", 400)]
        [InlineData("1122", 400)]
        public async Task CadastrarEmpresa(string cnpj, int esperado)
        {
            var obtido = await Api.Status(() => _empresaService.CreateAsync(Empresa(cnpj)), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("nenhum", 201)]
        [InlineData("CNPJ ja cadastrado", 409)]
        [InlineData("e-mail de um candidato", 409)]
        public async Task EmpresaDuplicada(string jaExiste, int esperado)
        {
            _empresas.CnpjExisteAsync("11222333000181", null).Returns(jaExiste == "CNPJ ja cadastrado");
            _candidatos.EmailExisteAsync("rh@portopesca.com").Returns(jaExiste == "e-mail de um candidato");

            var obtido = await Api.Status(() => _empresaService.CreateAsync(Empresa()), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("https://portopesca.com.br", "https://www.linkedin.com/company/porto", 201)]
        [InlineData("javascript:alert(1)", null, 400)]                     // XSS
        [InlineData("ftp://portopesca.com.br", null, 400)]
        [InlineData(null, "https://www.facebook.com/porto", 400)]          // nao e LinkedIn
        [InlineData(null, "https://linkedin.com.golpe.net/x", 400)]        // imitacao
        public async Task LinksDaEmpresa(string? site, string? linkedin, int esperado)
        {
            var dto = Empresa();
            dto.Site = site;
            dto.Linkedin = linkedin;

            var obtido = await Api.Status(() => _empresaService.CreateAsync(dto), 201);

            Assert.Equal(esperado, obtido);
        }

        /// <summary>RN09: a conta so pode ser excluida depois do prazo da ultima vaga.</summary>
        [Theory]
        [InlineData(null, 204)]  // nenhuma vaga no prazo
        [InlineData(10, 409)]    // vaga vence daqui a 10 dias
        public async Task ExcluirEmpresa(int? diasParaVencerUltimaVaga, int esperado)
        {
            _empresas.GetByIdAsync(7).Returns(Fabrica.NovaEmpresa(7));
            _vagas.UltimoVencimentoNoPrazoAsync(7, _relogio.AgoraUtc)
                .Returns(diasParaVencerUltimaVaga is null ? null : _relogio.AgoraUtc.AddDays(diasParaVencerUltimaVaga.Value));

            var obtido = await Api.Status(() => _empresaService.DeleteAsync(7), 204);

            Assert.Equal(esperado, obtido);
        }
    }
}
