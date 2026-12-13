# Auditoria de capacidades — estado atual (Fase 0)

> **Data:** 2026-12-12. **Método:** leitura de código em `runtime/`, `intelligence/`, `desktop/`,
> `contracts/` e confronto com documentação histórica. **Nenhuma IDE, modelo pago ou nuvem
> foi exercitada nesta auditoria.** Validação "em ambiente real" usa evidência já registrada
> em [validacao-real.md](../validacao-real.md) e no [ROADMAP](../ROADMAP.md).
>
> Inventário pedido `SPOCK_CAPABILITY_INVENTORY.md`: **ausente**. Esta matriz o substitui
> como referência atualizada.

## Escala de maturidade

| Código | Significado |
| --- | --- |
| **IV** | Implementada e validada em ambiente real (app, IDE, chave ou conta) |
| **IN** | Implementada, com testes automatizados; sem validação real completa |
| **P** | Implementada parcialmente (caminho feliz ou só um adaptador/canal) |
| **UI** | Disponível sobretudo na interface; motor incompleto ou só navegação |
| **PL** | Planejada / proposta documental, sem código de produção |
| **A** | Ausente |
| **BX** | Bloqueada por dependência externa (chave, conta, decisão do dono, orçamento CI) |

Regra desta auditoria: **definição ≠ utilização**. Ferramenta MCP listada ≠ chamada pelo agente.
Agente instalado na IDE ≠ agente governado pelo motor. Configuração Harness ≠ sessão IDE
acompanhada de ponta a ponta.

---

## 1. Matriz resumida

| Capacidade | Maturidade | Reutilizável? | Observação curta |
| --- | --- | --- | --- |
| Universal Boot (orquestração) | **IN** | Sim — núcleo | `BootService`, checkpoints, `spock_boot` nível 0 |
| Intent Recognition (léxico) | **IN** | Sim | `IntentRecognizer`; eval de intenção existe |
| Intent Recognition (modelo) | **P** / **BX** | Parcial | `ModelIntentStage`; não mudou resultados em 14 frases; chave oficial pendente |
| Capability Catalog / Registry | **IN** | Sim | ~54 fichas; teste de consistência (ADR-0016) |
| PermissionEvaluator do Boot | **IN** | Sim | Teto nível 1 (Preparation); mutações viram handoff |
| Home conversacional única | **P** | Parcial | `RequestComposer` + Boot; ainda há `AskKind` prévio e navega para a tela |
| Sessão conversacional persistente | **A** | — | Boots, runs, pipeline e LangGraph são stores distintos; sem chat multi-turno |
| Project Awareness contínuo | **P** | Sim | `BootFactsProbe` + Context Engine; sem branch/workspace vivos na sessão |
| Harness (plano/apply/lock/revert) | **IN** | Sim | Núcleo sólido; Claude/Cursor/Codex projetados |
| Harness em IDE real | **P** / **BX** | Parcial | C3 feito; homologação multi-IDE (C5) pendente |
| Project Brain / índice | **IN** | Sim | SQLite FTS5+símbolos+grafo; PB-1..7; mapa 3D em Conhecimento |
| Canal vetorial (embeddings) | **PL** | — | PoC medida; fora do produto (`EMBEDDINGS_NOT_READY`) |
| Context Engine | **IN** | Sim | **Sete** intents; proveniência; orçamento por consumidor |
| RAG lexical + RRF + glossário | **IN** | Sim | Sem embeddings; `SemanticSimilarity` = stub `not_implemented` |
| Mapa estrutural / relações | **P** | Sim | Grafo no índice; extração limitada a algumas linguagens |
| LangGraph workflows | **IN** | Sim | Só 2 grafos; ideia/pipeline são .NET, não LangGraph |
| Agents Python (planning/arch/judge/investigator) | **P** / **BX** | Sim | Sem tool calling; juízes com modelo dependem de chave |
| Agents Harness (.md) | **IN** | Sim | harness-engineer, code-reviewer, verifier (IDE decide usar) |
| Skills | **P** | Parcial | Markdown estático; genéricas por família de stack |
| Judges / Quality Review | **IN** | Sim | Detectores + juízes; similaridade semântica ausente |
| Evals | **P** | Sim | Datasets e Harness evals; baselines oficiais pendentes |
| ModelGateway + ModelBroker | **IN** | Sim | Proxy loopback; finalidades; `rewrite-query` aceito e **não usado** |
| Separação Model vs Agent vs Intelligence Gateway | **P** | Parcial | Model existe; Agent/Intelligence misturados no uso |
| MCP Server (Spock) | **IN** | Sim | SDK oficial; escopo; dezenas de `spock_*` + cloud/IaC |
| MCP Client (Spock consome terceiros) | **P** | Mínimo | Só cliente OAuth Jira/Atlassian; inventário lê `.mcp.json`; sem runtime genérico |
| Connector Hub (Jira/GitHub/cloud) | **P** / **BX** | Sim | Leitura; Jira OAuth parcial; AWS validado; Azure/GCP sem conta |
| Adaptadores IDE (projeção Harness) | **IN** | Sim | Arquivos/hooks/MCP gerados |
| Controle programático de IDE | **A** / **PL** | — | Sem App Server/SDK integrado; CLI só leitura |
| Engineering pipeline (tarefa→PR) | **P** | Parcial | `Pipeline/` com **16 passos** e `taskId`; **observa** evidências — não implementa nem abre PR |
| Ideas / gestão | **IN** / **BX** | Sim | Gestão determinística testada; ideia depende de modelo |
| Observabilidade / Execution Trace | **P** | Parcial | `ExecutionTraceService` (projeção de boots/deliveries/reviews); sem sessão única |
| Identidade / RBAC / organização | **A** / **PL** | — | Escopo = pasta autorizada; autonomia 3–4 nomeada e sem política |
| Microsoft Agent Framework | **A** | — | Ausente no runtime; ADR-0018 propõe **C** (não adotar agora) |

