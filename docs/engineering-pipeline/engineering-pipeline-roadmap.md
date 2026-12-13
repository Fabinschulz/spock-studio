# Roadmap do ciclo de engenharia (EP-*)

> Backlog que fecha as lacunas de [engineering-pipeline-audit.md](engineering-pipeline-audit.md). Cada item é uma entrega
> pequena, testável e reversível, com PR próprio. Reaproveita o backlog `INT-*` de
> [integration-audit](../integration-audit/spock-integration-roadmap.md) quando o item já existe lá.
> Itens marcados **(decisão do dono)** precisam de escolha dela antes de começar.

## 1. Princípios

- **Reutilizar, não duplicar.** O Boot coordena, o Harness governa, o LangGraph só entra onde há estado, ramificação,
  paralelismo ou recuperação, juízes avaliam, Evals validam. Nenhuma abstração nova onde já existe uma.
- **Determinístico primeiro, modelo depois.** Todo cálculo novo roda sem modelo e diz o método; o modelo só acrescenta, e
  nunca vira nota sem método reproduzível.
- **Só leitura antes de escrita.** Operações que escrevem no Jira ou no provedor Git (criar PR, comentar, aprovar) exigem
  decisão do dono, permissão verificada e confirmação explícita por ação. **Merge nunca é automático.**
- **Nada de segredo em log, trilha ou relatório.**
- **Prova real separada de teste com dublê.** Cada item diz o que foi provado com git, SQLite ou navegador reais e o que
  ficou só com dublê.

## 2. Backlog

| ID | Entrega | Lacuna | Tam. | Depende de | Aceitação resumida |
| --- | --- | --- | --- | --- | --- |
| **EP-1** | **Ticket completo.** Conector Jira lê comentários, subtarefas, components, todos os links (com tipo), remote links e **metadados de anexos**; baixa anexos permitidos para a pasta do ambiente (fora do git) com limite de tamanho/tipo; `spock_work_item_context` devolve tudo com origem rastreável. | 2 | M–G | — | Item de teste com comentários, anexos e subtarefas chega íntegro; anexo acima do limite ou tipo proibido é recusado com motivo; nenhum segredo na trilha |
| **EP-2** | **Seleção múltipla de tarefas na UI.** Um, vários, todas, remover; detalhe sem perder a seleção; marca de "já executada/em andamento no Spock"; dependências visíveis; filtro "só minhas". | 4 | M | EP-1 (parcial) | Teste de UI cobre as seis ações; a lista não perde seleção ao expandir |
| **EP-3** | **Planejamento multi-tarefa (motor).** Grafo de dependências, classificação (dependente, relacionada, independente, conflitante, bloqueada), fases derivadas do contexto, estratégia de paralelismo (só com isolamento), plano versionado com histórico. | 4 | G | — | Cenários 8–14 da lista de testes passam; sem fases fixas; conflito sempre vira sequência |
| **EP-4** | **Contexto por tarefa no pedido ao agente.** `focus` = chave do ticket, evidências recuperadas, dependentes e testes (`spock_impact`) e brief do Boot dentro do pedido; `runId` e ticket na entrega de contexto, com **motivo por item omitido**; contexto por papel (planejador, implementador, revisor). | 3 | M | — | O pedido contém o recorte do ticket, não só o resumo; a entrega de contexto lista fontes usadas e omitidas com motivo |
| **EP-5** | **Inteligência de PR (leitura) e guarda de merge.** Commits, diff (patch), checks e comentários de revisão do PR dentro do Spock; guarda real contra `gh pr merge`/push forçado no hook de política. Escrita no provedor **fica fora** até decisão do dono. | 5 | M–G | — | PR de teste mostra diff, checks e comentários; hook bloqueia merge pelo agente |
| **EP-6** | **Métricas e avaliação final reproduzíveis.** Cobertura de requisitos, aderência ao plano, qualidade dos testes, risco residual, confiança: cada uma com valor, método, fonte, evidências e limitações; gates duros configuráveis. | 6 | G | EP-7 (parcial) | Mesmos insumos dão mesmos números; cada indicador cita método e limite; sem nota única |
| **EP-7** | **Estado da tarefa e contrato dos 16 passos.** Entidade de tarefa no motor (id único ligando Boot, run, worktree, revisão, PR e trace), estados persistidos, bloqueio de transição sem a saída exigida, `traceId`, idempotência por ticket. | 1 | G | — | Reiniciar o app retoma a tarefa; passo sem saída não avança; branch/worktree/PR duplicados são recusados |
| **EP-8** | **Pré-checagem de integrações e permissões.** Antes de rodar: Jira (ler, comentários, anexos), Git (acesso, branch, PR), modelo, MCP. Mostra o que falta; não exige o que não é relevante. | 8 | M | — | Cada permissão é testada por chamada real quando houver credencial; sem credencial, "não verificado" |
| **EP-9** | **Handoff para QA.** Detecta frontend alterado **na worktree da tarefa**, sugere telas e jornadas, descobre variáveis de ambiente (só os nomes), prepara ambiente local isolado, reusa plano e contexto da implementação. | 7 | G | EP-7 | Tarefa com mudança de tela abre o QA já preenchido; evidência fica ligada à tarefa |
| **EP-10** | **Interpretação de anexos.** Texto de PDF/documento e leitura de imagem por modelo com visão (OCR quando necessário), sempre associados ao ticket de origem. | 2 | G | EP-1 | Imagem de tela vira lista de componentes e estados com referência ao anexo |
| **EP-11** | **Rejeição, iteração e aprendizado governado.** Motivo da rejeição, replanejamento só das etapas afetadas, histórico preservado; lição proposta → Eval de regressão → versão → promoção controlada. | 9 | G | EP-6, EP-7 | Rejeitar não reinicia tudo; nenhuma regra de produção muda sem Eval |
| **EP-12** | **Operações de PR no provedor.** Criar/atualizar PR, aprovar, pedir mudanças; merge só como ação separada com confirmação. **(decisão do dono)** | 5 | G | EP-5, EP-8 | Cada ação é distinta; aprovar o relatório do Spock nunca aprova o PR |
| **EP-13** | **Tela única do ciclo.** Demandas, Planejamento, Engenharia, Qualidade, PR, QA, Entrega em uma linha do tempo, com o Execution Trace e painéis técnicos recolhíveis. Validar com estudo de UX. | todas | G | EP-2, EP-3, EP-7 | A tela responde às 10 perguntas da visão geral |
| **EP-14** | **Prova real.** Rodada com agente, Jira e GitHub reais em ambiente controlado (INT-00, RW-15, H0-7). | 10 | M | os demais | Relatório com números; classificações rebaixadas ou promovidas com evidência |
| **EP-15** | **Ligar o ciclo.** A tarefa do EP-7 passa a ser criada no pedido e no plano aprovado, alimentada por adaptadores sobre o que o Spock já grava (ticket, contexto, plano, ambiente, revisão, avaliação, PR) e pelo agente (`spock_task_status`/`spock_task_register`, só leitura e progresso); `taskId` vira `traceId`; resumo mínimo na tela de Execução. | todas | M | EP-7 | Pedido aberto a partir da tarefa cria a tarefa do ciclo; passo sem artefato nunca avança; o agente não alcança nenhuma decisão |

