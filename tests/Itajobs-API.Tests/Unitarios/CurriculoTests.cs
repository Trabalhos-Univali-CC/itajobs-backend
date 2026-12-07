using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using NSubstitute;

namespace Itajobs_API.Tests.Unitarios
{
    /// <summary>RF04/RF12 - curriculo: quem pode ler (RN06/RN13), itens com datas e arquivos (PDF e foto).</summary>
    public class CurriculoTests
    {
        private readonly ICurriculoRepository _curriculos = Substitute.For<ICurriculoRepository>();
        private readonly ICandidatoRepository _candidatos = Substitute.For<ICandidatoRepository>();
        private readonly CurriculoService _service;
        private readonly Curriculo _curriculo;
        private static readonly DateOnly Hoje = DateOnly.FromDateTime(DateTime.Today);

        public CurriculoTests()
        {
            _service = new CurriculoService(_curriculos, _candidatos);
            _curriculo = new Curriculo { Id = 1, IdCandidato = 5, Candidato = Fabrica.NovoCandidato(5) };
            _curriculos.GetByIdAsync(1).Returns(_curriculo);
            _curriculos.GetArquivosSemConteudoAsync(Arg.Any<int>()).Returns([]);
            _curriculos.CreateAsync(Arg.Any<Curriculo>()).Returns(ci => ci.Arg<Curriculo>());
            _curriculos.AddExperienciaAsync(Arg.Any<LogExperiencia>()).Returns(ci => ci.Arg<LogExperiencia>());
            _curriculos.AddFormacaoAsync(Arg.Any<LogFormacao>()).Returns(ci => ci.Arg<LogFormacao>());
            _curriculos.AddCursoAsync(Arg.Any<LogCurso>()).Returns(ci => ci.Arg<LogCurso>());
            _curriculos.AddHabilidadeAsync(Arg.Any<LogHabilidade>()).Returns(ci => ci.Arg<LogHabilidade>());
            _curriculos.AddIdiomaAsync(Arg.Any<LogIdioma>()).Returns(ci => ci.Arg<LogIdioma>());
        }

        private static UsuarioLogado Usuario(string quem) => quem switch
        {
            "o titular" => Fabrica.Candidato(5),
            "outro candidato" => Fabrica.Candidato(6),
            _ => Fabrica.Empresa(7)
        };

        // ---------------------------------------------------------------- Visibilidade

        [Theory]
        [InlineData("o titular", VisibilidadeCurriculo.Publico, true)]
        [InlineData("o titular", VisibilidadeCurriculo.Restrito, true)]
        [InlineData("empresa", VisibilidadeCurriculo.Publico, true)]
        [InlineData("empresa", VisibilidadeCurriculo.Restrito, false)]
        [InlineData("outro candidato", VisibilidadeCurriculo.Publico, false)]
        public void PodeLerCurriculo(string quem, VisibilidadeCurriculo visibilidade, bool esperado)
        {
            Assert.Equal(esperado, CurriculoService.PodeLer(Usuario(quem), 5, visibilidade));
        }

