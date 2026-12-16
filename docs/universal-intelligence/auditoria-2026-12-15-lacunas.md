# Auditoria do caminho real — 2026-12-15

> Complementa [current-state-capability-audit.md](current-state-capability-audit.md) (2026-12-12). Método: rastrear o
> caminho que um pedido percorre da Home até a resposta, lendo o código do master `05aa84a7`. Nenhum modelo, Jira ou IDE
> foi exercitado nesta auditoria: onde a evidência é só de código, está dito.

## Classificação

1 implementada e funcional · 2 implementada, fora do fluxo principal · 3 integrada sem uso efetivo · 4 parcial ·
5 simulada ou dependente de dado artificial · 6 não implementada · 7 implementada com problema de arquitetura.

## Caminho de um pedido hoje

```text
Home (RequestComposer) ─ boot.start {projectId, text, source, capabilityId?, progressId}
  └─ BootService: IntentRecognizer (léxico) → ModelIntentStage (só se o léxico não resolver)
     → BootFacts → CapabilityRegistry → PermissionEvaluator (teto nível 1) → BootPlanner
     → passos: contexto, índice, capacidade (despacho interno) ou abrir tela
  └─ resultado: manchete e evidências de modelo de texto fixo + rota
Home grava o turno em workspace.session.append (texto da pessoa + manchete + bootId)
```

Nenhum modelo escreve a resposta; o modelo só desempata a intenção. O histórico da sessão não volta ao motor.

## Matriz de lacunas

