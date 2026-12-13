# Matriz de compatibilidade das IDEs e agentes

> Parte do estudo [Engineering Intelligence Hub](README.md). **Consulta refeita em 2026-11-30, só em documentação
> oficial** (lista de fontes no §7; a primeira consulta foi em 2026-11-16). Nada foi instalado nem executado. "Não
> verificado" = sem confirmação oficial encontrada. Esta matriz envelhece rápido: em duas semanas mudaram a versão das
> cinco ferramentas, o endereço da documentação de uma delas e o lugar onde outra lê skills (§2). Cada adaptador deve ter
> um teste de conformidade com a versão mínima suportada, e a matriz deve ser revista a cada entrega do SPOCK Connect.

## 1. Versões consultadas

| Ferramenta | Em 2026-11-16 | Em 2026-11-30 | Data da versão |
| --- | --- | --- | --- |
| Claude Code | 2.1.325 | 2.1.332 | 2026-11-25 |
| Cursor | Editor 3.27; CLI v2026.10.22 | **Não verificado**: o changelog não traz número de versão (última entrada 2026-11-06) | — |
| OpenAI Codex CLI | 0.169.0 | 0.172.0 estável (0.174.0-alpha.9 em pré-lançamento) | 2026-11-24 |
| Gemini CLI | v0.68.0 | v0.71.1 estável | 2026-11-24 |
| GitHub Copilot (VS Code) | VS Code 1.146 | VS Code 1.148 | 2026-11-25 |
| Especificação MCP | 2026-07-28 | 2026-07-28 (continua a atual) | — |
| SDK C# do MCP | decisão pendente | `ModelContextProtocol` 2.4.0, Apache-2.0, o que o Spock usa ([ADR-0009](../architecture/adr/0009-sdk-oficial-do-mcp.md)) | 2026-11-07 |

## 2. O que mudou entre 16/11 e 30/11

| Mudança | Efeito no SPOCK |
| --- | --- |
| A documentação do Cursor passou a ser servida em `docs.grok.com/build/…` (as URLs de `cursor.com/docs` redirecionam; conferido abrindo a página em 30/11), com o produto apresentado como "Grok Build": a janela de agentes e um terminal `grok`. Os caminhos do projeto continuam `.cursor/`. Não achamos comunicado oficial da troca de nome | Nenhuma mudança no adaptador hoje. O terminal `grok` é uma superfície nova, com configuração própria (`.grok/config.toml`, `.grok/rules`, `.grok/agents`), que também lê `.cursor/mcp.json`, `.mcp.json` e `.cursor/rules`. O nome exibido na tela do Spock e as fontes desta matriz precisam acompanhar |
| Cursor: na janela de agentes, hooks de projeto rodam sem etapa separada de confiança; no terminal, exigem `/hooks-trust` (prazo padrão de 5 s) | O aviso que o plano dá hoje ("o Cursor só roda hooks de projeto em workspace confiável") precisa distinguir as duas superfícies |
| Copilot: as skills do harness Copilot ficam em `.github/skills` e `~/.copilot/skills`; `.agents/skills` pertence ao harness Codex dentro do VS Code | A matriz de 16/11 estava errada neste ponto. Um adaptador Copilot precisa gravar em `.github/skills`; `.agents/skills` não serve de pasta comum para ele |
| Copilot: o VS Code organiza a documentação por harness (Copilot, Claude, Codex e Local); o harness Local está marcado para remoção em fevereiro de 2027. A configuração guiada de `.mcp.json` na raiz depende do ajuste experimental `chat.mcp.workspaceRootConfig.enabled` | O adaptador Copilot (P2) só deve ser desenhado depois de fevereiro, ou contra o harness Copilot apenas |
| Codex: hook que chama ferramenta MCP passou a ser suportado; o manifesto de plugin principal é `plugin.json` na raiz (formato "Agent Plugins"), com `.codex-plugin/` como reserva; a 0.172.0 sobe servidores stdio sob demanda, com a lista de ferramentas em cache | A lista em cache reforça que mudança de ferramentas precisa de `tools/list_changed` ou de reinício. Um formato de plugin comum a Codex e Cursor reduz o custo do pacote de usuário (A2) |
| Claude Code: no `.mcp.json`, `${CLAUDE_PROJECT_DIR}` só existe no ambiente do servidor; como variável de expansão exige padrão (`${CLAUDE_PROJECT_DIR:-.}`) | O Spock grava `spock mcp --project-dir .`, que não depende da variável. Nada a mudar |
| Claude Code 2.1.332: skills vindas de servidores MCP (beta); elicitação por formulário e por URL; o cliente fala a revisão 2026-07-28 | Skills pelo MCP podem, no futuro, dispensar a cópia em `.claude/skills`. Não usar enquanto for beta |
| Antigravity 2.0 (aplicativo, CLI e IDE) documenta o que lê: `AGENTS.md` e `GEMINI.md` (sem aninhamento) e `.agents/{rules,skills,agents,plugins,hooks.json,mcp_config.json}` | O adaptador do lado Google deve mirar o Antigravity, não o Gemini CLI. Os eventos de hook dele não estão documentados |

