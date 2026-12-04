# Spock — Auditoria estratégica: AI Engineering & Project Intelligence

**Data:** 2026-12-04  
**Escopo:** investigação somente leitura do código em `master` (com alterações locais de rotinas/preferências reconhecidas, sem implementação nesta fase)  
**Método:** cruzamento de código (`runtime/`, `intelligence/`, `desktop/`, `contracts/`) com estudos existentes em `docs/`, priorizando o código quando divergirem  
**Princípio:** não inventar capacidade; distinguir UI/documentação de comportamento real

---

## Veredito executivo

O Spock **já não é um chat genérico com LLM**. É uma plataforma **local-first** de governança + contexto + gestão + infraestrutura, com um diferencial raro: o modelo **não escreve no projeto** sem plano, aprovação, diário e reversão; e a IDE recebe contexto **estruturado** via MCP com escopo por projeto.

O que falta para a visão de “cérebro de inteligência do projeto” não é outra tela de chat. É fechar quatro eixos:

1. **Intelligence Core / Knowledge Hub** — transformar o RAG lexical atual em recuperação conceitual confiável e memória estratificada.
2. **Model Hub** — evoluir o `ModelGateway` de “proxy multi-provedor” para roteamento, fallback, custo e recomendação de estratégia.
3. **Agentes com ferramentas + automações** — sair de personas/prompts e rotinas só de leitura para workflows com tool calling, gatilhos externos e verificação.
4. **Integrações profundas de entrega** — Jira/GitHub ricos o bastante para Project Intelligence e o ciclo issue → contexto → PR sem inventar fatos.

**Posição estratégica recomendada:** consolidar o Spock como **camada de contexto, governança e inteligência de projeto** que amplifica qualquer IDE/agente (Claude Code, Cursor, Codex…), em vez de competir como mais um copiloto de código genérico.

---

## A. Diagnóstico atual

### A.1 Arquitetura encontrada

```text
desktop/ui (React 19) ──invoke──► desktop/host (Tauri 2 / Rust)
                                      │ NDJSON v1
                                      ▼
                              runtime (.NET 10)
                         ┌────────────┼────────────┐
                         │            │            │
                    ModelGateway   MCP stdio    Loopback HTTP
                    (chaves/cofre) (IDE)        (intelligence/)
                         │                         │
                    OpenAI/Anthropic/           LangGraph
                    Google                      FTS5 + agents
```

| Camada | Tecnologia | Papel real |
| --- | --- | --- |
| UI | React 19, MUI, `@mariliz/ui-kit` | Telas; sem regra de negócio |
| Host | Tauri 2 / Rust | Janela, terminal, cofre de ciclo de vida, allowlist de métodos |
| Launcher `spock` | Rust | Entrada PATH para IDE (`mcp`, `context`) |
| Motor | .NET 10 (`Mariliz.*`) | Domínio, protocolo (~150+ métodos), MCP, integrações, IaC, gestão, qualidade |
| Inteligência | Python 3.14 + LangGraph | Workflows, índice, evals; **sem chave de modelo** |
| Contratos | JSON Schema + fixtures | Fronteira motor ↔ inteligência ↔ MCP |

**Escala aproximada (dez/2026):** ~46k linhas em `Mariliz.Application`; ~7,4k em `intelligence/` (sem `packages/`).

**Persistência:** local-first. Dados em `%LOCALAPPDATA%\Mariliz` (ou equivalente) + artefatos no projeto (`.spock/` / legado `.mariliz/`, `spock.yaml`). Sem servidor Spock, sem login de usuário, sem organização multi-tenant.

**Composição:** manual (`Program.cs`, `McpEntry`, composições). Direção Core ← Application ← Infrastructure é majoritariamente respeitada; MCP e parte do I/O ainda moram na Application.

### A.2 Recursos existentes (implementados de fato)

#### Governança e Harness (ativo mais forte)

