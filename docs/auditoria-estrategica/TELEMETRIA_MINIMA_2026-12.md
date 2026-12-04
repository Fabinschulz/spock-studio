# Telemetria mínima — latência, tokens, erros

**Data:** 2026-12-04  
**Escopo:** instrumentação local sem OTel/SaaS. Tokens já existiam; esta onda acrescenta **duração** e **falhas** no caminho de modelo e MCP.  
**Sucesso (audit):** painel Uso deixa de mentir sobre “só tokens”.

## O que passou a existir

| Sinal | Onde | Como |
| --- | --- | --- |
| Tokens / custo estimado | `run.usage`, broker | Já havia; mantido |
| `durationMs` por chamada de modelo | `ChatCompletion`, broker, diário (`JournalModelLine`) | `Stopwatch` em `ChatOnceAsync` |
| `durationMs` por tool MCP | Auditoria `ide.context.read` / `ide.denied` | `Stopwatch` em `McpServer.CallAsync` |
| `failedRuns` | `run.usage.totals` / por projeto | Diário com `Error` ou estado `failed` |
| Erros do proxy de modelo | `ModelUsage.Errors` ao fechar a grant | Contagem em falhas `MODEL_*` do broker |

## Critérios de aceite

1. Resposta ok do broker inclui `durationMs` ≥ 0.  
2. `run.usage.totals` expõe `durationMs` e `failedRuns`.  
3. Evento de auditoria MCP traz `durationMs`.  
4. UI Uso mostra latência total e execuções com erro.

## Fora deste corte

- OpenTelemetry / export remoto  
- Percentis (p50/p95) persistidos  
- Dashboard separado de MCP (só audit + Uso)

## Próximo

~~MCP resources + `contextVersion`~~ **Feito** — [MCP_CONTEXT_RESOURCES_2026-12.md](MCP_CONTEXT_RESOURCES_2026-12.md).  
~~Prompt Intelligence v1~~ **Feito** — [PROMPT_INTELLIGENCE_V1_2026-12.md](PROMPT_INTELLIGENCE_V1_2026-12.md).  
~~F4 ContextConsumer~~ **Feito** — [F4_CONTEXT_DESTINATION_V1_2026-12.md](F4_CONTEXT_DESTINATION_V1_2026-12.md).  
~~`SOURCE_STALE`~~ **Feito** — [MCP_SOURCE_STALE_2026-12.md](MCP_SOURCE_STALE_2026-12.md) + [extensão](MCP_SOURCE_STALE_EXTEND_2026-12.md).  
~~Prompt Intelligence com modelo (App)~~ **Feito** — [PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md](PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md). Em seguida: embeddings se o lexical regredir; Agent Runtime.
