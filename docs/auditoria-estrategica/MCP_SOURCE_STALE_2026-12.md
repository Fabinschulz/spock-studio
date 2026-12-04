# MCP `SOURCE_STALE` (aviso)

**Data:** 2026-12-04  
**Escopo:** código estável de frescor como **aviso** (não erro) em tools MCP que já expõem `asOf`/`complete`.  
**Sucesso (audit):** agente lê `_meta.spock/warningCode` sem perder `structuredContent`.

## O que passou a existir

| Peça | Onde | Como |
| --- | --- | --- |
| `McpErrorCodes.SourceStale` | `McpTool.cs` | Fora de `IsDenial` |
| `McpReply.WarningCode` + `_meta spock/warningCode` | `McpServer` | Só em sucesso (`isError: false`) |
| Detecção | `McpSourceFreshness` | Sync incompleta **ou** `asOf` > 24 h (`ContextEngine.IntegrationFreshFor`) |
| Wire | `spock_work_item_context` | Limitation + warning meta |

## Critérios de aceite

1. Sync incompleta → sucesso + `SOURCE_STALE` em `_meta` + limitation.  
2. Sync ok com `asOf` recente → sem warning.  
3. Schema de saída do work item inalterado (aviso só em `_meta` / limitations).  
4. Sem throw / `isError` por frescor.

## Fora deste corte

- `SOURCE_NOT_LINKED`  
- Aviso em bootstrap / pull request / management (próximo micro-corte)  
- Resync automático

## Próximo

Estender o aviso a `spock_pull_request_status` e pacotes com `freshness: stale`, ou Prompt Intelligence com modelo sob política.
