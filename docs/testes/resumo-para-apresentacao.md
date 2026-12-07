# Backend ItaJobs: material para os slides e o relatório de testes

Situação em 30/11/2026. Organizado pelos itens do documento "M3 - Documento final do Projeto - Testes".

## 1. Plano de Testes (estratégia, ferramentas, ambiente)

- **Backend:** API ASP.NET Core (.NET 10) + PostgreSQL 18.
- **Ambiente dos testes:** Windows 11 Pro, máquina com 16 núcleos, PostgreSQL 18 local.
- **Ferramentas:**

  | Tipo | Ferramenta |
  | --- | --- |
  | Unitários | xUnit 2.9 + NSubstitute (simula o banco) |
  | Cobertura | Coverlet + ReportGenerator |
  | Integração | xUnit + Microsoft.AspNetCore.Mvc.Testing (API inteira em memória) + PostgreSQL real |
  | Externos (requisições) | já feitos pela equipe |
  | Carga | gerador de carga próprio (resultados na seção 6) |

- **Escopo testado no backend:** cadastro e login, currículo, vagas (prazo, busca, exclusão), candidaturas, mensagens, comprovante de localização, controle de acesso, concorrência no banco.
- **Fora do escopo automatizado:**
  - integrações externas de verdade (ViaCEP, SMTP, Google), substituídas por versões simuladas nos testes;
  - telas, testadas pelo front e pelos testes E2E.

## 2. Testes unitários e cobertura

| Suíte | Casos | Passaram | Falharam | Cobertura das regras de negócio (Services) |
| --- | --- | --- | --- | --- |
| Unitários | 227 | 227 | 0 | **76,9%** |

- **Exigência do documento:** 60% de cobertura nas regras de negócio. Alcançado: **76,9%**.
- **Escopo da porcentagem:** as camadas de regra de negócio (Services, Models, Utils), inteiras, sem excluir nenhuma classe. Controllers e acesso ao banco ficam com os testes de integração.
- **Evidência para o Drive (pasta "Unitários"):**
  - relatório `docs/testes/cobertura-unitarios/index.html` do repositório backend;
  - print do terminal com o resultado, com data e hora visíveis.
- **Comando para rodar ao vivo** (cerca de 5 segundos, não precisa de banco):
  ```
  dotnet test --filter "Categoria!=Banco"
  ```

## 3. Testes de integração (API ↔ banco)

São 75 testes de integração com PostgreSQL real, em um banco de testes criado e apagado automaticamente. Cenários entre camadas:

1. **API (HTTP) ↔ autenticação ↔ banco:** 47 chamadas de controle de acesso (detalhes na seção 4).
2. **Serviço ↔ banco, concorrência:** 12 cenários com requisições simultâneas. Exemplo: 20 candidaturas iguais ao mesmo tempo gravam só 1.
3. **Serviço ↔ banco, regras:**
   - RN07: histórico da candidatura;
   - vencimento da vaga e candidaturas no mesmo instante;
   - RN09: exclusão da conta da empresa.
4. **Fluxos completos com banco:** excluir e recriar currículo, vaga saindo da busca no vencimento, mensagem, comprovante.

Comando ao vivo de um teste de integração (precisa do Postgres):

```
dotnet test --filter "FullyQualifiedName~ControleDeAcessoHttpTests"
```

## 4. Testes de segurança (OWASP Top 10)

| Risco OWASP | Como foi testado | Resultado |
| --- | --- | --- |
| A01 Controle de acesso | 47 chamadas à API inteira, como: sem sessão, token falso, candidato titular, outro candidato, empresa dona e outra empresa. Cobre publicar, editar e excluir vaga, ver inscritos, candidatar em nome de outro, ler e baixar currículo, mensagem e comprovante. | Todas responderam o esperado (401/403) |
| A03 Injeção (SQL) | Busca de vagas com `' OR 1=1 --`, `'; DROP TABLE vaga; --` e `UNION SELECT senha_hash...` | 0 resultados e tabela intacta (consultas parametrizadas) |
| A03 Injeção (XSS) | Links de portfólio, site e LinkedIn com `javascript:` e `data:` | Recusados com 400 |
| A07 Autenticação | Senha errada e e-mail inexistente têm a mesma mensagem; limite de 5 tentativas por minuto (429); token de recuperação guardado só como hash, uso único | OK |
| A02 Dados sensíveis | Senhas com hash PBKDF2 e sal (testado); erro de banco nunca devolve detalhes internos (testado) | OK |

Defeitos e correções de segurança e consistência: ver a seção 7.

## 5. Novidades do backend nesta entrega

Pendências do plano consolidado de backend implementadas hoje:

- **RN07 (uma candidatura por vaga):** cancelar não apaga mais.
  - O candidato desistir grava "retirada"; a empresa cancelar grava "cancelada".
  - A candidatura fica no histórico, sai da lista de interessados e uma nova inscrição na mesma vaga é recusada.
