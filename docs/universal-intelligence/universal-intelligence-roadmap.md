# Roadmap — Universal Intelligence (Fases 0–7)

> Incremental. Não entregar tudo de uma vez. Itens INT/EP/PB/H0 já abertos no
> [ROADMAP.md](../ROADMAP.md) e nos estudos citados **não são apagados** — são encaixados.

## Sequência de execução (decidida)

Ordem obrigatória de implementação e validação:

1. **Universal Intelligence Interface + Universal Boot** — entrada conversacional e roteamento unificado.
2. **Intelligence Gateway via MCP** — cérebro (contexto, busca, Harness, Boot) disponível às IDEs.
3. **Adaptador profundo Cursor** — validar e corrigir primeiro; Claude Code em rodada separada depois.
4. **MAF** — somente após PoC e decisão explícita (hoje ADR-0018 = **C**, sem dependência).

## Fase 0 — Auditoria e viabilidade *(esta entrega documental)*

| Entrega | Status |
| --- | --- |
| Auditoria de código × docs | Feito — [current-state-capability-audit.md](current-state-capability-audit.md) |
| Matriz de capacidades | Feito |
| Análise IDEs / gateways / MAF | Feito (docs; PoCs pendentes) |
| ADRs 0017–0019 | Propostas neste ciclo |
| Riscos | Registrados na auditoria |

**Saída:** go/no-go de arquitetura — **go com restrições** (PoCs IDE antes de afirmar compatibilidade; MAF = C, sem dependência).

## Fase 1 — Universal Intelligence Interface

| Item | Aceite |
| --- | --- |
| Home centrada no campo conversacional | Sem AskKind obrigatório |
| Boot integrado (já existe) + resposta contextual | Handoff explicado + ações |
| Intent híbrido medido | Eval ampliada; clarificação em empate |
| Seletor projeto/ambiente/modelo/Harness | Indicadores, não formulário de tipo | Feito — chips no cabeçalho da Home (Harness / Modelo / Conexões) ligam ao fluxo existente, sem segundo apply |
| Sessão mínima (single-turn timeline) | Resultados Boot na conversa |
| POC 1 | Capacidade real acionada pela Home |

## Fase 2 — Intelligence Core

| Item | Aceite | Status |
| --- | --- | --- |
| Fachada Intelligence Gateway | UI/MCP usam composição única | Parcial — `IdeContextStack` (índice + ContextEngine) compartilhado por MCP/`spock_boot`; hook de sessão com mesma `EngineComposition` |
| Brain + Context + lexical | Política de seleção com telemetria used/skipped | Parcial — `selection` + `omitted[].code` no `spock_context_bootstrap` e no registro de entrega (peças grosseiras v1) |
| Harness Awareness na conversa | Fluxo Configurar único | Feito na Fase 1 (`BootResults.ApplyHarnessAwareness`) |
| Refresh de índice acionável pela IDE path | Stale visível | Feito — `spock_boot` + `engineering.knowledge_refresh`; frescor git na busca/`spock_impact` |
| Sem canal vetorial | Salvo nova medição (PB-8) | Mantido |

## Fase 3 — SPOCK Workspace

| Item | Aceite | Status |
| --- | --- | --- |
| WorkspaceSession store (ADR-0019) | Persiste após restart | Feito — `projects/{id}/sessions/workspace.json` + `workspace.session.read/append` + crumbs de navegação |
| Multi-turn + anexos | Separado de Harness lock | Parcial — multi-turn + crumbs; anexos na sessão e no Boot (metadados; sem leitura do arquivo) |
| AgentRuntime inicial | Via ModelGateway / CLI oficial | Parcial — `IAgentRuntime` envolve `AgentRunService` (CLI só leitura, `surface=cli`); `agent.runtime.describe` declara write e App Server como ausentes |
| Observabilidade na conversa | Modelo, tools, fontes, juízes | Parcial — fontes/selection + toolsConsulted/model + juízes (só se `quality.review_*` concluiu neste Boot; senão “sem dado”); id do modelo da sessão IDE continua sem dado |
| POC 1 completa | Conversação + evidências | Aberto |

## Fase 4 — IDE Intelligence Gateway *(execução item 3: Cursor primeiro)*

