# Harness universal e inteligência determinística

> O Harness continua a governança do ambiente de engenharia. Workspace e Gateway
> **consomem** o mesmo núcleo; adaptadores só projetam.

## 1. Estado

| Aspecto | Situação |
| --- | --- |
| Ciclo discover→plan→apply→validate→revert | Implementado |
| Lock / revisões / escopo gerenciado | Implementado |
| Claude / Cursor / Codex | Projeções no código; honesty UI por `surface`; homologação IDE real (INT-00) aberta |
| Fluxo único de configuração | Tela Configurar + capacidade `engineering.configure` |
| Awareness na Home | Fatos no Boot (`BootResults.ApplyHarnessAwareness`); UX conversacional parcial |

## 2. Dual-mode (ADR-0017): um apply, duas superfícies

Workspace (app Spock) e Intelligence Gateway (MCP / projeções IDE) são **dois modos do mesmo
cérebro**. O Harness não se bifurca:

| Superfície | Lê / mostra | Escreve / aplica |
| --- | --- | --- |
| **Workspace** | Boot facts (ausente / desatualizado / inválido), painel Configurar, sessão conversacional | Só o fluxo aprovado Configurar / `engineering.configure` → `HarnessComposition` |
| **Gateway** | Arquivos projetados (`AGENTS.md`, hooks, skills), MCP de status/evals, Stop hook lembrando validação | **Nenhum** segundo apply; IDE consome projeção já aplicada |

**Proibido:** segundo caminho de apply paralelo ao Configurar / `HarnessComposition` (nem
“apply rápido” no MCP, nem write direto da Home, nem lock misturado com `WorkspaceSession`).

`WorkspaceSession` (ADR-0019) guarda mensagens, crumbs e refs de anexos — **não** é lock do
Harness nem despacho LangGraph.

### Checklist honesto

| Feito | Aberto |
| --- | --- |
| Ciclo discover→plan→apply→validate→revert no motor | PoC E2E numa IDE real (INT-00) |
| Awareness no Boot + handoff Configurar | Skills/agents por stack medidos em produção |
| Projeções por adaptador + honesty UI | Gateway acionar configure sem UI (se desejado, pelo **mesmo** método) |
| Sessão conversacional distinta do lock | AgentRuntime / CLI oficial |

## 3. Awareness obrigatório

Antes de operações de engenharia, verificar:

arquivos gerenciados, regras, skills, agentes, hooks, config IDE, declaração, lock,
evals, compatibilidade de stack, atualizações pendentes.

| Estado | Comportamento |
| --- | --- |
| Ausente | Explicar importância; oferecer Configurar (auto/manual/ver plano) |
| Desatualizado | Informar o que mudou; propor atualização pelo mesmo fluxo |
| Inválido | Bloquear capacidades dependentes ou listar limitações explícitas |

## 4. Independência de IDE

Conteúdo canônico + projeções (ADR-0004). Não presumir que o mesmo hook/agente/regra
funcione igual em todas as IDEs — a matriz de adaptadores declara limitações.

## 5. Relação com Universal Boot

`engineering.configure` permanece handoff (InternalChange). O Boot prepara e explica;
a tela (ou futuro Workspace step) executa o plano com aprovação humana.
