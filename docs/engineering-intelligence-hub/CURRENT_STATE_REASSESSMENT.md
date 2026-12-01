# Reavaliação do estado atual

> Parte do estudo [Engineering Intelligence Hub](README.md) (2026-11-16). Código lido em `master` `bea3302` (depois dos
> PRs #109 a #118). Os achados da auditoria estratégica de 15/11 (removida do repositório em 2026-11-24; está no histórico do git) foram conferidos
> de novo no código. Somente leitura; os testes não foram executados nesta rodada.

## 1. Os achados da auditoria, hoje

| Achado | Auditoria | Hoje | Evidência (conferida) | Situação |
| --- | --- | --- | --- | --- |
| P0-1 AssumeRole na IaC (R-01) | IaC usa só o perfil de origem | **Igual** | `Iac/IacOperationService.cs:492`: `AWS_PROFILE = profile ?? sourceProfile`; `roleArn` ignorado. A leitura cloud assume o papel (`Infrastructure.Cloud/Aws/AwsCredentials.cs:18-22`) | Aberto |
| P0-2 Teto de tokens (R-05) | Tela 64k/120k, Python 20k/40k | **Parcial**: o motor já envia o teto (`WorkflowRequests.cs:36`, `InvestigationService.cs:93`), mas o Python faz `min(MAX_TOKENS, pedido)` | `engineering/graph.py:80`, `engineering/state.py:18,110`, `investigation/graph.py:32,82` | Aberto: o corte continua silencioso |
| P0-3 D-02 no build | CI sem `SpockEdition` | **Igual**, e agora também no MCP | `ci.yml:145,150-151` sem edição; `McpEntry.cs:52-53` monta o runtime da IaC sem política, que cai em `Unrestricted` (`IacRuntimeService.cs:49`) | Aberto, com uma via nova (MCP-2) |
| P0-3 Ícone e nome | Associação ao personagem | Não reavaliado neste estudo | — | Decisão do dono |
| P0-4 Validação com modelo real (R-03) | Nunca rodou | **Igual** (C-17 da homologação) | relatório de homologação de 16/11, fora do repositório | Aberto, depende das chaves do dono |
| P1-1 ADR de execução e de IA | Inexistente | Igual | `docs/architecture/adr/` só tem a 0001 | Aberto |
| P1-2 Elo de entrega | Inexistente | Igual | Sem pacote de tarefa, critérios nem pendências no motor | Aberto |
| P1-3 Git e GitHub tipados | Só `git status`; GitHub só issues e PRs como item | Igual | `Discovery/SystemProbe.cs:36,40`; `GitHubConnector.cs:57-112` | Aberto |
| P1-4 Demanda estruturada | Sem `description` do Jira | Igual | `JiraConnector.cs:16` | Aberto |
| P1-5 Arquitetura existente | Não reconhece | Igual; a homologação acrescentou detecção de comandos em subpasta | `NodeDetector.cs` (C-05) | Aberto |
| P1-6 Ambiente dos filhos (R-10) | Herdado | **Igual** | `SystemProcessRunner.cs:28` só acrescenta; o Python recebe o ambiente inteiro (`LoopbackAiRuntime.cs:244-250`) | Aberto |
| P1-6 MCP sem projeto (R-11) | Expõe todos | **Igual** | `McpOptions.cs:27`, `McpProjectResolver.cs:9` | Aberto |
| RT-50 Política por destino | Um booleano | Igual | `ContextualizationPolicy(bool FeedsKnowledge)` (`ContextualizationPolicy.cs:4`) | Aberto |
| RT-43 Recall do RAG | 0,25 medido; 0,33 documentado | Igual; a homologação somou C-08 (projeto grande indexa em 5 rodadas, limite de 2.000 arquivos) | `spock-questions.json`, `KnowledgeSources.cs:13-15` | Aberto |
| INT-22 Harness para Cursor/Codex | Bloqueado | Igual; o inventário agora **lê** `AGENTS.md`, `.agents/skills` e o MCP do Codex | `AiEnvironments.cs:10-11`, `HarnessInventoryReader.cs:17-22,67-116` | Aberto |
| P2-10 Composição duplicada | Só montagem repetida | **Piorou**: a montagem divergiu com efeito (política de edição, histórico de riscos, state sem nuvem) | `McpEntry.cs:46-73` contra `Program.cs:50,76-79` | Aberto, promovido a P0 neste estudo |
| C-09 Ligar a IDE | — (homologação) | Só `claude mcp add --scope user`; sem `.mcp.json`, sem `MARILIZ_DATA_DIR` | `ide-setup.ts:27-55` | Aberto |

**Leitura:** nenhum P0 da auditoria foi fechado desde 15/11; o trabalho do período foi IaC (entregas 7 a 10), licenças e
a homologação. O P0-2 avançou metade. A duplicação de composição deixou de ser cosmética. Por isso o roadmap deste estudo
começa por eles.

**Atualização de 2026-11-18** (`master` `0e00ecc`, conferida no código). A tabela acima é o retrato de `bea3302`; hoje:

| Achado | Situação |
| --- | --- |
| P0-1 AssumeRole na IaC | Fechado (H0-4, #123): a credencial do papel chega pelo provedor (`IacOperationService.cs`, `AwsCredentials.cs`) |
| P0-2 Teto de tokens | Fechado (H0-3, #122): o Python aceita 64k/120k e usa o teto que o motor envia |
| P0-3 D-02 no build | Parcial: a via do MCP fechou com a composição comum (H0-2); o CI continua sem `SpockEdition` (H0-6) |
| P1-1 ADRs | Propostas escritas: `docs/architecture/adr/` tem 0001 a 0009 |
| P1-4 Jira sem `description` | Aberto |
| P1-5 Arquitetura existente | Aberto (W2-2 do [roadmap da plataforma](../ai-engineering-platform/SPOCK_EVOLUTION_ROADMAP.md)) |
| P1-6 Ambiente dos filhos | Fechado (H0-5, #121): `ChildEnvironment` filtra segredos para todo filho |
| P1-6 MCP sem projeto | Fechado (H0-1, #120) |
| P2-10 Composição duplicada | Fechado no efeito (H0-2, #120); a composição manual continua em vários pontos de entrada |
| INT-22 Harness para Cursor/Codex | Fechado (C3, #139-#142) |
| C-09 Ligar a IDE | Fechado: `.mcp.json` gerado pelo Harness (C2, #130) |

**Atualização de 2026-11-30** (`master` `dfc70de2`, conferida no código; nenhum teste foi executado). O pedido do estudo
foi reapresentado e os achados foram conferidos de novo, um a um:

| Achado | Situação | Evidência |
| --- | --- | --- |
| MCP sem projeto (R-11) | **Fechado** | Sem `--project` ou `--project-dir` o servidor não sobe (`Mcp/McpOptions.cs`, saída 2 em `McpEntry.cs`); fora do escopo responde como inexistente (`McpProjectResolver.cs`) |
| Composição duplicada (MCP-2) | **Fechado** | `EngineComposition` com `BuildEdition.IacPolicy()` nos dois pontos de entrada |
| Fronteira de governança dos modelos | **Fechado no modo Chave**, com três vias por fora, todas intencionais | Toda chamada do motor passa por `ModelGateway.ChatAsync`; o Python não tem chave e chama o motor em loopback com token por execução. Por fora: os CLIs de IA (cada um fala com o próprio provedor e herda a credencial dele), o script de campanha `scripts/live-campaign.py` e a troca de host só em build Debug |
| Teto de tokens (P0-2) | **Fechado** | `Models/ModelBudgets.cs`: execução 20.000 (2.000 a 64.000), investigação 30.000 (5.000 a 120.000); por chamada, 8.192 no gateway e no Python |
| Validação com modelo real (P0-4) | **Parcial** | Rodou de 26 a 29/11 com dois provedores, por um gateway e sem chave oficial ([validacao-real.md](../validacao-real.md)). Um terceiro provedor nunca rodou. O juiz não foi medido com chave oficial |
| AssumeRole na IaC (P0-1) | **Fechado** | Credenciais temporárias do STS só para o processo da IaC (`Infrastructure.Cloud/Aws/AwsCloudProvider.cs`) |
| Ambiente dos filhos (R-10) | **Fechado**, por lista de bloqueio | `Infrastructure/ChildEnvironment.cs` tira nomes com cara de segredo; exceção por ferramenta. O estudo propunha lista de permissão; o que entrou é o inverso, e um segredo com nome fora do padrão passa |
| D-02 no build (H0-6) | **Aberto** | Não existe workflow de release; o `ci.yml` do Windows usa `build-runtime.ps1`, cujo padrão é `development`; Linux e macOS publicam sem edição. Nenhum build falha sem edição |
| Política por destino (RT-50, F4) | **Aberto** | `ContextualizationPolicy(bool FeedsKnowledge)`, igual a 16/11 |
| Jira sem descrição nem critérios (P1-4) | **Aberto** | `JiraConnector.cs:16`: a lista de campos não mudou; também faltam prioridade, sprint e comentários |
| Git e GitHub tipados (P1-3) | **Parcial** | Diff local da árvore, da branch e de um commit em `Quality/Git/GitChangeReader.cs`. Sem log, sem worktrees, sem arquivos, reviews e checks de PR |
| Azure DevOps, GitLab, Linear, bancos, cliente MCP | **Não existem** | Só GitHub e Jira Cloud em `Integrations/IntegrationProviders.cs`, os dois em leitura |
| Arquitetura existente (P1-5) | **Quase fechado** | `Analysis/ArchitectureAnalyzer.cs`, `project.architecture`, avaliação e plano de modernização pela sessão. Faltam as ferramentas MCP de leitura direta (`project_architecture`, `project_rules`) |
| Contexto de engenharia e gestão juntos (F2, E1) | **Parcial** | O Context Engine tem as intenções `bootstrap` e `architecture`; as demais devolvem `CONTEXT_INTENT_UNKNOWN`. Gestão chega à IDE pelo texto do `project_briefing` e pelas leituras de gestão do `spock_boot` |
| Estado entre IDEs (F1) | **Parcial** | `project.id` estável; hooks de sessão e de prompt. A tela de diagnóstico por IDE existe (C4, em Agentes); falta o aviso de fork |
| Harness para mais de uma IDE (INT-22) | **Fechado para três** | Claude Code, Codex e Cursor. Codex e Cursor nunca rodaram instalados. Copilot e o lado Google não existem |
| Leitura de diff, testes e evidências; pendências | **Parcial, pela Qualidade** | [ADR-0011](../architecture/adr/0011-engineering-quality-intelligence.md): revisão com juízes determinísticos, gates do projeto com autorização, decisão de entrega. O juiz de requisitos só confere critérios digitados à mão e só com modelo configurado. Sem pacote de tarefa a partir de item sincronizado e sem ferramenta MCP |
| Recall do RAG (RT-43) | **Não remedido em projeto real** | O conjunto sintético (`evaluations/datasets/recall.json`, 14 casos, k=3) marca 1,0; o 0,25 medido em projeto real em 15/11 não foi repetido. Sem dicionário pt/en; a finalidade `rewrite-query` existe e ninguém a chama |
| Frescor dos dados de gestão | **Achado novo** | `MetricSource.LastSyncedAt` é a data do item mais novo lido, não a da última sincronização concluída (`Management/ManagementService.cs:48`). Com a fonte fora do ar, a data mostrada pode parecer recente |
| Cofre de credenciais | **Parcial** | DPAPI, Keychain e Secret Service implementados; macOS e Linux sem validação em máquina real |
| Identidade de pessoa, papéis, organização, login, telemetria | **Não existem** | Conferido por busca; coerente com o Modelo A |

**Leitura de 30/11:** dos cinco bloqueios que o estudo punha antes da expansão, quatro fecharam e o quinto (edição no
build) depende do dono. A fundação de contexto e os três adaptadores existem. O que não andou é a metade de gestão e de
entrega na IDE: nenhuma ferramenta de gestão estruturada, Jira sem critérios, política ainda booleana, verificação de
entrega sem ligação com o item de trabalho. E duas coisas apareceram fora do estudo e mudam o caminho recomendado: o
[Universal Boot](../universal-boot/README.md) (`spock_boot` já entrega leituras de gestão estruturadas) e a Qualidade
(já lê o diff e decide a entrega). O [ROADMAP.md](ROADMAP.md) §10 reordena a sequência com isso.

Diagnóstico atual completo em [../ai-engineering-platform/SPOCK_CURRENT_STATE.md](../ai-engineering-platform/SPOCK_CURRENT_STATE.md).

## 2. Inventário: o que existe e como entra na nova arquitetura

Legenda: **R** reutilizar como está; **A** ampliar; **N** novo; **C** corrigir antes.

### 2.1 Núcleo de inteligência do projeto

| Componente | Onde | O que faz hoje | Papel no hub | Ação |
| --- | --- | --- | --- | --- |
| Identidade do projeto | `Workspace/WorkspaceAuthorizer.cs:78-82` | `p-` + SHA-256 do caminho; pasta só pelo diálogo nativo | Chave de todo o contexto | **A**: precisa de um id estável no repositório (worktree e clone viram outro projeto hoje) |
| Perfil tecnológico | `Discovery/` | Linguagens, frameworks, comandos, CI, ambientes de IA | Seção "perfil" do contexto | **R**, com C-12 (perfil velho até "Atualizar") |
| Arquitetura do projeto | — | Só a declarada pela fase A (`ArchitectureDocuments.cs`) | Seção "arquitetura" | **N** (P1-5) |
| Inventário do Harness | `HarnessInventoryReader.cs` | Lê `.claude/`, `CLAUDE.md`, `AGENTS.md`, `.agents/skills`, `.mcp.json`, `.codex/config.toml` | Base para detectar divergência entre canônico e arquivos da IDE | **R** |
| Declaração e lock | `DeclaredConfig.cs`, `ManagedLockFile.cs` | `mariliz.yaml` e `mariliz.lock` com sha256 por arquivo | Modelo canônico do Harness e versão do contexto | **A** |
| Plano, diff, aprovação, reversão | `PlanBuilder.cs`, `WritePlanner.cs`, `ApplyExecution.cs`, `RevertService.cs` | Três vias (lock, disco, desejado), conflito, idempotência, backup | Mecanismo de sincronização dos arquivos de IDE | **R**: é o ativo mais valioso para a Parte II do pedido |
| Escopo gravável | `Core/Policy/ManagedScope.cs:12-24` | `.claude/`, `.mariliz/`, `mariliz.yaml`, `mariliz.lock` | Precisa incluir os arquivos de cada adaptador | **A** (com `CLAUDE.md`, `AGENTS.md`, `.cursor/`, `.mcp.json` em modo bloco) |
| Blocos gerenciados dentro de arquivo | — | Posse é do arquivo inteiro; `settings.json` tem mesclagem dirigida | Necessário para `CLAUDE.md`/`AGENTS.md` da pessoa | **N** |

### 2.2 Conhecimento

| Componente | Onde | Papel | Ação |
| --- | --- | --- | --- |
| Índice FTS5 + símbolos + RRF | `intelligence/knowledge/` | Busca do Context Engine | **R**, melhorar recall (P2-3) |
| Fontes do índice | `Workflows/KnowledgeSources.cs` | Seleção, bloqueio de segredo, orçamento | **A**: orçamento de indexação separado do de execução (C-08) |
| Decisões como memória | `Management/DecisionMemory.cs` | Conhecimento aprovado | **R** |
| Dados externos no índice | `Integrations/ExternalKnowledge.cs` | Conhecimento de integração rotulado | **R**, sob política por destino |
| Revisão de contexto com tokens | `Context/ContextReviewService.cs` | Base do orçamento do Context Engine | **R** |
| Proveniência por trecho | `knowledge/index.py:215-228` | Caminho, hash, linha, versão | **A**: devolver `indexed_at` e a classificação |

### 2.3 Gestão

| Componente | Onde | Papel | Ação |
| --- | --- | --- | --- |
| Indicadores de fluxo, previsão, marcos, riscos, sinais do portfólio | `Management/*Calculator.cs`, `RiskRules.cs`, `PortfolioSignals.cs` | Fonte única dos números para tela **e** IDE | **R** |
| Proveniência de métrica | `MetricSource` (`FlowMetrics.cs:35-41`) | `LastSyncedAt`, `Complete`, provedor, recurso | **R**: já é o que o pedido exige por métrica; falta catálogo com definição e fórmula |
| Assistente verificado | `ManagementAssistant.cs`, `AnswerVerifier.cs` | Padrão de resposta fato, cálculo, inferência, recomendação | **R** na tela; na IDE quem redige é o modelo da IDE, então a verificação vira contrato de dados (ver [ENTERPRISE_INTELLIGENCE.md](ENTERPRISE_INTELLIGENCE.md)) |
| Briefing gerencial no MCP | `Mcp/ManagementBriefing.cs` | Primeira versão da gestão na IDE | **A** para ferramentas estruturadas |
| Organização, equipe, papéis | — | — | Depende de [DEPLOYMENT_MODELS.md](DEPLOYMENT_MODELS.md) |

### 2.4 Integrações

| Componente | Onde | Papel | Ação |
| --- | --- | --- | --- |
| Conexão, vínculo, recorte, política | `Integrations/` | Catálogo central do Connector Hub | **R** + política por destino (**A**) |
| GitHub | `GitHubConnector.cs` | Issues e PRs | **A** (P1-3) |
| Jira Cloud | `JiraConnector.cs` | Issues, changelog, links, fixVersions | **A**: `description`, critérios; validação de ponta a ponta |
| Azure DevOps, GitLab, Linear, bancos | — | — | **N** (P2), atrás de `IIntegrationConnector` |
| Sincronização | `SyncService.cs` | Sob demanda, incremental | **A**: sincronização leve antes de responder na IDE quando estiver velha, com teto |
| Cloud | `Application/Cloud`, `Infrastructure.Cloud` | Leitura com `agentAccess` | **R** |
| Inventário de MCP de terceiros | `Engineering/McpInventory.cs` | Ponto de partida do cliente MCP | **A** (P2) |
| Cofre | `SecretVaults.cs` | Segredos fora de contexto | **R** |

### 2.5 Interface com as IDEs

| Componente | Onde | Papel | Ação |
| --- | --- | --- | --- |
| Servidor MCP | `Mcp/` | Contrato principal | **C** (escopo, composição) e **A** (bootstrap, gestão estruturada) — ver [MCP_CAPABILITY_CATALOG.md](MCP_CAPABILITY_CATALOG.md) |
| Configuração da IDE | `ide-setup.ts`, `IdeConnection.cs` | Texto para copiar | **A**: vira componente do Harness, aplicado com diff |
| Hook PreToolUse | `Assets/hooks/mariliz-policy.py`, `SettingsMerger.cs` | Política dos agentes no Claude Code | **R**; base para hooks de contexto |
| CLIs de IA em leitura | `AiToolCatalog.cs`, `AgentRunService.cs` | Execução de agente pela tela | **R**; sem relação com o hub, exceto que não recebem o MCP |

## 3. Respostas curtas às perguntas de inventário

- **O SPOCK tem os elementos fundamentais?** Sim para conhecimento, governança de escrita e gestão calculada. Não para
  identidade estável do projeto, contexto composto com orçamento, saída estruturada no MCP, adaptadores multi-IDE e
  verificação de entrega.
- **O que corrigir antes de expandir?** Escopo obrigatório do MCP, composição única do MCP, teto de tokens, ambiente dos
  filhos e AssumeRole. Os três primeiros afetam diretamente o hub.

## 4. O que ficou velho nos documentos deste estudo (2026-11-30)

Os documentos de desenho abaixo não foram reescritos: continuam valendo como proposta. Onde descrevem "o que existe
hoje", leia com estas correções.

| Documento | Afirmação | Hoje |
| --- | --- | --- |
| [PRODUCT_VISION.md](PRODUCT_VISION.md) | Nada foi implementado; só o Claude Code recebe o Harness | F1, bootstrap, MCP sobre o SDK oficial e os adaptadores de Claude Code, Codex e Cursor estão no `master` |
| [ARCHITECTURE.md](ARCHITECTURE.md) | MCP com composição própria, escopo opcional e só texto; `mariliz.yaml` | Composição comum, vínculo obrigatório, quatro ferramentas com saída estruturada; a declaração é `spock.yaml` (o nome antigo segue aceito) |
| [CONTEXT_ENGINE.md](CONTEXT_ENGINE.md) | Cinco intenções; filtro por destino; comparação de hash de manifesto | Duas intenções (`bootstrap`, `architecture`); sem política por destino; a versão do contexto inclui também o texto das restrições de versão, as capacidades de nuvem e o acesso do agente |
| [CONTEXT_PERSISTENCE_AND_ADAPTERS.md](CONTEXT_PERSISTENCE_AND_ADAPTERS.md) | Erro `PROJECT_NOT_BOUND`; adaptadores Copilot e Gemini; `list_changed`; evals `EV-CTX` | Sem vínculo o servidor não sobe (saída 2 com mensagem); os dois adaptadores, o aviso de lista e os evals não existem |
| [MCP_CAPABILITY_CATALOG.md](MCP_CAPABILITY_CATALOG.md) | Ver a atualização de 30/11 no topo do documento | — |
| [CONNECTOR_HUB.md](CONNECTOR_HUB.md) | Não há leitura de branch, commit nem diff | Há diff local na Qualidade; o resto do inventário continua certo (um booleano por vínculo, nenhum cliente MCP) |
| [ENTERPRISE_INTELLIGENCE.md](ENTERPRISE_INTELLIGENCE.md) | `syncedAt` e "data da última sincronização completa" como se existissem | Não existem como campo; ver o achado de frescor acima |
| [DELIVERY_VERIFICATION.md](DELIVERY_VERIFICATION.md) | Não existe leitura de diff nem detecção de pendências; critérios só de item sincronizado | A Qualidade lê o diff, aponta achados e registra a decisão de entrega, com critérios digitados |
| [CANONICAL_HARNESS_MODEL.md](CANONICAL_HARNESS_MODEL.md) | `aiEnvironment` com um valor; escopo só do Claude Code; 14 evals | `aiEnvironments` é lista; o escopo inclui `.cursor/`, `.codex/` e a skill em `.agents/skills`; são 15 evals (14 determinísticos e um juiz por modelo) |
| [ACCESS_POLICIES_AND_SECURITY.md](ACCESS_POLICIES_AND_SECURITY.md) | Vínculo fraco do MCP; filhos herdam o ambiente | Os dois fecharam; a redação cobre também a saída estruturada; a política por destino segue proposta |
| [QUALITY_AND_OBSERVABILITY.md](QUALITY_AND_OBSERVABILITY.md) | Eventos `ide.bootstrap` e `ide.denied` propostos | `ide.bootstrap`, `ide.prompt`, `ide.boot` e `ide.denied` existem, e o diagnóstico por IDE está na tela de Agentes (C4) |
| [IDE_COMPATIBILITY_MATRIX.md](IDE_COMPATIBILITY_MATRIX.md) | Reescrita em 30/11 | — |