- Plano com diff, lock (`spock.lock`/`mariliz.lock`), aprovação, apply, revert, revisões.
- Escopo gravável controlado; regiões gerenciadas em arquivos compartilhados com a pessoa.
- Harness para **Claude Code, Cursor e Codex** (regras, skills por stack, MCP, hooks).
- Regras/skills geradas a partir do catálogo da Organização + convenções do projeto (`ArchitectureAnalyzer`).
- Avaliação de arquitetura, modernização e desenho de projeto no **modo Sessão** (agente da IDE + ferramentas MCP `*_prepare`/`*_check`).

#### Model Gateway (parcialmente maduro)

- Provedores: **OpenAI, Anthropic, Google Gemini** (`ModelProviders`).
- Chaves no cofre OS (DPAPI / Keychain / Secret Service); Python só fala com loopback + token por execução.
- Modelo e teto por finalidade (`assistant`, `judge`, `workflow`).
- Allowlist de endpoints; probe antes de gravar chave.
- Modos de modelo documentados: **Chave** (hoje), **Sessão** (forte via MCP), **CLI** (desenho, não completo).

#### Knowledge / RAG

- Índice SQLite **FTS5 + BM25 + símbolos + RRF** por projeto.
- Fontes: arquivos do projeto, `@decision/`, `@external/` (integrações com política), `@reference/` (catálogo Organização), `@analysis/` (arquitetura).
- Filtro por tecnologia / frontmatter; chunking por linguagem.
- `sqlite-vec` empacotado **sem uso** (ADR: embeddings só com ganho medido).
- Evals de recall sintético, referências e arquitetura; recall em projeto real historicamente fraco (~0,25–0,33).

#### Context Engine (Intelligence Core embrionário)

Intenções implementadas: `bootstrap`, `architecture`, `development`, `management`, `infrastructure`, `delivery`, `investigation` (com foco).  
Itens com origem, classificação (`discovered`/`declared`/`approved`/…), frescor e orçamento de tokens com `omitted[]`.

#### MCP Hub (como **servidor**)

Servidor MCP oficial (`ModelContextProtocol.Core`), escopo obrigatório por projeto. Ferramentas relevantes incluem:

- Contexto: `spock_context_bootstrap`, `project_briefing`, `search_project`, `decisions`, `spock_boot`
- Engenharia: `spock_architecture_reference`, `spock_architecture_assessment_*`, `spock_modernization_plan_*`, `spock_project_design_*`, `spock_project_scaffold_*`
- Entrega: `spock_work_item_context`, `spock_git_changes`, `spock_pull_request_status`, `spock_review_changes`, `spock_delivery_check`
- Cloud/IaC: leituras cloud liberadas + `iac_*`
- Política IDE por vínculo: `IdeLevel` (`None`/`Summary`/`Items`/`Full`) além de `feedsKnowledge`

**Não existe cliente MCP** no Spock (só inventário de `.mcp.json`).

#### Project Intelligence

- Portfólio, métricas de fluxo, previsão Monte Carlo, riscos, marcos, relatório, linha do tempo.
- Assistentes de projeto/portfólio com `AnswerVerifier` (não inventa número).
- Investigação LangGraph com laço e teto.
- Decisões imutáveis com snapshot de fatos → memória indexável.

#### AI Engineering / Quality

- Workflow `engineering.request` (planning → architecture → judge).
- Análise estrutural determinística (.NET + React).
- Qualidade: revisão de mudanças, juízes, gates (build/test/lint/typecheck), decisões de entrega.
- Segurança: varredura de segredos/permissões perigosas + plano de correção aprovado; scanner de dependências na Qualidade.
- Jornada “Da ideia ao projeto” + scaffold.

#### DevOps / Cloud

- Conectores cloud **somente leitura** AWS/Azure/GCP.
- IaC OpenTofu/Terraform: validate, plan, apply aprovado, state, drift, custo (AWS), geração de `.tf`.
- Escrita em nuvem **só** via apply de plano aprovado.

#### Automações (nascentes)