## 3. Matriz

| Capacidade | Claude Code | Cursor | Codex | Gemini CLI | Copilot (VS Code) |
| --- | --- | --- | --- | --- | --- |
| Instrução persistente do projeto | **Sim**: `CLAUDE.md` ou `.claude/CLAUDE.md`, `@imports` até 4 níveis; `CLAUDE.local.md` | **Sim**: `.cursor/rules/*.mdc` (`.md` simples é ignorado), `AGENTS.md`. Leitura de `CLAUDE.md` pelo CLI: não verificado | **Sim**: `AGENTS.md` (e `AGENTS.override.md`), até 32 KiB, sem imports | **Sim**: `GEMINI.md` hierárquico, `@file.md` | **Sim**: `.github/copilot-instructions.md`, `AGENTS.md` |
| `AGENTS.md` | **Sim** (≥ 2.1.277), por padrão só sem `CLAUDE.md` nem `CLAUDE.local.md`; há ajuste para carregar os dois | **Sim**, inclusive aninhado | **Nativo** | **Parcial**: por `context.fileName` | **Sim**, o mais próximo vence |
| Regras condicionais por caminho | **Sim**: `.claude/rules/*.md` com `paths:` | **Sim**: `.mdc` com `globs` | **Parcial**: `AGENTS.md` por diretório | **Parcial**: `GEMINI.md` por diretório | **Sim**: `.github/instructions/*.instructions.md` com `applyTo` |
| MCP no projeto | **Sim**: `.mcp.json`, com aprovação interativa (modo `-p` e SDK carregam sem perguntar) | **Sim**: `.cursor/mcp.json`, aprovação por padrão | **Sim**: `.codex/config.toml`, só em projeto confiável; stdio e HTTP | **Sim**: `.gemini/settings.json`, só em pasta confiável | **Sim**: `.mcp.json` na raiz, com a ressalva do ajuste experimental (§2) |
| Variável de pasta do projeto na config | `${VAR:-padrão}`; `${CLAUDE_PROJECT_DIR}` só com padrão | `${workspaceFolder}`, `${userHome}`, `${env:X}` | Não verificado (args relativos) | `$VAR`, `${VAR}` | `${NAME:-padrão}` |
| MCP resources | **Sim** (`@servidor:uri`) | **Sim** | Não verificado | **Sim** | **Parcial** (só para MCP Apps) |
| MCP prompts | **Sim** (`/mcp__servidor__prompt`) | **Sim** | Não verificado | **Sim** | **Não** |
| `structuredContent` / `outputSchema` | Não verificado | Não verificado | Não verificado | Não verificado | Não verificado |
| `tools/list_changed` | **Sim** (ferramentas, prompts e resources; só ferramentas em `-p` e SDK) | Não verificado | Não verificado (lista em cache desde a 0.172.0) | Não verificado | Não verificado |
| Elicitação | **Sim** (formulário e URL) | **Sim** | **Opcional**: recusada, salvo `approval_policy.granular.mcp_elicitations = true` | Não verificado | **Sim** (formulário e URL) |
| Roots | **Sim** | **Sim** | Não verificado | Não verificado | **Parcial**; roots está **descontinuado** na spec 2026-07-28 |
| Hook de início de sessão com contexto | **Sim**: `SessionStart` (`additionalContext` ou saída padrão, até 10.000 caracteres) | **Sim**: `sessionStart` (`additional_context`) | **Sim**: `SessionStart` (~2.500 tokens; saída padrão ou `additionalContext`) | **Sim**: `SessionStart` (a saída tem que ser só JSON) | **Sim**: `sessionStart` (Preview, pasta confiável, prazo de 30 s) |
| Hook por prompt com injeção de contexto | **Sim**: `UserPromptSubmit` (prazo de 30 s) | **Não**: `beforeSubmitPrompt` só permite ou bloqueia | **Sim**: `UserPromptSubmit` | **Sim**: `BeforeAgent` | **Não**: a saída de `userPromptSubmitted` é descartada |
| Hook que chama ferramenta MCP | **Sim**: tipo `mcp_tool` (não no `SessionStart` de lançamento) | Não | **Sim** | Não verificado | Não |
| Hook de fim de turno que reabre o agente (INT-05) | **Sim**: `Stop` em `.claude/settings.json`; `{"decision":"block","reason":…}` ou saída 2 reabre; entrada com `stop_hook_active` e `last_assistant_message`; teto de 8 reaberturas seguidas; **não roda** em interrupção do usuário (evento `Interrupt`) e erro de API vai para `StopFailure`; aceita o tipo `mcp_tool` | **Sim** na janela de agentes: `stop` em `.cursor/hooks.json`; `followup_message` vira a próxima mensagem do usuário; entrada com `status` (`completed`, `aborted`, `error`) e `loop_count`; `loop_limit` por script, padrão 5. No terminal `grok`: `Stop` existe, mas a página o lista fora dos eventos que bloqueiam e não descreve como continuar | **Sim**: `Stop` em `.codex/hooks.json` (projeto confiável); `{"decision":"block","reason":…}` ou saída 2 vira novo prompt; entrada com `turn_id`, `stop_hook_active`, `last_assistant_message`; texto puro na saída é inválido. A página não diz o que ocorre em interrupção, erro, `/review` ou CLI × aplicativo | **Sim**: `AfterAgent` em `settings.json`; `decision: "deny"` ou saída 2 refaz a resposta; entrada com `prompt_response` e `stop_hook_active`. O aviso oficial manda migrar para o Antigravity (CLI substituído em 18/06/2026) | **Sim**: `agentStop` (camelCase) ou `Stop` (formato do VS Code) em `.github/hooks/*.json`; `decision: "block"` com `reason` força outro turno; `stop_hook_active`; teto de 8 bloqueios seguidos; prazo padrão de 30 s |
| Skills | `.claude/skills/<n>/SKILL.md` | `.cursor/skills`, `.agents/skills` (lê também `.claude/skills` e `.codex/skills`); `name` igual à pasta | `.agents/skills` | `.gemini/skills`, `.agents/skills` | `.github/skills`, `~/.copilot/skills` |
| Subagentes | `.claude/agents/*.md` | `.cursor/agents/*.md` (lê `.claude/agents` e `.grok/agents`) | `.codex/agents/*.toml` | `.gemini/agents/*.md` | `.github/agents/*.agent.md` |
| Plugin / extensão | `.claude-plugin/plugin.json` + marketplace | `.cursor-plugin/plugin.json`; também `plugin.json` na raiz (só skills e MCP) | `plugin.json` na raiz; `.codex-plugin/` como reserva | `gemini-extension.json` | `plugin.json`; marketplaces em Preview |
| Confiança exigida | Aprovação do servidor de projeto | Aprovação por ferramenta MCP; hooks: nenhuma na janela de agentes, `/hooks-trust` no terminal | Projeto confiável; hooks por hash | Pasta confiável; hooks com impressão digital | Pasta confiável; controles enterprise |