---

## 2. Detalhamento por área

### 2.1 Universal Boot

| Item | Evidência |
| --- | --- |
| Código | `runtime/Mariliz.Application/Boot/*` (`BootService`, `IntentRecognizer`, `ModelIntentStage`, `CapabilityCatalog`, `BootPlanner`, `PermissionEvaluator`, `TaskBriefComposer`, `FileBootStore`) |
| Protocolo | `boot.start`, `boot.project`, resume/list; MCP `spock_boot` |
| UI | `desktop/ui/src/features/boot`, `features/home` + `RequestComposer` |
| Docs | [universal-boot/README.md](../universal-boot/README.md), [ADR-0010](../architecture/adr/0010-universal-boot.md) |

**Maturidade:** IN. O Boot **coordena** capacidades existentes; não é motor monolítico de execução (alinhado à visão).
Mutações abrem telas. Registro em `projects/<id>/boots/` distinto do diário de execuções.

**Lacuna vs Universal Intelligence Interface:** resposta ainda é card de Boot + navegação, não diálogo
multi-turno com progressive disclosure contínuo; pré-seleção de `AskKind` na Home.

### 2.2 Intent Recognition

| Camada | Estado |
| --- | --- |
| Léxico ponderado + desempate | IN — reprodutível, medido por eval |
| Hint da UI (`AskKind`) | P — reforço, não autoridade (certo); mas a UI ainda exige o tipo |
| Segundo estágio modelo | P / BX — existe; pouco efeito medido; chave oficial |
| Classificação semântica dedicada | A — não há embeddings de intenção |
| Seleção contextual de capacidades (política de uso) | P — disponibilidade por `BootFacts`; sem telemetria "por que não usei X" |

Fluxo atual efetivo: `Intent → Facts → Permission → Plan → Dispatch|Handoff → Checkpoint`.

### 2.3 Project Brain e Context Engine