- **Rotinas** (`RoutineService`/`RoutineScheduler`): gatilhos `manual` | `interval` | `event` internos (`sync.finished`, `iac.drift.found`, `run.failed`, `run.completed`).
- Passos = capacidades Direct do Boot, **leitura/preparação**; alteração no projeto continua nas telas próprias.
- Sem webhooks Jira/GitHub; exige app aberto para intervalo/evento.

#### Integrações externas

| Sistema | Estado |
| --- | --- |
| GitHub | Leitura (issues/PRs + detalhes de PR); sync incremental |
| Jira Cloud | Leitura; política IDE; campos ricos ainda limitados vs visão |
| AWS / Azure / GCP | Leitura; AWS mais validado |
| Bancos | Conexão local + cofre (Postgres etc. / SQLite no projeto); não é “DB intelligence” |
| GitLab, Azure DevOps, Linear, Trello, Confluence, Slack, Teams | **Inexistentes** |
| Docker/K8s como conectores nativos | **Inexistentes** (IaC pode gerar infra) |
| Observabilidade externa (Datadog etc.) | **Inexistente** |

### A.3 Tecnologias utilizadas

- .NET 10, Python 3.14, Rust/Tauri 2, React 19, pnpm, JSON Schema
- LangGraph + checkpoint SQLite
- SQLite FTS5 (conhecimento e checkpoints)
- SDKs cloud oficiais isolados em `Mariliz.Infrastructure.Cloud`
- MCP C# SDK 2.x

### A.4 Limitações arquiteturais críticas

1. **Agentes internos sem tool calling** — planning/architecture/judge/investigator são prompts + schema; recuperação ocorre *antes*; única ação com efeito tipicamente `record-decision` via motor.
2. **RAG sem semântica** — bom para identificadores; fraco para perguntas conceituais em português vs código em inglês.
3. **Sem identidade de pessoa/organização** — coerente com Modelo A local, mas bloqueia papéis, multi-usuário e Spock “centralizado” corporativo.
4. **Sem cliente MCP / hub de ferramentas de terceiros** — não orquestra MCPs externos.
5. **Sem roteamento inteligente de modelos** — provedor padrão + finalidade; sem fallback, custo real, local, OpenAI-compatible custom.
6. **Autonomia limitada** — Sessão depende do agente da IDE; Chave gera planos, não implementa código no repo.
7. **Eventos externos** — rotinas internas ≠ automação “quando Jira muda status”.
8. **Observabilidade de IA fraca** — tokens por run; custo monetário 0; sem OTel/latência por ferramenta.
9. **Documentação histórica desatualizada** — vários docs de nov/2026 subestimam Context Engine, MCP, Quality, W0–W4; este audit prevalece sobre eles.

---

## B. Matriz de capacidades

Legenda: **I** implementado · **P** parcial · **N** inexistente · **X** não recomendado agora

