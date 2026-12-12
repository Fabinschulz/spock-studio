# Auditoria de integração e orquestração da inteligência do Spock

> Fase 1 (diagnóstico), de 2026-12-10, sobre o commit `4c61e7a1` (master). Nenhum código de produção foi alterado.
> Os outros três documentos: [fluxo de execução](spock-execution-flow-analysis.md), [arquitetura-alvo](spock-target-architecture.md) e
> [roadmap](spock-integration-roadmap.md).

## 1. A pergunta e a resposta curta

> Quando alguém abre um pedido de engenharia e pede a um agente que analise, planeje, implemente e valide, o Spock usa e
> integra os recursos necessários para ampliar a inteligência e garantir a qualidade?

**Hoje, só em parte, e quase tudo depende de o agente querer.** O que o Spock tem é bom e está bem testado do lado dele:
contexto de abertura entregue por hook, busca com FTS5 + símbolos + RRF, revisão determinística do que mudou, conferência
de entrega, Harness gravado no projeto, auditoria. O que falta é a **cola**: nada liga esses recursos numa tarefa, nada
força o agente a usá-los na hora certa e nada prova depois que foram usados.

Em uma frase por etapa do ciclo:

| Etapa | O que acontece de fato |
| --- | --- |
| 1. Abertura | O hook de sessão entrega só metadados (identidade, versões, políticas, Harness, avisos). Sem código, decisão, conhecimento aprovado nem memória. |
| 2. Investigação | Tudo é *pull*: o agente precisa decidir chamar `search_project` ou `spock_context_bootstrap` com `focus`. Nada o manda fazer isso por prompt. |
| 3. Planejamento | `spock_boot` devolve "abra a tela Pedido de engenharia" para qualquer mudança. Não há plano nem restrições entregues ao agente. Os juízes de plano rodam só nos fluxos da interface. |
| 4. Implementação | O Harness chega como arquivos (texto). O único enforcement real é um hook de política que só existe no Claude Code. Não há hook de contexto durante a execução. |
| 5. Validação | `spock_review_changes` e `spock_delivery_check` funcionam e são independentes do agente, mas são disparados só por texto. Build, testes, lint e juízes de modelo só rodam pela tela Qualidade, com a pessoa. |
| 6. Aprendizado | O agente pode propor conhecimento (`spock_knowledge_propose`), mas nada o induz. Não há persistência de lições nem trace da tarefa. |

**Maturidade por agente** (do mais para o menos conectado): Claude Code, depois Codex, depois Cursor, depois Gemini (só MCP).
Nenhum dos três foi observado funcionando de ponta a ponta com o Spock, nem por testes do repositório nem por esta
auditoria (seção 9).

## 2. Método, escopo e limites

**Como foi feito.** Cinco leituras independentes do código (superfície MCP, integrações por agente, Boot/Harness/ciclo da
tarefa, conhecimento/contexto, qualidade/observabilidade), cada uma com arquivo e linha; mais **execução real** do que foi
possível: o motor foi compilado do `HEAD` e o servidor MCP foi iniciado como a IDE o inicia (`spock mcp --project-dir`,
stdio, JSON-RPC), contra uma **cópia** do próprio repositório com pasta de dados isolada (`MARILIZ_DATA_DIR`), um Python 3.14
com o lock do projeto e um índice real de 3.573 fontes. Os hooks de contexto foram chamados com o mesmo JSON que a IDE
manda. Os registros da execução estão na seção 9.

**Legenda das evidências.** *Fato*: lido no código ou observado numa execução (com arquivo:linha ou número `R#`).
*Hipótese*: inferência não provada. *Só doc*: declarado em documento, não verificado. Onde uma fonte é só doc, o texto diz.

**O que "comprovado" quer dizer aqui.** Execução real do lado do Spock: a ferramenta, o hook ou o fluxo rodou de verdade e
devolveu o resultado esperado. **Nenhuma capacidade chega a "comprovado de ponta a ponta"**, porque em nenhum momento um
Claude Code, Cursor ou Codex de verdade carregou a configuração, chamou a ferramenta e usou a resposta. Essa lacuna é a
primeira da lista (seção 7) e o primeiro item do roadmap.

**Limites desta auditoria.**
- Nenhum agente externo real foi executado (sem sessão logada do Claude Code, sem Codex nem Cursor instalados e autenticados
  para este fim). Tudo que depende de "o modelo lê e obedece" é hipótese.
- Sem integrações (GitHub/Jira) nem nuvem vinculadas na cópia: gestão, itens de trabalho, PR e leituras de nuvem não foram
  exercitados de ponta a ponta; só o que o código e os testes dizem.
- Sem modelo de IA configurado: o segundo estágio do Boot, o juiz por modelo e a conformidade com o Harness não rodaram.
- Os testes C# foram lidos, não executados (a suíte inteira é longa). Os 172 testes Python de conhecimento foram executados e passaram.
- O launcher `spock` não está no PATH desta máquina; o efeito disso está medido em R6 e pesa nas conclusões.

## 3. Inventário das capacidades (revalidado no código atual)

Não foi usado nenhum inventário antigo como verdade: cada linha foi conferida no código.

### 3.1 Servidor MCP exposto aos agentes (`runtime/Mariliz.Application/Mcp/`)

Execução real (R1): **35 ferramentas** anunciadas, mais `cloud_connections` e as dinâmicas `aws_*`/`azure_*`/`gcp_*` quando o
projeto libera conexões de nuvem; **1 resource** por projeto (`spock://project/<id>/context`); **sem prompts** (`prompts/list`
responde método indisponível); capacidades declaradas: `logging`, `resources`, `tools`; `instructions` com um parágrafo.

