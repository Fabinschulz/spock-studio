# Pipeline de contexto e inteligência

> Project Brain + Context Engine + RAG + política de seleção.
> Bases: [project-brain](../project-brain/README.md), [CONTEXT_ENGINE.md](../engineering-intelligence-hub/CONTEXT_ENGINE.md),
> [ADR-0002](../architecture/adr/0002-context-engine.md).

## 1. Fontes de verdade

| Fonte | Papel |
| --- | --- |
| Índice SQLite do projeto | Trechos, símbolos, (relações/atividade em evolução) |
| Context Engine | Composição por intenção + orçamento + proveniência |
| Decisões / perfil / Harness / integrações | Seções do pacote canônico |
| Mapa 3D | **Visualização** do Brain — não store paralelo |

## 2. Recuperação

| Canal | Estado | Política |
| --- | --- | --- |
| Lexical BM25 (FTS5) | Em produção | Sempre base |
| Símbolos | Em produção | Código / "onde fica" |
| RRF + glossário | Em produção | Fusão (sem modelo; `rewrite-query` do broker não é chamado) |
| Relações / estrutura | Parcial | Impacto / arquitetura |
| Atividade / git | Parcial / evolução PB | "por que mudou" |
| Embeddings | **Fora** (PB-8) | Só com ganho medido |
| Similaridade semântica | Stub | `not_implemented` — não apresentar como métrica |

Não enviar o projeto inteiro ao modelo. Contexto específico por intenção e papel do agente.
Registrar fontes, relevância, referências e limitações. Se evidência insuficiente: **dizer**.
Proibir preenchimento inventado.

## 3. Política de seleção contextual

Entrada: `IntentDecision` + `BootFacts` + classe de operação + orçamento.

Saída: conjunto de pieces `{brain, lexical, structural, harness, connectors, history, …}`
com motivo include/exclude.

Controles obrigatórios em toda request: escopo, auth, audit, evaluation mínima conforme risco.

## 4. Consumidores únicos

UI, workflows LangGraph, MCP e futuro Workspace usam o **mesmo** Context Engine /
`ProjectIndexSearch`. Proibido montar contexto ad hoc na UI.

## 5. Frescor

IDE-only usage precisa de caminho de refresh (lacuna conhecida). Boot/MCP devem
sinalizar índice stale e oferecer `engineering.knowledge_refresh` (prep) ou handoff.