| Área | Capacidade | Estado | Evidência / lacuna |
| --- | --- | --- | --- |
| AI infra | OpenAI / Anthropic / Gemini | I | `ModelProviders` + gateway |
| AI infra | Modelos locais / Ollama | N | — |
| AI infra | OpenAI-compatible custom | N | Allowlist fixa |
| AI infra | Seleção por finalidade | I | `model.purpose` |
| AI infra | Roteamento por tarefa / fallback | N | — |
| AI infra | Streaming fim-a-fim produto | P | Eventos de run; chat gateway limitado |
| AI infra | Tool/function calling interno | N | Agentes sem tools |
| AI infra | Gestão de API keys | I | Cofre + probe |
| Knowledge | Indexação projeto | I | FTS5 incremental |
| Knowledge | Embeddings / vector DB | X→P | `sqlite-vec` pronto; D3 exige medição |
| Knowledge | Busca híbrida lexical+símbolos | I | RRF |
| Knowledge | Busca semântica conceitual | N | — |
| Knowledge | Re-ranking neural | N | — |
| Knowledge | Memória estratificada (sessão/tarefa/org) | P | Decisões + índice; sem camadas formais |
| Context | Context Engine multi-intenção | I | 7 intenções |
| Context | Pacote orçado por tokens | I | |
| Context | Prompt Intelligence automático | P | MCP `spock_prompt_brief` sem modelo; App `context.promptBrief` com LLM; sem rewrite do pedido |
| MCP | Spock como servidor | I | Rico |
| MCP | Spock como cliente | N | Inventário só |
| MCP | Isolamento por projeto | I | Obrigatório |
| Agents | Personas Harness | P | 3 agentes .md |
| Agents | Orquestração multi-agente com tools | N | |
| Agents | Níveis de autonomia configuráveis | N | CLI só leitura; Sessão = IDE |
| Project Intel | Métricas / forecast / riscos | I | Determinístico |
| Project Intel | Dependências / capacidade / escopo planejado | N | `notCalculated` onde falta dado |
| Integrations | GitHub / Jira | P | Leitura; aprofundar campos/events |
| Integrations | Demais ALM/chat | N | Extensível via `IIntegrationConnector` |
| Automation | Rotinas internas | P | Sem webhook / sem mutação |
| Automation | Issue → PR autônomo | N | Visão; falta stack |
| Quality | Review + delivery check | I | |
| Security | Secrets / permissões agentes | I | |
| Security | SAST completo / prompt-injection defense profunda | P | Redação + política; falta camada dedicada |
| DevOps | IaC governado | I | Diferencial |
| DevOps | K8s/Docker ops agent | N | |
| Evals | Recall / management / architecture | P | Sem linha de base contínua com chave oficial |
| Product | Identidade / org / RBAC | N | Local single-user |
| Fine-tuning | LoRA / SFT / distillation | X | Preferir RAG + prompts + evals |

---

## C. Mapa de oportunidades

| Oportunidade | Viabilidade | Complexidade | Benefício | Risco | Esforço |
| --- | --- | --- | --- | --- | --- |
| Intelligence Core formal (API única de contexto) | Viável com adaptações (já existe Context Engine) | M | Alto — evita cada agente reconstruir contexto | Baixo | M |
| RAG semântico (`sqlite-vec` + embeddings) | PoC obrigatória (D3) | M–A | Alto se recall subir | Custo, tamanho, privacidade | M + PoC |
| Query rewrite + dicionário pt/en | Viável já | B | Alto no lexical atual | Baixo | B |
| Model Hub (fallback, custom endpoint, custo) | Viável sobre `ModelGateway` | M | Alto | Segurança allowlist | M |
| Recomendação de estratégia IA (RAG vs reasoning vs local) | Viável após métricas | M | Diferencial | Alucinação de recomendação | M |
| MCP Client Hub (só leitura primeiro) | Necessita infra nova leve | M | Alto | Superfície de ataque | M |
| Spock MCP resources dinâmicos + invalidação | Adaptação | B–M | Médio | Cache stale | B |
| Agentes com tools + verificação | Nova infra no Python + contratos | A | Muito alto | Escape de ferramentas | A |
| Automações com webhooks Jira/GitHub | Nova infra + segurança | A | Muito alto (visão §11) | Loops, idempotência | A |
| Project Intelligence profundo (descrição Jira, dependências) | Adaptação conectores | M | Alto | Dados incompletos | M |
| Prompt Intelligence | Viável sobre Boot + Context | M | Alto UX | Escopo silencioso | M |
| Fine-tuning | **Não recomendado agora** | A | Baixo vs RAG | Custo/ops | — |
| Spock cloud multi-tenant | Pesquisa / modelo comercial | A | Novo mercado | Contradiz local-first | A / decisão |
| DevOps Intelligence (K8s incidents) | Depois de connectors | A | Médio | Blast radius | A |
| Security Intelligence agents | Ampliar Quality/Security | M | Alto | Falsos positivos | M |

---

## D. Arquitetura futura proposta

### D.1 Princípio

