# SPOCK Workspace — ambiente conversacional nativo

> Modo 1 da visão. ADR: [0019](../architecture/adr/0019-workspace-session-persistence.md).

## 1. Objetivo

Permitir que o usuário trabalhe **dentro** do Spock com sessão persistente, sem virar
um dashboard permanente nem um segundo Cursor.

## 2. Layout

```text
┌──────────────────────────────────────────────────────────┐
│ Projeto · Ambiente · Modelo · Harness · Conexões         │  (barra enxuta)
├────────────────────────────┬─────────────────────────────┤
│                            │  Contexto (progressive)     │
│   Conversa principal       │  — projeto / Brain          │
│   (mensagens, planos,      │  — agentes / ferramentas    │
│    aprovações, evidências) │  — plano / execuções        │
│                            │  — bloqueios                │
│                            │  detalhes sob demanda       │
└────────────────────────────┴─────────────────────────────┘
```

Progressive disclosure: só o necessário para a decisão atual; jargão (RAG, Judge, MCP)
com explicação curta quando aparecer.

## 3. Capacidades da sessão

Criar/retomar conversas; alternar projeto (com confirmação se execução ativa); anexar
arquivos/imagens/trechos; solicitar análises; acompanhar agentes; listar ferramentas;
aprovar operações; ver evidências.

## 4. Persistência — três stores distintos

| Store | Conteúdo | Não mistura com |
| --- | --- | --- |
| **WorkspaceSession** (novo) | Mensagens, anexos refs, bootIds, navigation crumbs | Lock Harness |
| **Boot** (`boots/`) | Intake, plano, checkpoints de orquestração | Chat livre |
| **Execution** (diário / LangGraph) | Workflow, aprovação, undo | Histórico conversacional |

Fechar o app e reabrir deve restaurar a sessão sem reabrir lock de Harness por engano.

## 5. Relação com o Boot

Toda mensagem do usuário passa pelo Boot (ou reusa capability já resolvida na sessão).
O Workspace **não** despacha LangGraph direto da UI.

## 6. Faseamento

| Fase | Entrega |
| --- | --- |
| 1 | Home conversacional + resultado Boot na timeline da conversa (ainda single-turn) |
| 3 | Session store, multi-turn, painel contextual, anexos |
| 3+ | Execução nativa com AgentRuntime + observabilidade na conversa |

POC 1: mensagem → Boot → capacidade real → resultado na conversa.
