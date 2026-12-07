using System.IdentityModel.Tokens.Jwt;
using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unitarios
{
    /// <summary>RF03 - login, token JWT, troca e recuperacao de senha, login com Google.</summary>
    public class LoginTests
    {
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly IAuthRepository _auth = Substitute.For<IAuthRepository>();
        private readonly GoogleTokenService _google = Substitute.For<GoogleTokenService>("client-id-de-teste");
        private readonly AuthService _service;

        private readonly UsuarioCandidato _candidato = Fabrica.NovoCandidato(id: 5);
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);

        public LoginTests()
        {
            var jwt = JwtOptions.Criar("segredo-de-teste-com-mais-de-32-caracteres!", TimeSpan.FromHours(8));
            _service = new AuthService(_candidatos, _empresas, _auth, new TokenService(jwt), _google,
                Substitute.For<IEmailService>(),
                new RecuperacaoSenhaOptions("http://front/redefinir-senha", TimeSpan.FromMinutes(30)));

            // Ana (candidata) e a Porto Pesca (empresa), as duas com a senha "senha1234".
            _candidato.Contato.Email = "ana@teste.com";
            _candidato.SenhaHash = SenhaHasher.Gerar("senha1234");
            _empresa.Contato.Email = "rh@porto.com";
            _empresa.SenhaHash = SenhaHasher.Gerar("senha1234");
            _candidatos.GetByEmailAsync("ana@teste.com").Returns(_candidato);
            _candidatos.GetByIdAsync(5).Returns(_candidato);
            _empresas.GetByEmailAsync("rh@porto.com").Returns(_empresa);
            _empresas.GetByIdAsync(7).Returns(_empresa);
        }

        // ---------------------------------------------------------------- Login

        [Theory]
        [InlineData("ana@teste.com", "senha1234", 200)]
        [InlineData("  ANA@TESTE.COM ", "senha1234", 200)]   // maiuscula e espacos
        [InlineData("ana@teste.com", "errada123", 401)]
        [InlineData("ninguem@teste.com", "senha1234", 401)]  // mesma resposta: nao revela se o e-mail existe
        public async Task Login(string email, string senha, int esperado)
        {
            var obtido = await Api.Status(() => _service.LoginAsync(new LoginDTO { Email = email, Senha = senha }));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(null, 200)]          // o perfil e descoberto pelo e-mail
        [InlineData("empresa", 200)]
        [InlineData("candidato", 401)]   // e-mail de empresa entrando como candidato
        public async Task LoginComPerfil(string? perfil, int esperado)
        {
            var dto = new LoginDTO { Email = "rh@porto.com", Senha = "senha1234", Tipo = perfil };

            var obtido = await Api.Status(() => _service.LoginAsync(dto));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("empresa", 7, 8)]
        [InlineData("candidato", 5, 8)]
        public void TokenJwt(string perfil, int id, int horasDeValidade)
        {
            var jwt = JwtOptions.Criar("segredo-de-teste-com-mais-de-32-caracteres!", TimeSpan.FromHours(horasDeValidade));

            var (token, expiraEm) = new TokenService(jwt).Gerar(new UsuarioLogado(perfil, id, "Usuario"));

            var lido = new JwtSecurityTokenHandler().ReadJwtToken(token);
            Assert.Equal(id.ToString(), lido.Claims.First(c => c.Type == JwtOptions.ClaimId).Value);
            Assert.Equal(perfil, lido.Claims.First(c => c.Type == JwtOptions.ClaimPerfil).Value);
            Assert.InRange(expiraEm, DateTime.UtcNow.AddHours(horasDeValidade).AddMinutes(-1), DateTime.UtcNow.AddHours(horasDeValidade).AddMinutes(1));
        }

        [Theory]
        [InlineData(31, false)]  // segredo curto: a API nem sobe
        [InlineData(32, true)]
        public void SegredoJwt(int tamanho, bool esperado)
        {
            var aceito = true;
            try
            {
                JwtOptions.Criar(new string('x', tamanho), TimeSpan.FromHours(1));
            }
            catch (InvalidOperationException)
            {
                aceito = false;
            }

            Assert.Equal(esperado, aceito);
        }

        // ---------------------------------------------------------------- Senha

        [Theory]
        [InlineData("senha1234", "novaSenha99", 204)]
        [InlineData("errada123", "novaSenha99", 400)]  // senha atual errada
        [InlineData("senha1234", "senha1234", 400)]    // nova igual a atual
        public async Task TrocarSenha(string atual, string nova, int esperado)
        {
            var dto = new TrocarSenhaDTO { SenhaAtual = atual, NovaSenha = nova };
            var hashAntes = _candidato.SenhaHash;

            var obtido = await Api.Status(() => _service.TrocarSenhaAsync(Fabrica.Candidato(5), dto));

            Assert.Equal(esperado, obtido);
            Assert.Equal(esperado == 204, _candidato.SenhaHash != hashAntes);  // so grava quando da certo
        }

        [Theory]
        [InlineData("ana@teste.com", true)]
        [InlineData("ninguem@teste.com", false)]  // nao da erro, so nao gera link
        public async Task EsqueciASenha(string email, bool esperado)
        {
            await _service.SolicitarRecuperacaoAsync(new EsqueciSenhaDTO { Email = email });

            var gerouLink = _auth.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IAuthRepository.AddRecuperacaoAsync));
            Assert.Equal(esperado, gerouLink);
        }

        [Theory]
        [InlineData("valido", 204)]
        [InlineData("ja usado ou expirado", 400)]
        [InlineData("inventado", 400)]
        public async Task RedefinirSenha(string link, int esperado)
        {
            if (link != "inventado")
            {
                _auth.GetRecuperacaoPorHashAsync(Arg.Any<string>()).Returns(new RecuperacaoSenha { Id = 1, IdCandidato = 5 });
                _auth.ConsumirRecuperacaoAsync(1).Returns(link == "valido");
            }

            var obtido = await Api.Status(() =>
                _service.RedefinirSenhaAsync(new RedefinirSenhaDTO { Token = "token", NovaSenha = "novaSenha99" }));

            Assert.Equal(esperado, obtido);
        }

        // ---------------------------------------------------------------- Google

        [Theory]
        [InlineData("ja vinculado a conta", 200)]
        [InlineData("e-mail verificado de uma conta", 200)]   // vincula no primeiro acesso
        [InlineData("e-mail nao verificado", 404)]            // nao vincula
        [InlineData("vinculado a conta apagada", 401)]
        public async Task LoginGoogle(string situacao, int esperado)
        {
            var verificado = situacao == "e-mail verificado de uma conta";
            _google.ValidarAsync(Arg.Any<string>()).Returns(new GoogleUsuario("sub-1", "ana@teste.com", verificado));
            if (situacao.StartsWith("ja vinculado"))
            {
                _auth.GetIdentidadeAsync(IdentidadeExterna.Google, "sub-1").Returns(new IdentidadeExterna { IdEmpresa = 7 });
            }
            if (situacao == "vinculado a conta apagada")
            {
                _auth.GetIdentidadeAsync(IdentidadeExterna.Google, "sub-1").Returns(new IdentidadeExterna { IdCandidato = 99 });
            }

            var obtido = await Api.Status(() => _service.LoginGoogleAsync(new GoogleLoginDTO { IdToken = "x" }));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("livre", 204)]
        [InlineData("o mesmo ja vinculado", 204)]
        [InlineData("vinculado a outra conta", 409)]
        [InlineData("conta ja tem outro Google", 409)]
        public async Task VincularGoogle(string situacao, int esperado)
        {
            _google.ValidarAsync(Arg.Any<string>()).Returns(new GoogleUsuario("sub-1", null, false));
            if (situacao == "o mesmo ja vinculado")
            {
                _auth.GetIdentidadeAsync(IdentidadeExterna.Google, "sub-1").Returns(new IdentidadeExterna { IdEmpresa = 7 });
            }
            if (situacao == "vinculado a outra conta")
            {
                _auth.GetIdentidadeAsync(IdentidadeExterna.Google, "sub-1").Returns(new IdentidadeExterna { IdEmpresa = 8 });
            }
            if (situacao == "conta ja tem outro Google")
            {
                _auth.GetIdentidadeDaContaAsync(IdentidadeExterna.Google, null, 7).Returns(new IdentidadeExterna { IdEmpresa = 7 });
            }

            var obtido = await Api.Status(() => _service.VincularGoogleAsync(Fabrica.Empresa(7), new GoogleLoginDTO { IdToken = "x" }));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("", 503)]  // Google sem client id configurado
        public async Task GoogleIndisponivel(string clientId, int esperado)
        {
            var obtido = await Api.Status(() => new GoogleTokenService(clientId).ValidarAsync("x"));

            Assert.Equal(esperado, obtido);
        }
    }
}
