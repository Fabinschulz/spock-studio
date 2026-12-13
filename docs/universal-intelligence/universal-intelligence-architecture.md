# Arquitetura — Universal Intelligence

> Evolução da arquitetura atual (Clean Architecture / DDD no motor .NET + Python `intelligence/`
> + UI React + host Tauri). **Não** inventa uma pilha paralela. ADR: [0017](../architecture/adr/0017-universal-intelligence-gateway.md).

## 1. Componentes (visão)

```text
┌──────────────────────────────── desktop / host ────────────────────────────────┐
│  Home (conversa) │ Workspace UI │ Telas de domínio │ Adaptadores de projeto   │
└────────────┬───────────────────────────┬───────────────────────────────────────┘
             │ protocolo NDJSON          │
┌────────────▼───────────────────────────▼───────────────────────────────────────┐
│                         Mariliz.Application                                      │
│  Boot (intake) ──► CapabilityRegistry ──► Domain services                         │
│       │                     │                                                    │
│       ├── ContextEngine ◄───┤                                                    │
│       ├── Harness* ◄────────┤                                                    │
│       ├── Quality / Judges  │                                                    │
│       ├── ModelGateway      │                                                    │
│       ├── AgentRuntime*     │  (* novos contratos finos; serviços existentes)   │
│       └── IdeAdapterHost*   │                                                    │
│  McpServer ── Intelligence Gateway surface                                      │
└────────────┬───────────────────────────┬───────────────────────────────────────┘
             │                           │
   ┌─────────▼─────────┐       ┌─────────▼─────────┐
   │ Infrastructure    │       │ intelligence/     │
   │ Vault · Files ·   │       │ LangGraph · RAG   │
   │ Python process    │       │ Index · Agents    │
   └───────────────────┘       └───────────────────┘
```

## 2. Contratos conceituais

Nomes abaixo são **referência**. Preferir interfaces/serviços já existentes quando bastarem.

| Conceito | Papel | Âncora atual |
| --- | --- | --- |
| `IUniversalBoot` | Intake, plano, checkpoint | `BootService` |
| `IIntentRecognizer` | Intent estruturado e rastreável | `IntentRecognizer` (+ estágio modelo) |
| `ICapabilityRegistry` | Catálogo e disponibilidade | `CapabilityRegistry` / `CapabilityCatalog` |
| `IProjectContextProvider` | Awareness do projeto | `BootFactsProbe` + `ContextEngine` |
| `IIntelligenceGateway` | Fachada Context+Harness+MCP+Brain | A criar como composição, não cópia |
| `IModelGateway` | Modelos e orçamento | `ModelGateway` / `ModelBroker` |
| `IAgentRuntime` | Execução em runtime externo/oficial | Estender `AgentRunService` + adaptadores |
| `IIdeAdapter` | Declara capacidades Supported/… | Hoje: projeções em `Harness` / `AiEnvironments` |
| `IHarnessOrchestrator` | Único apply/validate | Fluxo Configurar / `HarnessComposition` |
| `IExecutionStore` | Estado transacional de execução | Diários / checkpoint LangGraph |
| `IWorkspaceSessionStore` | Histórico conversacional | **Novo** (ADR-0019) — distinto de Boot/Harness/Pipeline |
| `IEvaluationPipeline` | Judges/Evals independentes | Quality + Python judge |
| `IExecutionTelemetry` | Evidências observáveis | `ExecutionTraceService` + auditoria (evoluir; correlacionar a `PipelineTask.TaskId`) |

### Fronteiras versionadas

| Par | Contrato |
| --- | --- |
| UI ↔ Motor | Protocolo NDJSON + métodos; UI **não** conhece LangGraph/MAF |
| Motor ↔ Python | Schemas `contracts/schemas/intelligence/` e `ai/` |
| Motor ↔ IDE | MCP + arquivos Harness + hooks; App Server/SDK só via `IIdeAdapter` |
| Persistência | `boots/` ≠ `execution/` ≠ `sessions/` (Workspace) ≠ lock do Harness |

## 3. Fluxo de uma solicitação (sequência)

```text
Usuário (Home ou IDE)
    │
    ▼
Universal Boot
    │  origin: ui | mcp | hook | cli | session
    │  resolve: projeto, facts, harness state
    ▼
IntentRecognizer  →  IntentDecision { capability, confidence, source, question? }
    │
    ▼
PermissionEvaluator (determinístico)
    │
    ▼
Capability policy (quais pieces: Brain, RAG, Harness, Judge…)
    │
    ├─ Direct read/prep  → dispatch método existente → summary na conversa
    ├─ Handoff           → resposta conversacional + navegação com contexto
    └─ Workspace exec*   → AgentRuntime / workflow (Fase 3+) com Evaluation
    │
    ▼
Audit + Telemetry (o que usou / pulou / por quê)
```

\* Workspace exec não existe ainda; Fase 3. Até lá, handoff para telas/workflows atuais.

## 4. Diagrama de decisão de capacidades

```text
                    ┌─ risco baixo + leitura ──► Direct Boot
Intent resolvida ───┼─ mutação projeto/nuvem ──► Handoff (tela + aprovação)
                    ├─ engenharia multi-step ──► Workflow LangGraph (+ Harness check)
                    └─ ambíguo ────────────────► Clarificação (nunca chute)
```

## 5. Project Awareness (obrigatório antes de execução)

Antes de acionar capacidade sensível, o Boot/sessão deve conhecer (quando disponível):

projeto, repositório, branch (quando houver), stack, Harness, Brain freshness, integrações,
modelo/agente, skills, MCP, histórico recente, qualidade.

Se não houver projeto: perguntar. **Não** associar execução a projeto por mera inferência.

## 6. Política de seleção contextual

Para cada capacidade auxiliar (RAG, Brain, Judge, …):

| Registro | Conteúdo |
| --- | --- |
| used | sim/não |
| reason | por que entrou ou ficou de fora |
| evidence | ids/hashes/contagens (sem segredo) |

Objetivo: utilização inteligente, não checklist teatral.

## 7. Migração

1. Manter Boot e catálogo; evoluir intent e UX da Home (Fase 1).
2. Expor `IIntelligenceGateway` como fachada sobre Context+MCP+Harness (Fase 2).
3. Introduzir `WorkspaceSession` sem misturar com Harness lock (Fase 3).
4. Formalizar `IIdeAdapter` e PoCs (Fase 4).
5. MAF fora do runtime (ADR-0018 / estratégia C); on-ramp A só com ADR nova.

Plano: [universal-intelligence-roadmap.md](universal-intelligence-roadmap.md).