| Peça | Maturidade | Notas |
| --- | --- | --- |
| Índice por projeto (SQLite) | IN | Incremental por hash |
| Busca lexical BM25 + símbolos + RRF | IN | Glossário pt↔en |
| Embeddings / canal vetorial | PL | PoC sem ganho justificado |
| Context Engine (.NET) | IN | Sete intents (`bootstrap`…`investigation`); classificação de origem |
| Similaridade semântica / rerank aprendido | A / stub | `SemanticSimilarity.Evaluate()` → `not_implemented` |
| Mapa 3D (UI) | IN | Visualização em Conhecimento; não é segunda fonte de verdade |
| Ciclo de vida do conhecimento | P | Envelope/promoção em evolução (PB) |
| Contribuição de volta (agente → memória) | P / PL | `LessonService` (proposta→eval→promoção humana) |
| Atualização do índice só pela IDE | P | Lacuna conhecida: IDE consulta índice que ninguém atualiza |

### 2.4 Harness

| Peça | Maturidade |
| --- | --- |
| Discover → Plan → Approve → Apply → Validate → Revert | IN |
| Lock / revisões / escopo gerenciado | IN |
| Projeção Claude Code / Cursor / Codex | IN (código) / P (validação IDE) |
| Rules/skills por framework fino | P |
| Awareness automático na Home ("sem Harness, configurar?") | P — fatos no Boot; UX conversacional incompleta |
| Segundo fluxo de configuração paralelo | A (bom) — Home deve reusar Configurar |

### 2.5 LangGraph, Agents, Judges, Evals

| Peça | Maturidade |
| --- | --- |
| `engineering.request` (linear) | IN / BX (juiz modelo) |
| `management.investigation` (com laço) | IN |
| Agentes Python sem tools | P |
| Judge independente | IN (estrutura) / BX (modelo) |
| Code Review determinístico + juízes | IN |
| Evals Harness | IN |
| Evals de regressão de agentes com promoção | P (EP-11) |

### 2.6 Model / Agent / Intelligence gateways

| Gateway conceitual | Hoje |
| --- | --- |
| Model Gateway | `ModelGateway` + `ModelBroker` + cofre + finalidades + orçamento — **IN** |
| Agent Gateway | CLI só leitura (`AiToolCatalog`, `AgentRunService`); sem App Server/SDK — **P** |
| Intelligence Gateway | MCP + Context + Boot + Harness — **P** como fachada unificada; peças existem |

### 2.7 MCP e conectores

| Peça | Maturidade |
| --- | --- |
| Servidor MCP Spock | IN (testes de fio; escopo; redação) |
| Tipagem / erros estáveis / cursor | P |
| Cliente MCP genérico | A — só OAuth Jira/Atlassian (`Integrations/OAuth/McpClient.cs`) |
| Inventário `.mcp.json` | IN (leitura; Spock não é runtime cliente de MCPs arbitrários) |
| Jira / GitHub leitura | P / BX |
| Cloud AWS | IV (leitura) |
| Azure / GCP | IN (código) / BX (conta) |

### 2.7b Engineering Pipeline

| Peça | Maturidade |
| --- | --- |
| `PipelineTask` + 16 passos (`PipelineCatalog`) | IN (testes) |
| Ciclo que sincroniza artefatos existentes | IN |
| Condutor que implementa / abre PR | A — `PipelineService` observa; agente externo implementa |
| Planejamento multi-tarefa determinístico | IN |
| Preflight | IN |
| Docs antigos “sem entidade de tarefa” | **Obsoletos** — confrontar com `runtime/.../Pipeline/` |

`PipelineTask.TaskId` é o candidato natural a `traceId` (não criar outra identidade de tarefa).

### 2.8 IDEs

| Capacidade | Claude Code | Cursor | Codex |
| --- | --- | --- | --- |
| Projeção Harness (rules/MCP/hooks/skills) | IN (código) | IN (código) | IN (código) |
| Sessão real homologada | BX / P | BX / P | BX / P |
| Controle programático externo | PL (Agent SDK a investigar) | Unsupported / NotVerified para sessão interna | Supported via SDK/App Server (docs); **A no Spock** |
| Extrair token da assinatura IDE | **Proibido** | **Proibido** | **Proibido** |

