# Prompt Intelligence (modelo) v1 — expansão App-only

**Data:** 2026-12-04  
**Escopo:** brief determinístico (v1) + expansão por modelo **só** sob `ContextConsumer.App` (`context.promptBrief`). MCP `spock_prompt_brief` permanece **sem modelo**. O pedido original **nunca** é reescrito.  
**Sucesso (audit):** App recebe `modelState` used/failed/unavailable com claims citando só evidências já listadas; Ide/MCP não chama chat.

## O que passou a existir

| Peça | Onde | Como |
| --- | --- | --- |
| `PromptBriefModelStage` | `Context/PromptBriefModelStage.cs` | Uma chamada, JSON estrito, fail-closed; timeout 20s |
| `PromptBriefModelResult` / claims | `Context/PromptBriefExpansion.cs` | Estados `skipped` / `unavailable` / `failed` / `used` |
| `PromptBriefComposer.ApplyModel` | `Context/PromptBrief.cs` | Anexa leitura/claims sem tocar em `OriginalText` |
| `PromptBriefService` | `Context/PromptBriefService.cs` | Ide devolve v1; App chama modelo se configurado |
| Protocolo | `context.promptBrief` | `ContextRequestHandler` + `ContextConsumer.App` |
| MCP | `spock_prompt_brief` | Continua composer-only; schema sem `modelState` |

## Critérios de aceite

1. `OriginalText` permanece igual ao pedido (após redação/corte) em used, failed e unavailable.  
2. Claims só com `evidenceIndexes` válidos (0-based) da lista já entregue; sem evidência, claims inventados falham.  
3. Ide / MCP: nenhuma chamada a chat mesmo com gateway injetado.  
4. App sem modelo: `modelState=unavailable` e limitação `PROMPT_BRIEF_MODEL_UNAVAILABLE`.  
5. Resposta inválida / timeout / `MODEL_NOT_CONFIGURED`: `failed` com código; brief determinístico permanece útil.  
6. Schema MCP **não** ganha campos de modelo (required fields inalterados).

## Fora deste corte

- Modelo no MCP / hooks Ide  
- Reescrita do pedido ou `rewrite-query`  
- Auto-preencher composer / ligação automática ao Boot  
- Embeddings / Agent Runtime

## Próximo

PoC embeddings se o lexical regredir; Agent Runtime com tools allowlisted depois.