| Grupo | Ferramentas |
| --- | --- |
| Contexto e descoberta | `spock_context_bootstrap`, `list_projects`, `project_briefing`, `decisions`, `search_project`, `spock_prompt_brief`, `spock_architecture_reference`, `spock_version_check`, `spock_context_deliveries`, `spock_work_item_context`, `spock_design_theme_read` |
| Orquestração | `spock_boot` |
| Verificação e entrega | `spock_review_changes`, `spock_delivery_check`, `spock_git_changes`, `spock_pull_request_status` |
| Aprendizado | `spock_knowledge_propose` (única que grava do lado do agente: cria um candidato que a pessoa aprova) |
| Modo Sessão (o agente escreve um arquivo, o Spock confere) | `spock_architecture_assessment_prepare/_check`, `spock_assessment_plan_prepare/_check`, `spock_modernization_plan_prepare/_check`, `spock_project_design_prepare/_check`, `spock_project_scaffold_prepare/_check` |
| Infraestrutura | `iac_status`, `iac_validate`, `iac_plan_summary`, `iac_history`, `iac_drift_summary`, `iac_blueprint_check`, `iac_state`, `iac_architecture_prepare`, `cloud_connections`, `aws_*`, `azure_*`, `gcp_*` |

Fonte: `McpServer.cs`, `McpEntry.cs`, `*Tool.cs`. Pontos de protocolo (fato): saídas texto + `structuredContent` validadas contra `contracts/schemas/mcp/*.output.schema.json`; segredos
redigidos em tudo que sai (`McpServer.cs:293-294`); `tools/list_changed` e `resources/list_changed` por varredura de 5 s
(`McpServer.cs:121-151`); sem progress, logging, sampling, elicitation nem subscribe.

### 3.2 Inteligência e conhecimento

| Recurso | Onde | Estado real |
| --- | --- | --- |
| Índice SQLite FTS5 + BM25 | `intelligence/knowledge/index.py:40-41,223-259` | Em produção; 172 testes Python passam. |
| Busca de símbolos e fusão RRF (K=60) | `retrieval.py:10-37,78-143` | Em produção. Canal de símbolos e de "menção de nome de código". |
| TF-IDF | — | **Não existe** (só o BM25 do FTS5). |
| Vetor/embeddings | só PoC em `evaluations/ide_questions_vector.py` | **Não existe no produto, por decisão** (ganho de Recall@5 de 0,527 para 0,605, p=0,18, custo alto: `docs/project-brain/README.md:1216-1235`). |
| Dedup | teto de 2 trechos por arquivo (`retrieval.py:27`) | Só isso; não há dedup semântico. |
| Chunking | `chunking.py` | Por declaração só em 8 linguagens; o resto entra como texto. |
| Mapa estrutural e grafo | `structure.py`, `graph.py` | Só C#, TS/JS, Python, Java, Kotlin. Chega ao agente só pelo pacote com `focus`. |
| Expansão PT→EN | `query_expand.py:19-94` | Dicionário fixo de ~60 palavras, com nomes do próprio Spock. |
| Context Engine (6 intenções, orçamento de tokens, cache, `contextVersion`) | `Context/ContextEngine*.cs` | Em produção. |
| Project Brain: conhecimento aprovado, proposta pelo agente, decisões | `Registry/`, `KnowledgeProposeTool.cs`, `DecisionMemory` | Em produção; aprovação humana na tela. |
| Mapa mental 3D (B3D) | `desktop/ui/src/features/project/` | Só para a pessoa. O agente não o consome. |
| "Lições aprendidas", glossário do projeto | — | **Não existem** como funcionalidade do motor. O que há de "lições" é um arquivo de uma skill de terceiros instalada no projeto. |
| Atualização do índice | `IdeIndexRefresh.cs:26-117` | Sob demanda (1ª busca e a cada 10 min). **Não há file watcher.** |

### 3.3 Engenharia e execução

| Recurso | Onde | Estado real |
| --- | --- | --- |
| Universal Boot (53 fichas: 29 diretas, 22 de encaminhamento, 2 compostas) | `Boot/*` | Completo na interface. No MCP só 13 leituras são executadas (`McpBootDispatcher.cs:22-93`). |
| Capability Registry | `Boot/CapabilityRegistry.cs` | Existe; **4 catálogos paralelos** de "capacidade" sem verificação cruzada (seção 7, L12). |
| Harness (compor, planejar, aplicar, reverter, validar) | `Harness/*`, `Validation/*` | Completo. R5: 24 mudanças planejadas, 19 evals executados. |
| Skills, regras e agentes do Harness | `Assets/*` | Gravados como arquivos; adesão não medida. |
| Workflows Python (LangGraph: planejar, arquitetura, juiz) | `intelligence/workflows`, `agents/*` | Só pela interface/protocolo. Usam o modelo configurado do usuário, **nunca** o do agente da IDE; zero referências em `Mcp/`. |
| Triggers e eventos | — | **Não existem** como mecanismo; há Routines agendadas só na interface. |
| Ciclo da tarefa (tela Execução, BP-23) | `TaskEnvironments/*`, `desktop/ui/src/features/execution/*` | Não há entidade "tarefa" no motor; é uma derivação no front + worktree + arquivo de pedido (seção 4 do fluxo). |
| Execução, checkpoints e retomada | `Workflows/*`, `Boot/*` | Reais para a análise e para o Boot; **inexistentes** para a implementação pelo agente. |
| Build, testes, lint, `validate_spec`, lint do Harness | `Quality/QualityGates.cs` | Só pela tela Qualidade, com a pessoa autorizando cada gate. |
| Análise de impacto e dependências | `ContextEngine.Knowledge.cs:105-158` | Só como seção do pacote com `focus`. Não há ferramenta própria. |

### 3.4 Qualidade e governança