Não reescrever a plataforma. **Elevar** o que já existe a um núcleo compartilhado:

```text
                         ┌─────────────────────────────┐
                         │     Experience (UI / IDE)    │
                         └──────────────┬──────────────┘
                                        │
         ┌──────────────────────────────┼──────────────────────────────┐
         │                              ▼                              │
         │                    Protocol + MCP Gateway                   │
         │                              │                              │
         │              ┌───────────────┼───────────────┐              │
         │              ▼               ▼               ▼              │
         │      Intelligence Core   Model Hub      MCP Tool Hub        │
         │      (contexto/memória)  (provedores)   (server+client)     │
         │              │               │               │              │
         │              ▼               ▼               ▼              │
         │         Knowledge Hub    Agent Runtime    Connector Hub     │
         │         (RAG/index)      (LangGraph+)     (Jira/GH/Cloud)    │
         │              │               │               │              │
         │              └───────────────┼───────────────┘              │
         │                              ▼                              │
         │                    Governance Kernel                        │
         │         (plan/approve/apply/audit/routines)                 │
         └─────────────────────────────────────────────────────────────┘
```

### D.2 Componentes

| Componente | Base atual | Evolução |
| --- | --- | --- |
| **Intelligence Core** | `ContextEngine` + classificações | API canônica `context.resolve(intent, focus, consumer)`; versões; política por destino |
| **Knowledge Hub** | `intelligence/knowledge` | Camadas de memória; pipeline ingestão; híbrido lexical+vetorial; invalidação |
| **Model Hub** | `ModelGateway`/`ModelBroker` | Registry de provedores; routing policies; fallback; custo; health |
| **MCP Hub** | `McpServer` + inventário | Client manager; grants; discovery; Spock também como resource server |
| **Agent Runtime** | LangGraph workflows | Agentes com tools allowlisted; delegação; critérios de aceite; human gates |
| **Automation Fabric** | `Routines` + IaC drift scheduler | Event bus; webhooks assinados; idempotência; anti-ciclo |
| **Connector Hub** | `IIntegrationConnector` | Novos ALM sob o mesmo contrato; escrita só com governança |
| **Governance Kernel** | Harness/Runs/Audit/Quality | Único caminho para efeito colateral |

### D.3 Fluxo de contexto (alvo)

1. Intenção do usuário/agente → classificação (Boot / PromptSignals / intent explícito).
2. Intelligence Core monta pacote (projeto + foco + orçamento do modelo destino).
3. Knowledge Hub recupera evidências com proveniência e classe de confiança.
4. Model Hub escolhe modelo/estratégia (ou Sessão: só entrega contexto via MCP).
5. Agent Runtime executa com tools; efeitos passam pelo Governance Kernel.
6. Resultados viram memória **somente** se classificados (fato verificado / decisão aprovada / hipótese).

### D.4 Segurança e governança

Manter e reforçar:

- Isolamento por `projectId` / escopo MCP
- Segredos fora de prompts e de processos filhos
- Menor privilégio por ferramenta e por `IdeLevel`
- Aprovação humana em mutações (código, IaC, integrações de escrita)
- Defesa contra prompt injection em `@external/` e descrições de issue (já parcialmente tratada)
- Auditoria de leituras MCP e de ações

### D.5 Experiência de produto (organização conceitual)

Mapear hubs para a navegação já convergente (workspace unificado), sem explodir módulos:

| Conceito | Onde vive hoje / deve viver |
| --- | --- |
| Projects | Início, Configurar, projeto |
| Intelligence Core / Knowledge | Conhecimento + Context preview + MCP |
| Model Hub | Configurações → IA |
| MCP Hub | Agentes / Conexões / inventário |
| AI Engineering | Pedido, Engenharia, Qualidade, Ideia |
| Agents & Automations | Agentes + Rotinas (evoluir) |
| Project Intelligence | Gestão / Portfólio |
| DevOps & Cloud | Infraestrutura / Cloud |
| Security | Segurança + Quality rules |
| Observability | Execuções / Auditoria / Usage |

