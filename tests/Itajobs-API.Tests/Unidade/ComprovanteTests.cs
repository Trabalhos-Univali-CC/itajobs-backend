using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unidade
{
    /// <summary>Entrega 5 do plano: comprovante de localizacao (RF02 · RN11).</summary>
    public class ComprovanteTests
    {
        private readonly IEmpresaComprovanteRepository _comprovantes = Substitute.For<IEmpresaComprovanteRepository>();
        private readonly IEmpresaRepository _empresas = Substitute.For<IEmpresaRepository>();
        private readonly EmpresaComprovanteService _service;

        public ComprovanteTests()
        {
            _service = new EmpresaComprovanteService(_comprovantes, _empresas, new RelogioFalso());
            _empresas.ExisteAsync(7).Returns(true);
        }

        private static readonly byte[] Pdf = "%PDF-1.7\n..."u8.ToArray();
        private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
        private static readonly byte[] Webp = "RIFF\0\0\0\0WEBPVP8 "u8.ToArray();
        private static readonly byte[] Gif = "GIF89a"u8.ToArray();

        [Fact]
        public void Aceita_pdf_jpeg_e_png_pelo_conteudo()
        {
            Assert.Equal("application/pdf", EmpresaComprovanteService.DetectarContentType(Pdf));
            Assert.Equal("image/jpeg", EmpresaComprovanteService.DetectarContentType(Jpeg));
            Assert.Equal("image/png", EmpresaComprovanteService.DetectarContentType(Fabrica.Png()));
        }

        [Fact]
        public void Recusa_webp_gif_e_texto_mesmo_com_nome_de_pdf()
        {
            Assert.Null(EmpresaComprovanteService.DetectarContentType(Webp));
            Assert.Null(EmpresaComprovanteService.DetectarContentType(Gif));
            Assert.Null(EmpresaComprovanteService.DetectarContentType("nao sou pdf"u8.ToArray()));
        }

        [Fact]
        public async Task Envio_valido_fica_em_analise()
        {
            var salvo = await _service.SalvarAsync(7, "conta-de-luz.pdf", Pdf);

            Assert.Equal(StatusComprovante.EmAnalise, salvo!.Status);
            Assert.Equal("application/pdf", salvo.ContentType);
            await _comprovantes.Received(1).SalvarAsync(Arg.Is<EmpresaComprovante>(c =>
                c.IdEmpresa == 7 && c.Status == StatusComprovante.EmAnalise));
        }

        [Fact]
        public async Task Arquivo_invalido_e_recusado_sem_gravar()
        {
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarAsync(7, "comprovante.pdf", Gif));

            Assert.Equal(TipoErro.Invalido, erro.Tipo);
            await _comprovantes.DidNotReceive().SalvarAsync(Arg.Any<EmpresaComprovante>());
        }

        [Fact]
        public async Task Arquivo_vazio_ou_acima_de_5_MB_e_recusado()
        {
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarAsync(7, "x.pdf", []));

            var grande = new byte[EmpresaComprovanteService.TamanhoMaximo + 1];
            Pdf.CopyTo(grande, 0);
            await Assert.ThrowsAsync<RegraNegocioException>(() => _service.SalvarAsync(7, "x.pdf", grande));
        }

        [Fact]
        public async Task Empresa_inexistente_devolve_null_para_o_404()
        {
            Assert.Null(await _service.SalvarAsync(99, "x.pdf", Pdf));
        }
    }
}
