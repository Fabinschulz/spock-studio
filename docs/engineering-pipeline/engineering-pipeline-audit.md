# Auditoria do ciclo de engenharia do Spock (tarefa até PR)

> Fase 0 da evolução "Engenharia autônoma e inteligente". Base: commit `e39873b7` (master, 2026-12-12). Somente leitura:
> nenhum código de produção foi alterado. Parte das conclusões já existia em [docs/integration-audit](../integration-audit/README.md)
> (2026-12-10, commit `4c61e7a1`, focada em agentes externos). Este documento **atualiza** aquele diagnóstico (89 commits
> depois), cobre o que ele não cobria (seleção de tarefas, multi-tarefa, PR, QA) e liga cada lacuna a uma entrega em
> [engineering-pipeline-roadmap.md](engineering-pipeline-roadmap.md).

## 1. Resposta curta

O Spock hoje **prepara** e **confere**, mas não **conduz**. O ciclo real de uma tarefa tem três partes sem dono comum:

1. **Análise** (Spock): workflow LangGraph de 10 nós quase lineares gera contexto, plano e impacto e só propõe gravar um
   registro de decisão. Sem modelo configurado, o plano é de 2 a 4 passos fixos e o impacto é o nome da stack.
2. **Implementação** (agente externo): a pessoa prepara uma worktree; o host digita `claude "Leia ../pedido-ao-agente.md"`
   num terminal; o agente implementa, testa e abre o PR **seguindo um texto** que o próprio código admite que o Spock "não
   consegue obrigar" (`agent-handoff.ts`, `buildAgentPrompt`). O Spock não vê o que o agente faz.
3. **Conferência** (Spock, depois): lê o PR já sincronizado e as revisões gravadas; a pessoa vai à tela Qualidade.

Não existe orquestrador por ticket, estado de tarefa persistido no motor, bloqueio de transição, multi-tarefa, paralelismo,
operação de PR (criar, comentar, aprovar, merge), pré-checagem de permissões nem ponte entre implementação e QA.

## 2. Legenda e método

**A** funcional · **B** parcial · **C** existe, mas o ciclo da tarefa não usa · **D** só interface/definição ·
**E** depende de configuração · **F** não existe. Um recurso só conta como integrado se tem caminho de chamada real no ciclo
(não basta o nome aparecer). Quatro leituras paralelas do código (inteligência, orquestração, qualidade, integrações) e
verificação dos chamadores e dos testes (real × dublê). Onde o doc e o código divergem, vale o código.

## 3. Mapa por capacidade

### 3.1 Inteligência e contexto

| Capacidade | Status | Fato verificado | Participa do ciclo? |
| --- | --- | --- | --- |
| Universal Boot (`Boot/`, `spock_boot`) | A na UI, C no agente | 53 fichas. Na UI escolhe a tarefa. `spock_boot` devolve `brief` (tipo, risco, plano mínimo) | O prompt do agente **não** cita `spock_boot` |
| Project Brain (registro, decisões, `spock_knowledge_propose`) | B | Conhecimento aprovado entra na busca e no pacote `development` (máx. 5 itens). Lições aprendidas: F | Indireto |
| Context Engine (`Context/`) | B | 7 intenções, orçamento, cache. `focus` aceita arquivo, pasta ou **chave de ticket** | Um ponto (`ContextPackageFacts`), **sem `focus`**, 12 fatos/5.000 caracteres |
| RAG e busca lexical (`retrieval.py`) | A (E: índice) | FTS5 BM25 + símbolos + RRF; por pedido, não dump do projeto | Workflow sim; **os trechos não vão ao agente** |
| Busca semântica/vetor | F no produto | Só PoC fora do produto; decisão de 2026-12-06 de não construir | Ninguém (`EMBEDDINGS_NOT_READY` em toda run) |
| Mapa estrutural (`structure.py`, `graph.py`) | B | C#, TS/JS, Python, Java/Kotlin; demais como texto. Reforço de vizinhos desligado | Só o par teste/arquivo |
| Impacto (`spock_impact`, `Analysis/`) | C (`spock_impact`), B (workflow) | Existe em três formas, nenhuma obrigatória | Só como passo opcional do brief |
| Histórico/memória | C (histórico), F (lições) | `memory/execution.py` é só o checkpoint do LangGraph, não histórico | `History` só com `focus` em arquivo |
| Descoberta de repositório | A (E: GitHub/`gh`) | Resolve repo, base e worktree; confere índice por commit | Antes do agente; nunca visto com GitHub real (RW-15) |

### 3.2 Orquestração e engenharia

