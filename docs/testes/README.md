# Testes automatizados do backend (xUnit + Coverlet)

Atende ao item "Unitarios" do documento de testes (cobertura de pelo menos 60% nas regras
de negocio, codigo no repositorio, relatorio de cobertura) e da suporte aos itens
"Integracao" e "Seguranca" (controle de acesso, SQL injection, XSS).

## Resultado (04/12/2026)

| Suite                      | Casos | Passaram | Falharam | Cobertura das regras de negocio* |
| -------------------------- | ----- | -------- | -------- | -------------------------------- |
| Unitarios (`Unitarios/`)   | 227   | 227      | 0        | **76,9 %** (minimo exigido: 60%) |

\* Linhas cobertas em `src/Services` (onde ficam as regras de negocio), sem excluir nenhuma
classe. Controllers, Repositories e Migrations sao a camada HTTP e o acesso ao banco; ficam
com os testes de integracao (`Banco/`) e os testes externos de requisicao.

Relatorio de cobertura: `docs/testes/cobertura-unitarios/index.html`.

### Como os testes unitarios sao escritos

Cada teste tem um nome curto (o que e testado), os parametros (como) e o resultado esperado,
quase sempre o codigo HTTP que a API responderia. No terminal aparece assim:

```
Aprovado Candidatar(vaga: "vencida", esperado: 400)
Aprovado ExcluirVaga(status: Aberta, minutosParaVencer: 1, esperado: 409)
Aprovado Cpf(cpf: "111.111.111-11", esperado: False)
```

O helper `Apoio/Api.cs` roda a regra e devolve o codigo (201, 400, 404, 409...) com o mesmo
mapeamento do `RegraNegocioFilter`; o teste compara esse numero com o `esperado`.

## Como rodar

Na pasta `itajobs-backend`:

```bash
pwsh tests/apresentacao.ps1                 # roteiro da apresentacao: roda tudo e abre os relatorios
dotnet test --filter "Categoria!=Banco"     # so os unitarios, sem banco (rodar ao vivo, ~5 s)
dotnet test                                 # tudo, inclusive integracao com o Postgres (~15 s)
pwsh tests/apresentacao.ps1 -SemBanco       # so os unitarios + relatorios

# Teste de carga (a API precisa estar rodando na 8080)
dotnet run -c Release --project tests/Itajobs-Carga -- --rapido   # demonstracao: 50, 100, 200 usuarios, ~40 s
dotnet run -c Release --project tests/Itajobs-Carga               # completo: 50 a 1000 usuarios, ~2 min
```

O teste de carga mostra o andamento a cada segundo e gera `docs/testes/carga/index.html` (graficos
de vazao, tempo medio/p95/p99, taxa de erro e linha do tempo) mais `resultados.csv`/`.json`.

Ferramentas: xUnit 2.9, NSubstitute (repositorios simulados), Microsoft.AspNetCore.Mvc.Testing
(API inteira em memoria), Coverlet (cobertura), ReportGenerator 5.6 (relatorio; ferramenta
local do repositorio, `dotnet tool restore`). Ambiente: .NET 10, Windows 11, PostgreSQL 18.

Os testes de `Banco/` criam um banco separado (`itajobs_testes`), aplicam as migrations e
apagam tudo no final. O banco de desenvolvimento nao e tocado.

## O que cada arquivo testa

### Unitarios (`Unitarios/`)

