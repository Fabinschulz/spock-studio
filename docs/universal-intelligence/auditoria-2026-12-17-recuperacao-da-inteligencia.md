# Recuperação da inteligência operacional e bloqueantes (2026-12-17)

Base: `master` 8f12e0e4. Complementa [auditoria-2026-12-17-plataforma.md](auditoria-2026-12-17-plataforma.md) (matriz de capacidades da mesma data) e
registra a decisão em [ADR-0021](../architecture/adr/0021-contexto-do-trabalho-e-bloqueantes.md). Método: leitura do caminho Home → conversa/Boot →
catálogo → leitura, e depois reprodução da falha com testes antes de mudar o código. Nada aqui foi visto no app instalado, com modelo real, com GitHub
real ou com Jira real; o que foi executado está em "O que foi provado".

## Por que o Spock dizia "Não encontrei uma capacidade…"

| # | Causa | Prova | Correção |
|---|---|---|---|
| 1 | O reconhecedor do Boot casa palavra inteira, sem radical. O catálogo tinha "bloqueios" e "bloqueados", não "bloqueantes", "pendências" nem "impedindo". | Teste `O_reconhecedor_entende_a_pergunta_sobre_bloqueantes_e_contexto` (8 frases) só podia passar com a ficha nova | Ficha nova com radicais (`bloquea*`, `pendencia*`, `impedir*`…) e pesos |
| 2 | Nenhuma capacidade lia branch, PR, tarefa e documentos juntos. `management.risks` exige Jira. | `CapabilityCatalog.cs` antes da mudança | `engineering.work_context` e `engineering.blockers`, sem exigir Jira |
| 3 | Cada leitor redescobria branch e PR por conta própria, sem origem nem data. | Três leitores com a própria heurística | `WorkContextService`, um contexto tipado com origem, data e confiança |
| 4 | `ChatTools.MaxTools` era 32; `ConversationTools.Offer` parava no teto sem avisar, então a ficha nova podia nem chegar ao modelo. | Teste `A_conversa_oferece_contexto_e_bloqueantes_sem_cortar_nenhuma_ferramenta_por_teto` | Teto 48; o teste falha se uma ficha de leitura for cortada |
| 5 | A lista do Jira na Home não é automática: vem do atalho "Listar tarefas" ou de o modelo/Boot ler `management.open_items`. | Leitura de `TaskListOffer` e `home-page.tsx` | Nenhuma mudança necessária; o contexto do trabalho só lê Jira/GitHub **sincronizados** e só procura tarefa pela chave no nome da branch ou da PR |

## Matriz de rastreabilidade (o que roda na pergunta de bloqueantes)

"Executado" quer dizer: aparece no código que atende a pergunta e foi exercitado por teste. Existir como classe não conta.

| Componente | Na pergunta de bloqueantes | Evidência | Limite |
|---|---|---|---|
| Boot / Capability Registry | Sim: a ficha `engineering.blockers` é escolhida pelo léxico, com permissão e plano | `BlockerInvestigationTests` (reconhecimento, protocolo) | Léxico, não semântico; o estágio de modelo do Boot é opcional |
| Conversa com ferramentas (ADR-0020) | Sim: o modelo recebe `engineering.blockers` e `engineering.work_context` e é instruído a chamá-las antes de perguntar | Teste de oferta; prompt em `ConversationTurnService.cs` | Provada com provedor roteirizado, nunca com modelo real |
| Context Engine (git, PR, tarefa, fontes) | Sim | `WorkContextService`; cenários A, B, C | PR e tarefa da última sincronização, não ao vivo |
| RAG / busca lexical | Não: a investigação lê arquivos de texto por palavra-chave. A busca do índice continua disponível à conversa (`engineering.knowledge_search`), mas não é parte da investigação | `BlockerDocumentScanner` | Busca semântica segue sendo stub (auditoria da plataforma) |
| Harness | Parcial: os resultados de evals do Harness viram risco ou validação não executada; sem rodada, aparece só como fonte "indisponível" | `FromHarness` no investigador; golden mostra `harness: unavailable` | Não executa evals: só lê o que já rodou |
| LangGraph, agentes, Judges | **Não.** Só entram por handoff; `quality.review_changes` está excluído da conversa por `ProtocolDeadlines` | Auditoria da plataforma | Fora do escopo desta entrega; ver "Próximas melhorias" |
| Skills | Não usadas | — | — |
| MCP | Não alterado. As duas leituras novas ficam disponíveis ao motor, não foram expostas como ferramentas MCP | `Program.cs` | Expor ao MCP é decisão separada |
| Project Brain | Não | — | — |