| Recurso | Onde | Estado real |
| --- | --- | --- |
| Revisão determinística (detectores QR-SEC/BUG/REL/REG/CMP/ARC/SCP e juízes) | `Quality/CodeReviewService.cs`, `ReviewJudges.cs` | Em produção; via MCP sem build/teste/lint, modelo, SCA nem critérios. |
| Conferência de entrega | `Mcp/DeliveryCheckTool.cs` | Lê a última revisão gravada; não confere frescor. |
| Juiz por modelo, conformidade com o Harness, requisitos | `Quality/CodeReviewExtras.cs`, `Conformance/*` | Só pela interface, com modelo configurado. |
| Juízes do workflow (`judge.py`, `JudgmentVerifier.cs`) | `intelligence/agents/judge.py` | Julgam o plano que o próprio Spock gerou, não o código do agente. |
| `ModelJudgeCheck` (eval do Harness) | removido em 2026-12-12 (INT-18) | Era um stub que devolvia sempre `NotRun`. O diagnóstico acima é o do dia da rodada. |
| SCA/OSV, varredura de segurança | `Quality/DependencyScanner`, `Security*` | Só interface. Segredos, SQL concatenado e `eval` chegam ao agente pelas regras QR-SEC da revisão. |
| Validação de arquitetura | `ArchitectureAnalyzer`, modo Sessão | Real; depende de alguém pedir a avaliação. |
| Proveniência | `ReferenceProvenance`, `JudgmentVerifier` | Das regras geradas e do julgamento do workflow. **Do código que o agente escreve, não há.** |
| Permissões e aprovações | `ApprovalBinding`, `PermissionEvaluator`, `ApplyApprovals` | Boas: Boot em nível 0 por código; aprovação presa a hash de ações e ao `planId`. |
| Auditoria | `FileAuditLog` (`audit.ndjson`) | Em produção; sem rotação; sem id de sessão ou tarefa. |

### 3.5 Gestão e complementares

Portfólio, acompanhamento, riscos, previsão, marcos, relatório, decisões: leitura via Boot (`management.*`) e via
`project_briefing`; dependem de GitHub/Jira vinculados (não exercitado, R3). Infraestrutura (IaC e nuvem): ferramentas
`iac_*` e leituras de nuvem por vínculo (não exercitado). Roadmap, backlog, dependência entre tarefas e Work Readiness:
**não existem** como capacidade (dito pelo próprio `docs/universal-boot/README.md` §2.4). Ideias e requisitos: modo Sessão
(`spock_project_design_*`).

### 3.6 Recursos fora da lista do pedido

Hooks de contexto (`spock context session|prompt`), Modos de modelo (Chave, CLI, Sessão), conexão de IDE pela tela Agentes
(`ide.configure`, só registra o MCP na conta da pessoa), `spock_work_item_context`, `spock_pull_request_status`,
`spock_git_changes`, `spock_version_check` e a política de versões, `spock_design_theme_read`, Routines, Search Intelligence
(telas de observabilidade da busca), avaliação do sistema (E2E), Quality Intelligence (medição SZZ), Sentry do produto.

## 4. Matriz de utilização das capacidades

Etapas: **E1** abertura, **E2** investigação, **E3** planejamento, **E4** implementação, **E5** validação, **E6** conclusão.
Classes: **IC** integrado e comprovado (disparo mecânico e execução real do lado do Spock; ver a ressalva do método);
**IP** integrado parcialmente; **DNU** disponível, mas não utilizado; **II** integração incompleta; **NI** não integrado;
**NA** não aplicável àquela etapa. "Texto" quer dizer que só uma instrução em linguagem natural manda o agente usar.