| Capacidade | Status | Fato verificado |
| --- | --- | --- |
| Harness (plan/apply/review) | A, **mas é gerador de configuração do projeto**, não orquestrador | Grava CLAUDE.md/AGENTS.md, rules, skills, 3 subagentes, hooks e MCP. Não roda por ticket |
| Harness State | B | Estado = lock de componentes. **Estado da tarefa não existe** |
| Agentes e subagentes | B / C | `intelligence/agents/*` são funções sobre o modelo (sem registro, delegação ou paralelismo). 3 subagentes só no Claude Code |
| Skills | A (geração) / C (uso) | Markdown estático; a IDE decide se usa |
| Workflows e LangGraph | A, escopo estreito | 2 grafos; checkpoint SQLite só para a pausa de aprovação; sem `Send`/paralelismo |
| ModelBroker | E | Proxy com teto por execução; modelo por finalidade (assistente/juiz/workflow/boot), não por passo ou ticket. Nunca testado com LLM real |
| Capability Registry (`Boot/CapabilityCatalog.cs`) | A (Boot) / C | `Registry/` é outra coisa (conhecimento) |
| Sessões, checkpoints, recuperação | B | Recupera análise pausada, Boot e worktree. Não recupera a implementação nem a sessão do agente |
| TaskEnvironments (worktree) | A | Idempotente por pasta/branch; `git` real nos testes. Sem dedupe por ticket (título diferente gera outra branch) |
| Multi-tarefa, paralelismo, conflito | F | Nenhum código (BP-23 pendente) |
| Concorrência | B | 1 preparo por vez (gate estático); 1 run não terminal por projeto. Trava de instância única do motor não confirmada |

### 3.3 Qualidade e governança

| Capacidade | Status | Fato verificado |
| --- | --- | --- |
| Juiz do workflow (`judge.py`) | B + E | Julga plano e impacto do próprio Spock, nunca o código. Independência só de contexto, não de modelo |
| Juízes da revisão (`ReviewJudges.cs`) | B | Agregam achados `QR-*` do diff, determinísticos. Requisitos, Modelo e Execução ficam `not_run` até serem pedidos |
| Revisão por modelo, requisitos, conformidade | E + C | Só pela tela e com modelo; o MCP não usa |
| `ModelJudgeCheck` (eval do Harness) | D | Devolve sempre `NotRun` (INT-18) |
| Evals | C | Medem busca, revisão histórica e arquitetura; nenhum mede a implementação de uma tarefa |
| Testes e build | E + C | Só pela tela, com autorização (INT-09 sem ferramenta MCP) |
| Segurança e SCA | C | Só pela tela; o agente só alcança QR-SEC-001/003/006 |
| Proveniência | B | Forte para o juiz do workflow; **autoria do código do agente não é registrada** |
| Observabilidade | A/B | Auditoria e linha do tempo funcionam; o Execution Trace existe **sem tela e sem `traceId`** |
| QA Playwright (avaliação do sistema) | A + C + E | Funciona (Edge real), mas **sem ligação com implementação ou PR**; evidência só em texto |
| Gates | B | Só brandos: nada bloqueia PR ou merge; hook `Stop` só no Claude Code; `delivery_check` é consultivo |

### 3.4 Integrações e entrega

| Capacidade | Status | Fato verificado |
| --- | --- | --- |
| Jira: campos básicos | A | Título, tipo, status, assignee, labels, prioridade, datas, parent, fixVersions, descrição (ADF→texto, 8.000 caracteres, sem imagens) |
| Jira: critérios de aceite | B | Inferidos por regex da descrição; campo customizado não é lido |
| Jira: links, histórico | B | Só "Blocks" aberto; só transições de status |
| Jira: **comentários, anexos, subtarefas, components, remote links, custom fields** | **F** | Nada é lido nem baixado (nem metadados). Transporte dos conectores só faz GET |
| OCR, visão, PDF/doc | F | Nenhuma camada; formatos de modelo são só texto |
| Provedores Git | só GitHub | GitLab/Azure/Bitbucket só como host reconhecido |
| Push, criar/atualizar PR, comentar, aprovar, merge | **F** | Quem faz é o agente. Guarda contra merge é só texto no prompt |
| PR: arquivos, checks, revisões | A (leitura) | Até 100 arquivos sem patch; só os 30 PRs abertos mais recentes |
| PR: commits, diff, comentários de revisão | F | Só contadores; PR na UI é um chip |
| MCP do Spock | A | 37 ferramentas fixas; nenhum agente real as chamou (INT-00) |
| Cliente MCP externo | B | Só Jira/OAuth, 2 ferramentas fixas |
| Pré-checagem de permissões | F | Só testa a conexão ao conectar; permissões de comentário, anexo, branch e PR não são testadas |
| Seleção de tarefas na UI | B | Seleciona **uma**; sem multi-seleção, "selecionar todas", marca de "já executada/em andamento" nem dependências. Lista: 30 mais recentes do projeto, não só as da pessoa |
| Handoff para QA | F no ciclo | Seleção de regressão existe, mas lê a raiz do projeto, não a worktree da tarefa; sem variáveis de ambiente, sem evidência no PR |

## 4. Os 16 passos do ciclo-alvo: o que existe como código