| Arquivo               | Casos | Requisitos                   | Testes (nome = o que e testado) |
| --------------------- | ----- | ---------------------------- | ------------------------------- |
| `CadastroTests.cs`    | 39    | RF01, RF02, RN09, RN10       | `Cpf`, `Cnpj`, `CadastrarCandidato`, `CandidatoDuplicado`, `CepDoCadastro` (so Itajai), `ConferirSenha` (hash com sal), `CadastrarEmpresa`, `EmpresaDuplicada`, `LinksDaEmpresa` (XSS), `ExcluirEmpresa` (RN09) |
| `LoginTests.cs`       | 28    | RF03                         | `Login`, `LoginComPerfil`, `TokenJwt`, `SegredoJwt`, `TrocarSenha`, `EsqueciASenha`, `RedefinirSenha`, `LoginGoogle`, `VincularGoogle`, `GoogleIndisponivel` |
| `VagaTests.cs`        | 43    | RF05, RF09, RF10, RN08, RN09 | `PrazoDaVaga` (limites 0, 1, 90, 91), `Vencimento`, `StatusNoVencimento`, `ReabrirVaga`, `ExcluirVaga`, `EditarVaga`, `Salario`, `PalavrasChave`, `TamanhoDaPalavraChave`, `BuscarVagasDaEmpresa`, `FiltroDeSalario`, `Paginacao`, `EncerrarVencidas` |
| `CandidaturaTests.cs` | 24    | RF07, RF08, RN05, RN07       | `Candidatar`, `CandidatarComCurriculo`, `CandidatarDeNovo`, `EncerrarCandidatura`, `Desistir`, `AlterarStatus`, `Interessados`, `HistoricoDoCandidato` |
| `CurriculoTests.cs`   | 44    | RF04, RF12, RN06, RN13       | `PodeLerCurriculo`, `RegistroDeAcesso`, `AlterarVisibilidade`, `CurriculoNaListaDeCandidatos`, `CriarCurriculo`, `Portfolio`, `Experiencia`, `Formacao`, `Curso`, `Habilidade`, `Idioma`, `ItemEmCurriculoInexistente`, `EnviarArquivo`, `NomeDoArquivo` |
| `EmpresaTests.cs`     | 21    | RF02, RN11, perfil           | `Comprovante`, `StatusDoComprovante`, `Imagem`, `Galeria`, `Avaliar`, `Reavaliar`, `ExcluirAvaliacao` |
| `MensagemTests.cs`    | 11    | RF13, RN12                   | `EnviarMensagem`, `Destinatario`, `FalhaNoEmail`, `MesmaChave` (sem envio duplicado) |
| `SegurancaTests.cs`   | 17    | RNF03, RNF07                 | `DonoDoRecurso`, `ExigirPermissao`, `RespostaDeErro` (erros do banco viram 400/409, nunca 500), `Saude` |

### Integracao (`Banco/`, Postgres real)

| Arquivo                          | Testes | O que cobre |
| -------------------------------- | ------ | ----------- |
| `ControleDeAcessoHttpTests.cs`   | 47     | RNF07 / OWASP A01: a API inteira em memoria, cada rota chamada como sem sessao, token falso, candidato titular, outro candidato, empresa dona e outra empresa (401/403 esperados). Mais SQL injection na busca e erro sem detalhes internos |
| `ConcorrenciaTests.cs`           | 12     | Requisicoes simultaneas: candidatura duplicada, encerramento x candidatura, galeria, avaliacoes, habilidade, e-mail, edicao com dados velhos, rotina em varias instancias, mensagem idempotente, comprovante |
| `Rn07EPrazoTests.cs`             | 8      | RN07 no banco (historico, retirada x aprovacao simultaneas, CHECK de status), vencimento x candidaturas no mesmo instante, RN09 na conta da empresa, RN12 com curriculo restrito, `/api/saude` 200 |
| `FluxosTests.cs`                 | 8      | Criterios de aceite ponta a ponta (curriculo, prazo, paginacao, acesso, mensagem, comprovante) |

## Defeitos encontrados pelos testes

1. **CHECK de remuneracao aceitava faixa incompleta.** Vaga com so `salario_minimo` passava
   no banco (comparacao com NULL num CHECK da "desconhecido"). Corrigido com `IS NOT NULL`
   explicito (migration `CorrigirCheckRemuneracaoVaga`).
2. **Edicao com dados antigos sobrescrevia outra requisicao.** Editar uma vaga regravava a
   empresa inteira (nota e avaliacoes) e um PUT simultaneo podia reabrir uma vaga recem-
   encerrada. Corrigido gravando so as colunas alteradas e com controle de versao (`xmin`).
   Testes: `Edicao_com_dados_velhos_nao_sobrescreve_o_encerramento_da_vaga` e
   `Editar_vaga_nao_regrava_a_nota_da_empresa`.
3. **Nota errada com avaliacoes simultaneas** e **galeria passando de 10 fotos**. Corrigido
   travando a linha da empresa. Testes: `Avaliacoes_simultaneas_deixam_a_nota_igual_a_media_real`
   e `Doze_fotos_ao_mesmo_tempo_na_galeria_param_no_limite_de_dez`. Sem a trava, voltam a falhar.
   Evidencia antes/depois em `evidencias/bug-galeria-e-nota-ANTES.txt` (12 fotos gravadas com
   limite 10; nota 2,00 com media real 2,75) e `evidencias/bug-galeria-e-nota-DEPOIS.txt`.
4. **RN07 nao era cumprida:** cancelar apagava a candidatura e liberava nova inscricao na
   mesma vaga. Corrigido: o cancelamento grava `retirada`/`cancelada` e bloqueia nova
   inscricao. Teste: `RN07_retirada_fica_no_historico_sai_da_selecao_e_bloqueia_nova_inscricao`.