| Capacidade | Implementação | Disponibilidade ao agente | Descoberta | Acionamento | Execução comprovada | Resultado entregue | Etapas | Evidência | Classe | Recomendação |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Contexto de abertura (bootstrap) por hook | `ContextHookEntry.cs`, `ContextEngine` | Sim (com o launcher no PATH) | Automática: o hook injeta o texto | Hook `SessionStart` (mecânico) | Sim: 0,6 s, 3.009 caracteres (R11) | Texto na sessão | E1 | R11; `ContextHookEntry.cs:80-102` | **IC** (só metadados) | Ampliar o conteúdo (INT-07) e cobrir a ausência do launcher (INT-03) |
| `spock_context_bootstrap` com `intent=development`, `focus`, `question` | `ContextEngine.Development/Focus.cs` | Sim | Só a descrição da ferramenta | Só se o agente escolher | Sim, 20,7 s; 1ª chamada falhou com erro genérico (R7) | Pacote com evidências, testes do foco, última revisão | E2, E3 | R7, R14 | **DNU** | Mandar chamar no início de tarefa (INT-04, INT-07); investigar a falha e a latência |
| `search_project` | `ProjectContextTools.cs:308`, `retrieval.py` | Sim | Texto (CLAUDE.md, instructions) | Agente | Sim, até a resposta (R8); teste de processo real | Trechos com arquivo, linha, `stale` | E2, E4 | R8; `McpIndexRefreshProcessTests` | **IP** | Enriquecer resposta; hook de busca por tarefa (INT-08, INT-12) |
| `spock_prompt_brief` | `PromptBriefTool.cs` | Sim | Só instructions do servidor | Agente | Sim (R8) | Brief com evidências | E2, E3 | R8 | **DNU** | Citar no bloco gerado (INT-04) |
| `project_briefing` | `ProjectContextTools.cs:226` | Sim | Texto | Agente | Sim (R14) | Tecnologias, comandos, Harness | E2, E3 | R14 | **IP** | Idem |
| `decisions` | `ProjectContextTools.cs:265` | Sim | Texto, sem "quando" | Agente | Sim; vazio na cópia (R14) | Lista filtrada por substring | E3 | R14 | **IP** | Ranquear por foco; ler ADRs do repositório |
| Mapa estrutural e grafo (quem usa, testes) | `structure.py`, `graph.py` | Só via `focus` | Descrição da ferramenta | Agente | Sim: 24 testes do foco (R14) | Seção do pacote | E2, E3, E4 | R14 | **IP** | Ferramenta de impacto (INT-08) |
| Análise de impacto | — | Não há ferramenta | — | — | Busca "quem usa o BootService" não achou chamadores (R8) | — | E3, E4 | R8; Recall@5 de impacto 0,458 | **II** | INT-08 |
| Conhecimento aprovado (Project Brain) | `Registry/*` | Via busca ou `intent=development` | Indireta | Agente | Testes; não visto na cópia | `@knowledge/` nos trechos | E2, E3 | `ContextIntentsTests.Brain.cs` | **IP** | Entrar no pacote de sessão |
| `spock_knowledge_propose` | `KnowledgeProposeTool.cs` | Sim | Instructions, **não** o bloco gerado | Agente | Sim: candidato criado (R12) | Id do candidato | E6 | R12 | **DNU** | Mandar propor ao fechar (INT-05) |
| Memória/lições | — | — | — | — | — | — | E6 | grep | **NI** | INT-13 |
| Vetor, TF-IDF | — | — | — | — | — | — | — | `README.md:66` | **NI** (decisão) | Manter fora |
| Atualização do índice | `IdeIndexRefresh.cs` | Automática na busca | — | 1ª busca + 10 min | Sim: 1.141 docs, 12.258 trechos em 20 s, modo rápido (R7) | Aviso `stale` | E2, E4 | R7 | **IP** | Sem watcher; aceitável, medir |
| `spock_architecture_reference` | `OrganizationReferences` | Sim | Só descrição | Agente | Sim (R14) | Padrões REF-* | E3 | R14 | **DNU** | Citar no bloco, por stack |
| `spock_version_check` | `VersionCheck` | Sim | Texto (CLAUDE.md) | Agente | Sim (R9) | Divergência de versão | E5 | R9 | **IP** | Parte do hook de encerramento (INT-05) |
| `spock_boot` (leituras) | `BootTool.cs`, `McpBootDispatcher.cs` | Sim | Só instructions | Agente | Sim (R3, R4) | 13 leituras | E1 | R3 | **IP** | Reposicionar (INT-07) |
| `spock_boot` (pedido de mudança) | `PermissionEvaluator.cs:32-57` | Sim | — | Agente | Sim: sempre "abra a tela" (R4) | Encaminhamento à pessoa | E1, E3 | R4 | **II** | INT-07 |
| Universal Boot na interface | `Boot/*` | Para a pessoa | Tela Início | Pessoa | Testes de processo real; ~35 testes | Cartão, plano, registro | E1 | `BootServiceTests` | **IC** (UI) | — |
| Harness: compor, aplicar, validar | `Harness/*`, `Validation/*` | Arquivos no projeto | Leitura nativa da IDE | Pessoa na tela | Sim: 24 mudanças, 19 evals (R5) | Arquivos + lock | E1, E4 | R5 | **IC** | — |
| Harness: hook de política | `Assets/hooks/mariliz-policy.py` | **Só Claude Code** | — | Hook `PreToolUse` (mecânico) | Sim: `EV-HOOK-001` passou (R5) | Nega ou pergunta | E4 | R5; `HookCheck.cs:54-80` | **IC** (1 de 3 agentes) | INT-11 |
| Harness: regras, skills, bloco de instruções | `Assets/*`, `HarnessComposition.cs:706-718` | Sim | Leitura nativa | Texto | Arquivos gerados (R6); adesão não medida | — | E1–E5 | R6 | **IP** | Medir adesão (INT-00, INT-10) |
| Subagentes `code-reviewer`, `verifier` | `Assets/agents/*` | Só Claude Code | Pasta de agentes | Agente principal | Gerados (R5); uso não medido | — | E5 | `delivery_check` marca "não medido" | **DNU** | Dar acesso às ferramentas do Spock (INT-05) |
| Workflows Python (planejar, arquitetura, juiz) | `intelligence/workflows`, `agents/*` | **Não** (só UI) | — | Pessoa | Testes; sem modelo o plano é trivial | — | E3 | `LoopbackAiRuntime.cs:131` | **NI** ao agente externo | Decisão de produto (INT-07) |
| Ciclo da tarefa: worktree e pedido | `TaskEnvironments/*`, `agent.rs` | Para a pessoa | Tela Execução | Pessoa | Testes de motor e host | Prompt para o agente | E1 | `TaskEnvironmentTests` | **IP** | INT-02 |
| Estado "implementando/entregue"; retomada | — | — | — | — | Só flag em `localStorage` | — | E4, E6 | `run-handoff-memory.ts` | **NI** | INT-10 |
| `spock_git_changes` | `GitChangesTool.cs` | Sim | Texto | Agente | Sim (R9) | Árvore e commits | E4, E5 | R9 | **IP** | — |
| `spock_review_changes` | `ReviewChangesTool.cs` | Sim | Texto + instructions | Agente (nada força) | Sim: reprovou 3 problemas plantados (R9) | Veredito e achados | E5 | R9 | **IP** | INT-05 |
| `spock_delivery_check` | `DeliveryCheckTool.cs` | Sim | Texto | Agente | Sim: BLOQUEADA com o motivo (R9); `item` deu `ITEM_NOT_FOUND` (R10) | Pendências, não verificável | E5, E6 | R9, R10 | **IP** | INT-06 |
| Build, testes, lint, `validate_spec` | `QualityGates.cs` | **Não** pelo MCP | — | Pessoa, com autorização | Testes de UI | — | E5 | `QualityGateTests` | **DNU** | INT-09 |
| Juiz por modelo; conformidade com o Harness | `CodeReviewExtras.cs` | **Não** pelo MCP | — | Pessoa | Não rodou (sem modelo) | — | E5 | R9 | **DNU** | Decisão de produto |
| Varredura de segurança, SCA/OSV | `Security*`, `DependencyScanner` | **Não** pelo MCP | — | Pessoa | Testes | — | E5 | `SecurityTests` | **DNU** | INT-09 |
| Avaliação de arquitetura (modo Sessão) | `ArchitectureAssessmentTools.cs` | Sim | Descrição, sem "quando" | Só se a pessoa pedir | Sim: achou 1 violação real (R13) | Análise + arquivo a conferir | E3, E5 | R13 | **IP** | Citar no bloco, por tipo de tarefa |
| Evals do Harness | `Validation/EvalCatalog.cs` | UI; o resultado da última execução também por `spock_boot` (`engineering.harness_evals`, INT-12, 2026-12-11) | — | Aplicar/validar | Sim: 16 passaram, 2 bloqueados, 1 não executado (R5) | Relatório do run | E5 | R5 | **IC** (UI) | `ModelJudgeCheck` removido (INT-18, 2026-12-12) |
| Evals de produto (recall, review, SZZ) | `intelligence/evaluations/*` | Dev/CI | — | Dev | Sim: Recall@5 0,603 (42 perguntas) | — | NA | agente de conhecimento | **NA** | INT-12 |
| Auditoria (`audit.ndjson`, Boot, entregas, revisões) | `FileAuditLog` etc. | Para a pessoa | Tela Auditoria | Automática | Sim: 24 linhas (R12) | — | E1–E6 | R12 | **IC** (sem correlação) | INT-01 |
| Permissões e aprovações | `ApprovalBinding`, `PermissionEvaluator` | Spock | — | Automática | Testes + R4 (nível 0) | — | E1, E4 | `McpBootProcessTests` | **IC** | — |
| Proveniência do código do agente | — | — | — | — | — | — | E5 | `JudgmentVerifier.cs` | **NI** | INT-10 |
| Gestão (portfólio, riscos, previsão, marcos) | `Management/*` | Via Boot e briefing | Texto | Agente | **Não exercitado** (sem integração vinculada) | — | E1, E3 | R3 | **IP** (hipótese) | Rodada com dados reais |
| IaC e nuvem (`iac_*`, `aws_*`...) | `IacMcpTools.cs`, `CloudMcpTools.cs` | Sim, por vínculo | Descrição | Agente | **Não exercitado** | — | E3, E5 | testes de handler | **IP** (hipótese) | Rodada com projeto IaC |
| Roadmap, backlog, dependências entre tarefas | — | — | — | — | — | — | E3 | `universal-boot/README.md` §2.4 | **NI** | Fora do escopo agora |

