using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Utils;

namespace Itajobs_API.src.Services
{
    /// <summary>
    /// Comprovante de localizacao da empresa (RF02, RN11).
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Um arquivo por empresa: PDF, JPG ou PNG, ate 5 MB. O tipo e conferido pelo
    /// conteudo, nao pelo nome nem pelo content-type que o cliente mandou.</item>
    /// <item>So a propria empresa ve e baixa. Enviar de novo substitui e volta para "em analise".</item>
    /// <item>A empresa so aparece com <c>localizacaoComprovada: true</c> depois de aprovado.
    /// A aprovacao ainda e manual (nao ha perfil de administrador na API).</item>
    /// <item>Nao bloqueia cadastro nem publicacao de vagas: as validacoes de CNPJ e CEP de
    /// Itajai continuam como estao.</item>
    /// </list>
    /// </remarks>
    public class EmpresaComprovanteService
    {
        public const int TamanhoMaximo = 5 * 1024 * 1024;

        private readonly IEmpresaComprovanteRepository _repository;
        private readonly IEmpresaRepository _empresaRepository;
        private readonly TimeProvider _relogio;

        public EmpresaComprovanteService(
            IEmpresaComprovanteRepository repository,
            IEmpresaRepository empresaRepository,
            TimeProvider relogio)
        {
            _repository = repository;
            _empresaRepository = empresaRepository;
            _relogio = relogio;
        }

        /// <summary><c>null</c> = a empresa nao enviou comprovante.</summary>
        public async Task<ComprovanteDTO?> GetAsync(int idEmpresa)
        {
            var comprovante = await _repository.GetSemConteudoAsync(idEmpresa);
            return comprovante is null ? null : ToDTO(comprovante);
        }

        /// <summary><c>null</c> = a empresa nao enviou comprovante.</summary>
        public async Task<ImagemDownloadDTO?> BaixarAsync(int idEmpresa)
        {
            var c = await _repository.GetAsync(idEmpresa);
            return c is null ? null : new ImagemDownloadDTO(c.Nome, c.ContentType, c.Conteudo, c.EnviadoEm);
        }

        /// <summary>Cria ou substitui. <c>null</c> = empresa nao encontrada.</summary>
        public async Task<ComprovanteDTO?> SalvarAsync(int idEmpresa, string? nomeOriginal, byte[] conteudo)
        {
            if (conteudo.Length == 0)
            {
                throw new RegraNegocioException(TipoErro.Invalido, "O arquivo esta vazio.");
            }

            if (conteudo.Length > TamanhoMaximo)
            {
                throw new RegraNegocioException(TipoErro.Invalido, "O comprovante pode ter no maximo 5 MB.");
            }

            var contentType = DetectarContentType(conteudo)
                ?? throw new RegraNegocioException(TipoErro.Invalido,
                    "O comprovante precisa ser um PDF, JPG ou PNG.");

            if (!await _empresaRepository.ExisteAsync(idEmpresa))
            {
                return null;
            }

            var comprovante = new EmpresaComprovante
            {
                IdEmpresa = idEmpresa,
                Nome = Imagem.NomeDoArquivo(nomeOriginal, "comprovante" + Extensao(contentType)),
                ContentType = contentType,
                Tamanho = conteudo.Length,
                Conteudo = conteudo,
                EnviadoEm = VagaService.AgoraUtc(_relogio),
                Status = StatusComprovante.EmAnalise
            };

            await _repository.SalvarAsync(comprovante);
            return ToDTO(comprovante);
        }

        public Task<bool> DeleteAsync(int idEmpresa) => _repository.DeleteAsync(idEmpresa);

        /// <summary>PDF (<c>%PDF-</c>), JPG ou PNG pelos primeiros bytes; <c>null</c> fora disso.</summary>
        public static string? DetectarContentType(byte[] conteudo)
        {
            if (conteudo.AsSpan().StartsWith("%PDF-"u8))
            {
                return "application/pdf";
            }

            var imagem = Imagem.DetectarContentType(conteudo);
            return imagem is "image/jpeg" or "image/png" ? imagem : null;
        }

        private static string Extensao(string contentType) =>
            contentType == "application/pdf" ? ".pdf" : "." + Imagem.Extensao(contentType);

        private static ComprovanteDTO ToDTO(EmpresaComprovante c) => new()
        {
            Nome = c.Nome,
            ContentType = c.ContentType,
            Tamanho = c.Tamanho,
            EnviadoEm = DateTime.SpecifyKind(c.EnviadoEm, DateTimeKind.Utc),
            Status = c.Status,
            AnalisadoEm = c.AnalisadoEm is null ? null : DateTime.SpecifyKind(c.AnalisadoEm.Value, DateTimeKind.Utc)
        };
    }
}
