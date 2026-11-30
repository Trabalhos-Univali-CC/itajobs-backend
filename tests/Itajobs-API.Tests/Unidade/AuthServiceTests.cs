using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>RF03: login, troca e recuperacao de senha, login com Google.</summary>
    public class AuthServiceTests
    {
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly IAuthRepository _auth = Substitute.For<IAuthRepository>();
        private readonly IEmailService _email = Substitute.For<IEmailService>();
        private readonly GoogleTokenService _google = Substitute.For<GoogleTokenService>("client-id-de-teste");
        private readonly AuthService _service;

        private readonly UsuarioCandidato _candidato = Fabrica.NovoCandidato(id: 5);
        private readonly UsuarioEmpresa _empresa = Fabrica.NovaEmpresa(id: 7);

        public AuthServiceTests()
        {
            var jwt = JwtOptions.Criar("segredo-de-teste-com-mais-de-32-caracteres!", TimeSpan.FromHours(1));
            _service = new AuthService(_candidatos, _empresas, _auth, new TokenService(jwt), _google, _email,
                new RecuperacaoSenhaOptions("http://front/redefinir-senha", TimeSpan.FromMinutes(30)));

            _candidato.SenhaHash = SenhaHasher.Gerar("senha1234");
            _empresa.SenhaHash = SenhaHasher.Gerar("senha1234");
            _candidatos.GetByEmailAsync(_candidato.Contato.Email).Returns(_candidato);
            _candidatos.GetByIdAsync(5).Returns(_candidato);
            _empresas.GetByEmailAsync(_empresa.Contato.Email).Returns(_empresa);
            _empresas.GetByIdAsync(7).Returns(_empresa);
        }

        // ---------- Login ----------

        [Fact]
        public async Task Login_de_candidato_com_email_em_maiuscula_e_espacos_gera_token()
        {
            var token = await _service.LoginAsync(new LoginDTO { Email = $"  {_candidato.Contato.Email.ToUpper()} ", Senha = "senha1234" });

            Assert.False(string.IsNullOrEmpty(token.Token));
            Assert.Equal(Perfis.Candidato, token.Usuario.Tipo);
            Assert.Equal(5, token.Usuario.Id);
            Assert.True(token.ExpiraEm > DateTime.UtcNow);
        }

        [Fact]
        public async Task Login_de_empresa_sem_informar_tipo_acha_a_conta_pelo_email()
        {
            var token = await _service.LoginAsync(new LoginDTO { Email = _empresa.Contato.Email, Senha = "senha1234" });
            Assert.Equal(Perfis.Empresa, token.Usuario.Tipo);
        }

        [Fact]
        public async Task Senha_errada_e_401_com_a_mesma_mensagem_de_email_inexistente()
        {
            var senhaErrada = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.LoginAsync(new LoginDTO { Email = _candidato.Contato.Email, Senha = "errada123" }));
            var semConta = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.LoginAsync(new LoginDTO { Email = "ninguem@teste.local", Senha = "senha1234" }));

            Assert.Equal(TipoErro.NaoAutenticado, senhaErrada.Tipo);
            Assert.Equal(senhaErrada.Message, semConta.Message);
        }

        [Fact]
        public async Task Tipo_informado_diferente_da_conta_e_401()
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.LoginAsync(new LoginDTO { Email = _empresa.Contato.Email, Senha = "senha1234", Tipo = Perfis.Candidato }));
            Assert.Equal(TipoErro.NaoAutenticado, erro.Tipo);
        }

        // ---------- Troca de senha ----------

        [Fact]
        public async Task Trocar_senha_com_a_atual_certa_grava_o_novo_hash()
        {
            await _service.TrocarSenhaAsync(Fabrica.Candidato(5), new TrocarSenhaDTO { SenhaAtual = "senha1234", NovaSenha = "novaSenha99" });

            await _candidatos.Received(1).UpdateAsync(_candidato);
            Assert.True(SenhaHasher.Confere(_candidato.SenhaHash, "novaSenha99"));
        }

        [Fact]
        public async Task Trocar_senha_da_empresa_grava_na_empresa()
        {
            await _service.TrocarSenhaAsync(Fabrica.Empresa(7), new TrocarSenhaDTO { SenhaAtual = "senha1234", NovaSenha = "novaSenha99" });

            await _empresas.Received(1).UpdateAsync(_empresa);
        }

        [Fact]
        public async Task Senha_atual_errada_e_400_e_nao_grava()
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.TrocarSenhaAsync(Fabrica.Candidato(5), new TrocarSenhaDTO { SenhaAtual = "errada123", NovaSenha = "novaSenha99" }));

            Assert.Equal(TipoErro.Invalido, erro.Tipo);
            await _candidatos.DidNotReceive().UpdateAsync(Arg.Any<UsuarioCandidato>());
        }

        [Fact]
        public async Task Nova_senha_igual_a_atual_e_recusada()
        {
            await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.TrocarSenhaAsync(Fabrica.Candidato(5), new TrocarSenhaDTO { SenhaAtual = "senha1234", NovaSenha = "senha1234" }));
        }

        [Fact]
        public async Task Conta_apagada_depois_do_login_e_401()
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.TrocarSenhaAsync(Fabrica.Candidato(99), new TrocarSenhaDTO { SenhaAtual = "a1234567", NovaSenha = "b1234567" }));
            Assert.Equal(TipoErro.NaoAutenticado, erro.Tipo);
        }

        // ---------- Recuperacao de senha ----------

        [Fact]
        public async Task Esqueci_a_senha_grava_so_o_hash_do_token_e_manda_o_link()
        {
            RecuperacaoSenha? gravada = null;
            await _auth.AddRecuperacaoAsync(Arg.Do<RecuperacaoSenha>(r => gravada = r));
            var enviado = new TaskCompletionSource<string>();
            _email.EnviarAsync(default!, default!, default!, default)
                .ReturnsForAnyArgs(ci => { enviado.TrySetResult(ci.ArgAt<string>(2)); return true; });

            await _service.SolicitarRecuperacaoAsync(new EsqueciSenhaDTO { Email = _candidato.Contato.Email });

            var corpo = await enviado.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var token = corpo.Split("token=")[1].Split('\n')[0];
            Assert.NotNull(gravada);
            Assert.Equal(5, gravada!.IdCandidato);
            Assert.Equal(64, gravada.TokenHash.Length);
            Assert.DoesNotContain(token, gravada.TokenHash);
            Assert.Equal(TimeSpan.FromMinutes(30), gravada.ExpiraEm - gravada.CriadoEm);
            await _auth.Received(1).ApagarRecuperacoesPendentesAsync(5, null);
        }

        [Fact]
        public async Task Esqueci_a_senha_de_email_sem_conta_nao_faz_nada_nem_da_erro()
        {
            await _service.SolicitarRecuperacaoAsync(new EsqueciSenhaDTO { Email = "ninguem@teste.local" });

            await _auth.DidNotReceive().AddRecuperacaoAsync(Arg.Any<RecuperacaoSenha>());
        }

        [Fact]
        public async Task Redefinir_com_link_valido_troca_a_senha_e_invalida_os_outros_links()
        {
            _auth.GetRecuperacaoPorHashAsync(Arg.Any<string>()).Returns(new RecuperacaoSenha { Id = 1, IdEmpresa = 7 });
            _auth.ConsumirRecuperacaoAsync(1).Returns(true);

            await _service.RedefinirSenhaAsync(new RedefinirSenhaDTO { Token = "token-qualquer", NovaSenha = "novaSenha99" });

            Assert.True(SenhaHasher.Confere(_empresa.SenhaHash, "novaSenha99"));
            await _auth.Received(1).ApagarRecuperacoesPendentesAsync(null, 7);
        }

        [Fact]
        public async Task Link_ja_usado_ou_expirado_e_400()
        {
            _auth.GetRecuperacaoPorHashAsync(Arg.Any<string>()).Returns(new RecuperacaoSenha { Id = 1, IdCandidato = 5 });
            _auth.ConsumirRecuperacaoAsync(1).Returns(false);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.RedefinirSenhaAsync(new RedefinirSenhaDTO { Token = "x", NovaSenha = "novaSenha99" }));

            Assert.Equal(TipoErro.Invalido, erro.Tipo);
            await _candidatos.DidNotReceive().UpdateAsync(Arg.Any<UsuarioCandidato>());
        }

        [Fact]
        public async Task Link_inventado_e_400()
        {
            await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.RedefinirSenhaAsync(new RedefinirSenhaDTO { Token = "inventado", NovaSenha = "novaSenha99" }));
        }

        // ---------- Google ----------

        private void GoogleDevolve(string sub, string? email, bool verificado) =>
            _google.ValidarAsync(Arg.Any<string>()).Returns(new GoogleUsuario(sub, email, verificado));

        [Fact]
        public async Task Google_ja_vinculado_entra_na_conta_vinculada()
        {
            GoogleDevolve("sub-1", "outro@gmail.com", true);
            _auth.GetIdentidadeAsync(IdentidadeExterna.Google, "sub-1").Returns(new IdentidadeExterna { IdEmpresa = 7 });

            var token = await _service.LoginGoogleAsync(new GoogleLoginDTO { IdToken = "x" });

            Assert.Equal(Perfis.Empresa, token.Usuario.Tipo);
            Assert.Equal(7, token.Usuario.Id);
        }

        [Fact]
        public async Task Primeiro_acesso_com_email_verificado_vincula_e_entra()
        {
            GoogleDevolve("sub-2", _candidato.Contato.Email, true);

            var token = await _service.LoginGoogleAsync(new GoogleLoginDTO { IdToken = "x" });

            Assert.Equal(5, token.Usuario.Id);
            await _auth.Received(1).AddIdentidadeAsync(Arg.Is<IdentidadeExterna>(i => i.IdCandidato == 5 && i.IdentificadorExterno == "sub-2"));
        }

        [Fact]
        public async Task Email_do_google_nao_verificado_nao_vincula_e_e_404()
        {
            GoogleDevolve("sub-3", _candidato.Contato.Email, false);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.LoginGoogleAsync(new GoogleLoginDTO { IdToken = "x" }));

            Assert.Equal(TipoErro.NaoEncontrado, erro.Tipo);
            await _auth.DidNotReceive().AddIdentidadeAsync(Arg.Any<IdentidadeExterna>());
        }

        [Fact]
        public async Task Vinculo_de_conta_que_foi_apagada_e_401()
        {
            GoogleDevolve("sub-4", null, false);
            _auth.GetIdentidadeAsync(IdentidadeExterna.Google, "sub-4").Returns(new IdentidadeExterna { IdCandidato = 99 });

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.LoginGoogleAsync(new GoogleLoginDTO { IdToken = "x" }));
            Assert.Equal(TipoErro.NaoAutenticado, erro.Tipo);
        }

        [Fact]
        public async Task Vincular_google_de_outra_conta_e_409()
        {
            GoogleDevolve("sub-5", null, false);
            _auth.GetIdentidadeAsync(IdentidadeExterna.Google, "sub-5").Returns(new IdentidadeExterna { IdEmpresa = 8 });

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.VincularGoogleAsync(Fabrica.Empresa(7), new GoogleLoginDTO { IdToken = "x" }));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);
        }

        [Fact]
        public async Task Vincular_o_mesmo_google_de_novo_nao_faz_nada()
        {
            GoogleDevolve("sub-6", null, false);
            _auth.GetIdentidadeAsync(IdentidadeExterna.Google, "sub-6").Returns(new IdentidadeExterna { IdEmpresa = 7 });

            await _service.VincularGoogleAsync(Fabrica.Empresa(7), new GoogleLoginDTO { IdToken = "x" });

            await _auth.DidNotReceive().AddIdentidadeAsync(Arg.Any<IdentidadeExterna>());
        }

        [Fact]
        public async Task Conta_que_ja_tem_outro_google_e_409()
        {
            GoogleDevolve("sub-7", null, false);
            _auth.GetIdentidadeDaContaAsync(IdentidadeExterna.Google, 5, null).Returns(new IdentidadeExterna { IdCandidato = 5 });

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                _service.VincularGoogleAsync(Fabrica.Candidato(5), new GoogleLoginDTO { IdToken = "x" }));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);
        }

        [Fact]
        public async Task Vincular_google_livre_grava_o_vinculo()
        {
            GoogleDevolve("sub-8", null, false);

            await _service.VincularGoogleAsync(Fabrica.Candidato(5), new GoogleLoginDTO { IdToken = "x" });

            await _auth.Received(1).AddIdentidadeAsync(Arg.Is<IdentidadeExterna>(i => i.IdCandidato == 5 && i.IdEmpresa == null));
        }

        [Fact]
        public async Task Desvincular_apaga_o_vinculo_da_conta()
        {
            _auth.ApagarIdentidadeDaContaAsync(IdentidadeExterna.Google, null, 7).Returns(true);

            Assert.True(await _service.DesvincularGoogleAsync(Fabrica.Empresa(7)));
        }

        [Fact]
        public async Task Google_sem_client_id_configurado_responde_503()
        {
            var semGoogle = new GoogleTokenService("");

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => semGoogle.ValidarAsync("x"));
            Assert.Equal(TipoErro.Indisponivel, erro.Tipo);
        }
    }
}
