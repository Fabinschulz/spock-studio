# Prompt Intelligence v1 — brief com evidências

**Data:** 2026-12-04  
**Escopo:** pedido vago → brief estruturado com evidências do índice, **sem modelo** e **sem reescrever** o texto da pessoa.  
**Sucesso (audit):** IDE/agente recebe `originalText` intacto + trechos do projeto + limitações explícitas (não inventa escopo).

## O que passou a existir

| Peça | Onde | Como |
| --- | --- | --- |
| `PromptBriefComposer` | `Context/PromptBrief.cs` | Normaliza (redação) + monta brief determinístico |
| Tool `spock_prompt_brief` | MCP | Mesmo `ProjectIndexSearch` de `search_project` |
| Contrato | `spock_prompt_brief.output.schema.json` | `originalText`, `clarifiedBrief`, `evidence[]`, `limitations[]` |
| Auditoria | `ide.context_read` | Caminhos e contagem; **sem** corpo do pedido |

## Critérios de aceite

1. Resposta inclui `originalText` igual ao pedido (após redação/corte de tamanho).  
2. Com índice e match, `evidence` tem ≥ 1 item com `path`/`startLine`.  
3. Sem match ou sem índice: `evidence` vazio e `limitations` honestas.  
4. Sem chamada a modelo / `rewrite-query` / `ModelIntentStage`.  
5. Trilha não grava o texto do pedido.

## Fora deste corte

- Reescrita por LLM ou `rewrite-query`  
- Auto-preencher o composer / hook `context prompt`  
- Prompts MCP e resources `profile`/`rules`  
- Ligação automática ao Boot ou ao workflow de especificação

## Próximo

~~F4 consumidor Ide/App~~ **Feito** — [F4_CONTEXT_DESTINATION_V1_2026-12.md](F4_CONTEXT_DESTINATION_V1_2026-12.md).  
~~`SOURCE_STALE`~~ **Feito** — [MCP_SOURCE_STALE_2026-12.md](MCP_SOURCE_STALE_2026-12.md) + [extensão PR/bootstrap](MCP_SOURCE_STALE_EXTEND_2026-12.md).  
~~Modelo sob política App~~ **Feito** — [PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md](PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md). Em seguida: embeddings se o lexical regredir; Agent Runtime.
