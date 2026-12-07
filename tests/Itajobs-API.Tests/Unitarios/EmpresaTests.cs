using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unitarios
{
    /// <summary>Perfil da empresa: comprovante de localizacao (RN11), logo e galeria, avaliacao pelos candidatos.</summary>
    public class EmpresaTests
    {
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly IEmpresaImagemRepository _imagens = Substitute.For<IEmpresaImagemRepository>();
        private readonly IAvaliacaoRepository _avaliacoes = Substitute.For<IAvaliacaoRepository>();
        private readonly ICandidaturaRepository _candidaturas = Substitute.For<ICandidaturaRepository>();
        private readonly UsuarioCandidato _candidato = Fabrica.NovoCandidato(5);

        public EmpresaTests()
        {
            _empresas.ExisteAsync(7).Returns(true);
            _empresas.GetByIdAsync(7).Returns(Fabrica.NovaEmpresa(7));
            // A trava da empresa (FOR UPDATE) so executa a operacao; a trava real e testada no PostgreSQL.
            _empresas.ComEmpresaTravadaAsync(7, Arg.Any<Func<Task<EmpresaImagemDTO?>>>()).Returns(ci => ci.Arg<Func<Task<EmpresaImagemDTO?>>>()());
            _empresas.ComEmpresaTravadaAsync(7, Arg.Any<Func<Task<AvaliacaoDTO?>>>()).Returns(ci => ci.Arg<Func<Task<AvaliacaoDTO?>>>()());
            _empresas.ComEmpresaTravadaAsync(7, Arg.Any<Func<Task<bool>>>()).Returns(ci => ci.Arg<Func<Task<bool>>>()());
        }

        private static byte[] Arquivo(string tipo, long tamanho = 0)
        {
            byte[] inicio = tipo switch
            {
                "PDF" => "%PDF-1.7\n"u8.ToArray(),
                "JPEG" => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10],
                "PNG" => Fabrica.Png(),
                "WEBP" => "RIFF\0\0\0\0WEBPVP8 "u8.ToArray(),
                "GIF" => "GIF89a"u8.ToArray(),
                "texto" => "nao sou pdf"u8.ToArray(),
                _ => []
            };
            if (tamanho <= inicio.Length)
            {
                return inicio;
            }

            var bytes = new byte[tamanho];
            inicio.CopyTo(bytes, 0);
            return bytes;
        }

        // ---------------------------------------------------------------- Comprovante de localizacao (RN11)

        [Theory]
        [InlineData("PDF", 1, 200)]
        [InlineData("JPEG", 1, 200)]
        [InlineData("PNG", 1, 200)]
        [InlineData("WEBP", 1, 400)]
        [InlineData("GIF", 1, 400)]
        [InlineData("texto", 1, 400)]   // texto com nome .pdf
        [InlineData("vazio", 0, 400)]
        [InlineData("PDF", 6, 400)]     // acima de 5 MB
        public async Task Comprovante(string arquivo, int megabytes, int esperado)
        {
            var service = new EmpresaComprovanteService(Substitute.For<IEmpresaComprovanteRepository>(), _empresas, new RelogioFalso());
            var bytes = Arquivo(arquivo, megabytes == 1 ? 0 : megabytes * 1024L * 1024L);

            var obtido = await Api.Status(() => service.SalvarAsync(7, "comprovante.pdf", bytes));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(StatusComprovante.EmAnalise)]  // todo comprovante novo fica em analise
        public async Task StatusDoComprovante(StatusComprovante esperado)
        {
            var service = new EmpresaComprovanteService(Substitute.For<IEmpresaComprovanteRepository>(), _empresas, new RelogioFalso());

            var salvo = await service.SalvarAsync(7, "conta-de-luz.pdf", Arquivo("PDF"));

            Assert.Equal(esperado, salvo!.Status);
        }

        // ---------------------------------------------------------------- Imagens

        [Theory]
        [InlineData(TipoImagemEmpresa.Logo, "PNG", 1, 200)]
        [InlineData(TipoImagemEmpresa.Logo, "PNG", 3, 400)]       // logo acima de 2 MB
        [InlineData(TipoImagemEmpresa.Banner, "GIF", 1, 400)]
        [InlineData(TipoImagemEmpresa.Galeria, "PNG", 1, 400)]    // galeria tem rota propria
        public async Task Imagem(TipoImagemEmpresa tipo, string arquivo, int megabytes, int esperado)
        {
            var service = new EmpresaImagemService(_imagens, _empresas);
            var bytes = Arquivo(arquivo, megabytes == 1 ? 0 : megabytes * 1024L * 1024L);

            var obtido = await Api.Status(() => service.SalvarUnicaAsync(7, tipo, "imagem.png", bytes));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(4, null, 201)]
        [InlineData(4, -1, 400)]      // ordem negativa
        [InlineData(10, null, 400)]   // galeria cheia (maximo de 10 fotos)
        public async Task Galeria(int fotosAtuais, int? ordem, int esperado)
        {
            var service = new EmpresaImagemService(_imagens, _empresas);
            _imagens.ContarGaleriaAsync(7).Returns(fotosAtuais);

            var obtido = await Api.Status(() => service.AdicionarGaleriaAsync(7, "galpao.png", Fabrica.Png(), ordem), 201);

            Assert.Equal(esperado, obtido);
        }

        // ---------------------------------------------------------------- Avaliacao

        [Theory]
        [InlineData(true, 200)]
        [InlineData(false, 400)]  // so avalia quem ja se candidatou na empresa
        public async Task Avaliar(bool seCandidatou, int esperado)
        {
            var service = new AvaliacaoService(_avaliacoes, _empresas, _candidaturas);
            _candidaturas.CandidatouNaEmpresaAsync(5, 7).Returns(seCandidatou);
            _avaliacoes.GetAsync(7, 5).Returns(null, new AvaliacaoEmpresa { IdEmpresa = 7, IdCandidato = 5, Candidato = _candidato, Nota = 4 });

            var obtido = await Api.Status(() => service.AvaliarAsync(7, 5, new AvaliacaoCreateDTO { Nota = 4 }));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(2, 5, 5)]  // avaliar de novo substitui a nota anterior
        public async Task Reavaliar(int notaAnterior, int notaNova, int esperado)
        {
            var service = new AvaliacaoService(_avaliacoes, _empresas, _candidaturas);
            _candidaturas.CandidatouNaEmpresaAsync(5, 7).Returns(true);
            var existente = new AvaliacaoEmpresa { IdEmpresa = 7, IdCandidato = 5, Candidato = _candidato, Nota = notaAnterior };
            _avaliacoes.GetAsync(7, 5).Returns(existente);

            await service.AvaliarAsync(7, 5, new AvaliacaoCreateDTO { Nota = notaNova });

            Assert.Equal(esperado, existente.Nota);
            await _avaliacoes.Received(1).RecalcularNotaAsync(7);  // media da empresa recalculada
        }

        [Theory]
        [InlineData(true, 204)]
        [InlineData(false, 404)]
        public async Task ExcluirAvaliacao(bool existe, int esperado)
        {
            var service = new AvaliacaoService(_avaliacoes, _empresas, _candidaturas);
            if (existe)
            {
                _avaliacoes.GetAsync(7, 5).Returns(new AvaliacaoEmpresa { IdEmpresa = 7, IdCandidato = 5, Candidato = _candidato, Nota = 3 });
            }

            var obtido = await Api.Status(() => service.DeleteAsync(7, 5), 204);

            Assert.Equal(esperado, obtido);
        }
    }
}
