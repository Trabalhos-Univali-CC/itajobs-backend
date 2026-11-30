using System.IdentityModel.Tokens.Jwt;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.src.Utils;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>Regras pequenas usadas pelos Services: documentos, links, senha, token, permissoes.</summary>
    public class RegrasAuxiliaresTests
    {
        [Theory]
        [InlineData("529.982.247-25", true)]
        [InlineData("52998224725", true)]
        [InlineData("529.982.247-26", false)]
        [InlineData("000.000.000-00", false)]
        [InlineData("5299822472", false)]
        public void Cpf(string cpf, bool valido)
        {
            Assert.Equal(valido, Documento.CpfValido(Documento.NormalizarCpf(cpf)));
        }

        [Theory]
        [InlineData("11.222.333/0001-81", true)]
        [InlineData("12.ABC.345/01DE-35", true)]
        [InlineData("11.222.333/0001-80", false)]
        [InlineData("AA.AAA.AAA/AAAA-AA", false)]
        [InlineData("11.111.111/1111-11", false)]
        public void Cnpj(string cnpj, bool valido)
        {
            Assert.Equal(valido, Documento.CnpjValido(Documento.NormalizarCnpj(cnpj)));
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("  ", null)]
        [InlineData(" https://site.com.br ", "https://site.com.br")]
        [InlineData("http://site.com.br/a?b=1", "http://site.com.br/a?b=1")]
        public void Link_valido_ou_vazio(string? entrada, string? esperado)
        {
            Assert.Equal(esperado, Link.Validar(entrada, "site"));
        }

        [Theory]
        [InlineData("javascript:alert(1)")]
        [InlineData("site.com.br")]
        [InlineData("ftp://site.com.br")]
        [InlineData("data:text/html,oi")]
        public void Link_sem_http_e_recusado_contra_xss(string entrada)
        {
            Assert.Throws<RegraNegocioException>(() => Link.Validar(entrada, "site"));
        }

        [Fact]
        public void Link_de_dominio_aceita_subdominio_e_recusa_imitacao()
        {
            Assert.NotNull(Link.Validar("https://br.linkedin.com/in/eu", "LinkedIn", "linkedin.com"));
            Assert.NotNull(Link.Validar("https://linkedin.com/in/eu", "LinkedIn", "linkedin.com"));
            Assert.Throws<RegraNegocioException>(() => Link.Validar("https://falsolinkedin.com/in/eu", "LinkedIn", "linkedin.com"));
        }

        [Fact]
        public void Senha_vira_hash_com_sal_e_so_confere_a_certa()
        {
            var hash1 = SenhaHasher.Gerar("senha1234");
            var hash2 = SenhaHasher.Gerar("senha1234");

            Assert.NotEqual(hash1, hash2);
            Assert.True(SenhaHasher.Confere(hash1, "senha1234"));
            Assert.False(SenhaHasher.Confere(hash1, "Senha1234"));
            Assert.False(SenhaHasher.Confere("", "senha1234"));
        }

        [Fact]
        public void Token_jwt_leva_id_nome_e_perfil_e_expira()
        {
            var jwt = JwtOptions.Criar("segredo-de-teste-com-mais-de-32-caracteres!", TimeSpan.FromHours(2));
            var (token, expiraEm) = new TokenService(jwt).Gerar(new UsuarioLogado(Perfis.Empresa, 7, "Porto Pesca"));

            var lido = new JwtSecurityTokenHandler().ReadJwtToken(token);
            Assert.Equal("7", lido.Claims.First(c => c.Type == JwtOptions.ClaimId).Value);
            Assert.Equal(Perfis.Empresa, lido.Claims.First(c => c.Type == JwtOptions.ClaimPerfil).Value);
            Assert.InRange(expiraEm, DateTime.UtcNow.AddMinutes(119), DateTime.UtcNow.AddMinutes(121));
            Assert.Equal(JwtOptions.Issuer, jwt.ParametrosDeValidacao().ValidIssuer);
        }

        [Fact]
        public void Segredo_jwt_curto_impede_a_api_de_subir()
        {
            Assert.Throws<InvalidOperationException>(() => JwtOptions.Criar("curto", TimeSpan.FromHours(1)));
        }

        [Fact]
        public void Permissoes_do_usuario_logado()
        {
            var candidato = Fabrica.Candidato(5);
            var empresa = Fabrica.Empresa(7);

            Assert.True(candidato.EhCandidato(5));
            Assert.False(candidato.EhCandidato(6));
            Assert.False(candidato.EhAlgumaEmpresa);
            Assert.True(empresa.EhEmpresa(7));
            Assert.False(empresa.EhEmpresa(8));
            Assert.True(empresa.EhAlgumaEmpresa);
            UsuarioLogado.Exigir(true);
            Assert.Equal(TipoErro.Proibido, Assert.Throws<RegraNegocioException>(() => UsuarioLogado.Exigir(false)).Tipo);
        }

        [Fact]
        public void Nome_de_arquivo_perde_a_pasta_e_e_cortado_em_255()
        {
            Assert.Equal("cv.pdf", Imagem.NomeDoArquivo(@"..\..\cv.pdf", "padrao.pdf"));
            Assert.Equal("padrao.pdf", Imagem.NomeDoArquivo(null, "padrao.pdf"));
            Assert.Equal(255, Imagem.NomeDoArquivo(new string('a', 300) + ".pdf", "x").Length);
            Assert.Equal("webp", Imagem.Extensao("image/webp"));
            Assert.Equal("image/webp", Imagem.DetectarContentType("RIFF\0\0\0\0WEBPVP8 "u8.ToArray()));
        }

        [Fact]
        public void Relogio_de_itajai_fica_tres_horas_atras_do_utc()
        {
            var diferenca = DateTime.UtcNow - Relogio.Agora;
            Assert.InRange(diferenca.TotalHours, 2.9, 3.1);
        }

        [Fact]
        public async Task Rotina_de_encerramento_roda_e_engole_erro_do_banco()
        {
            var vagas = Substitute.For<IVagaRepository>();
            vagas.EncerrarVencidasAsync(Arg.Any<DateTime>()).Returns(3);
            var servicos = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddScoped(servicos, _ =>
                new VagaService(vagas, Substitute.For<IEmpresaRepository>(), new RelogioFalso()));
            await using var provedor = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(servicos);
            var rotina = new EncerramentoVagasService(
                Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(provedor),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<EncerramentoVagasService>.Instance,
                TimeSpan.FromMinutes(5));

            Assert.Equal(3, await rotina.RodarUmaVezAsync());

            vagas.EncerrarVencidasAsync(Arg.Any<DateTime>()).Returns<int>(_ => throw new TimeoutException("banco fora"));
            Assert.Equal(0, await rotina.RodarUmaVezAsync());
        }
    }
}