**Fim de turno (acrescentado em 2026-12-11, INT-05).** As cinco documentam um hook que roda quando o agente termina de responder e pode reabri-lo com um texto. O que muda entre elas e pesa no desenho do Spock: (a) todas trazem uma guarda contra laço (`stop_hook_active` em Claude Code, Codex, Gemini CLI e Copilot; `loop_count` e `loop_limit` no Cursor), então "no máximo uma reabertura por revisão pendente" é o Spock que precisa garantir, guardando o estado ele mesmo; (b) o Cursor devolve `status` (`aborted` e `error`), o Claude Code simplesmente não roda em interrupção, e Codex e Copilot não documentam o caso, então o hook não pode supor que sempre há um fim limpo; (c) só o Claude Code documenta que o hook pode chamar uma ferramenta MCP no `Stop`; nas outras o hook é um comando, que no Spock é o executável `spock`; (d) o terminal `grok` do Cursor não descreve como continuar a partir de `Stop`, então ali o lembrete é só "sugerido". Nada disto foi executado: é o que a documentação diz, e parte da leitura das páginas do Claude Code, do Codex e do Copilot veio de resumo da página, não do texto literal (§7). Nos issues abertos do repositório do Codex há relatos de que o `Stop` não roda quando o turno termina por erro de API e quando o turno é um `/review`; são relatos de usuários, não documentação, e ficam como hipótese até a rodada INT-00.