## 5. Integrações externas

### 5.1 Dois caminhos de conexão, que não se falam

1. **Tela Agentes (`ide.configure`)** (`IdeSetupService.cs`): registra só o servidor MCP **na conta da pessoa** (Claude Code e
   Codex pelas CLIs deles; Cursor em `~/.cursor/mcp.json`; Gemini em `~/.gemini/settings.json`). Não grava instrução, hook
   nem regra.
2. **Tela Configurar (Harness)** (`HarnessComposition.cs`): grava arquivos **dentro do projeto**, só para Claude Code,
   Codex e Cursor. Gemini não tem Harness.

Os dois podem deixar dois servidores com chaves diferentes (`spock-<slug>` na conta, `spock` no projeto) (hipótese; sem teste).

### 5.2 Os dez pontos, por agente

| Ponto | Claude Code | Codex | Cursor |
| --- | --- | --- | --- |
| 1. Como se conecta | `.mcp.json` com `spock mcp --project-dir .` | `.codex/config.toml` | `.cursor/mcp.json` com `${workspaceFolder}` |
| 2. Ferramentas que descobre | Todas, sujeito à aprovação do servidor na IDE (hipótese) | Todas, em projeto confiável (só doc) | Todas, com aprovação por ferramenta (só doc) |
| 3. Instruções e skills | Bloco em `CLAUDE.md`, 8 regras por caminho, 4 skills, 3 subagentes, `.specs` | Bloco em `AGENTS.md` (idêntico ao do Claude: 1.588 bytes, R6) e 1 skill | Regra `.mdc` e 1 skill |
| 4. Contexto do projeto | Hook `SessionStart` | Hook `SessionStart` | Hook `sessionStart` (JSON) |
| 5. Consulta ao RAG | Por texto; sem busca por prompt | Idem | Idem; sem hook por prompt |
| 6. Aciona Agents, Workflows, Harness | Subagentes locais; workflows do Spock só pela interface | Nenhum | Nenhum |
| 7. Recebe resultados | Texto de ferramenta + `structuredContent` | Idem | Idem (texto junto, por cautela) |
| 8. Participação dos juízes | `spock_review_changes` por texto | Idem | Idem |
| 9. Sincronia do estado | Nenhuma: sem id de sessão ou tarefa | Nenhuma | Nenhuma |
| 10. Falhas | Deriva do Harness por hash; `never-seen` após 14 dias; servidor caído **não** é detectado | Idem | Idem |
| Hook por prompt | Sim (aviso condicional) | Sim | **Não** (limite da IDE) |
| Hook de política | **Sim** (`PreToolUse`) | Não | Não |
| Equivalência | Referência | Menor, sem regras nem política | Menor ainda |