## Antes e depois

Antes: pergunta → Boot (`NoMatch`, "Não encontrei uma capacidade…") ou modelo sem ferramenta de leitura → resposta genérica ou pedido de Jira.

Depois: pergunta → conversa (modelo chama `engineering.blockers`) ou Boot (ficha direta) → `BlockerInvestigator` → `WorkContextService`
(git + sincronização) + `BlockerDocumentScanner` + PR + tarefa + Harness → `BlockerReport` → matriz na Home (`BlockersOffer`) com itens,
evidência, fontes consultadas e limitações.

## O que foi acrescentado

- Backend: `runtime/Mariliz.Application/WorkContext/` (`WorkContextModels`, `WorkContextService`, `BlockerModels`, `BlockerDocumentScanner`,
  `BlockerInvestigator`), `WorkContextRequestHandler`, `WorkContextSummaries`, métodos `engineering.work_context` e `engineering.blockers`
  (papel `open`, só leitura), duas fichas `Direct` no catálogo, teto de ferramentas 32 → 48.
- Interface: `features/work-blockers` (matriz, oferta com carregamento/erro, hook, rótulos); a Home mostra a matriz quando o turno ou o Boot
  usou `engineering.blockers`.
- Categorias: bloqueio confirmado, dependência pendente, risco identificado, validação não executada, informação insuficiente. Cada item
  carrega origem, trecho, lugar (arquivo:linha, PR, check, tarefa), estado, impacto e próxima ação.
- Regras de honestidade: hipótese nunca vira fato (`inferred` vs `confirmed`); negação e item resolvido ("sem bloqueios", "desbloqueado",
  `[x]`) não contam; sem achados, o relatório diz quais fontes leu e quais não conseguiu ler.

## Cenários de aceite

| Cenário | Resultado | Onde |
|---|---|---|
| A. PR com bloqueio documentado | **Passa**: documento, revisão com mudanças pedidas, check falho e dependência de tarefa viram itens, com relação "trabalho atual" | `BlockerInvestigationTests` |
| B. Branch principal | **Passa**: investiga o projeto, sem inventar PR (`PULL_REQUEST_NOT_SYNCED` só em branch de trabalho) | idem |
| C. Sem Jira | **Passa**: o relatório sai só com git e documentos e marca a fonte como `not_linked` | idem |
| D. Com Jira | **Parcial**: o teste usa a fonte de tarefas sincronizada (provedor falso, `BlockedBy`, status, labels). Não há teste contra o Jira real | idem |
| E. Pergunta técnica simples | **Parcial, agora com teste**: com Jira vinculado e oferecido, um turno de pergunta técnica e um de repositório/PR (`work_context` e `blockers`) não geram nenhuma chamada de rede, e a regra "não consulte tarefas do Jira" está no que o modelo lê. A escolha da ferramenta é do modelo (roteirizado no teste) e não foi medida com modelo real | `ConversationTurnTests` |
| F. Falhas de integração diferenciadas | **Passa, no motor**: credencial recusada, sem permissão, limite e provedor fora do ar são provocados pelo caminho real (resposta HTTP, teste da conexão, fatos do Boot) e cada um aparece no relatório com texto próprio, sem texto do provedor e sem virar bloqueio; o sincronizado continua com a data. Fonte não vinculada e fonte sem dado também são testadas e distintas. "Credencial vencida" (OAuth) divide o motivo com "recusada" e só difere no que fazer (testado em `ConnectionHealthTests`). Achado e corrigido: duas fontes com falha geravam itens com o mesmo id | `BlockerInvestigationTests` |
| G. Rastreabilidade | **Parcial**: o turno já grava as leituras feitas com a resposta, e a matriz mostra as fontes consultadas. Não há tela nova de execução | `Fontes consultadas` na matriz |