### 2.9 Home / UX

| Peça | Maturidade |
| --- | --- |
| Campo central + Boot | IN |
| Eliminar escolha prévia de tipo | P — `AskKind` ainda existe |
| Painel contextual progressivo | P — redesenho de áreas feito; painel de sessão não |
| Navegação preservando sessão/contexto | P — handoff de rota; sem sessão de chat |
| Linguagem sem jargão | P — redesenho avançou; termos técnicos ainda aparecem |

### 2.10 Segurança

| Peça | Maturidade |
| --- | --- |
| Pasta autorizada / PathGuard / SecretScanner | IN |
| Aprovação por hash de plano | IN |
| Cofre SO | IN / BX (Linux/macOS live) |
| Usuário / org / RBAC | A |
| Sandbox de ferramentas do Workspace | A (Workspace ainda não existe) |
| Prompt injection defenses | P — prompts marcam conteúdo não confiável |

---

## 3. O que reutilizar (sem duplicar)

1. **Boot** como único intake (UI, MCP, futuro CLI/hooks) — ADR-0010.
2. **CapabilityCatalog** + testes de consistência — não criar quinto catálogo sem ADR.
3. **Context Engine** + índice Python — única composição de contexto.
4. **HarnessComposition** + fluxo Configurar — único caminho de apply.
5. **ModelGateway/ModelBroker** — Model Gateway da visão.
6. **MCP Server** — superfície do Intelligence Gateway para IDEs.
7. **Quality Review + Judges** — Evaluation Pipeline.
8. **`PipelineTask`** — identidade de tarefa / `traceId`; não inventar outro ciclo.
9. **integration-audit** target (task brief, Stop hook) — roadmap INT encaixa nas Fases 4–6.
10. **Project Brain PB-*** — não reabrir vetorial sem ganho medido.
11. **`ExecutionTraceService`** — evoluir a projeção; não segundo store de eventos.

## 4. O que não confundir

| Aparência | Realidade |
| --- | --- |
| Home com campo de pedido | Não é Workspace multi-turno persistente |
| `spock_boot` no MCP | Só leitura/nível 0; não executa o ciclo de engenharia |
| Agentes `.md` no Harness | Instruções para a IDE; o Spock não os "roda" |
| ModelIntentStage | Não é classificação semântica de intenção |
| Mapa 3D | Visualização do Brain, não store paralelo |
| CLI `agent run` | Leitura; não é Agent Gateway completo |
| Pipeline de 16 passos | Registro/observação de evidências — **não** implementa nem abre PR |
| Cliente MCP do Jira OAuth | Não é runtime genérico para MCPs de terceiros |

## 5. Riscos da Fase 0

| Risco | Impacto |
| --- | --- |
| Duplicar orquestração (Boot + MAF workflows + LangGraph) | Dois donos de interrupt/aprovação |
| Prometer controle de Cursor/Claude além de MCP/hooks | Expectativa falsa |
| Chat Workspace sem separar estado do Harness | Corrida e unlock indevido |
| Cliente MCP + Gateway sem política | Superfície de ataque |
| Vetorial "porque a visão pediu" | Custo sem ganho (já medido) |

## 6. Veredito

A evolução é **viável** porque o núcleo de inteligência já existe. O trabalho dominante é:

1. **UX de entrada** (Home → conversa, sem AskKind obrigatório).
2. **Contrato de sessão** (Workspace) distinto de Boot/Harness.
3. **Fachada Intelligence Gateway** sobre MCP/Context/Harness.
4. **Adaptadores honestos** + PoCs reais (especialmente Codex App Server/SDK).
5. **MAF:** ficar em C (ADR-0018); não bloquear Fases 1–4 com PoC 5.
6. **Fechar lacunas INT/EP** já diagnosticadas, sem novo motor paralelo.

Próximo artefato: [universal-intelligence-architecture.md](universal-intelligence-architecture.md).