**As três integrações não são equivalentes** (fato), e o contrato é o mesmo (as 35 ferramentas), o que está de acordo
com o princípio de independência de fornecedor. A diferença está no que cada IDE deixa o Spock gravar e executar, e em
nenhum caso há equivalência no que é *imposto*.

### 5.3 Dois riscos específicos das integrações, ambos confirmados em execução

- **Sem o launcher `spock` no PATH, o plano não grava `.mcp.json` nem os hooks de contexto**, mas **grava o bloco de
  instruções**, que manda chamar "o servidor MCP `spock`" e cita o hook (R6). O agente recebe uma instrução que aponta para
  algo que não existe. O próprio plano avisa (`LAUNCHER_MISSING`), mas o aviso fica na tela do aplicativo.
- **Worktree da tarefa fora do projeto autorizado.** O Spock cria a worktree em `<pasta de dados>/tasks/...`. O hook de
  contexto responde "esta pasta não está aberta no Spock Studio" nesse caminho; o servidor MCP, ao contrário, resolveu o
  projeto pelo id estável do `spock.yaml` (R11). Ou seja, no fluxo que o próprio Spock inicia, o contexto automático falha e
  o agente fica só com o que for chamado por ferramenta.

## 6. Orquestração

Existe um mecanismo central de decisão? **Parcialmente, e no lugar errado para o agente.**

- O **Universal Boot** decide capacidade, permissão e plano, e é bem feito para a interface. Para o agente externo ele
  devolve o encaminhamento "abra a tela" em qualquer pedido de mudança (R4). A sequência é fixa por ficha; o risco só entra
  pela classe de operação da ficha (`PermissionEvaluator.cs:32-57`); não há ramificação por tipo de tarefa. `spock_boot`
  nem aparece no bloco de instruções gerado.
- O **Harness** governa o projeto, mas como texto e arquivos; só o hook de política é imposto.
- O **Capability Registry** do Boot, o catálogo do Harness, o catálogo de ferramentas MCP e o catálogo de CLIs de agentes são
  **quatro vocabulários** que não se referenciam de forma verificada.