## O que foi provado

- `BlockerInvestigationTests`: 12 métodos, 19 casos passando (cenários A, B, C, sem bloqueios, PR não sincronizada, sincronização velha, pasta sem
  repositório, 8 frases naturais, `open_items` versus `blockers`, oferta sem corte, resultado de protocolo, formato do golden). O golden
  `contracts/fixtures/golden/engineering-blockers.json` normaliza hash, data de commit e id de conexão, e foi conferido estável sem a variável
  de regeneração.
- Interface: `blockers-matrix.test.tsx` (7) lê o golden com o Zod real, confere colunas, categorias, totais, evidência, fontes, estado vazio e
  acessibilidade. Vitest completo: 388 arquivos, 4016 testes passando; `tsc`, ESLint e Prettier limpos nos arquivos tocados.
- Suíte do motor (`Mariliz.Application.Tests`): a primeira passada completa deu 6581 passando e 4 falhando, todas pela mudança (papel dos dois
  métodos novos não declarado em `MethodRoles`; teto de vigia de tokens da lista do catálogo, 1802 contra 1800; golden do catálogo e do projeto do
  Boot). Corrigidas deliberadamente: papéis declarados como `open`, teto de vigia 1800 → 1900 (o limite real do estágio é 3500) e goldens
  regenerados por `MARILIZ_UPDATE_GOLDEN=1`, com diff conferido (56 linhas de ficha nova e a contagem "57 capacidades").
- Não provado: app instalado, modelo real, GitHub e Jira reais, Rust (`cargo`) para a lista de métodos do host, suítes de integração do
  runtime.

## Limitações

- Documentos: leitura por palavra-chave (`bloqueado`, `aguardando`, `pendente de`, `depende de`); pendência escrita de outro jeito não aparece.
- PR e tarefa vêm da última sincronização; uma PR sem sincronização não é achada, e o relatório diz isso em vez de calar.
- Comentários de revisão não resolvidos não entram como item, e o relatório de uma PR diz isso. A sincronização guarda só a contagem
  (`review_comments`); o estado "resolvido" de uma conversa só existe no GraphQL do GitHub (`reviewThreads`).
- A tarefa só é ligada pela chave no nome da branch ou no título da PR; nunca por palpite.
- O limite de 400 arquivos, 200 KB cada e 120 sinais pode deixar documentos de fora em repositórios grandes; o relatório registra o corte.

## Próximas melhorias

1. ~~Mensagem de `NoMatch` do Boot~~ — feito depois desta auditoria: `IntentRecognizer.NoMatchMessage` diz que as palavras não bateram (e que isso não
   prova que o Spock não faça), nomeia as fichas mais próximas quando há e nunca afirma que a capacidade não existe. Testado no motor; não visto no app.
2. Comentários de revisão pendentes como item da matriz: **não feito, por falta de dado.** Pede ler `reviewThreads` pelo GraphQL (autor, trecho,
   `isResolved`, link) na sincronização e guardar texto de terceiros, hoje evitado de propósito; é decisão do dono, não ajuste pequeno. Enquanto isso o
   relatório diz que os comentários não são lidos.
3. ~~Teste de cada motivo de falha de integração (F) e de pergunta técnica simples sem chamar Jira (E)~~ — feito (ver cenários); a medida com modelo real segue aberta.
4. Decidir se `engineering.blockers` vira ferramenta MCP (decisão do dono).
5. Levar agentes, Judges e LangGraph à conversa só quando houver prazo compatível; hoje `quality.review_changes` é excluído por prazo.
6. Limpeza de código morto da auditoria da plataforma (`ReviewScoring`, `brain-test-data.ts`, avaliação duplicada do Agent Framework): não
   iniciada nesta rodada, porque exige prova de ausência de uso (DI, reflexão, extensão) e não é pré-requisito da correção.
