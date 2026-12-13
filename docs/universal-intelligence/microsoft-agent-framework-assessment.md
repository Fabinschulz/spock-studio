# Avaliação — Microsoft Agent Framework (resumo Universal Intelligence)

> **Data:** 2026-12-12. Avaliação completa (pacotes, capacidades, fontes):  
> [../engineering-intelligence-hub/microsoft-agent-framework-assessment.md](../engineering-intelligence-hub/microsoft-agent-framework-assessment.md).  
> Decisão: [ADR-0018](../architecture/adr/0018-langgraph-maf-boundary.md) ·  
> [langgraph-maf-architecture-decision.md](langgraph-maf-architecture-decision.md).

## 1. Situação

| Item | Estado |
| --- | --- |
| Core `Microsoft.Agents.AI` | Estável **1.29.0** (2026-12-07), MIT, `net10.0`/`net11.0` |
| Workflows / OpenAI / Anthropic | Estáveis 1.29.0 |
| Foundry / Hosting / A2A / DevUI | Preview / rc / alpha |
| No código do Spock | **Ausente** (só detecção de dependência de projeto) |

## 2. Sobreposição com o Spock

| Área MAF | Sobreposição | Nota |
| --- | --- | --- |
| Workflows / HITL / checkpoints | **Colide** com LangGraph | Não adotar |
| Agents / sessions / middleware / tools | Útil só para agente .NET futuro | On-ramp A, não agora |
| MCP | Cliente | Spock é **servidor** |
| `HarnessAgent` | Nome enganoso | ≠ Harness Spock |
| RAG / OTel / evals | Parcialmente útil sem o laço | Avaliar à parte se necessário |

## 3. Recomendação

**Estratégia C:** não adicionar `Microsoft.Agents.AI*` ao runtime.

**A** permanece o único caminho futuro (agente in-process atrás do `ModelBroker`, sem workflows MAF),
com ADR nova — não está adotado. **B** rejeitado.

PoC 5 é opcional; não bloqueia Workspace nem Gateway IDE.
