using Itajobs_API.src.Data;
using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Repositories;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Itajobs_API.Tests.Banco
{
    /// <summary>
    /// Concorrencia no banco: varias requests ao mesmo tempo sobre o mesmo registro.
    /// Cada teste dispara as requests juntas e confere o estado final no Postgres.
    /// </summary>
    [Collection(BancoCollection.Nome)]
    [Trait("Categoria", "Banco")]
    public class ConcorrenciaTests
    {
        private readonly BancoFixture _banco;

        public ConcorrenciaTests(BancoFixture banco)
        {
            _banco = banco;
            _banco.Relogio.Definir(DateTime.UtcNow);
            _banco.Email.Demora = TimeSpan.Zero;
            _banco.Email.Falhar = false;
        }

        /// <summary>Recusa esperada: regra de negocio ou o indice unico do banco (409 na API).</summary>
        private static bool RecusaDeConflito(Exception? erro) =>
            erro is RegraNegocioException { Tipo: TipoErro.Conflito }
            || erro is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } };

        [Fact]
        public async Task Vinte_candidaturas_iguais_ao_mesmo_tempo_gravam_uma_so()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);
            var candidato = await _banco.CriarCandidatoAsync();

            var resultados = await _banco.AoMesmoTempoAsync(20, (sp, _) =>
                sp.GetRequiredService<CandidaturaService>().CreateAsync(vaga.Id, new CandidaturaCreateDTO { IdCandidato = candidato.Id }));

            Assert.Equal(1, resultados.Count(r => r.Erro is null));
            Assert.All(resultados.Where(r => r.Erro is not null), r => Assert.True(RecusaDeConflito(r.Erro), r.Erro?.ToString()));

            await using var db = _banco.NovoContexto();
            Assert.Equal(1, await db.Candidaturas.CountAsync(c => c.IdVaga == vaga.Id));
        }

        [Fact]
        public async Task Encerrar_a_vaga_espera_a_candidatura_em_andamento_terminar()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);
            var candidato = await _banco.CriarCandidatoAsync();

            using var travou = new ManualResetEventSlim();
            using var liberar = new ManualResetEventSlim();

            // A candidatura trava a vaga (FOR SHARE) e fica parada antes de gravar.
            var candidatura = Task.Run(() => _banco.NaRequestAsync(async sp =>
            {
                var repositorio = sp.GetRequiredService<ICandidaturaRepository>();
                return await repositorio.CreateAsync(new Candidatura { IdVaga = vaga.Id, IdCandidato = candidato.Id }, _ =>
                {
                    travou.Set();
                    liberar.Wait(TimeSpan.FromSeconds(30));
                });
            }));

            Assert.True(travou.Wait(TimeSpan.FromSeconds(30)), "a candidatura nao chegou na trava");

            var encerramento = Task.Run(() => _banco.NaRequestAsync(sp =>
                sp.GetRequiredService<VagaService>().AlterarStatusAsync(vaga.Id, StatusVaga.Encerrada)));

            await Task.Delay(700);
            Assert.False(encerramento.IsCompleted, "o encerramento nao esperou a candidatura");

            liberar.Set();
            await candidatura;
            var encerrada = await encerramento;

            Assert.Equal(StatusVaga.Encerrada, encerrada!.Status);
            await using var db = _banco.NovoContexto();
            Assert.Equal(1, await db.Candidaturas.CountAsync(c => c.IdVaga == vaga.Id));
        }

        [Fact]
        public async Task Doze_fotos_ao_mesmo_tempo_na_galeria_param_no_limite_de_dez()
        {
            var empresa = await _banco.CriarEmpresaAsync();

            var resultados = await _banco.AoMesmoTempoAsync(12, (sp, i) =>
                sp.GetRequiredService<EmpresaImagemService>().AdicionarGaleriaAsync(empresa.Id, $"foto{i}.png", Fabrica.Png(), null));

            Assert.Equal(EmpresaImagemService.MaximoFotosGaleria, resultados.Count(r => r.Erro is null));
            Assert.All(resultados.Where(r => r.Erro is not null),
                r => Assert.Equal(TipoErro.Invalido, Assert.IsType<RegraNegocioException>(r.Erro).Tipo));

            await using var db = _banco.NovoContexto();
            var fotos = await db.EmpresaArquivos.Where(a => a.IdEmpresa == empresa.Id).Select(a => a.Ordem).ToListAsync();
            Assert.Equal(10, fotos.Count);
            Assert.Equal(10, fotos.Distinct().Count()); // com a trava, a ordem automatica nao repete
        }

        [Fact]
        public async Task Avaliacoes_simultaneas_deixam_a_nota_igual_a_media_real()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);
            var candidatos = new List<UsuarioCandidato>();
            for (var i = 0; i < 12; i++)
            {
                var candidato = await _banco.CriarCandidatoAsync();
                await _banco.CriarCandidaturaAsync(vaga.Id, candidato.Id);
                candidatos.Add(candidato);
            }

            var resultados = await _banco.AoMesmoTempoAsync(candidatos.Count, (sp, i) =>
                sp.GetRequiredService<AvaliacaoService>().AvaliarAsync(empresa.Id, candidatos[i].Id,
                    new AvaliacaoCreateDTO { Nota = i % 5 + 1 }));

            Assert.All(resultados, r => Assert.Null(r.Erro));

            await using var db = _banco.NovoContexto();
            var media = await db.Avaliacoes.Where(a => a.IdEmpresa == empresa.Id).AverageAsync(a => (decimal)a.Nota);
            var nota = await db.Empresas.Where(e => e.Id == empresa.Id).Select(e => e.Nota).SingleAsync();
            Assert.Equal(12, await db.Avaliacoes.CountAsync(a => a.IdEmpresa == empresa.Id));
            Assert.Equal(Math.Round(media, 2), nota);
        }

        [Fact]
        public async Task Mesmo_candidato_avaliando_duas_vezes_ao_mesmo_tempo_fica_com_uma_avaliacao()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);
            var candidato = await _banco.CriarCandidatoAsync();
            await _banco.CriarCandidaturaAsync(vaga.Id, candidato.Id);

            var resultados = await _banco.AoMesmoTempoAsync(8, (sp, i) =>
                sp.GetRequiredService<AvaliacaoService>().AvaliarAsync(empresa.Id, candidato.Id,
                    new AvaliacaoCreateDTO { Nota = i % 5 + 1 }));

            Assert.All(resultados, r => Assert.Null(r.Erro)); // sem 409: a trava serializa

            await using var db = _banco.NovoContexto();
            var avaliacao = await db.Avaliacoes.SingleAsync(a => a.IdEmpresa == empresa.Id);
            var nota = await db.Empresas.Where(e => e.Id == empresa.Id).Select(e => e.Nota).SingleAsync();
            Assert.Equal(avaliacao.Nota, nota);
        }

        [Fact]
        public async Task Mesma_habilidade_enviada_varias_vezes_ao_mesmo_tempo_entra_uma_vez()
        {
            var candidato = await _banco.CriarCandidatoAsync();
            int idCurriculo;
            await using (var db = _banco.NovoContexto())
            {
                idCurriculo = await db.Curriculos.Where(c => c.IdCandidato == candidato.Id).Select(c => c.Id).SingleAsync();
            }

            var resultados = await _banco.AoMesmoTempoAsync(10, (sp, i) =>
                sp.GetRequiredService<CurriculoService>().AddHabilidadeAsync(idCurriculo,
                    new HabilidadeCreateDTO { Descricao = i % 2 == 0 ? "Solda MIG" : " solda mig " }));

            Assert.Equal(1, resultados.Count(r => r.Erro is null));
            Assert.All(resultados.Where(r => r.Erro is not null), r => Assert.True(RecusaDeConflito(r.Erro), r.Erro?.ToString()));

            await using var conferencia = _banco.NovoContexto();
            Assert.Equal(1, await conferencia.Habilidades.CountAsync(h => h.IdCurriculo == idCurriculo));
        }

        [Fact]
        public async Task Cadastros_simultaneos_com_o_mesmo_email_criam_uma_conta_so()
        {
            var email = $"disputa.{Fabrica.Proximo()}@teste.itajobs.local";

            var resultados = await _banco.AoMesmoTempoAsync(10, (sp, _) =>
                sp.GetRequiredService<CandidatoService>().CreateAsync(new CandidatoCreateDTO
                {
                    Nome = "Disputa",
                    Sobrenome = "Email",
                    Cpf = Fabrica.CpfValido(),
                    Senha = "senha1234",
                    Endereco = new EnderecoDTO { Cep = "88301001", Numero = "1" },
                    Contato = new ContatoDTO { Email = email, Telefone = "47999990000" }
                }));

            Assert.Equal(1, resultados.Count(r => r.Erro is null));
            Assert.All(resultados.Where(r => r.Erro is not null), r => Assert.True(RecusaDeConflito(r.Erro), r.Erro?.ToString()));

            await using var db = _banco.NovoContexto();
            Assert.Equal(1, await db.Contatos.CountAsync(c => c.Email == email));
        }

        [Fact]
        public async Task Edicao_com_dados_velhos_nao_sobrescreve_o_encerramento_da_vaga()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);

            // Duas requests leem a vaga aberta.
            await using var requestEdicao = _banco.NovoContexto();
            var lidaNaEdicao = await requestEdicao.Vagas.SingleAsync(v => v.Id == vaga.Id);

            // A outra encerra e grava primeiro.
            await _banco.NaRequestAsync(sp => sp.GetRequiredService<VagaService>().AlterarStatusAsync(vaga.Id, StatusVaga.Encerrada));

            // A edicao grava depois, com a versao velha: o xmin recusa.
            lidaNaEdicao.Cargo = "Cargo editado";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => requestEdicao.SaveChangesAsync());

            await using var db = _banco.NovoContexto();
            var final = await db.Vagas.SingleAsync(v => v.Id == vaga.Id);
            Assert.Equal(StatusVaga.Encerrada, final.Status);
            Assert.Equal("Soldador", final.Cargo);
        }

        [Fact]
        public async Task Editar_vaga_nao_regrava_a_nota_da_empresa()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);

            // A edicao le a vaga (com a empresa, nota ainda nula)...
            await using var requestEdicao = _banco.NovoContexto();
            var repositorio = new VagaRepository(requestEdicao);
            var lida = await repositorio.GetByIdAsync(vaga.Id);

            // ...uma avaliacao muda a nota no meio do caminho...
            await using (var outra = _banco.NovoContexto())
            {
                await outra.Empresas.Where(e => e.Id == empresa.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.Nota, 4.5m));
            }

            // ...e a edicao da vaga nao pode devolver a nota antiga para a empresa.
            lida!.Descricao = "Descricao nova";
            await repositorio.UpdateAsync(lida);

            await using var db = _banco.NovoContexto();
            Assert.Equal(4.5m, await db.Empresas.Where(e => e.Id == empresa.Id).Select(e => e.Nota).SingleAsync());
        }

        [Fact]
        public async Task Rotina_de_encerramento_em_varias_instancias_encerra_cada_vaga_uma_vez()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            for (var i = 0; i < 5; i++)
            {
                await _banco.CriarVagaAsync(empresa, validade: TimeSpan.FromMinutes(-1 - i));
            }

            var dentroDoPrazo = await _banco.CriarVagaAsync(empresa, validade: TimeSpan.FromDays(1));

            int esperadas;
            await using (var db = _banco.NovoContexto())
            {
                var agora = _banco.Relogio.AgoraUtc;
                esperadas = await db.Vagas.CountAsync(v => v.Status == StatusVaga.Aberta && v.ExpiraEm <= agora);
            }

            var resultados = await _banco.AoMesmoTempoAsync(4, (sp, _) => sp.GetRequiredService<VagaService>().EncerrarVencidasAsync());

            Assert.All(resultados, r => Assert.Null(r.Erro));
            Assert.Equal(esperadas, resultados.Sum(r => r.Resultado));
            Assert.Equal(0, await _banco.NaRequestAsync(sp => sp.GetRequiredService<VagaService>().EncerrarVencidasAsync()));

            await using var conferencia = _banco.NovoContexto();
            Assert.Equal(5, await conferencia.Vagas.CountAsync(v => v.IdEmpresa == empresa.Id && v.Status == StatusVaga.Encerrada));
            Assert.Equal(StatusVaga.Aberta, (await conferencia.Vagas.SingleAsync(v => v.Id == dentroDoPrazo.Id)).Status);
        }

        [Fact]
        public async Task Mensagem_repetida_com_a_mesma_chave_ao_mesmo_tempo_sai_uma_vez()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var candidato = await _banco.CriarCandidatoAsync(comCurriculo: false);
            var antes = _banco.Email.Enviados;
            _banco.Email.Demora = TimeSpan.FromMilliseconds(300);
            var chave = Guid.NewGuid().ToString();

            var resultados = await _banco.AoMesmoTempoAsync(10, (sp, _) =>
                sp.GetRequiredService<MensagemService>().EnviarAsync(empresa.Id, candidato.Id, new MensagemCreateDTO
                {
                    Assunto = "Entrevista",
                    Mensagem = "Gostariamos de conversar sobre uma vaga.",
                    ChaveIdempotencia = chave
                }));

            Assert.Equal(1, _banco.Email.Enviados - antes);
            Assert.All(resultados.Where(r => r.Erro is not null), r => Assert.True(RecusaDeConflito(r.Erro), r.Erro?.ToString()));

            await using var db = _banco.NovoContexto();
            var mensagem = await db.Mensagens.SingleAsync(m => m.IdEmpresa == empresa.Id);
            Assert.Equal(StatusMensagem.Enviada, mensagem.Status);
            Assert.Equal(1, mensagem.Tentativas);
        }

        [Fact]
        public async Task Comprovantes_enviados_ao_mesmo_tempo_nao_dao_erro_e_fica_um()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var pdf = "%PDF-1.7 teste"u8.ToArray();

            var resultados = await _banco.AoMesmoTempoAsync(8, (sp, i) =>
                sp.GetRequiredService<EmpresaComprovanteService>().SalvarAsync(empresa.Id, $"comprovante{i}.pdf", pdf));

            Assert.All(resultados, r => Assert.Null(r.Erro));
            await using var db = _banco.NovoContexto();
            Assert.Equal(1, await db.Comprovantes.CountAsync(c => c.IdEmpresa == empresa.Id));
        }
    }
}