## 3. Ondas e isolamento por arquivos

Paralelismo só quando os conjuntos de arquivos não se tocam. Cada sessão trabalha em **worktree própria**, parte do
`master` e abre PR próprio.

| Onda | Itens | Áreas que cada um toca (e que os outros não tocam) |
| --- | --- | --- |
| **1** (em paralelo) | EP-1, EP-3, EP-4, EP-5, EP-6 | EP-1: `Integrations/*`, `WorkItem*`, `Mcp/WorkItemContextTool`. EP-3: pasta nova `Planning/` e contrato próprio. EP-4: `execution/domain/agent-handoff.ts`, `Context/*`, `ContextDeliveryRecord`. EP-5: `GitHubConnector.PullRequests*`, hook de política, UI de PR. EP-6: pasta nova `Quality/Delivery/` |
| **2** | EP-7, EP-8, EP-2, EP-10 | EP-7 é o contrato que as demais consomem; EP-2 precisa do que EP-1 expõe |
| **3** | EP-9, EP-11, EP-12 | Dependem do estado da tarefa e das métricas |
| **4** | EP-13, EP-14 | Consolidação e prova |

Pontos de contato conhecidos entre a onda 1 (resolver no merge, não em paralelo): `ProtocolMethods.cs` (registro de
métodos novos) e `desktop/ui/src/shared/api/engine-client.ts`. Cada sessão acrescenta **só linhas novas** nesses arquivos.

## 4. Documentos entregues por item

| Documento | Dono |
| --- | --- |
| `engineering-pipeline-audit.md` | esta auditoria |
| `task-context-extraction.md` | EP-1 (e EP-10 para anexos) |
| `multi-task-planning-architecture.md` | EP-3 |
| `pull-request-intelligence.md` | EP-5 (e EP-12) |
| `actor-authentication.md` | Ator autenticado por canal (lacuna do EP-11, EP-12 e EP-15) |
| `engineering-quality-gates.md`, `judge-evaluation-strategy.md` | EP-6 |
| `harness-orchestration-architecture.md` | EP-7 (com EP-4 para contexto por papel) |
| `qa-handoff-architecture.md` | EP-9 |
| `controlled-agent-learning.md` | EP-11 |
| `real-proof-report.md` | EP-14 (prova real, anonimizada) |
| `engineering-pipeline-roadmap.md` | este arquivo, atualizado a cada onda |

