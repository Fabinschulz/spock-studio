# Matriz de compatibilidade dos adaptadores de IDE

> **Data:** 2026-12-12. Este arquivo é a visão **Universal Intelligence** (o que o Spock
> implementa × o que as IDEs documentam × o que falta provar).
>
> Consulta detalhada só em docs públicas (sem IDE executada):  
> [../engineering-intelligence-hub/ide-adapter-compatibility.md](../engineering-intelligence-hub/ide-adapter-compatibility.md)  
> Matriz histórica: [IDE_COMPATIBILITY_MATRIX.md](../engineering-intelligence-hub/IDE_COMPATIBILITY_MATRIX.md).

Estados: **Supported** · **PartiallySupported** · **Unsupported** · **NotVerified**

> **Fonte viva (código):** `IIdeAdapter` / `IdeAdapterCatalog` em `runtime/Mariliz.Application/Ide/`,
> exposta em `ide.diagnostics` → `ides[].capabilities`. Esta tabela resume; o motor é a verdade.

## 1. Matriz resumida (capacidade × IDE × Spock)

| Capacidade | Claude Code (docs) | Cursor / Grok Build (docs) | Codex (docs) | No Spock hoje |
| --- | --- | --- | --- | --- |
| MCP (stdio projeto) | Supported | Supported | Supported | Supported (servidor + grava config) |
| Hooks SessionStart / contexto | Supported | PartiallySupported — janela **fire-and-forget** (não espera) | Supported | PartiallySupported (gerados; homologação pendente) |
| Hook por prompt (injeção) | Supported | Unsupported | Supported | PartiallySupported (só onde a IDE permite) |
| Hook Stop / reabertura | Supported (`decision`/`reason`) | PartiallySupported (`followup_message` só se `completed`) | Supported (`decision`/`reason`) | Claude/Codex: PartiallySupported `decision`/`reason` + surface EndOfTurn (sem RealSession); Cursor: `followup_message` (#690/#693; Claude EndOfTurn em #697) |
| Contexto inicial (arquivo) | Supported | PartiallySupported — `.mdc` na **janela**; terminal **não** carrega `.mdc` | Supported | Supported (projeção); risco no terminal `grok` |
| Skills / subagents arquivos | Supported | PartiallySupported (pastas diferem janela×terminal) | Supported | Supported (catálogo limitado; subagentes sobretudo Claude) |
| Execução programática externa | PartiallySupported / NotVerified (SDK) | Unsupported / NotVerified p/ agente da UI | Supported (SDK + App Server, **docs**) | Absent — [POC 3 stub](poc-3-codex-app-server.md); sem cliente Spock |
| Streaming / sessões / aprovações via API | NotVerified | NotVerified | Supported (App Server, **docs**) | Absent — sem RealSession / App Server no Spock |
| Observabilidade da sessão IDE | PartiallySupported | PartiallySupported | PartiallySupported | PartiallySupported (audit MCP; trace parcial) |
| Usar assinatura da IDE como API Spock | Unsupported | Unsupported | Unsupported | **Proibido** |

## 2. Deltas que mudam o desenho (2026-12-12)

| Fato | Efeito |
| --- | --- |
| `sessionStart` da janela Cursor é fire-and-forget | Bootstrap determinístico na janela = regra `.mdc`, não o hook |
| Terminal `grok` não carrega `.mdc` | Quem usa só o terminal não vê `spock.mdc`; precisa de `AGENTS.md` |
| Stop do Cursor usa `followup_message`, não `decision`/`reason` | `spock context stop --ide cursor` emite `{"followup_message"}` só com `status=completed` e `loop_count=0`; sem RealSession |
| Codex documenta Stop no formato Claude | `HookCodexStop` grava Stop em `.codex/hooks.json` com `spock context stop` (sem RealSession) |
| Claude Stop projetado sem RealSession | Honesty UI: surface `end_of_turn` + PartiallySupported (paridade Codex); sem claim Supported (#697) |
| Nenhuma IDE executada nesta consulta | Supported no Spock ≠ sessão real homologada |

## 3. O que o Spock já grava (código)

| Peça | Claude Code | Cursor | Codex |
| --- | --- | --- | --- |
| Instrução | Bloco em `CLAUDE.md` | `.cursor/rules/spock.mdc` | Bloco em `AGENTS.md` |
| MCP | `.mcp.json` → `spock mcp --project-dir` | `.cursor/mcp.json` | `.codex/config.toml` |
| Hooks | SessionStart, UserPromptSubmit, Stop (+ política) | sessionStart + stop (`followup_message`) | SessionStart, UserPromptSubmit, Stop |
| Skills | `.claude/skills` | `.agents/skills` | `.agents/skills` |
| Subagentes catálogo | `.claude/agents` | — | — |

Testes de adaptador existem; **prova em IDE instalada** continua aberta (C5 / POC 2–4).

## 4. PoCs obrigatórias

| POC | Objetivo |
| --- | --- |
| 2 | IDE → MCP: tools, Brain, lexical, Harness, audit |
| 3 | Codex App Server/SDK: controles reais — stub documental ([poc-3-codex-app-server.md](poc-3-codex-app-server.md)); integração aberta |
| 4 | Cursor/Codex/Claude: limites honestos na UI a partir de `surface` em `ide.diagnostics` (janela × terminal; Stop JSON; #694/#697) |

## 5. Regras de honestidade

1. Supported só com prova (teste de conformidade ou sessão real).
2. PartiallySupported quando a IDE permite só um subconjunto.
3. Nunca marcar Supported só porque o arquivo foi gerado.
4. Manter a matriz do hub e esta resumida alinhadas a cada entrega de adaptador.
