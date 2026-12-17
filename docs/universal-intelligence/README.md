# Universal Intelligence Gateway

> Fase 0 (auditoria e viabilidade) da evolução do Spock para uma camada universal de
> inteligência, contexto e governança. Data: 2026-12-12. Base: `master` atual do repositório.
>
> Princípio: **o modelo raciocina e produz; o Spock contextualiza, orienta, governa, amplia e valida.**

## O que é este pacote

O Spock já possui Boot, Context Engine, Harness, MCP, Project Brain, juízes e workflows.
O que falta para a visão de *Universal Intelligence* não é reinventar esses blocos: é **unir
a entrada conversacional**, **tornar o núcleo consumível por Workspace e por IDEs** e
**provar a integração real** onde hoje só há projeção de arquivos.

Este pacote preserva o histórico (ADRs 0001–0016, hub, integration-audit, project-brain,
universal-boot) e confronta documentação antiga com o código.

**Não existe** `SPOCK_CAPABILITY_INVENTORY.md` no repositório. Os equivalentes históricos são:

| Documento | Papel |
| --- | --- |
| [Boot/CapabilityCatalog.cs](../../runtime/Mariliz.Application/Boot/CapabilityCatalog.cs) | Fonte viva das 55 fichas do Boot |
| [SPOCK_AI_ENGINEERING_CAPABILITIES.md](../ai-engineering-platform/SPOCK_AI_ENGINEERING_CAPABILITIES.md) | Matriz de AI Engineering (2026-11-17) |
| [SPOCK_CURRENT_STATE.md](../ai-engineering-platform/SPOCK_CURRENT_STATE.md) | Diagnóstico de código (2026-11-17) |
| [MCP_CAPABILITY_CATALOG.md](../engineering-intelligence-hub/MCP_CAPABILITY_CATALOG.md) | Ferramentas MCP (parcialmente desatualizado; ver ADR-0016) |
| [ADR-0016](../architecture/adr/0016-catalogos-de-capacidade-nao-derivam-de-uma-fonte.md) | Por que há quatro catálogos distintos |

## Índice dos entregáveis

| Documento | Conteúdo |
| --- | --- |
| [universal-intelligence-vision.md](universal-intelligence-vision.md) | Visão de produto: Workspace + Intelligence Gateway |
| [current-state-capability-audit.md](current-state-capability-audit.md) | Auditoria e matriz de maturidade (Fase 0) |
| [universal-intelligence-architecture.md](universal-intelligence-architecture.md) | Arquitetura-alvo e contratos |
| [universal-intent-routing.md](universal-intent-routing.md) | Intent Recognition e roteamento |
| [spock-workspace-architecture.md](spock-workspace-architecture.md) | Sessão conversacional nativa |
| [spock-intelligence-gateway.md](spock-intelligence-gateway.md) | Camada para IDEs externas |
| [ide-adapter-compatibility.md](ide-adapter-compatibility.md) | Matriz Claude / Cursor / Codex (resumo UI); detalhe em [hub](../engineering-intelligence-hub/ide-adapter-compatibility.md) |
| [microsoft-agent-framework-assessment.md](microsoft-agent-framework-assessment.md) | Resumo MAF; detalhe em [hub](../engineering-intelligence-hub/microsoft-agent-framework-assessment.md) |
| [langgraph-maf-architecture-decision.md](langgraph-maf-architecture-decision.md) | Fronteira LangGraph × MAF (decisão C) |
| [harness-unification.md](harness-unification.md) | Harness universal e awareness |
| [intelligence-context-pipeline.md](intelligence-context-pipeline.md) | Brain, Context Engine, RAG |
| [quality-governance-architecture.md](quality-governance-architecture.md) | Judges, Evals, Quality |
| [security-and-permissions.md](security-and-permissions.md) | Identidade, RBAC, sandbox |
| [universal-intelligence-roadmap.md](universal-intelligence-roadmap.md) | Fases 0–7, POCs e aceite |

## ADRs deste ciclo

| ADR | Assunto |
| --- | --- |
| [0017](../architecture/adr/0017-universal-intelligence-gateway.md) | Dual mode Workspace + Gateway sobre o mesmo núcleo |
| [0018](../architecture/adr/0018-langgraph-maf-boundary.md) | Estratégia C: sem MAF agora; A só como on-ramp futuro |
| [0019](../architecture/adr/0019-workspace-session-persistence.md) | Sessão conversacional distinta do Boot e do Harness |
| [0020](../architecture/adr/0020-turno-de-conversa-com-ferramentas.md) | Turno de conversa: o modelo propõe leituras do catálogo, o motor autoriza cada uma |
| [0021](../architecture/adr/0021-contexto-do-trabalho-e-bloqueantes.md) | Contexto do trabalho (branch, PR, tarefa) e investigação de bloqueantes com evidência |

## Relação com estudos anteriores

- [universal-boot](../universal-boot/README.md) e [ADR-0010](../architecture/adr/0010-universal-boot.md) — o Boot permanece o intake.
- [integration-audit](../integration-audit/README.md) — lacunas L1–L12 e roadmap INT-* continuam válidos; este pacote as encaixa na visão dual-mode.
- [project-brain](../project-brain/README.md) — PB-1..7 em implementação; canal vetorial fora (PB-8).
- [redesign/navegacao-por-intencao.md](../redesign/navegacao-por-intencao.md) — Home já usa Boot; ainda exige escolha prévia de tipo de atividade.
- [IDE_COMPATIBILITY_MATRIX.md](../engineering-intelligence-hub/IDE_COMPATIBILITY_MATRIX.md) — base documental; a matriz deste pacote marca o que foi *provado em código* vs só documentado.