- Existem **dois reconhecedores de intenção** (`IntentRecognizer`, em C#, e `features/ask/domain/intent.ts`) e **três sentidos
  de "agente"** (subagentes do Harness, agentes Python internos, CLIs de agentes externos).
- **Seis stores de estado** (run, boot, revisão, entrega de contexto, ambiente de tarefa, `localStorage`) sem um id de
  tarefa comum; a correlação é por nome de branch e chave do Jira.

O Spock **não** depende de uma sequência rígida de chamadas, mas por um motivo ruim: não há sequência nenhuma. Nada decide,
por tarefa, quais capacidades acionar.

## 7. Lacunas e riscos

Ordenadas por impacto sobre a pergunta "o Spock amplifica o agente?". Todas são fatos, salvo onde dito.

| # | Lacuna | Evidência | Impacto |
| --- | --- | --- | --- |
| L1 | **Nenhuma prova com agente real.** Nenhum teste nem execução registrada de Claude Code, Cursor ou Codex carregando a configuração, chamando uma ferramenta e usando o resultado. A matriz de compatibilidade do próprio repositório admite (`IDE_COMPATIBILITY_MATRIX.md:92-94`). | Seção 2; teste de adaptadores só confere arquivos. | Alto: toda a tese depende disso. |
| L2 | **O disparo é só por texto.** Não há hook `Stop`, `PostToolUse` nem `mcp_tool` gravado pelo Spock. "Antes de encerrar, chame `spock_review_changes`" é instrução que o modelo pode ignorar. | `SettingsMerger.cs:124-125`; grep de eventos de hook | Alto. |
| L3 | **Não há trace.** Nenhum id de sessão, tarefa ou correlação atravessa MCP, hooks, revisões e auditoria. `quality.reviewed` não diz se veio do MCP ou da tela, nem qual cliente. `spock_review_changes` não gera linha `ide.*`. | R12; `McpTool.cs` | Alto: impossível provar valor ou investigar falha. |
| L4 | **`spock_boot` é beco sem saída para mudanças.** Feature, bug, multimódulo: a mesma resposta "abra a tela" (R4). Não é adaptativo a tipo nem risco. Não é citado no bloco gerado. | R4; `BootBriefing.cs:36-45` | Alto: o "plano inteligente" não chega ao agente. |
| L5 | **Contexto só no início, e só metadados.** O pacote mais rico (`development` com `focus`) não é mandado por nada. Conhecimento aprovado, decisões e histórico ficam de fora do caminho automático. O hook por prompt não busca. | R7, R11; `PromptSignals.cs:22` | Alto. |
| L6 | **Verificação real só na tela.** Build, testes, lint, `validate_spec`, juiz por modelo, SCA e varredura exigem a pessoa. O agente roda os próprios testes e o Spock não confere. A aprovação do gate é um booleano do cliente, não presa a hash de comando. | `QualityGates.cs`; `QualityRequestHandler.cs:49` | Alto. |
| L7 | **Revisão via MCP tem pontos cegos.** Reprovou segredo, SQL concatenado e `eval`, mas aprovou "Qualidade do código" num arquivo com `except Exception: pass` (R9). Sem critérios, os "Requisitos" ficam não verificáveis. Não confere frescor: `delivery_check` mostra "retrato da revisão" sem comparar com a árvore atual. | R9 | Médio. |
| L8 | **`delivery_check --item` não acha revisão feita pelo MCP.** O texto de instrução manda informar `item`; a ferramenta respondeu `ITEM_NOT_FOUND` (R10). A explicação (revisão do MCP sem origem) é inferência do código. | R10; `DeliveryCheckTool.cs:87` | Médio. |
| L9 | **Impacto e dependências sem ferramenta**, com recall baixo: Recall@5 de 0,458 e hit@1 de 0,0 no tipo "impacto"; a busca "quem usa o BootService" devolveu a definição e um dataset de avaliação, sem chamadores (R8). | R8; `ide_questions.py` | Médio. |
| L10 | **Busca lexical sensível a idioma.** Recall@5 de 0,093 em português contra 0,648 em inglês num projeto .NET real (só doc, não reverificado). Medido hoje no repo do Spock: 0,667 com glossário e 0,25 sem; a doc cita 0,75. **Atualização (INT-12, 2026-12-11):** remedido na mesma base: 0,667 e 0,167; os textos citam o número medido e a ponte do idioma cobre o caso de código em inglês com comentário e log em português (ver o roadmap, INT-12). | agente de conhecimento; `search-intelligence/README.md:103-108` | Médio. |
| L11 | **Frescor sem watcher.** Edição do agente fica fora do índice por até 10 min; o trecho `stale` volta com o corpo antigo. | `IdeIndexRefresh.cs` | Baixo a médio. |
| L12 | **Mecanismos duplicados** (4 catálogos, 2 reconhecedores de intenção, 3 sentidos de "agente", 6 stores). | seção 6 | Médio: cada função nova precisa ser registrada em 3-4 lugares. |
| L13 | **Primeira chamada de contexto com foco falhou** com "An error occurred invoking" (sem código `[CODE]` do contrato) e a segunda levou 20,7 s (R7). Uma única observação; não reproduzida de propósito. | R7 | Médio (latência ao iniciar tarefa). |
| L14 | **Falhas silenciosas de conexão.** Servidor MCP caído ou comando `spock` ausente só aparece como "nunca visto" após 14 dias. Aprovação de servidor/hook por IDE não é detectada. | `IdeDiagnosticsService` | Médio. |
| L15 | **Subagentes sem acesso ao Spock** (hipótese): `code-reviewer` e `verifier` listam só `Read, Grep, Glob, Bash[, Write]`. | `Assets/agents/*` | Médio (hipótese). |
| L16 | **Resultado de busca sem `endLine`, score nem canal.** O rastro rico existe só na tela de Busca do aplicativo. | `ProjectContextTools.cs:340-345` | Baixo. |
| L17 | **Sem medida de efeito.** Nada mede se o agente acerta mais, gasta menos ou lê menos arquivos com o Spock. `history.jsonl` das evals tem 2 linhas de 2026-11-18, sem recuperação de código. | agente de conhecimento | Alto para decidir investimento. |

**Riscos de segurança e isolamento observados** (sem exploração):
- A política do agente é um hook de regex ("guard rail, não fronteira de segurança", no próprio script) e só vale no Claude Code;
  arquivos do Harness ficam em "perguntar", não em "negar" (hipótese de enfraquecimento: o agente poderia editar `rules:` do `spock.yaml`).
- Ferramentas anotadas como somente leitura gravam registros na pasta de dados do Spock (bootstrap, boot, revisão, busca): a
  anotação vale para o projeto do usuário, não para a pasta de dados; o texto do servidor diz "só leitura, com uma exceção",
  o que é impreciso (fato).
- A comparação autor/revisor não é verificada: o próprio código registra que o juiz por modelo pode ser o mesmo modelo do agente.

## 8. Achados colaterais (fora do escopo, registrados)

- **Dependência com vulnerabilidade alta conhecida no build do motor:** o `dotnet build` avisa `NU1903` para
  `System.Formats.Cbor 11.0.0` (GHSA-jhxf-6qff-p2jg), em `Mariliz.Runtime` e `Mariliz.Infrastructure.Cloud`.
- **Violação de camada detectada pelo próprio Spock no Spock:** `Mariliz.Application` referencia `ModelContextProtocol.Core`
  (`infrastructure-in-application`) (R13).
- **Documentação de números desatualizada:** Recall@5 documentado 0,75 contra 0,667 medido hoje no mesmo script, com o
  repositório maior (3.618 arquivos). Corrigido no INT-12 (2026-12-11): o número medido (0,667) passou aos textos.
- **Ruído no encerramento:** o Python do servidor MCP imprime `ConnectionAbortedError` no `stderr` ao fechar a conexão (R7).

## 9. Registros das execuções reais

Cópia do repositório em pasta temporária, pasta de dados isolada, motor compilado do `HEAD`, Python 3.14 com o lock do
projeto. Chamadas pelo protocolo real (JSON-RPC por stdio), como o cliente de teste do próprio repositório faz. Caminhos
locais omitidos.

| Id | O que foi feito | Resultado observado |
| --- | --- | --- |
| R1 | `initialize`, `tools/list`, `resources/list`, `prompts/list` | `spock-studio` 0.1.0; capacidades `logging`, `resources`, `tools`; 35 ferramentas; 1 resource; `prompts/list` → "Method not available". `instructions` não cita `list_projects`, `decisions`, `spock_architecture_reference`, `spock_version_check`, `spock_context_deliveries`, as 10 de modo Sessão, `spock_design_theme_read` nem `iac_*`. |
| R2 | `spock_context_bootstrap` em projeto recém-autorizado | 593 caracteres: "índice ainda não montado", "Harness não aplicado", "tecnologias ainda não analisadas". |
| R3 | `spock_boot` em modo projeto | "30 de 53 capacidades prontas"; problemas fixos: Serviços e Execuções "não disponíveis nesta versão" (apenas por não estarem montadas no MCP); "não consegui conferir os provedores de IA". Nenhum arquivo criado. |
| R4 | `spock_boot` com 6 pedidos | Bug: encaminhamento a `/pedido`. Segurança: encaminhamento a `/seguranca`. Funcionalidade nova e "alterar contexto, busca e interface": **a mesma resposta** de encaminhamento. Refatorar: pergunta de esclarecimento (Pedido x Arquitetura). Investigar sem alterar: pergunta (Pergunta sobre o código x Pedido). |
| R5 | `engineering.analyze`, `harness.plan`, `harness.apply`, `harness.validate` | 19 tecnologias detectadas; plano com 24 mudanças em `.claude/`, `.cursor/`, `.agents/`, `AGENTS.md`, `CLAUDE.md`, `spock.lock`; aplicado sem o comando de rede; 19 evals: 16 passaram, 2 bloqueados (`EV-SPEC-001`, `EV-IDEMP-001`), 1 não executado (`EV-JUDGE-001`); `completed_with_limitations`. Um `apply` interrompido (motor encerrado no meio) foi desfeito pelo Spock e registrado. |
| R6 | Conferência dos arquivos gerados | Sem launcher: **sem** `.mcp.json`, **sem** hooks `SessionStart` e `UserPromptSubmit` em `.claude/settings.json` (só o `PreToolUse` de política), sem `.codex/config.toml`, sem `.cursor/hooks.json`. `CLAUDE.md` e `AGENTS.md` com o mesmo bloco (1.588 bytes), que cita o servidor `spock` e o hook de sessão. Limitações emitidas: `LAUNCHER_MISSING`, `PROMPT_HOOK_UNAVAILABLE`, `NO_RULE_PROFILE` (Python e Rust), `HARNESS_ENGINEER_NOT_INVOKED`. |
| R7 | Índice e bootstrap com foco | Atualização rápida em 20 s: 3.573 fontes, 1.141 documentos, 12.258 trechos, 2.432 pendentes. `spock_context_bootstrap(intent=development, focus=pasta)`: 1ª chamada **erro genérico em 30 s**; 2ª chamada ok em 20,7 s, com 5 trechos de evidência. Sem o `langgraph` no Python, o motor respondeu `AI_RUNTIME_UNAVAILABLE`. |
| R8 | `search_project` e `spock_prompt_brief` | A pergunta sobre o reconhecimento de intenção do Boot devolveu o `README` do Boot em 1º e a seção correta; `BootTool.cs` em 4º. "judge verifier ProvenanceVerifier" achou `verifier.md` e `JudgmentVerifier.cs`. "quem usa o BootService" (em português e em inglês): definição do serviço e um dataset JSON, **sem chamadores**. `prompt_brief("melhorar a busca")` devolveu 5 evidências, mistura de docs, testes e código. |
| R9 | Revisão e entrega | Árvore sem mudança: `not_run` e entrega BLOQUEADA ("a revisão não concluiu"). Com um arquivo de teste com segredo, SQL por concatenação, `eval` e `except Exception: pass`: veredito `rejected`, 24 arquivos, **3 achados** (`QR-SEC-001`, `QR-SEC-005`, `QR-SEC-006`); a entrega ficou BLOQUEADA com 1 bloqueante; juízes de Arquitetura, Qualidade do código e Regressão "Aprovado"; 11 itens "não verificável" (requisitos, dependências, modelo, build/teste/lint, conformidade). O `except Exception: pass` não foi apontado. Na mesma sessão: `spock_git_changes` listou os 24 arquivos alterados da pasta de trabalho e `spock_version_check` não achou divergência de versão. |
| R10 | `spock_delivery_check(item="ABC-1")` | `[ITEM_NOT_FOUND]`. |
| R11 | Hooks chamados como a IDE chama | `context session`: 0,6 s, 3.009 caracteres, só bootstrap. `context prompt` com "corrigir o bug do botão salvar" e com "qual o estado do pull request e do jira": saída vazia nos dois. Hook de sessão numa **worktree fora do projeto**: "esta pasta não está aberta no Spock Studio"; o MCP iniciado nessa worktree resolveu o projeto. |
| R12 | Auditoria e `spock_knowledge_propose` | `audit.ndjson`: 24 linhas, campos `at`, `action`, `detail`; **nenhuma linha com id de sessão ou tarefa**; `quality.reviewed` sem cliente nem origem; nenhuma linha `ide.*` para `spock_review_changes`; `delivery_check` gerou 2 linhas (sucesso e erro). Candidato de conhecimento criado (`knowledge.proposed`, origem `ide`). |
| R13 | `spock_architecture_assessment_prepare` | Análise determinística: 9 projetos .NET, 28 features no front; **1 violação**: `Mariliz.Application` usa o SDK do MCP. |
| R14 | `bootstrap` de investigação, `project_briefing`, `decisions`, `spock_architecture_reference` | O pacote de investigação trouxe os 24 testes do foco, a última revisão da Qualidade (BLOQUEADA), as pendências e as mudanças recentes do Harness (incluindo a aplicação interrompida e desfeita). `decisions`: vazio. Referências REF-* listadas. |

Tempos: bootstrap 0,5–3,5 s (com foco, 20,7 s); `spock_boot` 0,0–0,3 s; `search_project` 0,1–5,6 s; revisão 2,7–3,5 s; hook de sessão 0,6 s.

## 10. Hipóteses abertas (não provadas)

1. A IDE carrega `.mcp.json` e hooks, aprova o servidor e injeta a saída do hook no contexto do modelo.
2. O modelo chama `spock_context_bootstrap`, `search_project` e `spock_review_changes` sem hook que force.
3. O Claude Code aceita ler `../pedido-ao-agente.md` (fora do diretório de trabalho) sem pedir permissão.
4. O agente consegue chamar as ferramentas do Spock a partir dos subagentes do Harness.
5. A latência de 20 s do bootstrap com foco é recorrente e não só efeito de partida a frio.
6. As integrações de gestão, itens de trabalho, PR e nuvem entregam o que o código diz com dados reais.