---

## E. Roadmap

Horizontes: **H0** fundação (0–6 sem) · **H1** inteligência (6–14 sem) · **H2** engenharia+gestão (14–24 sem) · **H3** autonomia controlada (24–40 sem)

### H0 — Fundação arquitetural

| Item | Por quê | Dependências | Sucesso |
| --- | --- | --- | --- |
| Unificar docs de estado (este audit como canônico) | Evitar decisões em docs mortos | — | Um índice de verdade |
| Telemetria mínima (latência tool, tokens, erros) | Sem isso Model Hub e RAG mentem | — | **Feito** (`TELEMETRIA_MINIMA_2026-12.md`): durationMs + failedRuns no Uso; MCP audita latência |
| Query rewrite + glossário pt/en no RAG | Maior ganho barato | Finalidade já existe | Recall real ≥ 0,5 |
| Completar campos Jira (description/AC) + frescor sync | Project + Prompt Intelligence | Conector | Item completo na IDE |
| Rotinas: documentar limites + UI estável | Base da automação | WIP local | Pessoa cria rotina útil |
| CI release com edição (`SpockEdition`) | Distribuição | Decisão dono | Build falha sem edição |

### H1 — Inteligência e conhecimento

| Item | Sucesso |
| --- | --- |
| Intelligence Core API estável + política por destino | **Parcial v1** (`F4_CONTEXT_DESTINATION_V1_2026-12.md`): `ContextConsumer` Ide/App; YAML multi-destino ainda aberto |
| PoC embeddings `sqlite-vec` com A/B no dataset real | Só adota se ganho ≥ meta |
| Memória estratificada (sessão / tarefa / projeto / arquitetural / operacional) com classes de confiança | Hipótese ≠ decisão |
| Model Hub: fallback + endpoint OpenAI-compatible allowlisted + custo estimado | **Feito** (`MODEL_HUB_V1_2026-12.md`, `MODEL_HUB_COMPATIBLE_2026-12.md`, `MODEL_HUB_COST_2026-12.md`) |
| MCP resources + invalidação por `contextVersion` | **Feito** (`MCP_CONTEXT_RESOURCES_2026-12.md`): `spock://project/{id}/context` + `resources/list_changed` |

### H2 — Engenharia de IA e gestão

| Item | Sucesso |
| --- | --- |
| Prompt Intelligence (expansão preservando intenção) | **Feito v1 modelo App** (`PROMPT_INTELLIGENCE_V1_2026-12.md` + `PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md`): MCP sem modelo; App `context.promptBrief` com claims fail-closed |
| Workflow de implementação assistida (plano → arquivos → testes → review) no Governance Kernel | Sem escrita fora do plano |
| Code review evidenciado ligado a work item | `spock_delivery_check` ↔ critérios reais |
| Project Intelligence: blockers, dependências, confiança da previsão | Respostas com limitações explícitas |
| Connector: GitLab **ou** Azure DevOps (um, pelo tráfego real) | Extensão do hub, não N conectores |

### H3 — Agentes e automações

| Item | Sucesso |
| --- | --- |
| Agent Runtime com tools allowlisted + verificação | Agente ≠ prompt |
| MCP Client (leitura) com grants por projeto | Spock orquestra tools externas |
| Webhooks Jira/GitHub + Automation Fabric | Fluxo §11 até PR **com** aprovação humana no merge |
| Security agent (deps + secrets + injection) | Achados com evidência |
| Avaliar Spock “centralizado” só se houver demanda enterprise | Não quebrar local-first |

### Esforço relativo (ordem de ataque)

1. Query rewrite / glossário (B)  
2. Jira rico + política destino (M)  
3. Telemetria (M) — **entregue** (`TELEMETRIA_MINIMA_2026-12.md`)  

4. PoC embeddings (M)  
5. Model Hub routing (M) — **failover + compatible + custo estimado entregues**  