O indício de 16/11 de que o Cursor descarta resultado só estruturado não foi reencontrado na documentação. O Spock continua
mandando texto junto com `structuredContent` em toda resposta, o que dispensa a confirmação.

## 4. O que é garantido, e o que não é

**Nenhuma das cinco ferramentas garante chamar uma ferramenta MCP em todo prompt.** O que é determinístico:

1. **Arquivo de instrução carregado no início da sessão** (todas). Releitura depois da compactação documentada no Claude
   Code para o arquivo da raiz.
2. **Hook de início de sessão que injeta texto** (todas, Copilot em Preview).
3. **Hook por prompt que injeta texto**: Claude Code, Codex e Gemini CLI. **Não** no Cursor nem no Copilot.

4. **Hook de fim de turno que reabre o agente** (as cinco, com as ressalvas da nota do §3): é onde o Spock pode lembrar a revisão antes de o trabalho ser dado como pronto. Determinístico só onde o evento roda; não roda em interrupção no Claude Code.

Consequência para o desenho ([ADR-0003](../architecture/adr/0003-persistencia-de-contexto.md)):
- o bootstrap de sessão é **determinístico** nas cinco (hook) e **instruído** como reserva (arquivo);
- o contexto vivo por prompt é **determinístico** em três e **instruído** em duas;
- a ferramenta MCP é sempre o caminho completo; o hook entrega um resumo curto e diz o que buscar.

## 5. Pontos que mudaram o desenho

| Fato | Efeito no SPOCK |
| --- | --- |
| A spec MCP 2026-07-28 é stateless: sem `initialize`, sem sessão, sem `ping`, com `server/discover` obrigatório; pedidos do servidor ao cliente (elicitação, sampling, roots) viram pedidos de várias idas e voltas; `subscriptions/listen` substitui a assinatura de resources. As revisões com handshake (≤ 2025-11-25) seguem interoperáveis | Decidido em 17/11: o Spock usa o SDK oficial C# (ADR-0009), que atende as revisões antigas e a nova. Falta conferir, com um cliente real, em que revisão cada IDE negocia |
| Roots, sampling, logging e registro dinâmico de cliente estão descontinuados (remoção não antes de 2027-07-28) | Reforça o vínculo por `--project`/`--project-dir` na configuração. Não desenhar nada sobre sampling |
| `outputSchema` aceita qualquer JSON Schema 2020-12 e `structuredContent` qualquer valor JSON | Os contratos em `contracts/schemas/mcp/` já são 2020-12 |
| `.mcp.json` na raiz é lido por Claude Code e pelo harness Copilot do VS Code (este, com ressalva) | Um arquivo pode atender dois clientes; formato comum `mcpServers` |
| Cursor e Codex leem `.agents/skills`; o Copilot **não** (corrigido em 30/11) | `.agents/skills` é a pasta comum de Codex, Cursor, Gemini CLI e Antigravity; Claude Code e Copilot têm pasta própria |
| `AGENTS.md` é lido por quatro das cinco, e pelo Antigravity | `AGENTS.md` é a projeção comum, como o adaptador Codex já faz |
| Gemini CLI: o aviso oficial manda usar o Antigravity, inclusive para o modelo mais novo | Adaptador do lado Google em P2, mirando o Antigravity |
| Claude Code adia ferramentas (tool search ligado): as `instructions` do servidor e a descrição de cada ferramenta pesam mais | Descrições de ferramenta escritas como intenção ("use para…") e instruções do servidor curtas |
| Limite de saída MCP no Claude Code: 25.000 tokens por padrão | Respostas com orçamento próprio, bem abaixo disso |

## 6. Implicações por adaptador

