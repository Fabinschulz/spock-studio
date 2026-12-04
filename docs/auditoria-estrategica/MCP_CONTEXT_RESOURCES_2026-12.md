# MCP resources + `contextVersion`

**Data:** 2026-12-04  
**Escopo:** resources MCP de leitura com invalidação local (sem OTel, sem prompts MCP, sem profile/rules extras).  
**Sucesso (audit):** IDE pode anexar o pacote bootstrap e ser avisada quando o contexto declarado muda.

## O que passou a existir

| Peça | Onde | Como |
| --- | --- | --- |
| Capacidade `resources` + `listChanged` | `McpServer` | Anunciada só com `IMcpResources` |
| URI `spock://project/{projectId}/context` | `McpContextResources` | Mesmo pacote de `spock_context_bootstrap` |
| `_meta.contextVersion` | list + read | Hash já calculado pelo Context Engine |
| `notifications/resources/list_changed` | vigia do `McpServer` | Mesmo intervalo das tools vivas (5 s) |
| Auditoria | `ide.context_read` / `ide.denied` | URI, versão, latência; sem corpo |

## Critérios de aceite

1. `initialize` anuncia `resources.listChanged` quando o catálogo está ligado.  
2. `resources/list` devolve a URI do projeto no escopo com `contextVersion` em `_meta`.  
3. `resources/read` devolve o texto do bootstrap; `_meta` traz `contextVersion` (e `composedAt`).  
4. URI fora do padrão → erro JSON-RPC com `INVALID_ARGUMENT`.  
5. Mudança de assinatura (`uri@version`) → `notifications/resources/list_changed`.

## Fora deste corte

- Resources `profile` / `rules` e prompts MCP  
- Subscribe por resource (só `list_changed`)  
- Cliente MCP no Spock  
- Prompt Intelligence (expansão de pedido)

## Próximo

~~Prompt Intelligence~~ **Feito (v1)** — [PROMPT_INTELLIGENCE_V1_2026-12.md](PROMPT_INTELLIGENCE_V1_2026-12.md). Em seguida: PoC embeddings se o dataset lexical pedir, ou Agent Runtime.
