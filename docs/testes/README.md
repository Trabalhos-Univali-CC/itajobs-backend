# Testes automatizados do backend (xUnit + Coverlet)

Atende ao item "Unitarios" do documento de testes (cobertura de pelo menos 60% nas regras
de negocio, codigo no repositorio, relatorio de cobertura) e da suporte aos itens
"Integracao" e "Seguranca" (controle de acesso, SQL injection, XSS).

## Resultado (30/11/2026)

| Suite                                          | Testes | Passaram | Falharam | Cobertura de linhas* | Cobertura de ramos* |
| ---------------------------------------------- | ------ | -------- | -------- | -------------------- | ------------------- |
| Unitarios (`Unidade/`)                         | 223    | 223      | 0        | **90,2 %**           | 82,8 %              |
| Unitarios + integracao (`Unidade/` + `Banco/`) | 298    | 298      | 0        | 93,9 %               | 87,1 %              |

\* Escopo da porcentagem: as camadas das regras de negocio, inteiras e sem excluir nenhuma
classe: `Services`, `Models` e `Utils`. Controllers, Repositories e Migrations sao a camada
HTTP e o acesso ao banco; ficam com os testes de integracao (`Banco/`) e os testes externos
de requisicao.

Relatorios (ReportGenerator a partir do Coverlet):

- `docs/testes/cobertura-unitarios/index.html`: so os testes unitarios (a evidencia pedida).
- `docs/testes/cobertura-completa/index.html`: unitarios + integracao com o Postgres.

## Como rodar

Na pasta `itajobs-backend`:

```bash
dotnet test --filter "Categoria!=Banco"     # so os unitarios, sem banco (rodar ao vivo, ~5 s)
dotnet test                                 # tudo, inclusive integracao com o Postgres (~15 s)
pwsh tests/cobertura.ps1                    # unitarios + relatorio de cobertura
pwsh tests/cobertura.ps1 -Completo          # tudo + relatorio de cobertura
```

Ferramentas: xUnit 2.9, NSubstitute (repositorios simulados), Microsoft.AspNetCore.Mvc.Testing
(API inteira em memoria), Coverlet (cobertura), ReportGenerator 5.6 (relatorio; ferramenta
local do repositorio, `dotnet tool restore`). Ambiente: .NET 10, Windows 11, PostgreSQL 18.

Os testes de `Banco/` criam um banco separado (`itajobs_testes`), aplicam as migrations e
apagam tudo no final. O banco de desenvolvimento nao e tocado.

## O que cada arquivo testa

### Unitarios (`Unidade/`)

| Arquivo                                     | Testes | Requisitos         | O que cobre |
| ------------------------------------------- | ------ | ------------------ | ----------- |
| `CadastroTests.cs`                          | 27     | RF01, RF02, RN10, RN09 | CPF e CNPJ (validos, digito errado, repetidos), e-mail unico entre candidato e empresa, CEP so de Itajai, senha em hash, site/LinkedIn, exclusao da conta da empresa so apos o prazo das vagas |
| `AuthServiceTests.cs`                       | 24     | RF03               | Login (senha errada e e-mail inexistente com a mesma mensagem), troca de senha, recuperacao por e-mail (token so em hash, link de uso unico), login e vinculo com Google |
| `CurriculoItensTests.cs`                    | 27     | RF04               | Experiencia, formacao e curso (datas no futuro, fim antes do inicio), habilidade e idioma repetidos, projeto, PDF e foto (tipo pelo conteudo, limite de tamanho) |
| `CurriculoVisibilidadeTests.cs`             | 16     | RF04, RF12, RN06, RN13 | Exclusao e recriacao do curriculo, visibilidade publico/restrito, registro de acesso das empresas, `idCurriculo` escondido da empresa |
| `VagaPrazoTests.cs`                         | 24     | RF05, RF09, RF10, RN08, RN09 | Prazo 1 a 90 dias (valores-limite 0, 1, 90, 91), vencimento no instante exato, reabrir vencida, excluir antes/depois do prazo, busca publica x painel |
| `VagaRegrasTests.cs`                        | 19     | RF06, RF09, RN02   | Remuneracao (a combinar, fixa, faixa e combinacoes invalidas), palavras-chave, bairro padrao, transferencia de empresa, filtros |
| `CandidaturaPrazoTests.cs`                  | 7      | RF07, RF08, RN05   | Candidatura em vaga aberta, fechada, vencida, duplicada, sem curriculo |
| `Rn07CandidaturaTests.cs`                   | 15     | RN07               | Retirada/cancelamento sem apagar, nova inscricao bloqueada, interessados x historico, status de candidatura encerrada |
| `MensagemServiceTests.cs`                   | 9      | RF13, RN12         | Envio sem candidatura e sem curriculo, falha de entrega registrada, idempotencia |
| `ComprovanteTests.cs`                       | 6      | RF02, RN11         | PDF/JPG/PNG pelo conteudo, tamanho, empresa inexistente |
| `EmpresaImagemEAvaliacaoTests.cs`           | 13     | Perfil e avaliacao | Logo, banner, galeria (limite de 10), avaliacao so de quem se candidatou, nota media |
| `RegrasAuxiliaresTests.cs`                  | 26     | RNF04, seguranca   | Links sem `javascript:` (XSS), hash de senha, token JWT, permissoes, nomes de arquivo, rotina de encerramento |
| `RegraNegocioFilterTests.cs`                | 9      | Erros da API       | Erros do banco (unico, FK, CHECK, concorrencia) viram 400/409, nunca 500 |
| `SaudeTests.cs` (em `Rn07CandidaturaTests.cs`) | 1   | RNF03              | `/api/saude` responde 503 sem o banco |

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
4. **RN07 nao era cumprida:** cancelar apagava a candidatura e liberava nova inscricao na
   mesma vaga. Corrigido: o cancelamento grava `retirada`/`cancelada` e bloqueia nova
   inscricao. Teste: `RN07_retirada_fica_no_historico_sai_da_selecao_e_bloqueia_nova_inscricao`.
