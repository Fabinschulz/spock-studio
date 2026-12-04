# MCP `SOURCE_STALE` — extensão PR + bootstrap

**Data:** 2026-12-04  
**Escopo:** mesmo aviso `_meta.spock/warningCode` em `spock_pull_request_status` e em pacotes MCP com item de integração `freshness: stale`.  
**Base:** [MCP_SOURCE_STALE_2026-12.md](MCP_SOURCE_STALE_2026-12.md).

## O que passou a existir

| Peça | Onde | Como |
| --- | --- | --- |
| PR | `PullRequestStatusTool` + `IClock` | Reusa `McpSourceFreshness` (sync incompleta ou `asOf` > 24 h) |
| Bootstrap / intents MCP | `ContextBootstrapTool.Reply` | Warning se algum item `classification=integration` e `freshness=stale` (sem reconsultar `SyncedData`) |

## Critérios de aceite

1. PR com sync incompleta → sucesso + `SOURCE_STALE` + limitation.  
2. PR com fonte fresca → sem warning.  
3. Bootstrap com conexão stale → `SOURCE_STALE`; profile/index stale sozinho → sem esse código.  
4. Schemas de saída inalterados (aviso só em `_meta` / limitations).

## Fora deste corte

- `SOURCE_NOT_LINKED`  
- Management / métricas com warning meta  
- Alinhar Connections incompletas do engine ao mesmo critério do Focus (opcional)

## Próximo

~~Prompt Intelligence com modelo (App)~~ **Feito** — [PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md](PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md). Em seguida: embeddings se o lexical regredir; Agent Runtime.