- **RN09 na conta da empresa:** a empresa não exclui a conta enquanto tiver vaga no prazo.
- **Concorrência entre vencimento e candidatura:** testada. Nenhuma candidatura entra depois do prazo, mesmo com a rotina de encerramento rodando ao mesmo tempo.
- **RNF03 (disponibilidade):** nova rota `GET /api/saude` para o monitor externo. Responde 200 com a API e o banco no ar, e 503 se o banco cair.
- **RNF07 (controle de acesso):** verificado por teste integrado (seção 4).

Implementadas antes, no mesmo plano:

- prazo e vencimento de vagas (RN08/RN09);
- visibilidade do currículo e registro de acessos (RN13/US13);
- mensagem da empresa ao candidato (RF13/RN12);
- comprovante de localização (RN11);
- correções de concorrência no banco.

## 6. Performance e carga (30/11/2026, máquina local)

Ferramenta própria em `tests/Itajobs-Carga` (sem instalar nada). Cada usuário virtual repete, sem pausa, ações sorteadas com o peso do uso típico: buscar vagas, filtrar, abrir vaga, ver sessão, ver currículo, ver candidaturas e login. Relatório com gráficos em `docs/testes/carga/index.html`.

| Usuários simultâneos | Requisições | Vazão (req/s) | Médio | p95 | p99 | Erros |
| --- | --- | --- | --- | --- | --- | --- |
| 50 | 34.645 | 1.726 | 28 ms | 85 ms | 226 ms | 0% |
| 100 | 34.429 | 1.707 | 57 ms | 130 ms | 291 ms | 0% |
| 200 | 35.895 | 1.777 | 109 ms | 184 ms | 410 ms | 0% |
| 500 | 36.634 | 1.805 | 268 ms | 400 ms | 563 ms | 0% |
| 1000 | 36.749 | 1.789 | 538 ms | 815 ms | 930 ms | 0% |

- **Ponto de degradação:** 1000 usuários simultâneos, com o p95 subindo de 85 ms para 815 ms. Mesmo assim, nenhum erro.
- **Vazão:** estabiliza em cerca de 1.800 requisições por segundo. A partir daí, mais usuários só aumentam a fila e o tempo de resposta.
- **Gargalo (análise):** o login. Ele calcula o hash PBKDF2 da senha, que é lento de propósito para dificultar força bruta. Prova: rodando o mesmo teste **sem o login**, que é só 5% das requisições, a vazão **dobra**, de cerca de 1.800 para cerca de 3.900 req/s. O p95 com 200 usuários cai de 184 ms para 79 ms. É um custo aceito em troca de segurança.
- **RNF02 (resposta em até 5 s):** atendido até 1000 usuários simultâneos (p95 de 0,8 s).
- **RNF05 (500 usuários simultâneos):** atendido, com 0% de erro e p95 de 400 ms.

Ressalvas para o relatório:
- API, banco e gerador de carga rodaram na mesma máquina, então o gerador disputa CPU com a API.
- O plano pede repetir a medição em homologação.

## 7. Defeitos encontrados pelos testes e correções

Para o slide "mostrar um bug encontrado pelos testes":

1. **Vaga com faixa salarial incompleta aceita pelo banco.**
   - Causa: no PostgreSQL, uma comparação com NULL numa regra CHECK dá "desconhecido" e a linha passa.
   - Correção: `IS NOT NULL` explícito, em uma migration.
2. **Edição com dados antigos sobrescrevia outra pessoa.** Editar uma vaga regravava a empresa inteira, inclusive a nota, e podia reabrir uma vaga recém-encerrada.
   - Correção: gravar só as colunas alteradas e usar controle de versão (`xmin`).
3. **Avaliações simultâneas deixavam a nota errada; galeria passava de 10 fotos.**
   - Correção: travar a linha da empresa no banco.
   - Prova: sem a trava, os testes voltam a falhar.
4. **RN07 não era cumprida.** Cancelar apagava a candidatura e liberava uma nova inscrição.
   - Correção: guardar o histórico, com o status "retirada" ou "cancelada".

## 8. Casos de teste do backend prontos para a planilha