6. Prompt Intelligence (M) — **v1 + modelo App entregues** (`PROMPT_INTELLIGENCE_V1_2026-12.md`, `PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md`)  
7. Agent tools + governance (A)  
8. Webhook automation (A)

---

## F. Provas de conceito recomendadas

Antes de infraestrutura pesada, validar:

| PoC | Hipótese | Aceite | Se falhar |
| --- | --- | --- | --- |
| **RAG lexical+rewrite** | Reformular PT→termos de código sobe recall sem embeddings | Recall@5 projeto real ≥ 0,5 | Ainda assim tentar embeddings |
| **Embeddings `sqlite-vec`** | Ganho marginal justifica tamanho/latência | Δ recall e groundedness vs lexical no mesmo set | Manter FTS5; arquivar vec |
| **Contexto MCP dinâmico** | `contextVersion` + bootstrap evita drift entre IDEs | IDE recebe aviso e pacote novo após sync | Hook mais agressivo |
| **Model routing** | Tarefa de código vs gestão escolhe modelo diferente com custo menor e qualidade ≥ baseline | Eval management + engineering | Só purpose manual |
| **Agente com 2–3 tools** | Planning chama `search` + `architecture_reference` e melhora evidência | ≥ N% planos com evidence válida | Manter retrieve-before-call |
| **Trigger Jira mock** | Evento → rotina → pacote development + rascunho de spec | Idempotente; auditável; sem escrita | Manter rotinas internas |
| **Issue→PR supervisionado** | Spec + branch + testes + PR draft com aprovação | Humano obrigatório no merge | Não vender autonomia total |

Fine-tuning / LoRA: **PoC só se** evals mostrarem falha sistemática de estilo **depois** de RAG+prompt+routing.

---

## G. Diferenciais competitivos

Em relação a copilots genéricos (IDE chat, wrappers de LLM):

1. **Governança de escrita de verdade** — plano, lock, aprovação, revert; o modelo propõe, o motor aplica.
2. **Contexto de projeto com proveniência** — classificação de fatos, frescor, orçamento, limitações explícitas (não “alucina métrica”).
3. **MCP como produto, não plugin** — Spock é a camada que a IDE consulta; multi-IDE sem lock-in.
4. **Project Intelligence determinístico + IA verificada** — números no .NET; linguagem no modelo com `AnswerVerifier`.
5. **IaC com o mesmo kernel de governança** — raro em tools de AI coding.
6. **Harness específico por stack + convenções do repo** — não só `.cursorrules` genérico.
7. **Local-first e chaves isoladas** — Python sem segredo; cloud credentials só no apply.
8. **Caminho Sessão** — útil sem API key, usando o agente que a pessoa já paga.

**Não competir em:** maior modelo, maior chat, maior marketplace de plugins.  
**Competir em:** *conhecer o projeto, governar efeitos, servir qualquer agente*.

---

## Síntese por seção do briefing (1–17)

| Pedido | Situação Spock hoje |
| --- | --- |
| 1 Visão copiloto de projetos | Direção alinhada; execução ainda híbrida (forte em contexto/governança; fraca em autonomia) |
| 2 Auditoria | Este documento |
| 3 Intelligence Core | Embrionário sólido (`ContextEngine`); falta formalizar como produto único |
| 4 RAG | Lexical híbrido bom; semântico ausente; memória parcial |
| 5 Fine-tuning | Não priorizar |
| 6 Model Hub | Failover + compatible + custo estimado ([MODEL_HUB_V1_2026-12.md](MODEL_HUB_V1_2026-12.md), [MODEL_HUB_COMPATIBLE_2026-12.md](MODEL_HUB_COMPATIBLE_2026-12.md), [MODEL_HUB_COST_2026-12.md](MODEL_HUB_COST_2026-12.md)); falta local/health |
| 7 MCP Hub | Excelente como server; ausente como client |
| 8 Project Intelligence | Forte no calculado; frágil no dado de origem e eventos |
| 9 AI Engineering | Harness+Quality+análise fortes; implementação autônoma fraca |
| 10 Autonomous agents | Não — prompts + Sessão IDE |
| 11 Event-driven | Rotinas internas só; sem webhook ALM |
| 12 DevOps | IaC/cloud leitura excelentes; ops K8s não |
| 13 Security | Bom núcleo; falta intelligence contínua |
| 14 Prompt Intelligence | MCP brief+evidência sem modelo ([PROMPT_INTELLIGENCE_V1_2026-12.md](PROMPT_INTELLIGENCE_V1_2026-12.md)); App expansão LLM ([PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md](PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md)); sem rewrite do pedido |
| 15 IDE integration | Um dos maiores ativos |
| 16 Eval/observability | Evals existem; observabilidade produção fraca |
| 17 UX plataforma | Workspace caminha para hubs coerentes; evitar modularização cosmética |

