# F4 política por destino v1 — `ContextConsumer`

**Data:** 2026-12-04  
**Escopo:** formalizar **quem** consome o pacote (`Ide` vs `App`) sobre a política já existente (`FeedsKnowledge` × `IdeLevel`). Sem YAML multi-destino.  
**Sucesso (audit):** MCP/hooks (Ide) e tela/CLI (App) não misturam o que cada um pode ver.

## O que passou a existir

| Peça | Onde | Como |
| --- | --- | --- |
| `ContextConsumer` | `Context/ContextConsumer.cs` | `Ide` (padrão), `App` |
| `Compose` / `ComposeAsync` | `ContextEngine` | Parâmetro `consumer` (default `Ide`) |
| Filtro de vínculos | `Build` | Ide omite `IdeLevel.None`; App lista todos |
| Gestão por consumidor | `ContextSources.Management` | `Func<ContextConsumer, ManagementService>` |
| CLI `context` | `CliRunner` | Usa `App` |

## Critérios de aceite

1. Default `Ide` mantém o comportamento MCP/hooks (fonte `None` não aparece).  
2. `App` vê nome/conexão de fonte fechada à IDE no bootstrap.  
3. `contextVersion` é o mesmo para Ide e App (hash da política declarada, não do filtro).  
4. Testes cobrem Ide fechado vs App visível.  
5. Doc desta onda + audit/ROADMAP atualizados.

## Fora deste corte

- YAML `destinations:` (management / workflow / assistant)  
- ADR-0007 aceite do dono por destino  
- Prompt Intelligence com modelo  
- Códigos MCP `SOURCE_STALE` / `SOURCE_NOT_LINKED`

## Próximo

~~`SOURCE_STALE` em tools MCP~~ **Feito** — [MCP_SOURCE_STALE_2026-12.md](MCP_SOURCE_STALE_2026-12.md) + [extensão PR/bootstrap](MCP_SOURCE_STALE_EXTEND_2026-12.md).  
~~Prompt Intelligence com modelo (App)~~ **Feito** — [PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md](PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md). Em seguida: embeddings se o lexical regredir; Agent Runtime.
