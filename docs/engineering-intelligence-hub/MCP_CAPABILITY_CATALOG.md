# Catálogo de capacidades MCP do SPOCK

> Parte do estudo [Engineering Intelligence Hub](README.md) (2026-11-16). Inventário lido em `master` `bea3302`.
> "Existente" é o que o código faz hoje; "recomendado" é proposta. Nada foi implementado.
>
> **Atualização de 2026-11-18** (`master` `0e00ecc`): a §1 descreve o servidor de `bea3302`. Desde então mudou:
>
> | Aspecto ou problema | Hoje |
> | --- | --- |
> | Implementação e protocolo | SDK oficial `ModelContextProtocol.Core` 2.4.0, handlers de baixo nível, stdio ([ADR-0009](../architecture/adr/0009-sdk-oficial-do-mcp.md)) |
> | Saída | `spock_context_bootstrap` com `structuredContent` e `outputSchema` (contrato em `contracts/schemas/mcp/`); as outras ferramentas seguem só em texto |
> | Instruções do servidor | "Numa sessão nova, comece por `spock_context_bootstrap`" (`McpServer.cs`) |
> | MCP-1 escopo | **Corrigido** (#120): sem `--project` ou `--project-dir` o servidor não sobe (`McpOptions.cs`) |
> | MCP-2 composição | **Corrigido** (#120): `EngineComposition` comum ao sidecar e ao MCP |
> | MCP-3 `iac_validate` | Aberto |
> | MCP-4 cliente autodeclarado | Aberto |
> | MCP-5 auditoria incompleta | Aberto (7 ferramentas sem registro) |
> | MCP-6 só texto | Parcial: só o bootstrap é estruturado |
> | MCP-7 configuração da IDE | **Corrigido**: o Harness grava a chave `spock` no `.mcp.json` (C2, #130) e projeta Cursor e Codex (C3, #139-#142) |
>
> **Atualização de 2026-11-30** (`master` `dfc70de2`, conferida no código):
>
> | Aspecto | Hoje |
> | --- | --- |
> | Ferramentas | 25 fixas (`McpEntry.cs:81`) mais uma por capacidade de nuvem liberada. A tabela do §1.1 ganhou as três que faltavam |
> | Saída estruturada | Quatro ferramentas com `structuredContent`, `outputSchema` e contrato em `contracts/schemas/mcp/`: `spock_context_bootstrap`, `spock_architecture_reference`, `spock_version_check`, `spock_boot`. As outras 21 seguem só em texto |
> | Redação | `SecretScanner` passa também pelo JSON estruturado |
> | Resources e prompts | Resource `spock://project/{id}/context` com `resources.listChanged` (2026-12); prompts MCP ainda não |
> | Erros | **Fechado no F3:** `_meta["spock/errorCode"]`. **2026-12:** `SOURCE_STALE` como aviso em `_meta["spock/warningCode"]` (work item, PR, bootstrap; [MCP_SOURCE_STALE_2026-12.md](../auditoria-estrategica/MCP_SOURCE_STALE_2026-12.md), [extensão](../auditoria-estrategica/MCP_SOURCE_STALE_EXTEND_2026-12.md)); `SOURCE_NOT_LINKED` segue aberto |
> | MCP-3 `iac_validate` | **Fechado no F3:** `readOnlyHint: false`, `destructiveHint: false` |
> | MCP-5 auditoria | **Fechado no F3:** o servidor registra as nove que não se auditavam, e `decisions` registra também sem resultado |
> | MCP-6 só texto | Parcial: quatro estruturadas |
> | Gestão | Nenhuma das ferramentas do §3.3 foi criada. O `spock_boot` roteia cinco leituras de gestão (acompanhamento, riscos, histórico de riscos, previsão, marcos) com saída estruturada (`Mcp/McpBootDispatcher.cs`); o conteúdo de cada uma não foi comparado com o contrato proposto no §5 |
> | Entrega | **D3 (2026-12-01):** `spock_delivery_check` lê a revisão da Qualidade já gravada e a decisão da pessoa (só leitura, nunca roda revisão). `spock_git_changes` e `spock_pull_request_status` (D1) foram criadas |
> | Tela de Agentes | **Fechado no F3:** `ide.connection` anuncia as 29 ferramentas fixas (`Mcp/McpCatalog.cs`); as de nuvem por leitura dependem do projeto. **2026-12-05 (PB-6):** a 30ª é `spock_knowledge_propose`, a única que grava fora do `iac_validate`: cria um candidato de conhecimento na pasta de dados (nunca no projeto), que não entra em contexto até a pessoa aprovar na tela Conhecimento; `readOnlyHint: false`, até 20 candidatos de agente esperando por projeto, origem `ide` e classificação `inferred`. **2026-12-05 (PB-5):** a 31ª é `spock_context_deliveries`, só leitura (`readOnlyHint: true`): lista as entregas de contexto do projeto (ou uma pelo id), com canal, foco, orçamento, versão e cada item com origem, classificação e hash, nunca o texto entregue |
> | Revisão do protocolo | Deixada ao SDK; qual revisão cada IDE negocia não foi verificado |
>
> **Atualização de 2026-12-01** (fechamento do F3, conferida no código; substitui as linhas de saída estruturada e de
> `listChanged` da tabela acima):
>
> | Aspecto | Hoje |
> | --- | --- |
> | Ferramentas | 31 fixas (`McpCatalog.Fixed`, incl. `spock_prompt_brief` 2026-12 sem modelo; expansão LLM só no protocolo App `context.promptBrief`) mais uma por capacidade de nuvem liberada |
> | Saída estruturada | **Todas as 30 fixas** têm `structuredContent` (sempre com o texto junto), `outputSchema` na própria ferramenta e contrato em `contracts/schemas/mcp/<nome>.output.schema.json`; as leituras de nuvem (`aws_*`, `azure_*`, `gcp_*`) dividem `cloud_read.output.schema.json`. Onde o conteúdo é livre (guias das `*_prepare`, seções de gestão do briefing, linhas das leituras de nuvem) o schema é largo de propósito: campos para os fatos, texto para o resto |
> | MCP-6 só texto | **Fechado** no código; falta ver como cada IDE usa o JSON (não verificado) |
> | `listChanged` | `true`: `tools/list` recalcula as leituras de nuvem e o servidor manda `notifications/tools/list_changed` quando elas mudam na sessão (conferência a cada 5 s; ver [ROADMAP.md](ROADMAP.md) §10). Sem IDE real para confirmar a releitura |
> | Conferência | O teste de fio valida o JSON de toda chamada contra o contrato; um teste exige schema em toda fixa e igual ao arquivo |
>
> **Recomendação revista para o §3.3 e o §3.4:** antes de criar seis ferramentas de gestão, medir o que o `spock_boot` já
> entrega nessas leituras e completar ali o que faltar (id da métrica, fórmula, fonte, data da última sincronização
> concluída, limitações). Nova de verdade fica só `work_item_context`, que depende de ler a descrição no Jira. Do mesmo
> modo, `delivery_check` deve expor a revisão da Qualidade que já existe, não um verificador novo. Ver
> [ROADMAP.md](ROADMAP.md) §10.
>
> Avaliação completa e atual em [../ai-engineering-platform/MCP_QUALITY_ASSESSMENT.md](../ai-engineering-platform/MCP_QUALITY_ASSESSMENT.md).

## 1. O servidor que existe

| Aspecto | Hoje | Evidência |
| --- | --- | --- |
| Entrada | Mesmo executável do motor com o argumento `mcp`, iniciado pela IDE | `Mariliz.Runtime/Program.cs:29`, `McpEntry.cs:42-76` |
| Implementação | JSON-RPC 2.0 próprio, uma mensagem por linha, sem SDK | `Mcp/McpServer.cs:9-37` |
| Protocolo | `2025-06-18` (aceita `2025-03-26` e `2024-11-05`) | `McpServer.cs:12-13` |
| Métodos | `initialize`, `ping`, `tools/list`, `tools/call`; o resto devolve -32601 | `McpServer.cs:60-67` |
| Resources, prompts | Não existem; `capabilities` só com `tools.listChanged=false` | `McpServer.cs:77` |
| Transporte | Só stdio | `McpEntry.cs` |
| Saída | Só texto (`content[].type = "text"`), redigido por `SecretScanner`; sem `structuredContent` nem `outputSchema` | `McpServer.cs:116-120` |
| Anotações | Todas as ferramentas com `readOnlyHint: true`; `openWorldHint` nas de nuvem e IaC | `McpServer.cs:89` |
| Instruções do servidor | "Comece por `project_briefing` e use `search_project`…" | `McpServer.cs:20-24` |
| Escopo | `--project p-…` (até 20); **sem argumento, todos os projetos autorizados** | `McpOptions.cs:27`, `McpProjectResolver.cs:8-9` |
| Projeto da chamada | Argumento `project`, ou a raiz que contém a pasta atual (prefixo mais longo), ou o único do escopo | `McpProjectResolver.cs:15-34` |
| Auditoria | `ide.context_read` em `audit.ndjson` com ferramenta, caminhos e cliente declarado, sem conteúdo | `ProjectContextTools.cs:34-36,241-255` |
| Lista de ferramentas | Fixa na partida; liberar uma nuvem depois exige reiniciar a IDE | `McpEntry.cs:76`, `CloudMcpTools.cs:8-10` |
| Limites | Em caracteres (`McpText.Fit`, até 20.000), não em tokens | `McpText.cs:8-28` |

### 1.1 Ferramentas existentes

| Ferramenta | Domínio | Parâmetros | Fonte dos dados | Efeito | Auditada |
| --- | --- | --- | --- | --- | --- |
| `spock_context_bootstrap` | Contexto | `project?`, `budget_tokens` (200–20.000, padrão 1.500) | Pacote `bootstrap` do Context Engine, com `structuredContent` e `outputSchema` | Nenhum | Sim (`ide.context_read`, com a versão do contexto) |
| `spock_architecture_reference` | Arquitetura | `project?`, `id?`, `technology?`, `topic?`, `limit` (1–20) | Padrões `REF-*` da pasta Organização, com saída estruturada | Nenhum | Sim (`ide.context_read`, com os ids) |
| `spock_version_check` | Arquitetura | `project?` | Manifestos de hoje contra o perfil analisado e combinações incompatíveis, com saída estruturada | Nenhum | Sim (`ide.context_read`) |
| `list_projects` | Contexto | — | Projetos do escopo desta conexão | Nenhum | **Não** |
| `project_briefing` | Contexto + gestão | `project?`, `max_chars` (1.000–20.000) | Perfil, estado do Harness, comandos, integrações e última sincronização, fluxo, riscos (5), marcos, decisões (5) | Nenhum | Sim |
| `decisions` | Conhecimento | `project?`, `query?`, `limit` | `DecisionMemory` | Nenhum | Só com resultado |
| `search_project` | Conhecimento | `query`, `project?`, `limit` (1–10) | Índice FTS5 pelo Python; marca arquivo mudado depois da indexação. Antes de buscar, o processo da IDE confere o índice (primeira busca da sessão e depois a cada 10 minutos) | Só o índice de busca, na pasta de dados (`ide.index_refreshed`) | Sim, com caminhos |
| `spock_impact` | Conhecimento | `target` (arquivo ou nome de código), `project?`, `limit` (1 a 30, padrão 15), `depth?` (1 a 6, padrão 1), `include?` (`tests`, `attention`, `entryPoints`, `capabilities`), `minConfidence?` (`extracted` ou `inferred`) | Quem depende do alvo pelo mapa estrutural do índice, com a linha lida do arquivo no disco, os testes, as menções por texto e o que a análise não cobre (INT-08). Com `depth` maior que 1 segue as dependências indiretas e traz, por item, distância, força (`strong`, `probable`, `possible`), confiança do caminho, rota e evidência; `cut` diz o que a travessia viu e não mostrou e `blindSpots` vem sempre. Com `include` de `entryPoints` diz quais telas, rotas e endpoints alcançam o alvo e cada arquivo listado, pelo fecho por arquivo (arquivo do núcleo comum vem só com a contagem), e com `capabilities` a capacidade candidata de cada um. Resposta de até 8.000 caracteres com saída estruturada | Nenhum | Sim (`ide.context_read`, com os arquivos entregues) |
| `cloud_connections` | Infra | `project?` | Vínculos cloud com `agentAccess` | Nenhum | — |
| `aws_*`, `azure_*`, `gcp_*` | Infra | `project?`, `connection?`, `limit`, `region?` | Leitura do provedor | Chamada externa de leitura | Sim (`cloud.read`) |
| `iac_status` | Infra | `project?` | Ferramenta e versão | Nenhum | — |
| `iac_validate` | Infra | `project?` | `fmt` e `validate` numa cópia | **Grava uma operação no histórico** apesar de `readOnlyHint` | Sim (`iac.validate`) |
| `iac_plan_summary`, `iac_history`, `iac_drift_summary`, `iac_state` | Infra | `project?`, `operation?` | Histórico, drift e state gravados | Nenhum | — |
| `iac_blueprint_check` | Infra | `blueprint` | Validação em memória | Nenhum | — |
| `iac_architecture_prepare` | Infra | `project?`, `provider?` | Regras do desenho e a proposta gravada em `.spock/iac-proposal.json` | Nenhum (quem grava a proposta é o agente) | — |
| `spock_architecture_assessment_prepare` | Arquitetura | `project?` | Análise determinística do código, `REF-*` das stacks do projeto e formato da avaliação | Nenhum | Sim (`ide.context_read`) |
| `spock_architecture_assessment_check` | Arquitetura | `project?` | A avaliação gravada em `.spock/architecture-assessment.json`, conferida contra a análise e a pasta Organização | Nenhum (quem grava é o agente) | Sim (`ide.context_read`) |
| `spock_assessment_plan_prepare` | Qualidade | `project?` | O vocabulário fechado de passos e localizadores, as regras do plano de testes do sistema, um exemplo e onde gravar (`.spock/assessment-plan.json`) | Nenhum | Sim (`ide.context_read`) |
| `spock_assessment_plan_check` | Qualidade | `project?` | O plano gravado, conferido pelo mesmo validador da tela; cada problema com o caminho do campo | Nenhum (quem grava é o agente; quem aprova e executa é a pessoa, na tela) | Sim (`ide.context_read`) |
| `spock_parity_scenarios_prepare` | Modernização | `pair?`, `project?` | Os pares de capacidades que a paridade sustenta (com os cenários já observados em cada um), o formato dos cenários de caixa-preta que rodam iguais no legado e no moderno, as regras e onde gravar (`.spock/parity-scenarios.json`, no projeto moderno). O par só aparece com os dois projetos no escopo da conexão | Nenhum | Sim (`ide.context_read`) |
| `spock_parity_scenarios_check` | Modernização | `pair?`, `project?` | Os cenários gravados, conferidos pelo validador do plano de testes uma vez para cada lado; cada problema com o caminho do campo, o hash que a pessoa aprova, e um aviso para o cenário cujo par de capacidades não sustenta presença na leitura da paridade | Nenhum (quem grava é o agente; quem manda executar nos dois lados é a pessoa, e o resultado que conta é o da execução) | Sim (`ide.context_read`) |
| `spock_modernization_plan_prepare` | Arquitetura | `project?` | Divergências da avaliação (D1, D2...), convenções, versões atrás da recomendada com o caminho de LTS em LTS e a página oficial de cada salto (V1, V2...), e o formato do plano de modernização; passos estruturais exigem a avaliação válida, saltos de versão não | Nenhum | Sim (`ide.context_read`) |
| `spock_modernization_plan_check` | Arquitetura | `project?` | O plano gravado em `.spock/modernization-plan.json`, conferido, e a decisão da pessoa em cada passo (só os aprovados podem ser executados) | Nenhum (quem grava é o agente; quem aprova é a pessoa, na tela) | Sim (`ide.context_read`) |
| `spock_project_design_prepare` | Arquitetura | `project?` | As perguntas de escopo (o que criar, sistema existente, onde o código vive), o formato da especificação, da arquitetura e do backlog de Da ideia ao projeto e os critérios de escolha de stack do §10 do catálogo, com o caminho de `.spock/project-design.json` (o campo `scope` é opcional) | Nenhum | Sim (`ide.context_read`) |
| `spock_project_design_check` | Arquitetura | `project?` | O arquivo gravado, conferido etapa por etapa com as verificações do modo Chave (escopo válido e respeitado pela stack, rastreio até os requisitos, critério do §10, alternativa e trade-off de cada escolha), e se os documentos já foram gravados | Nenhum (quem grava os documentos é a pessoa, na tela) | Sim (`ide.context_read`) |
| `spock_project_scaffold_prepare` | Arquitetura | `project?` | Plano de criação do esqueleto a partir da arquitetura aprovada e do escopo (`.spock/arquitetura/escopo.json`): versões da política (MV-5) com o motivo, comandos oficiais (`dotnet new`, `npm create vite`) em ordem, a camada HTTP do frontend (`http`, axios, TanStack Query, com a autenticação do contrato em `existingApi.auth`), o passo de testes (Vitest, jsdom, Testing Library, script `test`), o destino do frontend (raiz do repositório ou `frontend/`), o registro `spock-versions.json` e a verificação | Nenhum (quem roda os comandos é o agente) | Sim (`ide.context_read`) |
| `spock_project_scaffold_check` | Arquitetura | `project?` | O esqueleto criado conferido contra o plano: SDK, alvo e referências do .NET, Node e versões exatas do frontend (com axios, zod e TanStack Query), arquivos-chave da camada HTTP, autenticação coerente com o contrato, passo de testes (script, bibliotecas e ao menos um teste), alias `@/`, registro | Nenhum | Sim (`ide.context_read`) |
| `spock_design_theme_read` | Arquitetura | `reference` | Identidade visual de um projeto de referência já autorizado: variáveis CSS do tema (marca, superfícies, raio, fonte, claro e escuro) e um `theme.css` pronto para o projeto novo | Nenhum | Sim (`ide.context_read`) |
| `spock_boot` | Boot | `project?`, `request?` (até 2.000 caracteres), `capabilityId?`, `mode` (`request` ou `project`) | O [Universal Boot](../universal-boot/README.md) no nível 0, com `structuredContent` e `outputSchema` (`spock_boot.output.schema.json`): 14 leituras do projeto (engenharia, padrões, gestão, auditoria), entre elas o resultado dos evals do Harness (`engineering.harness_evals`, só lê o que o diário da última aplicação ou validação guardou); o que altera algo volta como a rota da tela, e o que o MCP não monta aparece como indisponível | Nenhum no projeto; só o registro do Boot (`projects/<id>/boots/`) e a auditoria, na pasta de dados do Spock | Sim (`ide.boot`, sem o texto do pedido) |

### 1.2 Problemas encontrados no servidor atual

| Id | Problema | Gravidade | Origem |
| --- | --- | --- | --- |
| MCP-1 | Sem `--project`, expõe todos os projetos autorizados (R-11, ainda aberto) | Alta | `McpProjectResolver.cs:8-9` |
| MCP-2 | A composição do `McpEntry` diverge da do `Program.cs`: `IacRuntimeService` sem a política de edição (`iacPolicy`), `ManagementService` sem histórico de riscos, `IacStateService` sem nuvem | Alta para a política de edição (D-02); média para o resto | `McpEntry.cs:46-73` contra `Program.cs:50,76-79` (P2-10 da auditoria, agora com efeito) |
| MCP-3 | `iac_validate` anuncia `readOnlyHint` e grava histórico | Baixa | `IacMcpTools.cs:198-214` |
| MCP-4 | Identidade do cliente declarada, não verificada | Baixa no modelo local | `McpServer.cs:124-131` |
| MCP-5 | `list_projects` e várias ferramentas de IaC sem auditoria | Baixa | Inventário |
| MCP-6 | Resposta só em texto: a IDE não recebe números estruturados, data de sincronização como campo nem proveniência tipada | Média para gestão na IDE | `McpServer.cs:116-120` |
| MCP-7 | Configuração da IDE só por comando de usuário (`claude mcp add --scope user`); nenhum `.mcp.json` do projeto | Média (C-09) | `ide-setup.ts:27-55` |

## 2. Princípios do catálogo recomendado

1. **Agrupar por domínio e intenção**, não por tabela nem por endpoint. Nem uma ferramenta genérica "consultar", nem
   centenas de micro-ferramentas: cada ferramenta responde a uma pergunta que a pessoa faria.
2. **Projeto obrigatório e resolvido no motor.** Sem vínculo válido, toda ferramenta devolve o erro
   `PROJECT_NOT_BOUND` com o que fazer; nunca uma lista de todos ([ADR-0007](../architecture/adr/0007-politicas-de-acesso.md)).
3. **Saída dupla.** `structuredContent` com `outputSchema` (números, datas, ids nativos, proveniência) e texto curto
   legível. O texto é derivado do estruturado, nunca o contrário.
4. **Proveniência em todo item.** `source` (`repo`, `jira`, `github`, `azure-devops`, `decision`, `spock-calc`,
   `inference`), `nativeId`, `observedAt` ou `syncedAt`, `freshness` (`fresh`, `stale`, `unknown`), `classification`
   (descoberto, declarado, aprovado, integração, inferido).
5. **Escrita fora do MCP de leitura.** Ferramentas com efeito ficam num grupo separado, com `destructiveHint` correto,
   e só depois da iniciativa de escrita controlada (P3).
6. **Orçamento em tokens**, coerente com o modelo de orçamento do motor, e não só em caracteres.

## 3. Catálogo recomendado

Legenda: **E** existe, **A** ampliar o existente, **N** nova. Fase: ver [ROADMAP.md](ROADMAP.md).

### 3.1 Bootstrap e contexto técnico

| Ferramenta | Situação | Pergunta que responde | Retorno estruturado | Fase |
| --- | --- | --- | --- | --- |
| `spock_context_bootstrap` | **N** (substitui o uso de `list_projects` como porta de entrada) | "Que projeto é este e o que o SPOCK sabe dele?" | `projectId`, nome, `contextVersion`, perfil resumido (≤ 600 tokens), políticas obrigatórias, conexões disponíveis com estado e última sincronização, ferramentas liberadas, o que buscar sob demanda, limitações | P1 |
| `project_briefing` | **A** | Resumo técnico e gerencial | Igual ao atual mais `structuredContent` e proveniência | P1 |
| `project_architecture` | **N** | "Como este projeto está organizado?" | Camadas, módulos, direção de dependências, evidência por item, classificação (descoberto/aprovado), divergências | P1 (depende de P1-5 da auditoria) |
| `project_rules` | **N** | "Quais regras valem para este arquivo/pasta?" | Regras aplicáveis ao caminho, origem (Harness, decisão, `AGENTS.md`), versão | P1 |
| `search_project` | **A** | Busca de trechos | Trechos com caminho, linhas, hash, `indexedAt`, `stale`, fonte (repo, decisão, externo autorizado) | P1 |
| `decisions` | **E** | Decisões registradas | Mais `structuredContent` | P1 |

### 3.2 Engenharia de IA

| Ferramenta | Situação | Retorno | Fase |
| --- | --- | --- | --- |
| `harness_status` | **N** (dados já existem em `HarnessStatusService`) | Componentes, estado (íntegro, modificado, faltando), versão do contexto gerado por IDE, divergência entre canônico e arquivos | P1 |
| `agent_policy` | **N** (dados em `AgentPolicy`) | Regras deny/ask/allow vigentes para a IDE | P2 |

### 3.3 Gestão

Um conjunto pequeno, cada ferramenta com filtros e proveniência. Os nomes conceituais do pedido foram fundidos onde
seriam redundantes.

| Ferramenta | Situação | Cobre | Retorno | Fase |
| --- | --- | --- | --- | --- |
| `project_status` | **N** (sobre `ManagementService`) | Andamento, saúde, indicadores, atrasados, bloqueados, próximo marco | Métricas do catálogo ([ENTERPRISE_INTELLIGENCE.md](ENTERPRISE_INTELLIGENCE.md) §4) com fórmula, período, fonte, `syncedAt`, `notCalculated` com motivo | P1 |
| `project_work_items` | **N** | Itens por estado, tipo, marco, bloqueio, dependência; filtro por chave | Itens com chave nativa, estado, datas, ligação com execuções e PRs | P1 |
| `project_risks` | **N** (sobre `RiskRules`/`RiskHistory`) | Riscos e bloqueios atuais e a variação | Regra que disparou, evidência, desde quando | P1 |
| `project_milestones` | **N** | Marcos, previsão, comprometimento | Data alvo, previsão Monte Carlo, probabilidade, limitações | P1 |
| `project_changes` | **N** (sobre `ProjectTimeline`) | "O que mudou desde X?" | Eventos com data e fonte | P1 |
| `work_item_context` | **N** | "Quais os critérios de aceite da tarefa em que estou?" | Descrição, critérios, comentários autorizados, ligações (PR, branch, execuções); resolve a chave pelo argumento ou pelo nome da branch | P1 (depende de ler `description` do Jira, INT-07) |
| `portfolio_overview` | **N** (sobre `Portfolio`/`PortfolioSignals`) | Projetos, sinais, maiores riscos | Só os projetos que a credencial e o vínculo permitem | P2 |

`organization_get_overview` não entra: sem organização no modelo de domínio (Modelo A), seria uma ferramenta vazia.

### 3.4 Entrega

| Ferramenta | Situação | Retorno | Fase |
| --- | --- | --- | --- |
| `delivery_check` | **Feita como `spock_delivery_check`** (D3) | O estado da entrega da revisão da Qualidade mais recente do projeto, de um item ou de um id: `deliveryState`, `pending[]`, `verified[]`, `unverifiable[]`, decisões e assinatura da pessoa, limitações. Contrato `spock_delivery_check.output.schema.json`. Detalhe no [ROADMAP.md](ROADMAP.md) §10 | P1/P2 ([DELIVERY_VERIFICATION.md](DELIVERY_VERIFICATION.md)) |
| `git_changes` | **Feita como `spock_git_changes`** (D1, metade local) | Argumentos `base?` e `project?`. Branch, upstream e adiantado/atrasado, estado da árvore, commits desde a base (até 20, sem e-mail do autor), arquivos alterados da branch e da árvore (até 200 cada, sem conteúdo nem diff), worktrees (até 20) e totais reais. Lê o git a cada chamada, sem cache; não grava nada. Contrato `spock_git_changes.output.schema.json`. "Fora do escopo declarado" depende do pacote de tarefa e não entrou | P1 |
| `pull_request_status` | **Feita como `spock_pull_request_status`** (D1, metade GitHub) | Argumento `number` (45 ou #45). Lê só o que a sincronização do app guardou; o servidor MCP nunca chama o GitHub. Estado, branches, se dá para mesclar, linhas e arquivos alterados, resumo das revisões e dos checks. Metadados e contagens a partir do nível `items`; logins, nomes de arquivo e nomes de check só no `full`. Até 3 fontes com o mesmo número; até 50 arquivos listados, com o total real. Contrato `spock_pull_request_status.output.schema.json` | P2 |

### 3.5 Infraestrutura (existente)

Mantém-se como está, com três correções: composição comum (MCP-2), `readOnlyHint` coerente (MCP-3) e auditoria em todas
(MCP-5). A lista dinâmica por vínculo passa a usar `notifications/tools/list_changed` onde o cliente suporta, em vez de
pedir reinício.

## 4. Resources e prompts

**Atualização 2026-12-04:** o resource de abertura foi implementado — ver [MCP_CONTEXT_RESOURCES_2026-12.md](../auditoria-estrategica/MCP_CONTEXT_RESOURCES_2026-12.md).

| Tipo | Situação | Por que | Ressalva |
| --- | --- | --- | --- |
| Resource `spock://project/{id}/context` | **Feito** | Pacote bootstrap anexável; `_meta.contextVersion` + `notifications/resources/list_changed` | Ferramenta `spock_context_bootstrap` segue como caminho principal tipado |
| Resource `spock://project/{id}/profile` | Proposta | Perfil técnico como recurso legível | Suporte varia por cliente ([IDE_COMPATIBILITY_MATRIX.md](IDE_COMPATIBILITY_MATRIX.md)) |
| Resource `spock://project/{id}/rules` | Proposta | Regras canônicas | Idem |
| Prompt `spock-status` | Proposta | "Como está o projeto?" com as chamadas certas | Atalho, não requisito |
| Prompt `spock-delivery-check` | Proposta | Conferir a entrega atual | Idem |

Ferramentas continuam sendo o contrato principal; resources cobrem anexos `@` onde o cliente MCP as expõe.

## 5. Contrato de cada operação

Toda ferramenta nova segue a mesma ficha, versionada em `contracts/schemas/mcp/` com fixtures válidas e inválidas, como
já é regra para o protocolo do motor:

| Campo | Exemplo para `project_status` |
| --- | --- |
| Nome e descrição | `project_status`: "Andamento do projeto com indicadores calculados pelo SPOCK, fonte e data" |
| Schema de entrada | `{ project?: string, period?: "7d" \| "30d" \| "90d", workType?: string }` |
| Schema de saída | `{ projectId, contextVersion, metrics[]: {id, value, unit, formula, period, source, syncedAt, freshness, limitations[]}, notCalculated[], limitations[] }` |
| Escopo | Projeto vinculado; fonte com política `management` liberada |
| Impacto | Leitura local; nenhuma chamada externa |
| Erros | `PROJECT_NOT_BOUND`, `PROJECT_AMBIGUOUS`, `SOURCE_NOT_LINKED`, `SOURCE_STALE` (aviso, não erro), `POLICY_DENIED` |
| Limites | Até N métricas; resposta ≤ 2.000 tokens |
| Auditoria | `ide.context_read` com ferramenta, ids de métricas, sem valores |

## 6. MCP e plugins

O MCP é o contrato de integração. Pacotes de distribuição (plugin do Claude Code, extensão do Gemini CLI, plugin do Codex)
são **embalagem** da mesma coisa: configuração MCP + instruções + skills + hooks. O estudo recomenda não construir
marketplace nem publicar pacote antes de os adaptadores por projeto estarem validados (P2). Ver
[CONTEXT_PERSISTENCE_AND_ADAPTERS.md](CONTEXT_PERSISTENCE_AND_ADAPTERS.md) §7.