## 5. Decisões do dono

| # | Decisão | Impacto |
| --- | --- | --- |
| DD-EP-1 | O Spock pode **escrever** no provedor Git (criar PR, aprovar, comentar)? Com qual nível de confirmação? | **Decidida em 2026-12-13: pode.** Padrão: confirmação explícita por ação, na tela; o merge é ação separada, com confirmação própria e nunca automático; aprovar a avaliação do Spock (EP-11) é diferente de aprovar o PR e de mesclar; o nível é configurável por ação no motor, mas só existe `always`. Libera EP-12 |
| DD-EP-2 | O Spock pode baixar anexos do Jira para disco local? Limite de tamanho e tipos? | **Decidido em 2026-12-13: sim.** O limite de 10 MB e os tipos imagem/PDF/texto ficam; não sobem |
| DD-EP-3 | Imagens de ticket podem ir a um modelo com visão de provedor externo? | **Decidido em 2026-12-13: sim**, com o provedor que a pessoa já configurou, só com a confirmação dela e dizendo o que sai do computador. Liberou o EP-10 |
| DD-EP-4 | Estimativa de esforço: só quando houver histórico suficiente, ou nunca? | EP-3 não estima sem dado |
| DD-EP-5 | Modelo independente para o juiz: exigir outro provedor, ou aceitar regra determinística como independência? | EP-6 |

## 6. Andamento

Atualizado em 2026-12-12. Tudo abaixo está no `master`, mas nada foi provado com Jira, GitHub ou agente reais.

