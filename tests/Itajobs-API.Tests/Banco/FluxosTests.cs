using Itajobs_API.src.DTO;
using Itajobs_API.src.Models;
using Itajobs_API.src.Services;
using Itajobs_API.Tests.Apoio;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Itajobs_API.Tests.Banco
{
    /// <summary>
    /// Os criterios de aceite do plano, ponta a ponta nos Services, com o banco de verdade.
    /// </summary>
    [Collection(BancoCollection.Nome)]
    [Trait("Categoria", "Banco")]
    public class FluxosTests
    {
        private readonly BancoFixture _banco;

        public FluxosTests(BancoFixture banco)
        {
            _banco = banco;
            _banco.Relogio.Definir(DateTime.UtcNow);
            _banco.Email.Demora = TimeSpan.Zero;
            _banco.Email.Falhar = false;
        }

        private Task<T> Request<T>(Func<IServiceProvider, Task<T>> acao) => _banco.NaRequestAsync(acao);

        // ---------- Entrega 1: exclusao real do curriculo ----------

        [Fact]
        public async Task Excluir_curriculo_mantem_conta_e_candidaturas_e_exige_recriar_para_nova_candidatura()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga1 = await _banco.CriarVagaAsync(empresa);
            var vaga2 = await _banco.CriarVagaAsync(empresa);
            var candidato = await _banco.CriarCandidatoAsync();

            await Request(sp => sp.GetRequiredService<CandidaturaService>().CreateAsync(vaga1.Id, new CandidaturaCreateDTO { IdCandidato = candidato.Id }));
            var curriculo = await Request(sp => sp.GetRequiredService<CurriculoService>().GetByCandidatoAsync(candidato.Id));

            Assert.True(await Request(sp => sp.GetRequiredService<CurriculoService>().DeleteAsync(curriculo!.Id)));

            Assert.Null(await Request(sp => sp.GetRequiredService<CurriculoService>().GetByCandidatoAsync(candidato.Id)));
            Assert.NotNull(await Request(sp => sp.GetRequiredService<CandidatoService>().GetByIdAsync(candidato.Id)));
            Assert.Single((await Request(sp => sp.GetRequiredService<CandidaturaService>().GetByCandidatoAsync(candidato.Id)))!);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                Request(sp => sp.GetRequiredService<CandidaturaService>().CreateAsync(vaga2.Id, new CandidaturaCreateDTO { IdCandidato = candidato.Id })));
            Assert.Contains("curriculo", erro.Message);

            var recriado = await Request(sp => sp.GetRequiredService<CurriculoService>().CreateAsync(new CurriculoCreateDTO { IdCandidato = candidato.Id }));
            Assert.NotEqual(curriculo!.Id, recriado.Id);
            Assert.NotNull(await Request(sp => sp.GetRequiredService<CandidaturaService>().CreateAsync(vaga2.Id, new CandidaturaCreateDTO { IdCandidato = candidato.Id })));
        }

        // ---------- Entrega 2: validade da vaga ----------

        [Fact]
        public async Task Vaga_sai_da_busca_e_para_de_aceitar_candidatura_no_instante_do_vencimento()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var candidato = await _banco.CriarCandidatoAsync();
            var outro = await _banco.CriarCandidatoAsync();
            var criada = await Request(sp => sp.GetRequiredService<VagaService>().CreateAsync(new VagaCreateDTO
            {
                IdEmpresa = empresa.Id,
                Cargo = $"Prazo {Fabrica.Proximo()}",
                Descricao = "Vaga com prazo",
                TipoContrato = TipoContrato.Clt,
                Jornada = Jornada.Integral,
                PrazoDias = 1
            }));

            Task<PaginaDTO<VagaDTO>> Buscar(UsuarioLogado? leitor) => Request(sp =>
                sp.GetRequiredService<VagaService>().BuscarAsync(new VagaFiltroDTO { Cargo = criada.Cargo, IdEmpresa = empresa.Id }, leitor));

            // Antes do vencimento: aparece e aceita candidatura.
            Assert.Single((await Buscar(null)).Itens);
            await Request(sp => sp.GetRequiredService<CandidaturaService>().CreateAsync(criada.Id, new CandidaturaCreateDTO { IdCandidato = candidato.Id }));

            // No instante do vencimento (a rotina ainda nao rodou).
            _banco.Relogio.Definir(criada.ExpiraEm);

            var publica = await Buscar(Fabrica.Candidato(outro.Id));
            Assert.Empty(publica.Itens);
            Assert.Equal(0, publica.Total);

            var detalhe = await Request(sp => sp.GetRequiredService<VagaService>().GetByIdAsync(criada.Id));
            Assert.Equal(StatusVaga.Encerrada, detalhe!.Status);

            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
                Request(sp => sp.GetRequiredService<CandidaturaService>().CreateAsync(criada.Id, new CandidaturaCreateDTO { IdCandidato = outro.Id })));
            Assert.Contains("prazo", erro.Message);

            // O painel da empresa e o historico do candidato continuam vendo o anuncio.
            var painel = await Buscar(Fabrica.Empresa(empresa.Id));
            Assert.Equal(StatusVaga.Encerrada, Assert.Single(painel.Itens).Status);
            var historico = await Request(sp => sp.GetRequiredService<CandidaturaService>().GetByCandidatoAsync(candidato.Id));
            Assert.Equal(StatusVaga.Encerrada, Assert.Single(historico!).StatusVaga);

            // A busca por "encerrada" acha a vencida.
            var encerradas = await Request(sp => sp.GetRequiredService<VagaService>().BuscarAsync(
                new VagaFiltroDTO { Cargo = criada.Cargo, Status = StatusVaga.Encerrada }));
            Assert.Single(encerradas.Itens);
        }

        [Fact]
        public async Task Exclusao_so_depois_do_prazo()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var vaga = await _banco.CriarVagaAsync(empresa, validade: TimeSpan.FromHours(2));

            // Fechar antes nao libera.
            await Request(sp => sp.GetRequiredService<VagaService>().AlterarStatusAsync(vaga.Id, StatusVaga.Encerrada));
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => Request(sp => sp.GetRequiredService<VagaService>().DeleteAsync(vaga.Id)));
            Assert.Equal(TipoErro.Conflito, erro.Tipo);

            _banco.Relogio.Avancar(TimeSpan.FromHours(2));
            Assert.True(await Request(sp => sp.GetRequiredService<VagaService>().DeleteAsync(vaga.Id)));
            Assert.Null(await Request(sp => sp.GetRequiredService<VagaService>().GetByIdAsync(vaga.Id)));
        }

        [Fact]
        public async Task Paginacao_conta_so_as_vagas_ativas()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var cargo = $"Pagina {Fabrica.Proximo()}";
            await using (var db = _banco.NovoContexto())
            {
                for (var i = 0; i < 5; i++)
                {
                    var vaga = Fabrica.NovaVaga(empresa, _banco.Relogio.AgoraUtc.AddDays(i < 3 ? 1 : -1));
                    vaga.Empresa = null!;
                    vaga.Cargo = cargo;
                    db.Vagas.Add(vaga);
                }

                await db.SaveChangesAsync();
            }

            var pagina = await Request(sp => sp.GetRequiredService<VagaService>().BuscarAsync(
                new VagaFiltroDTO { Cargo = cargo, TamanhoPagina = 2, Pagina = 2 }));

            Assert.Equal(3, pagina.Total);
            Assert.Single(pagina.Itens);
        }

        // ---------- Entrega 3: visibilidade e registro de acesso ----------

        [Fact]
        public async Task Registro_de_acesso_sobrevive_a_exclusao_do_curriculo()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var candidato = await _banco.CriarCandidatoAsync();
            var curriculo = await Request(sp => sp.GetRequiredService<CurriculoService>().GetByCandidatoAsync(candidato.Id));

            await Request(async sp =>
            {
                var service = sp.GetRequiredService<CurriculoService>();
                await service.RegistrarAcessoAsync(Fabrica.Empresa(empresa.Id), candidato.Id, curriculo!.Id, TipoAcessoCurriculo.Consulta);
                await service.RegistrarAcessoAsync(Fabrica.Empresa(empresa.Id), candidato.Id, curriculo.Id, TipoAcessoCurriculo.Pdf);
                return true;
            });

            await Request(sp => sp.GetRequiredService<CurriculoService>().DeleteAsync(curriculo!.Id));

            var acessos = await Request(sp => sp.GetRequiredService<CurriculoService>().GetAcessosAsync(candidato.Id));
            Assert.Equal(2, acessos!.Count);
            Assert.All(acessos, a => Assert.Equal(empresa.Nome, a.NomeEmpresa));

            await using var db = _banco.NovoContexto();
            Assert.All(await db.CurriculoAcessos.Where(a => a.IdCandidato == candidato.Id).ToListAsync(), a => Assert.Null(a.IdCurriculo));
        }

        [Fact]
        public async Task Visibilidade_persiste_e_a_empresa_deixa_de_ver_o_idCurriculo()
        {
            var candidato = await _banco.CriarCandidatoAsync();
            var curriculo = await Request(sp => sp.GetRequiredService<CurriculoService>().GetByCandidatoAsync(candidato.Id));
            Assert.Equal(VisibilidadeCurriculo.Publico, curriculo!.Visibilidade);

            await Request(sp => sp.GetRequiredService<CurriculoService>().UpdateAsync(curriculo.Id,
                new CurriculoUpdateDTO { Visibilidade = VisibilidadeCurriculo.Restrito }));

            // Recarregar (outra request) mantem a escolha.
            var relido = await Request(sp => sp.GetRequiredService<CurriculoService>().GetAcessoInfoAsync(curriculo.Id));
            Assert.Equal(VisibilidadeCurriculo.Restrito, relido!.Visibilidade);

            var vistoPelaEmpresa = await Request(sp => sp.GetRequiredService<CandidatoService>().GetByIdAsync(candidato.Id, paraEmpresa: true));
            Assert.Null(vistoPelaEmpresa!.IdCurriculo);
        }

        // ---------- Entrega 4: mensagem ----------

        [Fact]
        public async Task Falha_de_entrega_fica_registrada_e_o_reenvio_com_a_mesma_chave_aproveita_o_registro()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            var candidato = await _banco.CriarCandidatoAsync(comCurriculo: false);
            var dto = new MensagemCreateDTO { Assunto = "Proposta", Mensagem = "Temos uma vaga para voce.", ChaveIdempotencia = Guid.NewGuid().ToString() };

            _banco.Email.Falhar = true;
            var (primeira, _) = await Request(sp => sp.GetRequiredService<MensagemService>().EnviarAsync(empresa.Id, candidato.Id, dto));
            Assert.Equal(StatusMensagem.Falhou, primeira.Status);

            _banco.Email.Falhar = false;
            var (segunda, nova) = await Request(sp => sp.GetRequiredService<MensagemService>().EnviarAsync(empresa.Id, candidato.Id, dto));
            Assert.False(nova);
            Assert.Equal(primeira.Id, segunda.Id);
            Assert.Equal(StatusMensagem.Enviada, segunda.Status);
            Assert.Equal(2, segunda.Tentativas);

            var historico = await Request(sp => sp.GetRequiredService<MensagemService>().GetByEmpresaAsync(empresa.Id));
            Assert.Single(historico!);
        }

        // ---------- Entrega 5: comprovante ----------

        [Fact]
        public async Task Empresa_so_aparece_comprovada_depois_da_aprovacao()
        {
            var empresa = await _banco.CriarEmpresaAsync();
            await Request(sp => sp.GetRequiredService<EmpresaComprovanteService>().SalvarAsync(empresa.Id, "conta.pdf", "%PDF-1.4 x"u8.ToArray()));

            Assert.False((await Request(sp => sp.GetRequiredService<EmpresaService>().GetByIdAsync(empresa.Id)))!.LocalizacaoComprovada);

            await using (var db = _banco.NovoContexto())
            {
                await db.Comprovantes.Where(c => c.IdEmpresa == empresa.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StatusComprovante.Aprovado));
            }

            Assert.True((await Request(sp => sp.GetRequiredService<EmpresaService>().GetByIdAsync(empresa.Id)))!.LocalizacaoComprovada);
            Assert.Contains(await Request(sp => sp.GetRequiredService<EmpresaService>().GetAllAsync()),
                e => e.Id == empresa.Id && e.LocalizacaoComprovada);

            // Reenviar volta para analise.
            await Request(sp => sp.GetRequiredService<EmpresaComprovanteService>().SalvarAsync(empresa.Id, "conta2.pdf", "%PDF-1.4 y"u8.ToArray()));
            Assert.False((await Request(sp => sp.GetRequiredService<EmpresaService>().GetByIdAsync(empresa.Id)))!.LocalizacaoComprovada);
        }
    }
}