| # | Capacidade | Classe | Severidade | Impacto na pessoa | Causa raiz | Evidência | Correção proposta |
| --- | --- | --- | --- | --- | --- | --- | --- |
| L1 | Listar tarefas do Jira pela conversa | 7 | Crítica | Jira conectado manda para Serviços | A disponibilidade conta só vínculos do projeto, não a conexão | `BootFacts.cs:76`, `CapabilityRegistry.cs:41` | Fatos distinguem conectado de vinculado; a resposta diz qual dos dois falta e, sem projeto, quais projetos têm a fonte (fatia 1) |
| L2 | Lista vazia por falta de sincronização | 7 | Crítica | "Nenhuma tarefa aberta" + "Abrir Serviços" quando só faltou ler o Jira | Lista vazia vira rota para Serviços e esconde o quadro que sincroniza | `BootResults.cs:370-377`, `open-items.ts:12-19`, `use-task-refresh.ts:97-104` | Sem rota quando a lista é a resposta: o quadro abre e sincroniza (fatia 1) |
| L3 | Resposta escrita por modelo | 6 | Crítica | Conversa parece formulário: manchete fixa, sem raciocínio sobre o projeto | Boot é só roteador determinístico (ADR-0010) | `CapabilitySummaries`, `BootResults`; `ModelIntentStage.cs:37-72` | Turno de conversa com modelo sobre o resultado do Boot (fatia 3, ADR nova) |
| L4 | Tool calling | 6 | Crítica | O modelo não consegue consultar Jira, busca, Brain ou Harness | `ChatRequest` sem ferramentas; formatos dos provedores só texto | `ModelContracts.cs:55`, `AnthropicFormat.cs:19-33,53-54` | Ferramentas no contrato do gateway (Anthropic e OpenAI primeiro); as ferramentas são as capacidades `Direct` do catálogo, autorizadas pelo mesmo `PermissionEvaluator` (fatia 2) |
| L5 | Streaming de texto | 6 | Alta | Espera em silêncio até o fim | Transporte faz um `SendAsync` só | `HttpsModelTransport.cs:51-52` | Streaming no transporte, publicado no canal de progresso que a Home já escuta (fatia 3) |
| L6 | Continuidade multi-turno | 3 | Alta | "e as do GitHub?" não sabe do que se fala | `boot.start` leva só o texto atual; a sessão grava mas ninguém lê | `BootService.cs:32-43`, `WorkspaceSessionService.cs:10-13` | O turno de conversa lê as últimas mensagens da sessão (fatia 3) |
| L7 | Cancelamento | 6 | Média | Sem botão de parar; só o prazo de 300 s | Não há `boot.cancel` | `ProtocolMethods.cs:496`, `ProtocolDeadlines.cs:23` | `boot.cancel` por `progressId` + botão no campo (fatia 4) |
| L8 | "Minhas" tarefas | 4 | Média | O pedido "minhas" mostra todas | `open_items` não aceita filtro; o quadro tem "Só minhas" mas começa desligado | `CapabilityParameters.cs:46-47`, `task-filters.ts:60` | O Boot lê "minhas" como filtro e o quadro abre filtrado quando há identidade (fatia 4) |
| L9 | Estado da conexão | 4 | Média | "Expirada" e "sem permissão" aparecem como "erro" genérico | `ConnectionStatus` tem 3 estados; motivo fino só no Preflight | `ConnectionStatus.cs`, `IPreflightConnector.cs:4-29` | Motivo do Preflight exposto na conexão (fatia 5); nuvem e modelos com a mesma regra depois da fatia 7 |
| L10 | Pré-requisitos | 7 | Média | Regras repetidas divergem (setup conta conexão com erro como ferramenta) | Preflight central existe, mas Boot e UI têm checagens próprias | `PreflightService.cs`, `CapabilityRegistry.cs:38-44`, `use-setup-status.ts:23-33`, dois `useModelConfigured` | Boot e setup passam a consultar o Preflight (fatia 5) |
| L11 | MCP: tarefas da pessoa | 6 | Média | IDE não consegue "liste minhas tarefas" sem `spock_boot` | Não há ferramenta de lista; só contexto de uma tarefa | `McpToolGuide.cs:14-68`, `WorkItemContextTool.cs` | `spock_work_items` só leitura, com o mesmo filtro de visibilidade (fatia 6) |
| L12 | Contratos MCP versionados | 4 | Baixa | Mudança de esquema quebra IDE sem aviso | Só esquemas de saída, sem versão no `$id` | `contracts/schemas/mcp/*` | Versão no `$id` e esquema de entrada (fatia 6) |
| L13 | Execução de CLI de IA governada | 2 | Média | `agent.run` fora do gateway: sem orçamento nem registro de modelo | Caminho próprio, texto puro | `AgentRunService.cs`, `AiToolCatalog.cs:16-26` | Mantido: o gateway com ferramentas é o caminho da conversa; CLI segue para tarefas longas |
| L14 | Agentes Python | 4 | Média | Sem ferramentas; um pedido de modelo por nó | Desenho LangGraph sem `bind_tools` | `agents/runner.py:45-92` | Não mexer agora: o laço de ferramentas fica no motor .NET, onde estão permissão e auditoria |
| L15 | Onboarding por perfil | 6 | Média | Primeira abertura sem guia de perfil | Só o checklist da Home | `home/setup-checklist` | Fatia 7: `/boas-vindas` em cinco etapas, perfil só na tela |
| L16 | Judges e evals | 1 | — | Determinísticos e honestos sobre o que não rodou | — | `ReviewJudges.cs:17-23`, Fase 4 da Home | Entram como ferramentas na fatia 2 (`quality.review_changes`) |
| L17 | Busca vetorial | 6 | — | — | Decidido não construir (PB-8, #505) | ROADMAP | Mantido |

## O que não muda

- O catálogo continua sendo a autoridade: o modelo só chama capacidades `Direct` que o `PermissionEvaluator` permite, com
  os parâmetros limitados pela ficha (`CapabilityParameters`). Escrita, credencial e o que é da pessoa (`MethodRoles.Person`)
  continuam na tela, com a aprovação dela.
- Nenhum token de IDE é reutilizado; Cursor, Claude Code e Codex entram pelo MCP e pela CLI oficial.

## Fatias

1. Jira conectado e lista vazia (L1, L2) — determinística, sem modelo. **Feita:** os fatos do Boot contam as conexões que
   respondem e os projetos com fonte vinculada; a falta de vínculo diz "falta só escolher a fonte do projeto" com o botão
   "Vincular ao projeto"; sem projeto, o Boot cita os projetos que têm a fonte; a lista vazia sem leitura completa diz
   "Ainda não há tarefas lidas" e o quadro aparece e lê as fontes, em vez de mandar para Serviços. Testado em unidade
   (`BootNextStepTests`, `BootSummariesTests`); não visto no app com Jira real.
2. Ferramentas no gateway de modelo (L4). **Feita:** `ChatRequest.Tools`, `ChatMessage.ToolCalls`/`ToolCallId` (papel
   `tool`) e `ChatCompletion.ToolCalls`, nos formatos OpenAI (também compatíveis e Ollama), Anthropic e Gemini. O gateway
   recusa antes de sair um pedido mal montado (`MODEL_TOOLS_INVALID`: JSON e ferramentas juntos, resultado sem chamada,
   chamada sem resultado, nome fora de `^[a-z][a-z0-9_]{0,63}$`, mais de 32 ferramentas), recusa a chamada a uma ferramenta
   que não foi oferecida (`MODEL_INVALID_RESPONSE`) e passa a redação de segredo também nos argumentos, na ida e na volta.
   O hash do pedido inclui chamadas e ferramentas só quando existem. O gateway não executa nada: quem executa e autoriza é o
   turno de conversa da fatia 3. O proxy do Python (`ModelBroker`) continua sem ferramentas. Testado com o fio HTTP gravado
   dos três formatos (`ModelToolCallingTests`); nenhuma chamada a um provedor real.
3. Turno de conversa: modelo + histórico + ferramentas + streaming (L3, L5, L6), com ADR que estende a 0010. Dividida em duas.
   - **3a, feita** ([ADR-0020](../architecture/adr/0020-turno-de-conversa-com-ferramentas.md)): `conversation.turn` (papel
     da pessoa, prazo de 420 s, finalidade de modelo própria `conversation`). O modelo recebe as últimas 12 mensagens da
     sessão e, como ferramentas, as capacidades `Direct` que não gravam (`Read`, `Query`, `Analysis`), cabem no prazo comum e
     o `PermissionEvaluator` libera agora; as que faltam vão ao modelo com o motivo, para ele explicar o que falta. Cada
     chamada é conferida de novo e despachada como o Boot; o argumento passa pela ficha (`CapabilityParameters`) e o projeto
     é sempre o do turno. O resultado volta como dado delimitado; no máximo 4 chamadas ao modelo e 8 leituras por turno.
     Sem modelo o turno devolve `model_unavailable`. Pergunta e resposta ficam na sessão; a auditoria guarda só contagens,
     ids, tokens e hash. Na Home, texto livre com projeto e modelo vai ao turno; tipo marcado, anexos, atalhos e retomadas
     seguem pelo Boot, e a falha do modelo cai no Boot com um aviso de uma linha. Quando o modelo leu as tarefas, o quadro de
     tarefas aparece embaixo da resposta (é ele que sincroniza as fontes). Testada com o provedor roteirizado no transporte
     (`ConversationTurnTests`) e na Home com o motor simulado; nada com modelo real nem no app.
   - **3b, feita:** texto chegando aos poucos (L5). `IModelChatTransport.StreamChatAsync` lê o SSE de OpenAI (com
     `stream_options.include_usage`), Anthropic (eventos de bloco, argumento da ferramenta em pedaços de JSON) e Gemini
     (`streamGenerateContent?alt=sse`) e remonta a resposta inteira, que o mesmo `Read` do formato lê. Pedido em JSON,
     compatíveis e motor local seguem de uma vez. O gateway solta só até o último espaço, sempre redigido de novo (a chave
     dividida entre dois pedaços não aparece nem pela metade); o turno publica `conversation.text` com no máximo um evento a
     cada 100 ms, e a Home mostra o texto fora da região anunciada, apagando-o quando o modelo para para ler dados. Testado
     com o fio SSE montado à mão a partir da documentação de cada provedor (`ModelStreamingTests`); nenhuma chamada a
     provedor real, então o formato exato que cada um manda hoje não foi conferido.
4. Cancelar e "minhas" (L7, L8). **Feita:**
   - Parar (L7): `progress.cancel` (papel Pessoa) para o pedido que usa aquele `progressId`, só no mesmo canal que o fez
     (outro canal não para o pedido alheio). Vale para `boot.start`, `boot.project`, `boot.resume` e `conversation.turn`.
     O Boot parado termina `interrupted` e pode ser retomado; o turno parado termina `cancelled`, não grava nada na sessão e
     fica na trilha. O turno passou a rodar fora do laço do motor: antes, enquanto esperava o modelo, prendia todos os outros
     pedidos, inclusive o de parar. A Home mostra **Parar** ao lado do andamento; se o pedido já estava terminando, diz isso.
   - "Minhas" (L8): `management.open_items` ganhou o filtro `assignee` = `me`, que o Boot tira do texto ("minhas",
     "atribuídas a mim", "comigo", "para mim"; "meu time" não conta) e o modelo pode pedir pela ferramenta. O motor filtra
     pela conta conectada antes do teto da lista; quando a fonte não diz quem é a pessoa (login Atlassian), mostra todas e diz
     por quê. O quadro abre com "Só minhas" ligado quando o Boot ou o turno leram assim.
   - Testado no motor (`CancellableRequestsTests`, `ConversationTurnTests`, `MineFilterTests`, `OpenItemsTests`) e na Home
     com o motor simulado. Nada com Jira real nem no app.
5. Estado fino da conexão e pré-requisitos únicos (L9, L10). **Feita:**
   - `ConnectionHealth` é a regra única de "esta conexão serve?": `ok`, `attention` com o motivo, ou `disconnected`. O motivo
     vem do mesmo mapeamento de código de erro que a pré-checagem usa (`PreflightProbes.ReasonOf`), e o texto vem de `PreflightText`:
     credencial recusada, sem permissão, limite de chamadas, provedor fora do ar. A mensagem do provedor não entra. Quem entrou
     pela conta Atlassian ou pelo login do `gh` ouve "entrar de novo", não "cole outro token".
   - `connection.list` manda `health`. Serviços e Conexões mostram o selo ("Credencial recusada") e o que fazer. A tela
     tinha o seu próprio dicionário de códigos `INTEGRATION_*`, que saiu. Nuvem e modelos vieram depois da fatia 7 (abaixo).
   - Usam a mesma regra: os fatos do Boot (`ConnectedIntegrations` e as fontes vinculadas com problema), a pré-checagem
     (sem credencial) e o passo "ferramentas" do começo da Home. Esse passo contava qualquer conexão, até a recusada.
   - Fonte do projeto com problema: o Boot responde com o que já foi sincronizado e diz por que pode estar velho. O turno de
     conversa põe o mesmo aviso no que o modelo lê.
   - Testado no motor (`ConnectionHealthTests`, com uma credencial recusada pelo caminho de "Testar conexão") e na tela com
     o motor simulado. Nada com GitHub ou Jira reais.
6. MCP: lista de tarefas e contratos versionados (L11, L12). **Feita:**
   - `spock_work_items`: as tarefas abertas que o Spock já sincronizou, das mais recentes para as mais antigas. `mine` traz só
     as da conta conectada; sem saber quem é a pessoa, vêm todas e a resposta diz por quê. É a mesma lista da tela de Tarefas,
     montada como para a IDE: só fonte com nível `items` ou `full`. Sai só metadado: id, título, situação, prioridade,
     endereço e data. Descrição, critérios e ticket ficam com `spock_work_item_context`, mesmo no nível `full`. Não chama o
     provedor, e a leitura fica na trilha sem o conteúdo.
   - Contratos: toda ferramenta fixa tem agora o esquema de entrada (`<ferramenta>.input.schema.json`) além do de saída. A
     versão vai no `$id` (`.../schemas/mcp/v1/...`) e no `tools/list` (`_meta` `spock/contractVersion`).
     `contracts/schemas/mcp/versions.json` guarda a impressão de cada esquema. O teste recusa mudar um contrato sem subir
     `ContractVersion`, mesmo com `MARILIZ_UPDATE_GOLDEN=1`.
   - Testado no motor, pelo fio do MCP, com dados sincronizados simulados. Nada com IDE real nem com GitHub ou Jira reais.
7. Onboarding por perfil (L15). **Feita:**
   - Primeira abertura no aplicativo leva a `/boas-vindas`, com cinco etapas: perfil, projeto, conexões, modelo de IA e
     resumo. Nenhuma é obrigatória: "Terminar depois" conclui de qualquer etapa e o resumo deixa concluir com pendências,
     dizendo o que fica faltando e onde resolver. Concluído, vai direto ao Início.
   - Perfil: os seis da especificação. Fica só na tela (`spock.onboarding` no armazenamento local), fora do motor, porque
     não é autorização: nada que o Spock permite ou recusa olha para ele. Ele ordena os atalhos sob o campo da Home e põe
     primeiro as conexões do perfil. Troca e "Refazer os primeiros passos" ficam em Configurações › Geral.
   - Projeto: escolhe a pasta ou um recente, ou deixa para depois. Com projeto, mostra o que as leituras de sempre dizem
     (git, tecnologias, Harness, arquivos indexados, fontes vinculadas); a leitura que falha aparece como "não foi possível
     ler agora", sem inventar valor.
   - Conexões: o estado vem do hub de conexões, com a regra de saúde da fatia 5. Conectada e válida não pede nada; as
     outras oferecem Testar e Gerenciar, que leva à tela que já cuida de credencial e permissão.
   - Modelo: os dois caminhos que já existem, chave de provedor ou agente instalado pela CLI oficial. O Spock não lê nem
     reaproveita a assinatura da IDE.
   - Quem já usava o Spock vê as boas-vindas uma vez depois de atualizar, com "Terminar depois" à mão.
   - Testado na tela com o motor fora do ar (o caminho inteiro anda mesmo assim) e nas regras de perfil, conexões, leituras
     do projeto e resumo. Não visto no app real, nem com conexões e modelos reais.

## Depois das fatias: estado fino de nuvem e modelos (L9, L10)

**Feita:**
- `ConnectionHealth` explica também a nuvem e cada provedor de modelo, com os mesmos estados (`ok`, `attention`,
  `disconnected`) e os motivos da pré-checagem. Entram três motivos novos: credencial vencida, configuração incompleta e
  chave ainda não testada.
- Nuvem: "Sem credencial", "Autenticação expirada", "Configuração incompleta" (identidade ou região), "Sem permissão" e
  "Provedor fora do ar". Para sem credencial e vencida, o que fazer é o texto que o conector montou para aquele provedor
  (como `aws sso login` e o perfil): é do Spock, não do provedor.
- Modelos: "Sem chave", "Não testada", "Chave recusada", "Limite de chamadas", "Provedor fora do ar", "Provedor
  sobrecarregado", "Sem resposta no prazo" e "Resposta inesperada". A mensagem do provedor nunca entra.
- `cloud.list` e as respostas de conexão da nuvem mandam `health`; `model.connection` (e o que devolve a conexão do
  modelo) manda `health` em cada provedor.
- A pré-checagem trata chave de modelo recusada no último teste como falta, com o caminho para Modelos; limite e provedor
  fora do ar não barram, porque podem já ter passado.
- A tela não tem mais dicionário próprio: o hub, Nuvem, Infraestrutura, Modelos e o Diagnóstico mostram o selo, o motivo e
  o que fazer que o motor manda. A cor do selo vem de uma regra só (`healthTone`).
- A fixture de nuvem foi escrita à mão; um teste confere que o estado nela é o que o motor calcula.
- Testado no motor (`CloudModelHealthTests` e a pré-checagem) e na tela com fixtures geradas pelo motor. Nada com nuvem ou
  provedor de modelo reais, nem visto no app.