| Item | PR | Estado | Limite declarado |
| --- | --- | --- | --- |
| EP-1 ticket completo | #659 | Mergeado | Só transporte falso e disco real; login pela conta Atlassian (MCP) não lê links externos nem baixa anexos; ninguém chama a preparação ainda |
| EP-3 planejamento (motor) | #660 | Mergeado | Índice só simulado nos testes; sem tela; módulo em comum e palavras de migração são palpite marcado como tal |
| EP-4 contexto por tarefa | #657 | Mergeado | O papel revisor não tem chamador; não visto com agente real |
| EP-5 PR (leitura) e guarda de merge | #656 | Mergeado | Hook provado com o script real; conector e tela só com dublê; Cursor e Codex não têm o hook |
| EP-6 métricas e avaliação final | #658 | Mergeado | Sem tela própria (a tela única do ciclo, EP-13, a mostra na etapa Qualidade); não calibrado com tarefas reais; juiz por modelo só como ponto de extensão |
| EP-11 rejeição, iteração e aprendizado governado | PR aberta | Aguardando revisão | Motor e tela provados com disco e git reais e os evals reais do Harness; sem agente real; `actor` agora vem do canal autenticado (ver a linha "Ator autenticado" abaixo); causa por regra, não calibrada; `engineering_lesson` sem eval nunca é promovida; histórico próprio, fora do log de auditoria global; tela só vista em Vitest. Detalhe em [controlled-agent-learning.md](controlled-agent-learning.md) |
| EP-15 ligar o ciclo | PR aberta | Aguardando revisão | Tarefa criada no pedido e no plano aprovado, adaptadores observados e ferramentas MCP de leitura e progresso, `traceId`, resumo na Execução; provado com disco e git reais e Jira/GitHub simulados; **sem agente real; juízes, evals e risco sem produtor; `actor` agora autenticado por canal (limite na linha "Ator autenticado"); sem observação em segundo plano; tela só vista em Vitest**. *(Juízes, evals e risco ganharam produtor no ticket de lacunas, linha abaixo.)* Detalhe em [harness-orchestration-architecture.md](harness-orchestration-architecture.md#ligar-o-ciclo-ep-15) |
| Lacuna: passos do ciclo sem produtor | PR aberta | Aguardando revisão | O Spock passou a registrar como **observado**, de fontes reais que já tem: risco (derivado do pedido), conhecimento e impacto (da entrega de contexto e do índice), mudança (git da branch e da worktree), testes (só quando a revisão rodou testes autorizados), juízes (determinísticos da revisão, DD-EP-5) e evals (diário do Harness, só se validado depois da mudança; senão `TASK_EVAL_NOT_RUN`, "eval não executado", e o método é o `harness.validate` que já existe). Provado com git, revisão, avaliação do EP-6 e evals do Harness reais, até `done` e no caso inverso. **Continuam sem produtor: viabilidade e plano técnico (só o agente declara); `DG-004` não passa para tarefa que vive só na worktree (a revisão de branch não roda testes); `DG-001`/`DG-005` pedem critérios ou o rebaixamento em `spock.yaml`; o eval do Harness é do projeto, não da mudança; sem agente, Jira ou GitHub reais.** Mapa dos 16 passos em [harness-orchestration-architecture.md](harness-orchestration-architecture.md#quem-escreve-cada-passo-mapa-final-depois-do-ticket-de-lacunas-2026-12-13) |
| EP-13 tela única do ciclo | PR aberta | Aguardando revisão | Rota `/ciclo` e `/ciclo/:chave`: sete etapas, estado em texto, evidência com base (observado ou declarado), visão geral multi-tarefa e detalhes técnicos recolhíveis; campo aditivo `feed` na prontidão do motor; **as 10 perguntas foram reconstruídas da auditoria (a lista original não está no repositório); avaliação heurística feita por mim, sem estudo com pessoas; só visto em Vitest; sem agente, Jira ou GitHub reais; juízes, evals e risco ganharam produtor depois (ticket de lacunas), viabilidade e plano técnico seguem sem**. Detalhe em [engineering-cycle-screen.md](engineering-cycle-screen.md) |
| EP-10 interpretação de anexos | PR aberta | Aguardando revisão | Texto, markdown, CSV, JSON, log e PDF com texto lidos pelo motor (leitor de PDF próprio, sem dependência nova, com limites); imagem por modelo com visão só com a confirmação da pessoa e para o provedor que ela viu; leitura rotulada "não é fato verificado", presa ao ticket, ao anexo (hash) e ao modelo, em cache e no contexto da tarefa, no MCP e no ciclo; tela na prévia da tarefa. **Nenhum modelo de visão, Jira ou anexo reais foram usados: a qualidade da leitura e os formatos reais dos provedores não foram provados; sem OCR, DOCX e XLSX; a tela só foi vista em Vitest; a capacidade na pré-checagem e o brief do Boot ficaram para depois.** Detalhe em [task-context-extraction.md](task-context-extraction.md#10-interpretar-o-conteúdo-dos-anexos-ep-10) |
| EP-12 operações de PR no provedor | PR aberta | Aguardando revisão | GitHub apenas; criar, atualizar, comentar, aprovar, pedir alterações e mesclar, a pedido da pessoa, com revisão e confirmação de uso único por ação (merge separado, nunca encadeado); sem método no MCP nem no Boot; credencial só no cabeçalho; trilha sem conteúdo; artefato do PR na tarefa. **Provado só contra um GitHub falso com estado; nada foi provado no GitHub real; tela só vista em Vitest; `actor` agora vem do canal autenticado.** Decisões pendentes: outro nível de confirmação, revisão em linha, outros provedores. Detalhe em [pull-request-intelligence.md](pull-request-intelligence.md#5-operações-de-escrita-no-provedor-ep-12) |
| Ator autenticado (lacuna do `actor`) | PR aberta | Aguardando revisão | Canal derivado pelo motor (credencial por sessão gerada pelo host, `auth` no envelope), papéis `person`/`agent`/`system`, política por método com padrão fechado, `ACTOR_NOT_PERMITTED` auditado sem conteúdo; provado com teste adversarial em memória e com o motor real em outro processo, contratos e fixtures do motor, `ProtocolSweepTests` e testes do host. **Não impede um processo do mesmo usuário que sobe um motor próprio com credencial própria ou edita os arquivos de dados; host e motor reais nunca conversaram de ponta a ponta; UI não vista no app real.** Detalhe em [actor-authentication.md](actor-authentication.md) |
| EP-14 prova real | PR de docs | Feita em 2026-12-13, parcial | Jira e GitHub reais, projeto real, app desktop real: pré-checagem, ticket completo, planejamento, ambiente, sincronização, revisão determinística, leitura, criação em rascunho e comentário de PR (cada um confirmado pela pessoa), preparo do QA e tela do ciclo. **Sem agente real (nada dele chegou ao Spock: 2 de 16 passos), sem modelo (anexos de imagem, juiz e conformidade não exercitados), sem testes nem evals sobre a mudança, sem aprovar, pedir alterações nem mesclar no GitHub real, EP-11 não rodado.** Defeitos: #691 e #692 corrigidos; pré-checagem sem o nível IDE (#707), botão de PR sem escolha de base (#708), tarefa presa à branch do primeiro pedido (#711) e cartões de ambiente contraditórios (#712) corrigidos em PR, sem merge, todos provados só com GitHub, Jira e agente falsos. Detalhe em [real-proof-report.md](real-proof-report.md) |

Pendência de CI no `master`: `ProtocolSweepTests` expira em `context.review` de forma intermitente e o instalador windows-x64
falhou uma vez; investigação em curso.

Onda 2: EP-7, EP-8, EP-2 e EP-10 (DD-EP-3 decidida em 2026-12-13).
