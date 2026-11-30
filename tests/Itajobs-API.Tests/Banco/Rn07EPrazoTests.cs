using Itajobs_API.src.Controllers;
using Itajobs_API.src.Data;
using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Itajobs_API.Tests.Banco
{
    /// <summary>
    /// Pendencias do plano consolidado com o banco real: RN07 (historico da candidatura),
    /// concorrencia entre vencimento e candidatura, RN09 na exclusao da conta e a saude da API.
    /// </summary>
    [Collection(BancoCollection.Nome)]
    [Trait("Categoria", "Banco")]
    public class Rn07EPrazoTests
    {
        private readonly BancoFixture _banco;

        public Rn07EPrazoTests(BancoFixture banco)
        {
            _banco = banco;
            _banco.Relogio.Definir(DateTime.UtcNow);
            _banco.Email.Demora = TimeSpan.Zero;
            _banco.Email.Falhar = false;
        }

        private Task<T> Request<T>(Func<IServiceProvider, Task<T>> acao) => _banco.NaRequestAsync(acao);

        private Task<CandidaturaDTO?> Candidatar(int idVaga, int idCandidato) =>
            Request(sp => sp.GetRequiredService<CandidaturaService>().CreateAsync(idVaga, new CandidaturaCreateDTO { IdCandidato = idCandidato }));

        [Fact]
        public async Task RN07_retirada_fica_no_historico_sai_da_selecao_e_bloqueia_nova_inscricao()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);
            var outraVaga = await _banco.CriarVagaAsync(empresa);
            var candidato = await _banco.CriarCandidatoAsync();
            var outroCandidato = await _banco.CriarCandidatoAsync();

            await Candidatar(vaga.Id, candidato.Id);
            await Candidatar(vaga.Id, outroCandidato.Id);  // RN04: varios candidatos na vaga
            Assert.True(await Request(sp => sp.GetRequiredService<CandidaturaService>().EncerrarAsync(vaga.Id, candidato.Id, Fabrica.Candidato(candidato.Id))));

            // Historico do candidato: a retirada continua la, com data.
            var historico = await Request(sp => sp.GetRequiredService<CandidaturaService>().GetByCandidatoAsync(candidato.Id));
            var retirada = Assert.Single(historico!);
            Assert.Equal(StatusCandidatura.Retirada, retirada.Status);
            Assert.NotNull(retirada.DataStatus);

            // Interessados da empresa: so quem participa; com historico, os dois.
            Assert.Single((await Request(sp => sp.GetRequiredService<CandidaturaService>().GetByVagaAsync(vaga.Id)))!);
            Assert.Equal(2, (await Request(sp => sp.GetRequiredService<CandidaturaService>().GetByVagaAsync(vaga.Id, historico: true)))!.Count);

            // Nova inscricao na mesma vaga: conflito. Outra vaga (RN03): liberada.
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => Candidatar(vaga.Id, candidato.Id));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);
            Assert.NotNull(await Candidatar(outraVaga.Id, candidato.Id));

            await using var db = _banco.NovoContexto();
            Assert.Equal(1, await db.Candidaturas.CountAsync(c => c.IdVaga == vaga.Id && c.IdCandidato == candidato.Id));
        }

        [Fact]
        public async Task RN07_empresa_aprovando_enquanto_o_candidato_desiste_termina_sempre_retirada()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);
            var candidatos = new List<UsuarioCandidato>();
            for (var i = 0; i < 10; i++)
            {
                var c = await _banco.CriarCandidatoAsync();
                await _banco.CriarCandidaturaAsync(vaga.Id, c.Id);
                candidatos.Add(c);
            }

            // Para cada candidato, uma request desiste e outra aprova, ao mesmo tempo.
            var resultados = await _banco.AoMesmoTempoAsync(candidatos.Count * 2, async (sp, i) =>
            {
                var c = candidatos[i / 2];
                var service = sp.GetRequiredService<CandidaturaService>();
                if (i % 2 == 0)
                {
                    return await service.EncerrarAsync(vaga.Id, c.Id, Fabrica.Candidato(c.Id));
                }

                await service.AlterarStatusAsync(vaga.Id, c.Id, StatusCandidatura.Aprovada);
                return true;
            });

            // A aprovacao que chega depois da retirada recebe 409; nenhuma desfaz a retirada.
            Assert.All(resultados.Where(r => r.Erro is not null),
                r => Assert.Equal(TipoErro.Conflito, Assert.IsType<RegraNegocioException>(r.Erro).Tipo));
            await using var db = _banco.NovoContexto();
            var status = await db.Candidaturas.Where(c => c.IdVaga == vaga.Id).Select(c => c.Status).ToListAsync();
            Assert.All(status, s => Assert.Equal(StatusCandidatura.Retirada, s));
        }

        [Fact]
        public async Task RN07_banco_recusa_status_desconhecido()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa);
            var candidato = await _banco.CriarCandidatoAsync();
            await _banco.CriarCandidaturaAsync(vaga.Id, candidato.Id);

            await using var db = _banco.NovoContexto();
            var erro = await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE candidatura SET status = 'Apagada' WHERE id_vaga = {vaga.Id}"));
            Assert.Contains("ck_candidatura_status", erro.Message);
        }

        [Fact]
        public async Task Vencimento_e_candidaturas_ao_mesmo_tempo_nada_entra_depois_do_prazo()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa, validade: TimeSpan.FromMinutes(1));
            var candidatos = new List<UsuarioCandidato>();
            for (var i = 0; i < 8; i++)
            {
                candidatos.Add(await _banco.CriarCandidatoAsync());
            }

            // O relogio passa do vencimento; a rotina de encerramento e 8 candidaturas disparam juntas.
            _banco.Relogio.Avancar(TimeSpan.FromMinutes(1));
            var resultados = await _banco.AoMesmoTempoAsync(candidatos.Count + 1, async (sp, i) =>
            {
                if (i == candidatos.Count)
                {
                    await sp.GetRequiredService<VagaService>().EncerrarVencidasAsync();
                    return true;
                }

                await sp.GetRequiredService<CandidaturaService>().CreateAsync(vaga.Id, new CandidaturaCreateDTO { IdCandidato = candidatos[i].Id });
                return true;
            });

            Assert.Null(resultados[^1].Erro);
            Assert.All(resultados.Take(candidatos.Count),
                r => Assert.Equal(TipoErro.Invalido, Assert.IsType<RegraNegocioException>(r.Erro).Tipo));

            await using var db = _banco.NovoContexto();
            Assert.Equal(0, await db.Candidaturas.CountAsync(c => c.IdVaga == vaga.Id));
            Assert.Equal(StatusVaga.Encerrada, (await db.Vagas.SingleAsync(v => v.Id == vaga.Id)).Status);
        }

        [Fact]
        public async Task Vencimento_e_candidaturas_ao_mesmo_tempo_antes_do_prazo_todas_entram()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa, validade: TimeSpan.FromMinutes(1));
            var candidatos = new List<UsuarioCandidato>();
            for (var i = 0; i < 8; i++)
            {
                candidatos.Add(await _banco.CriarCandidatoAsync());
            }

            var resultados = await _banco.AoMesmoTempoAsync(candidatos.Count + 1, async (sp, i) =>
            {
                if (i == candidatos.Count)
                {
                    await sp.GetRequiredService<VagaService>().EncerrarVencidasAsync();
                    return true;
                }

                await sp.GetRequiredService<CandidaturaService>().CreateAsync(vaga.Id, new CandidaturaCreateDTO { IdCandidato = candidatos[i].Id });
                return true;
            });

            Assert.All(resultados, r => Assert.Null(r.Erro));
            await using var db = _banco.NovoContexto();
            Assert.Equal(candidatos.Count, await db.Candidaturas.CountAsync(c => c.IdVaga == vaga.Id));
            Assert.Equal(StatusVaga.Aberta, (await db.Vagas.SingleAsync(v => v.Id == vaga.Id)).Status);
        }

        [Fact]
        public async Task RN09_conta_da_empresa_so_e_excluida_depois_do_prazo_das_vagas()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            await _banco.CriarVagaAsync(empresa, validade: TimeSpan.FromHours(3), status: StatusVaga.Encerrada);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                Request(sp => sp.GetRequiredService<EmpresaService>().DeleteAsync(empresa.Id)));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);

            _banco.Relogio.Avancar(TimeSpan.FromHours(3));
            Assert.True(await Request(sp => sp.GetRequiredService<EmpresaService>().DeleteAsync(empresa.Id)));
            Assert.Null(await Request(sp => sp.GetRequiredService<EmpresaService>().GetByIdAsync(empresa.Id)));
        }

        [Fact]
        public async Task RN12_mensagem_chega_a_candidato_com_curriculo_restrito()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var candidato = await _banco.CriarCandidatoAsync();
            await using (var db = _banco.NovoContexto())
            {
                await db.Curriculos.Where(c => c.IdCandidato == candidato.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Visibilidade, VisibilidadeCurriculo.Restrito));
            }

            var (mensagem, _) = await Request(sp => sp.GetRequiredService<MensagemService>().EnviarAsync(empresa.Id, candidato.Id,
                new MensagemCreateDTO { Assunto = "Contato", Mensagem = "Gostariamos de falar com voce." }));

            Assert.Equal(StatusMensagem.Enviada, mensagem.Status);
        }

        [Fact]
        public async Task RNF03_saude_responde_200_com_o_banco_no_ar()
        {
            var resposta = await Request(async sp =>
            {
                var controller = new SaudeController(sp.GetRequiredService<AppDbContext>())
                {
                    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
                };
                return await controller.Get(CancellationToken.None);
            });

            Assert.Equal(200, Assert.IsType<OkObjectResult>(resposta).StatusCode);
        }
    }
}