| Item | Aceite | Status |
| --- | --- | --- |
| `IIdeAdapter` + matriz viva | Estados honestos | Parcial — contrato tipado + matriz no `ide.diagnostics` (honesty UI por surface: Cursor + Codex + Claude EndOfTurn); INT-00 RealSession ainda aberto |
| POC 2 MCP companion | Tools + Brain + busca + Harness + audit | Parcial — MCP + refresh + guia |
| POC 3 Codex App Server/SDK | Controles reais documentados | Documentado sem integração — [poc-3-codex-app-server.md](poc-3-codex-app-server.md); cliente App Server/SDK ainda ausente |
| POC 4 Cursor | Limites comprovados | Parcial — honesty UI multi-IDE + gateway context parity MCP/Boot; falta INT-00 E2E real |
| Stop hook / task brief (INT) | Onde Supported | Claude/Codex = enforced (`decision`/`reason`); Cursor = enforced com `followup_message` (sem RealSession) |
| ≥1 IDE E2E | Critério de aceite global | Aberto |

## Fase 5 — Engineering Governance

| Item | Aceite | Status |
| --- | --- | --- |
| Harness unificado Workspace+Gateway | Sem segundo apply | Parcial — dual-mode documentado ([harness-unification.md](harness-unification.md)): Workspace e Gateway consomem o mesmo apply; INT-00 e medição de skills/agents ainda abertos |
| Skills/agents por stack (evolução) | Medidos | Aberto |
| LangGraph permanece orquestrador dos workflows atuais | ADR-0018 aceita (**C**: sem MAF no runtime) | Feito (ADR-0018 = C) |
| POC 5 MAF | **Opcional** — só se o dono quiser medir on-ramp A; não bloqueia a fase | Trancado em C |
| Judges/Evals em caminho crítico | Independentes do executor | Parcial — juízes no BootResult quando `quality.review_*` concluiu |

## Fase 6 — Universal Quality Pipeline

| Item | Aceite |
| --- | --- |
| Review + gates + security + PR intelligence | Evidências persistidas |
| POC 6 demanda real em projeto teste | Sem mocks como única prova |
| QA handoff | Conforme docs engineering-pipeline |

## Fase 7 — Aprendizado e maturidade

| Item | Aceite |
| --- | --- |
| Memórias separadas (sessão/projeto/execução/agente) | Contratos claros |
| Promoção controlada de lições | Eval sem regressão + aprovação |
| Evals de regressão no CI | Quando orçamento CI permitir |

---

## PoCs — definição de pronto

| POC | Simulado ok? | Contrato | Integração real |
| --- | --- | --- | --- |
| 1 Workspace | suporte | boot protocol | capacidade real no app |
| 2 IDE MCP | não suficiente | schemas MCP | IDE instalada |
| 3 Codex control | não | SDK/App Server docs ([stub](poc-3-codex-app-server.md)) | processo Codex (aberto) |
| 4 Cursor | evidência negativa conta | — | Cursor instalado |
| 5 MAF | opcional | NuGet 1.29+ | só se reabrir A; default = ADR-0018 C |
| 6 Quality | fixtures | — | repo teste + evidências |

## Critérios de aceite globais (resumo)

Home conversacional · Boot com capacidades reais · navegação com contexto · Brain alimenta
execuções · RAG contextual · Harness governa · Workspace real · ≥1 IDE E2E · adaptadores
honestos · Model≠Agent≠Intelligence · LangGraph/MAF sem duplicação · Judges/Evals com
evidência · sessões persistentes · permissões · auditoria · UI mostra amplificação ·
regressão ok.

## Plano de migração (alto nível)

1. Não quebrar protocolo nem MCP (só campos opcionais).
2. Feature-flag da Home nova; rollback para AskKind se eval de intent cair.
3. Session store aditivo.
4. Adaptadores versionados por IDE mínima suportada.
5. MAF fora do runtime (ADR-0018); se A reabrir, atrás de interface e removível.

## Plano de testes

| Camada | Foco |
| --- | --- |
| Unitário | Intent, Permission, adapters projection |
| Contrato | Protocol methods, MCP schemas, boot fixtures |
| Eval | Intent set ampliado; recall lexical |
| Live | Marcados `MARILIZ_LIVE_*` / chave oficial |
| UI | Vitest + a11y nas telas Home/Workspace |
| PoC | Checklists acima com evidência anexada ao PR |