| # | Passo | Existe? | Observação |
| --- | --- | --- | --- |
| 1 | Intake | Parcial | Pedido leva só chave e título; descrição do Jira não vai (BP-20) |
| 2 | Contexto | Sim | `WorkflowContextBuilder`, `spock_context_bootstrap`; entrega ao agente sem `focus` |
| 3 | Viabilidade | **Não** | Work Intelligence (etapa 3 do Boot) não iniciada |
| 4 | Conhecimento | Sim | RAG léxico, `search_project`, decisões |
| 5 | Impacto | Fraco | Trivial sem modelo; `spock_impact` opcional |
| 6 | Risco | Parcial | `TaskBrief` só pelo MCP |
| 7 | Plano técnico | Sim, **duplicado** | Plano Python (UI) e `TaskBrief.Plan` (MCP), sem ligação |
| 8 | Validação do plano | Parcial | Confere esquema e termos proibidos; juiz opcional |
| 9 | Workspace | Sim | Worktree por clique |
| 10 | Implementação | Fora do Spock | Agente externo, não observado |
| 11 | Testes | Parcial | Gates só na tela |
| 12 | Revisão de código | Sim | `spock_review_changes`, se o agente obedecer |
| 13 | Juízes | Parcial | Determinísticos; vários `not_run` |
| 14 | Evals | Parcial | Avaliam o Harness, não a tarefa |
| 15 | Consolidação de evidências | Parcial | `spock_delivery_check` + Execution Trace (só leitura) |
| 16 | Preparo do PR | **Não** | Nenhum conector escreve |

Para nenhum passo existe contrato de **entrada, dono, saída, critério de aprovação, evidência e estado persistido**. O estado
da jornada é derivado no front (eventos + `localStorage`, ~30 itens, só neste computador).

## 5. Métricas pedidas

| Métrica | Status | Fato |
| --- | --- | --- |
| Cobertura de requisitos | F | Só a contagem de critérios atendidos (com linha do diff) quando o modelo roda, pela tela |
| Aderência ao plano | F | Nenhum cálculo plano × diff |
| Similaridade semântica | F | Zero ocorrências; sem vetor |
| Qualidade dos testes | F | Só "teste apagado/desligado"; o trace declara `tests_not_observed` |
| Qualidade do código | F | Só achados `QR-*`; o painel recusa "Quality Score" de propósito |
| Risco residual | F | Só texto "o que não foi verificado" |
| Confiança da avaliação | B | Confiança por achado (confirmado, heurístico, hipótese); sem agregado |

Existem com método reproduzível: Recall@K/MRR da busca, recall/precisão da revisão (SZZ) e os KPIs do painel da revisão.

## 6. Divergências entre documentos e código

- `integration-audit/*` (2026-12-10) ainda diz: `spock_boot` sempre encaminha à tela (hoje devolve `brief`), não há hook
  `Stop` (existe, só Claude Code), não há trace (existe, sem tela), não há ferramenta de impacto (existe `spock_impact`).
- `ai-engineering-platform/SPOCK_CURRENT_STATE.md` (2026-11-17): diz que o Jira não lê a descrição (lê) e que o GitHub não lê
  detalhe de PR (lê). Não usar como estado atual.
- `memory/execution.py` **não é** histórico do projeto: é o checkpoint do LangGraph.
- `features/review-center` **não é** revisão de código: é a central de aprovações. A revisão está em `features/quality`.
- "GitHub via gh": o `gh` só fornece o token de leitura; nenhum `gh pr` roda no motor.
- `EV-JUDGE-001` nomeia dois conceitos (stub do Harness e juiz do workflow).

## 7. Principais lacunas, em ordem de impacto

1. **Sem entidade de tarefa nem máquina de estados no motor** (id único, passos, saídas, aprovações, bloqueio de transição).
2. **Ticket incompleto** para o agente: faltam comentários, anexos, subtarefas, links não bloqueantes, components e campos.
3. **Contexto por tarefa recuperado, mas não entregue** (sem `focus`, sem trechos, sem brief, sem impacto no prompt) e
   sem registro de motivo por item pulado nem `runId`/ticket.
4. **Multi-tarefa inexistente**: seleção, grafo de dependências, conflito, fases, paralelismo, versão do plano.
5. **PR fora do Spock**: não opera, não mostra diff nem comentários, sem guarda real contra merge.
6. **Qualidade sem gate duro, sem avaliação final** (ticket × plano × diff × testes) e sem as métricas independentes.
7. **QA desligado do ciclo.**
8. **Sem pré-checagem de integrações e permissões.**
9. **Sem aprendizado governado** (lições, memória por tarefa, promoção com Eval de regressão) nem ciclo de rejeição.
10. **Nada provado com agente, modelo, Jira e GitHub reais** (INT-00, RW-15, H0-7).

## 8. O que este diagnóstico **não** prova

Não foi executado nenhum agente externo, Jira ou GitHub reais; as conclusões de adesão do agente vêm dos documentos
anteriores e do código. Os números de contagem (37 ferramentas, 53 fichas) são das leituras desta rodada e devem ser
reconferidos ao mexer no catálogo.