---

## Próximo passo sugerido (Fase 6 prática)

1. Aprovar este diagnóstico como baseline.  
2. ~~Rodar PoC **query rewrite + recall real**~~ **Feito em 2026-12-04** — ver [POC_RAG_QUERY_EXPAND_2026-12.md](POC_RAG_QUERY_EXPAND_2026-12.md): Recall@5 **0,25 → 0,75** com glossário pt↔en; embeddings adiados.  
3. ~~Enriquecer Jira work item para IDE~~ **Feito em 2026-12-04** — critérios de aceite estruturados em `spock_work_item_context` e no foco do Context Engine ([WORK_ITEM_ACCEPTANCE_CRITERIA_2026-12.md](WORK_ITEM_ACCEPTANCE_CRITERIA_2026-12.md)); sprint/campo customizado e Jira real continuam abertos.  
4. ~~Model Hub failover~~ **Feito em 2026-12-04** — [MODEL_HUB_V1_2026-12.md](MODEL_HUB_V1_2026-12.md).  
5. ~~OpenAI-compatible allowlisted~~ **Feito em 2026-12-04** — [MODEL_HUB_COMPATIBLE_2026-12.md](MODEL_HUB_COMPATIBLE_2026-12.md).  
6. ~~Custo estimado~~ **Feito em 2026-12-04** — [MODEL_HUB_COST_2026-12.md](MODEL_HUB_COST_2026-12.md).  
7. ~~Telemetria mínima~~ **Feito em 2026-12-04** — [TELEMETRIA_MINIMA_2026-12.md](TELEMETRIA_MINIMA_2026-12.md).  
8. ~~MCP resources + `contextVersion`~~ **Feito em 2026-12-04** — [MCP_CONTEXT_RESOURCES_2026-12.md](MCP_CONTEXT_RESOURCES_2026-12.md).  
9. ~~Prompt Intelligence v1 (brief+evidência, sem modelo)~~ **Feito em 2026-12-04** — [PROMPT_INTELLIGENCE_V1_2026-12.md](PROMPT_INTELLIGENCE_V1_2026-12.md).  
10. ~~F4 política por destino v1 (`ContextConsumer`)~~ **Feito em 2026-12-04** — [F4_CONTEXT_DESTINATION_V1_2026-12.md](F4_CONTEXT_DESTINATION_V1_2026-12.md).  
11. ~~`SOURCE_STALE` em MCP (aviso)~~ **Feito em 2026-12-04** — [MCP_SOURCE_STALE_2026-12.md](MCP_SOURCE_STALE_2026-12.md) (`spock_work_item_context`).  
12. ~~Estender `SOURCE_STALE` a PR/bootstrap~~ **Feito em 2026-12-04** — [MCP_SOURCE_STALE_EXTEND_2026-12.md](MCP_SOURCE_STALE_EXTEND_2026-12.md).  
13. ~~Prompt Intelligence com modelo sob política (App)~~ **Feito em 2026-12-04** — [PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md](PROMPT_INTELLIGENCE_MODEL_V1_2026-12.md).  
14. Embeddings só se o lexical regredir; Agent Runtime depois.