| Adaptador | Instrução | MCP | Hooks | Skills/agentes | Estado |
| --- | --- | --- | --- | --- | --- |
| Claude Code | Bloco gerenciado no `CLAUDE.md` | `.mcp.json` | `SessionStart`, `UserPromptSubmit` e `Stop` (`decision`/`reason`) em `.claude/settings.json` | `.claude/agents`, `.claude/skills` | **Projeção feita** (C2 / INT-05); falta RealSession; honesty EndOfTurn via surface em #697 |
| Codex | Bloco gerenciado no `AGENTS.md` | `.codex/config.toml` | `SessionStart`, `UserPromptSubmit` e `Stop` (`decision`/`reason`, #693) em `.codex/hooks.json` | `.agents/skills` | **Projeção feita** (C3); nunca rodou no Codex instalado; sem RealSession |
| Cursor | `.cursor/rules/spock.mdc` (`alwaysApply`) | `.cursor/mcp.json` | `sessionStart` + `stop` (`followup_message`, #690) em `.cursor/hooks.json`; **sem** hook por prompt | `.agents/skills` ou `.claude/skills` | **Projeção feita** (C3); nunca rodou no Cursor instalado; terminal `grok` sem continuação documentada |
| Copilot | `AGENTS.md` (+ `.github/copilot-instructions.md` se já existir) | `.mcp.json` | `sessionStart` (Preview) em `.github/hooks/*.json` | `.github/skills`, `.github/agents` | P2, depois da remoção do harness Local |
| Antigravity / Gemini CLI | `AGENTS.md` | `.agents/mcp_config.json` (Antigravity) ou `.gemini/settings.json` | `.agents/hooks.json` (eventos não documentados) ou `SessionStart`/`BeforeAgent` | `.agents/skills` | P2, depois de saber qual produto o cliente usa |

## 7. Fontes (consultadas em 2026-11-30)

| Ferramenta | Fontes |
| --- | --- |
| Claude Code | code.claude.com/docs/en/memory, /mcp, /hooks (Stop, StopFailure, Interrupt, `mcp_tool`; lido em 2026-12-11), /skills, /plugins-reference, /changelog |
| Cursor | docs.grok.com/build/agents-window/rules, /hooks (`stop`, lido em 2026-12-11), docs.grok.com/build/features/hooks (terminal), /mcp, /hooks, /skills, /subagents, /plugins; docs.grok.com/build/features/mcp-servers (destino dos redirecionamentos de cursor.com/docs) |
| Codex | learn.chatgpt.com/docs/agent-configuration/agents-md, /extend/mcp, /hooks (`Stop`, lido em 2026-12-11; `developers.openai.com/codex/hooks` redireciona para cá), /config-file/config-reference, /build-skills, /agent-configuration/subagents; developers.openai.com/codex/plugins/build; github.com/openai/codex/releases |
| Gemini CLI e Antigravity | geminicli.com/docs/cli/gemini-md, /tools/mcp-server, /hooks, /hooks/reference (`AfterAgent`, lido em 2026-12-11), /cli/skills, /core/subagents, /extensions/reference; antigravity.google/docs/customization-discovery |
| Copilot | code.visualstudio.com/docs/copilot/customization/custom-instructions, /hooks, /custom-agents; code.visualstudio.com/docs/agents/reference/mcp-configuration, /agent-skills-reference; code.visualstudio.com/api/extension-guides/ai/mcp; docs.github.com/en/copilot/reference/hooks-configuration (`agentStop`, lido em 2026-12-11) |
| MCP | modelcontextprotocol.io/specification/versioning, /2026-07-28/changelog, /2026-07-28/deprecated; nuget.org/packages/ModelContextProtocol; github.com/modelcontextprotocol/csharp-sdk/releases |

Lacunas da pesquisa: o tratamento de `structuredContent` não está documentado em nenhum dos cinco clientes; resources e
prompts MCP no Codex; a versão do Cursor e a leitura de `CLAUDE.md` pelo CLI dele; os eventos de hook do Antigravity; a
página de formatos de plugin do VS Code não foi aberta. Nenhuma IDE foi executada: tudo acima é o que a documentação diz.

Lacunas da linha de fim de turno (2026-12-11): o texto literal da seção `Stop` do Claude Code, do Codex e do Copilot não foi conferido palavra por palavra (veio de resumo da página); prazo padrão do `Stop` não confirmado no Claude Code e no Cursor; o que acontece em interrupção, erro e `/review` está sem documentação no Codex e no Copilot; o terminal `grok` do Cursor não descreve a continuação a partir de `Stop`. Nenhuma IDE foi executada.