| ID | Requisito | Tipo | Entrada | Resultado esperado | Status | Evidência (teste automatizado) |
| --- | --- | --- | --- | --- | --- | --- |
| CT-B01 | RF09/RN08 | Valor-limite | prazoDias = 0 | 400 | Passou | `VagaPrazoTests.PrazoDias_zero_negativo_ou_acima_de_90_e_recusado` |
| CT-B02 | RF09/RN08 | Valor-limite | prazoDias = 90 / 91 | 201 / 400 | Passou | `VagaPrazoTests.PrazoDias_de_1_a_90_e_aceito` e `PrazoDias_zero_negativo_ou_acima_de_90_e_recusado` |
| CT-B03 | RN08 | Funcional | Candidatura no instante exato do vencimento | Recusada | Passou | `CandidaturaPrazoTests.Candidatura_no_instante_do_vencimento_e_recusada_mesmo_por_acesso_direto` |
| CT-B04 | RN09 | Negativo | Excluir vaga antes do prazo | 409 | Passou | `VagaPrazoTests.Excluir_antes_do_vencimento_e_recusado_com_409` |
| CT-B05 | RN09 | Negativo | Excluir conta da empresa com vaga no prazo | 409 | Passou | `CadastroTests.RN09_conta_com_vaga_no_prazo_nao_e_excluida` |
| CT-B06 | RN07 | Negativo | Candidatar de novo após desistir | 409, histórico mantido | Passou | `Rn07EPrazoTests.RN07_retirada_fica_no_historico_sai_da_selecao_e_bloqueia_nova_inscricao` |
| CT-B07 | RN07 | Concorrência | 20 candidaturas iguais ao mesmo tempo | 1 gravada, 19 recusadas | Passou | `ConcorrenciaTests.Vinte_candidaturas_iguais_ao_mesmo_tempo_gravam_uma_so` |
| CT-B08 | RN05 | Negativo | Candidato sem currículo se candidata | 400 | Passou | `CandidaturaPrazoTests.Candidato_sem_curriculo_nao_se_candidata` |
| CT-B09 | RN10 | Negativo | E-mail já usado por uma empresa no cadastro de candidato | 409 | Passou | `CadastroTests.Email_ja_usado_por_uma_empresa_e_409_para_o_candidato` |
| CT-B10 | RF01 | Negativo | CPF com dígito errado / repetido | 400 | Passou | `CadastroTests.Cpf_invalido_e_400` |
| CT-B11 | RN11 | Negativo | CEP de Florianópolis | 400 | Passou | `CadastroTests.Cep_de_outra_cidade_e_recusado` |
| CT-B12 | RN13 | Segurança | Empresa baixa foto de currículo restrito pela URL direta | 404 | Passou | teste externo + `CurriculoVisibilidadeTests.Empresa_le_so_curriculo_publico` |
| CT-B13 | RN12/RF13 | Funcional | Empresa envia mensagem a candidato sem currículo e sem candidatura | 201, mensagem registrada | Passou | `MensagemServiceTests.Empresa_envia_para_candidato_sem_curriculo_e_sem_candidatura` |
| CT-B14 | RF03 | Segurança | Senha errada x e-mail inexistente | Mesma mensagem, 401 | Passou | `AuthServiceTests.Senha_errada_e_401_com_a_mesma_mensagem_de_email_inexistente` |
| CT-B15 | RNF07 | Segurança | Outra empresa vê inscritos da vaga | 403 | Passou | `ControleDeAcessoHttpTests.Acesso` |
| CT-B16 | Segurança | Segurança | SQL injection na busca de vagas | 200, 0 resultados, tabela intacta | Passou | `ControleDeAcessoHttpTests.SQL_injection_na_busca_nao_vaza_nem_quebra` |
| CT-B17 | Segurança | Segurança | Portfólio `javascript:alert(1)` | 400 | Passou | `RegrasAuxiliaresTests.Link_sem_http_e_recusado_contra_xss` |
| CT-B18 | RNF03 | Integração | `GET /api/saude` com banco no ar / fora | 200 / 503 | Passou | `Rn07EPrazoTests.RNF03_saude_responde_200_com_o_banco_no_ar` e `SaudeTests` |

## 9. Pendências do plano que dependem da equipe ou do ambiente (para "melhorias futuras")

- **Homologação (TS07):** subir API e banco de homologação e repetir lá as medições de RNF02 e RNF05. Até agora as medições foram locais.
- **RNF03:** configurar um monitor externo chamando `/api/saude` e juntar o histórico do mês para comprovar pelo menos 95% de disponibilidade.
- **RNF04:** conferir HTTPS e o cookie de sessão no ambiente publicado.
- **Notificações automáticas (TS06) e recomendação de vagas:** a equipe precisa definir eventos e critérios antes de implementar.
- **Decisões tomadas no backend que a equipe pode rever:**
  - quem desistiu de uma vaga continua podendo avaliar a empresa;
  - a conta da empresa fica bloqueada para exclusão até a última vaga vencer;
  - a aprovação do comprovante ainda é feita direto no banco, porque não existe perfil de administrador.

## 10. Uso de IA (item obrigatório do relatório final)

Claude Code (Anthropic, modelo Claude Opus) foi usado no backend para:

- implementar as pendências do plano consolidado;
- escrever os testes unitários e de integração e gerar o relatório de cobertura;
- investigar e corrigir os defeitos de concorrência.

O código foi revisado e executado pela equipe. Todos os resultados vêm da execução real dos testes.