        [Theory]
        [InlineData("empresa", true)]
        [InlineData("o titular", false)]  // o proprio candidato nao entra no registro
        public async Task RegistroDeAcesso(string quem, bool esperado)
        {
            await _service.RegistrarAcessoAsync(Usuario(quem), idCandidato: 5, idCurriculo: 1, TipoAcessoCurriculo.Pdf);

            var registrou = _curriculos.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ICurriculoRepository.AddAcessoAsync));
            Assert.Equal(esperado, registrou);
        }

        [Theory]
        [InlineData(null, VisibilidadeCurriculo.Restrito)]  // nao enviou: mantem a atual (front antigo)
        [InlineData(VisibilidadeCurriculo.Publico, VisibilidadeCurriculo.Publico)]
        public async Task AlterarVisibilidade(VisibilidadeCurriculo? enviada, VisibilidadeCurriculo esperado)
        {
            _curriculo.Visibilidade = VisibilidadeCurriculo.Restrito;

            var dto = await _service.UpdateAsync(1, new CurriculoUpdateDTO { Visibilidade = enviada });

            Assert.Equal(esperado, dto!.Visibilidade);
        }

        [Theory]
        [InlineData(VisibilidadeCurriculo.Publico, true, true)]
        [InlineData(VisibilidadeCurriculo.Restrito, true, false)]   // empresa nem recebe o id
        [InlineData(VisibilidadeCurriculo.Restrito, false, true)]   // o titular recebe
        public async Task CurriculoNaListaDeCandidatos(VisibilidadeCurriculo visibilidade, bool paraEmpresa, bool esperado)
        {
            var candidato = Fabrica.NovoCandidato(5, comCurriculo: true);
            candidato.Curriculo!.Id = 100;
            candidato.Curriculo.Visibilidade = visibilidade;
            _candidatos.GetByIdAsync(5).Returns(candidato);
            var service = new CandidatoService(_candidatos, Substitute.For<IEmpresaRepository>(),
                new EnderecoService(Substitute.For<ICepService>()));

            var dto = await service.GetByIdAsync(5, paraEmpresa);

            Assert.Equal(esperado, dto!.IdCurriculo is not null);
        }

        // ---------------------------------------------------------------- Criar e editar

        [Theory]
        [InlineData("sem curriculo", 201)]
        [InlineData("ja tem curriculo", 409)]
        [InlineData("candidato inexistente", 404)]
        public async Task CriarCurriculo(string candidato, int esperado)
        {
            if (candidato != "candidato inexistente")
            {
                _candidatos.GetByIdAsync(5).Returns(Fabrica.NovoCandidato(5, comCurriculo: candidato == "ja tem curriculo"));
            }

            var obtido = await Api.Status(() => _service.CreateAsync(new CurriculoCreateDTO { IdCandidato = 5 }), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("https://github.com/ana", 200)]
        [InlineData("javascript:alert(1)", 400)]  // XSS
        [InlineData("github.com/ana", 400)]       // sem http
        public async Task Portfolio(string link, int esperado)
        {
            var obtido = await Api.Status(() => _service.UpdateAsync(1, new CurriculoUpdateDTO { Portfolio = link }));

            Assert.Equal(esperado, obtido);
        }

        // ---------------------------------------------------------------- Itens (datas em dias a partir de hoje)

        [Theory]
        [InlineData(-730, null, 201)]   // emprego atual
        [InlineData(-730, -30, 201)]
        [InlineData(1, null, 400)]      // comeca no futuro
        [InlineData(-10, 1, 400)]       // termina no futuro
        [InlineData(-10, -20, 400)]     // termina antes de comecar
        public async Task Experiencia(int inicio, int? fim, int esperado)
        {
            var dto = new ExperienciaCreateDTO
            {
                Cargo = "Soldador",
                DataInicio = Hoje.AddDays(inicio),
                DataFim = fim is null ? null : Hoje.AddDays(fim.Value)
            };

            var obtido = await Api.Status(() => _service.AddExperienciaAsync(1, dto), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(-180, 365, 201)]    // formacao em andamento pode terminar no futuro
        [InlineData(1, null, 400)]      // mas nao comecar
        [InlineData(-365, -730, 400)]
        public async Task Formacao(int inicio, int? fim, int esperado)
        {
            var dto = new FormacaoCreateDTO
            {
                Instituicao = "SENAI",
                Nivel = NivelFormacao.Tecnico,
                DataInicio = Hoje.AddDays(inicio),
                DataFim = fim is null ? null : Hoje.AddDays(fim.Value)
            };

            var obtido = await Api.Status(() => _service.AddFormacaoAsync(1, dto), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(0, 201)]
        [InlineData(1, 400)]  // conclusao no futuro
        public async Task Curso(int conclusao, int esperado)
        {
            var dto = new CursoCreateDTO { Nome = "NR-34", CargaHoraria = 8, DataConclusao = Hoje.AddDays(conclusao) };

            var obtido = await Api.Status(() => _service.AddCursoAsync(1, dto), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("Solda MIG", false, 201)]
        [InlineData(" Solda MIG ", true, 409)]  // repetida
        [InlineData("   ", false, 400)]         // vazia
        public async Task Habilidade(string descricao, bool jaExiste, int esperado)
        {
            _curriculos.HabilidadeExisteAsync(1, "Solda MIG").Returns(jaExiste);

            var obtido = await Api.Status(() => _service.AddHabilidadeAsync(1, new HabilidadeCreateDTO { Descricao = descricao }), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData("Ingles", false, 201)]
        [InlineData("Ingles", true, 409)]  // repetido
        [InlineData(" I ", false, 400)]    // nome curto
        public async Task Idioma(string idioma, bool jaExiste, int esperado)
        {
            _curriculos.IdiomaExisteAsync(1, "Ingles", null).Returns(jaExiste);
            var dto = new IdiomaCreateDTO { Idioma = idioma, Nivel = NivelIdioma.Basico };

            var obtido = await Api.Status(() => _service.AddIdiomaAsync(1, dto), 201);

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(99, 404)]  // curriculo que nao existe
        public async Task ItemEmCurriculoInexistente(int idCurriculo, int esperado)
        {
            var obtido = await Api.Status(() => _service.AddHabilidadeAsync(idCurriculo, new HabilidadeCreateDTO { Descricao = "X" }), 201);

            Assert.Equal(esperado, obtido);
        }

        // ---------------------------------------------------------------- Arquivos (o tipo e lido do conteudo, nao do nome)

        [Theory]
        [InlineData(TipoArquivo.Pdf, "PDF", 200)]
        [InlineData(TipoArquivo.Pdf, "texto com nome .pdf", 400)]  // arquivo falso
        [InlineData(TipoArquivo.Pdf, "vazio", 400)]
        [InlineData(TipoArquivo.Pdf, "PDF acima do limite", 400)]  // > 5 MB
        [InlineData(TipoArquivo.Foto, "PNG", 200)]
        [InlineData(TipoArquivo.Foto, "GIF", 400)]
        [InlineData(TipoArquivo.Foto, "PNG acima do limite", 400)]
        public async Task EnviarArquivo(TipoArquivo tipo, string conteudo, int esperado)
        {
            byte[] bytes = conteudo switch
            {
                "PDF" => "%PDF-1.7"u8.ToArray(),
                "texto com nome .pdf" => "nao sou pdf"u8.ToArray(),
                "vazio" => [],
                "PDF acima do limite" => ComInicio("%PDF-"u8.ToArray(), CurriculoService.TamanhoMaximoPdf + 1),
                "PNG" => Fabrica.Png(),
                "GIF" => "GIF89a"u8.ToArray(),
                _ => ComInicio(Fabrica.Png(), CurriculoService.TamanhoMaximoFoto + 1)
            };

            var obtido = await Api.Status(() => _service.SalvarArquivoAsync(1, tipo, "arquivo.pdf", bytes));

            Assert.Equal(esperado, obtido);
        }

        [Theory]
        [InlineData(@"C:\Users\ana\curriculo.pdf", "curriculo.pdf")]  // tira a pasta do computador
        [InlineData(@"..\..\curriculo.pdf", "curriculo.pdf")]         // tentativa de path traversal
        public async Task NomeDoArquivo(string enviado, string esperado)
        {
            var salvo = await _service.SalvarArquivoAsync(1, TipoArquivo.Pdf, enviado, "%PDF-1.7"u8.ToArray());

            Assert.Equal(esperado, salvo!.Nome);
        }

        private static byte[] ComInicio(byte[] inicio, long tamanho)
        {
            var bytes = new byte[tamanho];
            inicio.CopyTo(bytes, 0);
            return bytes;
        }
    }
}
