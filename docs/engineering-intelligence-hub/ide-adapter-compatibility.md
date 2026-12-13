# Compatibilidade dos adaptadores de IDE

Consulta feita em **2026-12-12**, só em documentação pública. Nada foi instalado nem executado. O rótulo é o que a página
oficial diz hoje, não o que o adaptador do Spock já grava.

| Rótulo | Significado |
| --- | --- |
| `Supported` | A página descreve o comportamento, com o formato que um adaptador pode usar |
| `PartiallySupported` | O recurso existe, mas a página limita superfície, formato ou momento em que ele vale |
| `Unsupported` | A página descreve o evento ou a superfície e não oferece esse efeito |
| `NotVerified` | Não há confirmação na documentação aberta nesta consulta |

A matriz anterior está em [IDE_COMPATIBILITY_MATRIX.md](IDE_COMPATIBILITY_MATRIX.md) (2026-11-30, com o fim de turno em
2026-12-11). O desenho dos adaptadores continua no [ADR-0004](../architecture/adr/0004-adaptadores-multi-ide.md).

## 1. Versões e páginas

| Ferramenta | O que esta consulta achou | Fonte |
| --- | --- | --- |
| Claude Code | Changelog público abre em **2.1.346**, 2026-12-11. Não há entrada de 2026-12-12 na página lida | [code.claude.com/docs/en/changelog](https://code.claude.com/docs/en/changelog) |
| Cursor / Grok Build | Número de versão do editor: `NotVerified`. O changelog do SDK (`@cursor/sdk`) chega a **1.5.4** em 2026-12-03; isso não é a versão do aplicativo. A documentação está em `docs.grok.com/build/…` e o produto aparece como Grok Build. Os caminhos de projeto continuam `.cursor/` | [docs.grok.com/build/agents-window/sdk/changelog](https://docs.grok.com/build/agents-window/sdk/changelog) |
| OpenAI Codex CLI | **0.177.4** estável, publicado em 2026-12-12. Pré-lançamento no mesmo dia: **0.178.0-alpha.5**. A documentação de hooks e MCP está em `learn.chatgpt.com` | [github.com/openai/codex/releases/tag/rust-v0.177.4](https://github.com/openai/codex/releases/tag/rust-v0.177.4), [learn.chatgpt.com/docs/changelog](https://learn.chatgpt.com/docs/changelog) |
| MCP no Claude Code | O runtime v2 (MCP TypeScript SDK 2.0) fala a revisão **2026-07-28**. A spec em si não foi reaberta nesta consulta | [code.claude.com/docs/en/mcp](https://code.claude.com/docs/en/mcp) |

Há duas superfícies no produto que a documentação chama de Grok Build. Elas não leem os mesmos arquivos:

- **Janela de agentes** (aplicativo): `.cursor/rules/*.mdc`, `.cursor/mcp.json`, `.cursor/hooks.json`, `.agents/skills`, `.cursor/skills`.
- **Terminal** (`grok`): `AGENTS.md`, `CLAUDE.md`, `.grok/rules/*.md`. A página do terminal diz que `.cursor/rules` e `.claude/rules` só entram como `*.md` solto, e que **`.mdc` não é carregado**.

O adaptador do Spock grava `.cursor/rules/spock.mdc`. Isso vale para a janela de agentes. No terminal, essa regra não entra.

## 2. Matriz (APIs públicas, 2026-12-12)

| Capacidade | Claude Code | Cursor / Grok Build | Codex |
| --- | --- | --- | --- |
| Instrução persistente do projeto | `Supported`. `CLAUDE.md`, `.claude/CLAUDE.md`, `CLAUDE.local.md`; `@imports` até 4 níveis | `PartiallySupported`. Janela: `.cursor/rules/*.mdc` e `AGENTS.md` aninhado; a ajuda diz que `CLAUDE.md` é sempre aplicado. Terminal: `AGENTS.md` e `CLAUDE.md`, sem teto de tamanho na página; `.mdc` não carrega | `Supported`. `AGENTS.md` no repositório e em `~/.codex/`; o arquivo mais perto do diretório de trabalho vence. O teto de 32 KiB da matriz de novembro **não foi reencontrado** (`NotVerified`) |
| `AGENTS.md` junto com `CLAUDE.md` | `PartiallySupported`. Desde 2.1.277, o padrão lê `AGENTS.md` só quando não há `CLAUDE.md` nem `CLAUDE.local.md` no diretório de trabalho ou acima. O ajuste `claude-md-and-agents-md` carrega os dois. `AGENTS.override.md` não é lido | `Supported` nas duas superfícies, com a ressalva do `.mdc` no terminal | `Supported` como arquivo nativo. `AGENTS.override.md`: `NotVerified` nesta consulta |
| Regras por caminho | `Supported`. `.claude/rules/*.md` com `paths:` | `PartiallySupported`. Janela: `.mdc` com `globs`. Terminal: frontmatter `globs` / `alwaysApply` é removido e a regra vale na sessão inteira; subpastas de `.cursor/rules` não são vasculhadas | `PartiallySupported`. `AGENTS.md` por diretório, o mais próximo vence. Não há `globs` documentado |
| MCP no projeto | `Supported`. `.mcp.json` com `mcpServers`. Aprovação interativa; `claude -p`, SDK e sessão em `bypassPermissions` carregam sem perguntar. `CLAUDE_PROJECT_DIR` no ambiente do servidor; na expansão de `${…}` da config de projeto exige padrão (`${CLAUDE_PROJECT_DIR:-.}`) | `Supported`. `.cursor/mcp.json` e `~/.cursor/mcp.json`. Transports `stdio`, SSE e Streamable HTTP. Variáveis `${workspaceFolder}`, `${userHome}`, `${env:NAME}`. Agentes na nuvem não leem o `mcp.json` da pasta pessoal | `Supported`. `.codex/config.toml`, stdio e Streamable HTTP, com bearer e OAuth. Projeto não confiável: a página de hooks diz que hooks de usuário e de sistema ainda carregam; o detalhe de "MCP só em projeto confiável" **não foi reaberto** (`NotVerified`) |
| MCP resources | `Supported`. `@servidor:uri` | `Supported`. A tabela de protocolo da janela lista Resources | `NotVerified`. Ausente da seção "Supported MCP features" |
| MCP prompts | `Supported`. `/mcp__servidor__prompt` e `/servidor:prompt` | `Supported`. A mesma tabela lista Prompts | `NotVerified`. Ausente dessa seção |
| `structuredContent` / `outputSchema` | `NotVerified` | `NotVerified`. A tabela de protocolo não cita | `NotVerified` |
| `tools/list_changed` | `Supported`. Tools, prompts e resources; em `-p` e no SDK só a lista de tools é atualizada. No runtime v2 a notificação chega por um stream que o cliente reabre com limites | `NotVerified` | `NotVerified`. Há catálogo em cache e stdio preguiçoso (`startup_readiness = "catalog"`); a página não diz o que faz com a notificação |
| Elicitação | `Supported`. Diálogo de formulário e de URL; o hook `ElicitationResult` existe. Na nuvem e em sessão não interativa a resposta pode não existir | `Supported` na tabela da janela, sem separar formulário e URL | `NotVerified`. O ajuste `approval_policy.granular.mcp_elicitations` da matriz de novembro não aparece na página atual de MCP |
| Roots | `PartiallySupported`. `roots/list` é atendido fora da nuvem; a página manda não depender disso em sessão na nuvem nem no chat do claude.ai | `Supported` na tabela da janela. A spec MCP continua com roots descontinuado; isso é da spec, não desta página | `NotVerified` |
| Hook de início de sessão com contexto | `Supported`. `SessionStart` em `.claude/settings.json`. `additionalContext` ou saída padrão, teto de 10.000 caracteres. `type: "mcp_tool"` no lançamento é ignorado, porque o MCP ainda não subiu | `PartiallySupported` na janela. `sessionStart` em `.cursor/hooks.json` aceita `additional_context`, mas a página diz que o hook é fire-and-forget: o loop **não espera** e `continue: false` não impede a sessão. No terminal o evento `SessionStart` existe; o texto recuperado **não** descreve campo de contexto (`NotVerified` nessa superfície) | `Supported`. `SessionStart` em `.codex/hooks.json` ou em `[hooks]` no `config.toml`. `additionalContext`; acima de cerca de 2.500 tokens o texto vai para disco e o modelo recebe um recorte. `SessionStart` pode rodar antes do MCP estar pronto e, nesse caso, não bloqueia a sessão |
| Hook por prompt que injeta contexto | `Supported`. `UserPromptSubmit`, prazo padrão de 30 s. `additionalContext` entra no contexto; `decision: "block"` impede o prompt e o `reason` não entra no contexto | `Unsupported` para injeção. Na janela, `beforeSubmitPrompt` só devolve `continue` e `user_message`. No terminal, `UserPromptSubmit` bloqueia com saída 2 ou `decision: "block"`, e a página diz que o `reason` é mostrado à pessoa e **não** entra no contexto do modelo | `Supported`. `UserPromptSubmit` com `additionalContext` |
| Hook cujo tratador chama uma ferramenta MCP | `Supported`, tipo `mcp_tool`. Não roda em `SessionStart` de lançamento nem em `Setup` | `Unsupported` na janela: os exemplos são comando. Existem `beforeMCPExecution` e `afterMCPExecution`, que observam uma chamada que o agente já ia fazer; não são um hook que invoca ferramenta. No terminal: `NotVerified` | `Supported`, tipo `mcp_tool`. Tipos `prompt` e `agent` são lidos e ignorados. Erro, servidor ausente ou ferramenta ausente não bloqueiam a operação |
| Hook de fim de turno que reabre o agente | `Supported`. `Stop` não roda em interrupção (`Interrupt`); erro de API vai para `StopFailure`. `decision: "block"` mais `reason`, ou saída 2, continua o turno. Entrada com `stop_hook_active` e `last_assistant_message`. Teto de 8 continuações seguidas, zerado quando o modelo chama uma ferramenta; `CLAUDE_CODE_STOP_HOOK_BLOCK_CAP` sobe o teto. `mcp_tool` é um tipo de hook geral, inclusive onde o MCP já está no ar | `PartiallySupported` na janela. `stop` devolve `followup_message`, e a página diz que isso só é consumido quando `status` é `completed` (`aborted` e `error` não continuam). `loop_count` e `loop_limit` (padrão 5 por script). O JSON não é o `decision`/`reason` do Claude Code. No terminal o evento `Stop` existe (prazo padrão de 600 s); o texto recuperado **não** descreve continuação (`NotVerified`) | `Supported`. `Stop` com `decision: "block"` e `reason`, ou saída 2 no stderr. Texto puro na saída é inválido. Entrada com `turn_id`, `stop_hook_active` e `last_assistant_message`. `continue: false` de qualquer hook correspondente vence a continuação. Interrupção é o evento `Interrupt`, que não reinicia o turno. O que ocorre em erro de API ou em `/review` continua `NotVerified` |
| Skills | `Supported`. `.claude/skills/<nome>/SKILL.md`. Skills vindas de servidor MCP estavam em beta em novembro; esta consulta não reabriu essa página (`NotVerified` para o estado do beta) | `PartiallySupported`. Janela: `.agents/skills`, `.cursor/skills`, e por compatibilidade `.claude/skills` e `.codex/skills`. Terminal: `.grok/skills` e `~/.agents/skills`; a página diz que `~/.agents/skills` é a única pasta lida pelas duas superfícies | `Supported`. `.agents/skills/<nome>/SKILL.md`, com `scripts/`, `references/` e `assets/` opcionais |
| Subagentes | `NotVerified` nesta consulta (a página de subagentes não foi aberta; o código do Spock ainda grava `.claude/agents`) | `NotVerified` nesta consulta | `NotVerified` nesta consulta |
| Plugin | `NotVerified` nesta consulta (a página de plugins não foi reaberta) | `Supported` como pacote. `plugin.json` descobre `skills/`, `rules/`, `hooks/hooks.json` e `mcp.json`. Não foi conferido o que o marketplace exige | `PartiallySupported`. `plugin.json` na raiz no formato Agent Plugins; `.codex-plugin/` segue como reserva. Hooks de ciclo de vida: a página de plugins limita isso a plugins de desktop instalados à mão |

## 3. O que o Spock já grava

Código em `runtime/Mariliz.Application/Harness/` (`Catalog`, `HarnessComposition`, `SettingsMerger`, `CursorHooksMerger`) e no
comando `spock context` (`ContextHookEntry`). `AiEnvironments.Supported` é Claude Code, Cursor e Codex. Os testes de
adaptador existem (`ClaudeCodeAdapterTests`, `CursorAdapterTests`, `CodexAdapterTests`, `HookScriptTests`). A matriz de
novembro já registrava que Cursor e Codex não tinham sido executados numa instalação real, e que faltava uma sessão
logada de Claude Code. Esta consulta também não executou nenhuma IDE.

| Peça | Claude Code | Cursor | Codex |
| --- | --- | --- | --- |
| Instrução | Bloco gerenciado em `CLAUDE.md` | `.cursor/rules/spock.mdc` (`alwaysApply`) | Bloco gerenciado em `AGENTS.md` |
| MCP | `.mcp.json`, comando `spock mcp --project-dir` | `.cursor/mcp.json` | tabela no `.codex/config.toml` |
| Hooks que o Harness mescla | `SessionStart`, `UserPromptSubmit` e `Stop` em `.claude/settings.json`, mais o hook de política | `sessionStart` e `stop` em `.cursor/hooks.json` (`--ide cursor`; Stop emite `followup_message`, #690) | `SessionStart`, `UserPromptSubmit` e `Stop` em `.codex/hooks.json` (`decision`/`reason`, #693) |
| Fim de turno no diagnóstico | PartiallySupported / SpockProjection — surface `EndOfTurn` (`decision`/`reason`; sem RealSession) | PartiallySupported / SpockProjection — `followup_message` só se `completed` (sem RealSession) | PartiallySupported / SpockProjection — surface `EndOfTurn` (`decision`/`reason`; sem RealSession) |
| Honesty UI (limites) | Painel via `surface` em `ide.diagnostics` quando o adaptador declara EndOfTurn (#697 em aberto) | Cartões a partir de `surface`/`title`/`note` (janela × terminal; aviso MCP) | Disclosure Fim do turno com `decision`/`reason` (#694 em aberto) |
| Skills do contrato | `.claude/skills` | `.agents/skills` | `.agents/skills` |
| Subagentes do catálogo | `.claude/agents` (Harness Engineer, Code Reviewer, Verifier) | não há projeção própria | não há projeção própria |

O `Stop` do Claude Code e do Codex chama `spock context stop` e, quando há alteração sem revisão, escreve
`{"decision":"block","reason":…}`. A janela de agentes do Grok Build / Cursor lê outro JSON: `spock context stop --ide cursor`
emite `{"followup_message":…}` só com `status: "completed"` e `loop_count=0` (#690). Projeção ≠ sessão real:
nenhum destes três carrega rótulo `Supported` / `RealSession` sem prova INT-00.

O bootstrap de sessão deixa de ser determinístico na janela de agentes. A página de 2026-12-09 diz que `sessionStart` não
segura o loop. O arquivo de regra (`.mdc` com `alwaysApply`) continua sendo o caminho que a janela carrega no início. O
hook de sessão é reserva, e pode chegar tarde.

Nenhuma das três páginas garante que o modelo chame uma ferramenta MCP em todo prompt. O que a documentação torna
repetível:

1. Arquivo de instrução no início da sessão, com a ressalva do `.mdc` no terminal do Grok Build e a ressalva do
   `AGENTS.md` quando já existe `CLAUDE.md` no Claude Code.
2. Hook de sessão que injeta texto: Claude Code e Codex. Na janela de agentes, o campo existe e o loop não espera.
3. Hook por prompt que injeta texto: Claude Code e Codex. Não na janela nem no terminal do Grok Build.
4. Hook de fim de turno que reabre: Claude Code e Codex, no formato `decision`/`reason`. Na janela de agentes, só
   `followup_message` depois de `completed`.

O servidor MCP do Spock é o processo `spock mcp` (stdio, `ModelContextProtocol.Core` 2.4.0, ADR-0009). Ele oferece as
ferramentas fixas de `McpCatalog` (37 na contagem do ADR-0016) mais as leituras de nuvem liberadas pelo projeto. A saída
leva texto e `structuredContent` juntos, porque o tratamento de resultado só estruturado segue `NotVerified` nos três
clientes. O Spock anuncia `tools.listChanged` e envia a notificação quando as leituras de nuvem mudam; só o Claude Code
documenta que consome essa notificação.

## 4. O que mudou desde 2026-11-30

| Fato novo | Efeito no adaptador |
| --- | --- |
| `sessionStart` da janela de agentes é fire-and-forget | O plano não pode tratar esse hook como entrega garantida antes do primeiro prompt. A regra `.mdc` continua sendo a entrega da janela |
| O terminal não carrega `.mdc` | Quem usa o terminal `grok` não vê `.cursor/rules/spock.mdc`. `AGENTS.md` é a projeção que as duas superfícies leem |
| `beforeSubmitPrompt` / `UserPromptSubmit` do Grok Build não injetam contexto | Nada a acrescentar no Cursor. O que o Spock faz hoje (só sessão) continua alinhado com a página |
| `stop` da janela só continua quando `status` é `completed`, e o campo é `followup_message` | Feito (#690): `spock context stop --ide cursor` emite `followup_message` nesse caso; sem RealSession |
| Claude Code 2.1.346: teto de 8 continuações do `Stop` zera quando há chamada de ferramenta; dá para subir com `CLAUDE_CODE_STOP_HOOK_BLOCK_CAP` | A guarda "uma reabertura por pendência" continua tendo de morar no Spock. O teto do cliente não é um contrato estável |
| Codex 0.177.4: `Stop` documentado com `decision: "block"`, saída 2, `stop_hook_active` e `Interrupt` separado | Feito (#693): Harness grava Stop em `.codex/hooks.json` no formato `decision`/`reason`; sem RealSession |
| Honesty UI deixa de ser só Cursor | Em aberto (#694/#697): painel de limites lê `surface` de `ide.diagnostics` (Cursor + Codex; Claude EndOfTurn) |
| Codex: resources, prompts, elicitation e `list_changed` não estão na lista de recursos MCP suportados | Não desenhar o adaptador em cima deles |
| Skills da janela também leem `.claude/skills` e `.codex/skills`; o terminal não | `.agents/skills` segue a pasta comum da janela e do Codex. Não é a pasta do terminal |

## 5. Lacunas desta consulta

- Nenhuma IDE foi executada. Conformidade do arquivo gerado com o cliente real continua por teste de instalação, como o
  ADR-0004 pede.
- `structuredContent` / `outputSchema` nos três.
- Resources, prompts, roots, elicitation e `tools/list_changed` no Codex.
- Versão do aplicativo Grok Build / Cursor, e se o terminal injeta contexto em `SessionStart` ou continua a partir de `Stop`.
- Subagentes e o formato de plugin do Claude Code; subagentes do Cursor e do Codex.
- Estado atual do beta de skills servidas por MCP no Claude Code.
- O teto de 32 KiB do `AGENTS.md` do Codex e a exigência de projeto confiável para o MCP do Codex não foram reencontrados.

## 6. Fontes abertas em 2026-12-12

| Ferramenta | Páginas |
| --- | --- |
| Claude Code | [memory](https://code.claude.com/docs/en/memory), [mcp](https://code.claude.com/docs/en/mcp), [hooks](https://code.claude.com/docs/en/hooks), [changelog](https://code.claude.com/docs/en/changelog) |
| Cursor / Grok Build | [rules da janela](https://docs.grok.com/build/agents-window/rules), [hooks da janela](https://docs.grok.com/build/agents-window/hooks), [mcp da janela](https://docs.grok.com/build/agents-window/mcp), [skills da janela](https://docs.grok.com/build/agents-window/skills), [plugins](https://docs.grok.com/build/agents-window/reference/plugins), [AGENTS.md do terminal](https://docs.grok.com/build/features/project-rules), [hooks do terminal](https://docs.grok.com/build/features/hooks) |
| Codex | [hooks](https://learn.chatgpt.com/docs/hooks), [mcp](https://learn.chatgpt.com/docs/extend/mcp), [customization](https://learn.chatgpt.com/docs/customization/overview), [plugins](https://developers.openai.com/plugins/build/plugins), [releases](https://github.com/openai/codex/releases/tag/rust-v0.177.4) |
