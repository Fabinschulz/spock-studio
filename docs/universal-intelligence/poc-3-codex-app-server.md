# POC 3 — Codex App Server / SDK (stub documental)

> **Status:** documentado sem integração.  
> **Data:** 2026-12-13. Consulta só em docs públicas OpenAI; **nenhum** processo App Server/SDK foi ligado ao Spock.  
> **Não** afirma `Supported` no Spock nem `RealSession` / sessão homologada.

Objetivo do POC 3 no roadmap: listar o que o **Codex documenta** como controle programático e contrastar com o que o **Spock controla hoje**. Esta entrega fecha só o lado documental. Integração real (cliente App Server ou SDK no runtime) permanece aberta.

## 1. Duas superfícies oficiais

| Superfície | Quando usar (docs OpenAI) | Pacote / entrada |
| --- | --- | --- |
| **Codex App Server** | Cliente rico no produto: auth, histórico de conversa, aprovações, eventos em stream | Processo local (`codex app-server`); protocolo JSON-RPC; código em `openai/codex` (`codex-rs/app-server`) |
| **Codex SDK** | Automação / CI / jobs programáticos; threads start/resume/run | TypeScript `@openai/codex-sdk`; Python `openai-codex` (fala com o app-server por baixo) |

Fontes: [App Server](https://learn.chatgpt.com/docs/app-server), [Codex SDK](https://learn.chatgpt.com/docs/codex-sdk), [Codex as a platform](https://developers.openai.com/blog/codex-as-a-platform).

O antigo `codex mcp-server` foi removido nas docs; quem precisava desse papel deve usar o App Server. Isso **não** muda o MCP **do Spock** (`spock mcp`): são processos distintos.

## 2. O que o App Server / SDK expõe (docs)

Primitivos: **Thread** (conversa) → **Turn** (pedido + trabalho do agente) → **Item** (mensagem, comando, file change, tool call, …).

Ciclo típico (App Server):

1. Conectar o transporte e enviar `initialize` + notificação `initialized`.
2. `thread/start` (ou `thread/resume` / `thread/fork`).
3. `turn/start` com `threadId` e input; opcionalmente `turn/steer` / `turn/interrupt`.
4. Consumir notificações (`item/*`, `turn/completed`, deltas de mensagem, progresso de tools).
5. Responder a pedidos de **aprovação** iniciados pelo servidor (comando / alteração de arquivo / permissões / elicitation MCP, conforme a página atual).

O SDK simplifica o mesmo ciclo (`startThread` / `run` / `resumeThread`, sandbox, overrides de config). Serve a CI e a ferramentas internas; o App Server é a superfície para UX de produto com stream e aprovações.

Capacidades que as docs atribuem a essas APIs (coluna **Codex (docs)** na matriz UI):

| Capacidade | Superfície documental |
| --- | --- |
| Execução programática externa | SDK + App Server |
| Streaming / sessões / histórico | App Server (eventos); SDK (run/resume) |
| Aprovações via API | App Server (server-initiated requests) |
| Cancelamento / interrupt | `turn/interrupt` (docs) |
| Resultado estruturado do turno | `turn/completed` / `finalResponse` (SDK) |

Nada disso foi exercido contra uma instalação Codex nesta entrega. Rótulo honestidade: **Docs only** — sem prova de sessão.

## 3. O que o Spock controla hoje

| Canal | Estado no Spock | Evidência |
| --- | --- | --- |
| Projeção Harness (`AGENTS.md`, `.codex/config.toml`, hooks, skills) | Presente | `CodexIdeAdapter` + Harness |
| MCP Spock no projeto | Presente | `.codex/config.toml` → `spock mcp` |
| Hooks SessionStart / UserPromptSubmit / Stop | Presente (projeção; Stop com `decision`/`reason`) | Sem RealSession |
| **Cliente App Server** | **Ausente** | Nenhum transporte/initialize no runtime |
| **Cliente Codex SDK** | **Ausente** | Sem `@openai/codex-sdk` / `openai-codex` no produto |
| Thread / turn / approvals via API | **Ausente** | Coluna “No Spock hoje” = Absent |
| Observabilidade de sessão IDE via App Server | **Ausente** | Só audit MCP / trace parcial |

Resumo: o Spock **orienta** o Codex por arquivos e MCP; **não** governa o agente Codex por App Server/SDK. A nota em `CodexIdeAdapter` (`AgentExecution` / `Streaming` / … com evidência `Docs`) descreve o que a IDE documenta — **não** o que o Spock já integra. Não promover essas linhas a `Supported` no Spock nem a RealSession sem POC de processo real.

Separação de gateways (já no [spock-intelligence-gateway.md](spock-intelligence-gateway.md)):

```text
IDE Agent  ──usa──►  Intelligence Gateway (MCP / Context / Harness)   ← Spock hoje
     │
     └──opcional──►  Agent Gateway (App Server / SDK)                 ← não integrado
```

Assinatura Codex ≠ chave de API do Spock. Sem engenharia reversa.

## 4. Critério de pronto (ainda aberto)

| Etapa | Critério | Status |
| --- | --- | --- |
| Stub documental | Lista exposições docs × controles Spock; sem claim Supported/RealSession no Spock | **Este arquivo** |
| Contrato | Decisão explícita: App Server (produto) vs SDK (CI/automação) atrás de `IIdeAdapter` | Aberto |
| Integração | Processo Codex real: initialize → thread → turn → (≥1) aprovação ou stream observado; evidência no PR | Aberto |
| Honestidade na UI | `ide.diagnostics` / matriz: Spock permanece Absent/PartiallySupported até prova | Mantido |

Simulação sozinha **não** fecha o POC 3 (ver tabela PoCs no [roadmap](universal-intelligence-roadmap.md)).

## 5. Próximos passos (fora desta entrega)

1. Spike mínimo App Server (stdio/WS) só leitura de eventos — sem UI Spock.
2. Mapear métodos usados → declarações `IIdeAdapter` (AgentExecution, Streaming, Approvals, Cancel, Result) com evidência `RealSession` só após o spike.
3. Decidir se o Agent Gateway Spock envelopa App Server ou só documenta o caminho SDK para jobs.
4. Manter hub engineering-intelligence alinhado em PR separado quando a matriz detalhada mudar.

## 6. Relacionados

- [ide-adapter-compatibility.md](ide-adapter-compatibility.md) — matriz resumida UI  
- [spock-intelligence-gateway.md](spock-intelligence-gateway.md) — PoCs 2–4  
- [universal-intelligence-roadmap.md](universal-intelligence-roadmap.md) — Fase 4 / PoCs  
- [current-state-capability-audit.md](current-state-capability-audit.md) — Agent Gateway = P / A no Spock  
