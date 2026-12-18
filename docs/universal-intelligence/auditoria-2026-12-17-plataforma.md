# Auditoria da plataforma de inteligência (2026-12-17)

Base: `master` 9db4fba3. Método: leitura de código e busca de referências por quatro auditorias independentes, mais conferência direta dos achados que viraram mudança. Os documentos anteriores (`current-state-capability-audit.md`, `auditoria-2026-12-15-lacunas.md`) foram tratados como hipótese. Nada aqui foi provado no app real; o que foi executado está dito na seção "O que foi provado".

## Matriz de capacidades

| Capacidade | Implementada | Integrada à Home | Usada na execução | Evidência |
|---|---|---|---|---|
| Universal Boot | Sim (léxico, modelo opcional, fatos, registry, permissão, plano, passos com checkpoint) | Sim, como segundo caminho: a Home tenta `conversation.turn` primeiro com projeto e modelo | Parcial: só o passo `capability` despacha; `handoff` abre a tela | `Boot/BootService.cs`, `home-page.tsx` |
| Capability Registry | Sim (55 fichas) | Indireta | Sim, por quatro despachantes com regras de elegibilidade próprias | `CapabilityCatalog.cs` |
| Conversa da Home | Sim (modelo + leituras do catálogo) | Sim | Sim | `ConversationTurnService.cs` |
| Busca lexical (FTS5/BM25) | Sim | **Antes: não.** Agora a conversa e o Boot buscam | Sim (tela do projeto, fluxo, MCP) | `engineering.knowledge_search` |
| Busca semântica | Não (decisão PB-8) | Não | Não | `SemanticSimilarity` é stub |
| Project Brain / grafo | Sim (SQLite por projeto) | Não | Sim (mapa, impacto, MCP) | `Py/knowledge` |
| Neo4j | Não existe | Não | Não | sem ocorrência no código |
| LangGraph | Sim (2 grafos) | Só por handoff para o pedido | Sim | `Py/workflows` |
| Judges | Sim (4 determinísticos + modelo opcional) | Não | Sim (`quality.review.start`, MCP) | `ReviewJudges.cs` |
| Evals | Sim (busca, Harness, entrega) | Não | Sim | `SearchEvalRun.cs` |
| MCP | Sim (40 ferramentas fixas, esquemas versionados) | Não (tela Agentes) | Quando a IDE chama | `McpCatalog.cs` |
| Harness | Sim | Aviso e link | Regras como arquivo; o MCP só entrega estado e contagens | `ContextEngine.cs` |
| Agentes | Python sem ferramentas; Agent Runtime roda a CLI instalada, fora do gateway | Handoff | Sim | `AgentRunService.cs` |

## Lacunas confirmadas

1. **A Home tinha menos inteligência que a IDE.** As ferramentas da conversa só aceitavam inteiros e listas fechadas; nenhuma levava texto, então o modelo não alcançava o índice. *Tratada nesta rodada.*
2. **O que cada resposta usou não ficava na conversa.** Só a auditoria guardava id e estado. *Tratada: as leituras ficam gravadas com a resposta.*
3. **"Ferramentas consultadas" do Boot incluía passos `handoff` que nunca rodaram.** *Tratada.*
4. **Menu com sete áreas e sobreposição entre Operações, Gestão e Engenharia.** *Tratada: seis áreas.*
5. Regras do Harness, arquitetura, política e resultados de avaliação chegam à IDE só como contagem. *Parcial:* a ferramenta `spock_harness_rules` (só leitura) entrega o estado do Harness por componente e a política do hook em texto (bloqueia, pergunta, libera). A arquitetura (`spock_architecture_state`: achados da análise e avaliação gravada com divergências) e os evals do Harness (`spock_harness_evals`: última execução e estado de cada eval, sem rodar nenhum) também são lidos pela IDE. O histórico das revisões e o resultado de cada juiz saem por `spock_review_history` (sem trecho de código nem justificativa; o detalhe de uma revisão segue em `spock_delivery_check`). A avaliação do sistema em execução (`spock_assessment_history`, sem o endereço do ambiente nem credenciais, com a mesma projeção da tela) e a varredura de segurança (`spock_security_scan`, sem nunca devolver o valor de uma credencial) também saem pelo MCP, só leitura. Executar avaliação e corrigir segurança seguem só pela tela, com plano e aprovação. Provado por teste de fio e contrato; nenhuma IDE real chamou as ferramentas.
6. Registro da IDE em escopo de usuário entrega o projeto em qualquer pasta, e um clone com o mesmo `project.id` é lido em silêncio. *Aberta (segurança).*
7. Paleta de comandos e compositor roteiam texto livre por heurística da interface, sem Boot. *Corrigida na paleta:* uma frase vira, em primeiro lugar, "Perguntar ao Spock Studio", que leva o texto à Home pelo estado da navegação (sem URL nem histórico) e segue o mesmo caminho da entrada (turno de conversa com modelo, Boot sem). Os quatro caminhos diretos seguem na paleta, em grupo próprio. O compositor da Home já enviava pelo Boot. A heurística `suggestAskKind` ainda ordena os caminhos diretos e as telas sugeridas, mas deixou de decidir o destino. Provado em Vitest; não visto no app real.
8. Nenhum `bootId` chega a Workflows/Pipeline/Execution; o handoff não tem rastro. *Parcial:* o cartão do Boot leva o `bootId` no estado da navegação até o pedido de engenharia; `workflow.start` aceita `input.bootId` (formato `boot-...`, recusado se inválido) e o grava no diário da execução (`RunJournal.BootId`), sem enviá-lo ao runtime de IA; `pipeline.task.open` aceita `bootId` e o grava no rastro de progresso (`pipeline.progress`), ao lado do `runId` e do `traceId`. É só referência: um Boot apagado depois aparece no Execution Trace como não encontrado. *No trace:* o Execution Trace devolve `originBootId` e `originBootFound`, lidos do registro `pipeline.progress` que abriu a tarefa (ligados pelo `traceId`); registro de Boot apagado vira `boot_record_not_found`. O `handoff_not_recorded` do trace é outro assunto (a passagem ao agente) e não muda. O `bootId` do diário da execução (`RunJournal`) ainda não aparece no trace, que agrupa por conexão de IDE. O cartão de pedido de tarefa da Home já passa o `bootId` quando a lista veio de um Boot (a de um turno de conversa não tem Boot). *Retomada:* a interface já usa o id do Boot de recuperação, que é o que aparece na tela depois do Retomar, então o `bootId` segue certo; o trace agora mostra a cadeia (`originBootRecoversId` e `originBootRecoveredById`, lidos do registro do Boot). *Vínculo de volta:* o `workflow.start` com `input.bootId` grava o `runId` no registro do Boot (`runIds`, até 20, sem duplicar); Boot ausente ou registro que não grava não impede a execução. O `pipeline.task.open` não grava o `taskId` no Boot. Provado em xUnit e Vitest; não visto no app real.
9. Retomada reexecuta o passo que estava `Running` na queda, sem chave de idempotência. *Corrigida no Boot:* o passo em andamento na queda ou no cancelamento só volta à fila se a operação for leitura, consulta, análise ou preparação; de configuração para cima fica `blocked`, com o motivo no registro, e a retomada o mantém assim em vez de refazê-lo. Provado em xUnit. A retomada de `workflow.resume` segue como estava.
10. O turno do Boot é gravado na sessão pela interface. *Corrigida para o Boot de uma conversa:* `boot.start` e `boot.resume` aceitam `sessionId` (e `boot.start`, `continuesTurn`); ao terminar (concluído, falho, aguardando esclarecimento ou interrompido) o motor grava a pergunta e a manchete na conversa pedida (`BootTurnRecorder`, ADR-0019), sem depender da tela. O mesmo `bootId` nunca entra duas vezes na conversa; a retomada grava só a resposta quando o Boot de origem já deixou o turno, e a pergunta junto quando não deixou; o texto é o do registro do Boot, que já saiu sem a linha com cara de segredo, no mesmo teto de 2000 caracteres da sessão; anexos entram só como referência. Falha ao gravar a conversa (por exemplo, conversa apagada) não falha o Boot. A interface deixou de gravar (`rememberTurn` removido): só diz a conversa, guarda a espera por conexão e o chip "Retomada", e relê a sessão. *Decisão:* Boot sem conversa (IDE, rotina) **não** grava turno: um pedido de agente de IDE não é uma fala da pessoa, e gravá-lo como mensagem `user` na conversa padrão atribuiria texto à pessoa e encheria a conversa a cada chamada; ele segue no histórico de Boots (`boot.list`). Se o dono quiser o contrário, o caminho é `sessionId` na chamada, não mudança no motor. *Ainda aberto:* um Boot que a queda do motor deixa em andamento só entra na conversa quando for retomado (a partida marca `interrupted` sem passar pelo gravador). Provado em xUnit (`BootTurnRecorderTests`) e Vitest da Home; não visto no app real.
11. Citação de `@context/` pode ser descartada depois de gastar tokens no fluxo de engenharia. *Corrigida (reproduzida no runtime Python, não no `ContextEngine`):* o agente conferia a citação contra o prompt, que leva os fatos `@context/` na frente, e a conferência final (`impact_eval`, ack, checkpoint) contra os trechos recuperados, que é o que o motor aceita. Impacto que citava o fato, mesmo junto de um trecho real, passava no agente e era descartado com `IMPACT_INVALID`; plano e juízo saíam com a citação do fato, e o juízo era escondido no ack. Agora só trecho recuperado é citável: a citação do fato é tirada da resposta já paga (limitação `CONTEXT_CITATION_NOT_EVIDENCE`) e o resto fica; só o fato citado sozinho, havendo trechos, é recusado pelo agente e cai nas regras. Provado em `intelligence/tests/test_context_citation.py` (falhava antes). O lado .NET não mudou.
12. Juiz de dependências sempre `not_run`, com motivo incorreto; lições só gravam referência fora de ProjectMemory. *Tratada:* o juiz lê o mapa estrutural do índice (quem importa ou usa os arquivos alterados, `ProjectStructureMap.DependentsAsync`) e roda quando há arquivo alterado e o mapa responde; fora disso diz o motivo observado, de um conjunto fechado (`DependencyImpact.NotRunReasons`: sem mapa na sessão, nada de código alterado, mapa sem resposta, revisão de commit). Ele nunca reprova: dependente de produção fora da alteração dá `approved_with_warnings` (o mapa mostra a relação, não se ela quebra), teste dependente não conta e lista cortada pelo índice não aprova. Contratos, eventos e serviços entre repositórios continuam fora do mapa e a limitação aparece no relatório. Lições: a referência `id@vN` é um ponteiro para a própria lição e a versão dela, e se resolve por `learning.lesson.get` (o conteúdo não muda depois de proposto e o hash da versão é conferido na promoção); decisão registrada, sem leitor novo (ver abaixo). Provado em xUnit; não visto no app real.
13. MCP sem limite de taxa nem prazo global; auditoria não cobre busca sem resultado. *Corrigida:* o `McpDispatcher` recusa com `RATE_LIMITED` (sem chamar a ferramenta) a chamada que passa de 60 por janela de 60 s para a mesma ferramenta na conexão, e devolve `TIMEOUT` quando a chamada passa de 180 s, mesmo que a ferramenta ignore o cancelamento. Os valores se ajustam por `SPOCK_MCP_RATE_CALLS`, `SPOCK_MCP_RATE_WINDOW_SECONDS` e `SPOCK_MCP_CALL_TIMEOUT_SECONDS` (valor inválido cai no padrão). A recusa por taxa fica na trilha (`ide.context_read`, `errorCode`, `retryAfterSeconds`), sem argumentos. A busca que volta vazia agora entra na trilha só com `items: 0` e nenhum caminho; o texto procurado nunca é gravado. Nenhum schema de contrato mudou. Provado em xUnit com o fio MCP; o limite é por processo (uma conexão de IDE) e não vale entre conexões; não visto com uma IDE real.

## Arquitetura-alvo e decisões

- **Um só orquestrador.** O Boot e o turno de conversa continuam compartilhando o catálogo, a permissão e o despacho. A busca entrou como uma ficha do catálogo com um único parâmetro de texto (`CapabilityParameters.TextByCapability`), em vez de um mecanismo paralelo.
- **Texto livre contido.** O valor é limitado, numa linha, sem linha com cara de segredo, e vai ao índice só como consulta. O projeto nunca vem do modelo. Rotinas não oferecem a capacidade (não têm pedido de onde tirar o texto).
- **Rastro do turno.** As leituras (capacidade, estado, manchete, texto procurado) ficam na mensagem do assistente; a auditoria aponta o `messageId` e continua sem guardar texto.
- **Microsoft Agent Framework.** Mantida a decisão do ADR-0018 (não adotar). Nada nesta rodada mudou a comparação.
- **Autonomia e aprovação.** Nenhuma mudança: a conversa continua só lendo, e escrita externa segue exigindo a pessoa.
- **Menu.** Home, Inteligência, Projetos, Qualidade, Conexões, Configurações. Nenhuma rota perdeu dono; o item "Pedidos" saiu do menu porque o pedido nasce na conversa, e a rota segue acessível.

## O que foi provado

- Motor compila com 0 erros. 48 testes do motor passaram, incluindo a busca ponta a ponta com o índice Python real e modelo roteirizado.
- Interface: tipos limpos, lint e formatação limpos, testes de `src/app` (278), da Home, conversa, sessão e esquemas passaram.
- **Não executado:** suíte completa do motor e da interface, Python, e qualquer uso no app real com modelo real.

## Código morto removido nesta rodada

ActionCard, SectionCard, CollapsibleSection, ProjectPicker, a vitrine antiga da Home (`explore`), `ASK_STARTERS` e um SCSS sem importador, todos sem referência fora de testes e barrels.

### Fechamento das sobras (2026-12-17)

Cada item foi conferido contra runtime, testes, contratos, MCP, CLI, host Rust, scripts e docs antes de decidir.

**Removido**

- 37 tipos inferidos e o esquema `handoffGetResultSchema` em `desktop/ui/src/shared/schema`, sem nenhuma referência (nem local, nem em teste, nem em barrel). Prova: busca por identificador em todo `desktop/ui/src` e `tsc`.

**Mantido, com o motivo**

- `IDeliveryJudge` e `DeliveryEvaluation.Opinions`: não são código morto. `Opinions` está no contrato golden `quality-delivery-evaluation.json` e `DeliveryEvaluator.Evaluate` aceita a lista de juízes; o ponto de extensão espera a decisão DD-EP-5 (ver `judge-evaluation-strategy.md`). Sem implementação no produto de propósito.
- `SemanticSimilarity`: o avaliador o chama e o indicador `not_implemented` aparece na saída e nos golden. É um stub declarado (decisão PB-8), não sobra.
- Os 19 métodos de protocolo que a interface não chama (a auditoria dizia 18): todos têm handler, papel em `MethodRoles.cs` e teste de contrato, e alguns têm outro consumidor. Nenhum foi removido porque nenhum está sem referência.
  - Consumidor fora da interface: `engineering.harness_evals` e `engineering.knowledge.excerpts` (catálogo do Boot e leitura MCP), `agent.runtime.describe` (anunciado em `hello`).
  - Superfície só da pessoa, que o agente não pode chamar e que os testes de ator impõem: `pipeline.task.create|advance|register|skip|reopen`, `learning.lesson.propose|get`. A interface ainda não tem botão para elas (o MCP usa `PipelineAgentPort`, não o protocolo). É lacuna de interface, não código morto.
  - Só teste de contrato e documento: `knowledge.registry.get`, `knowledge.shared.get`, `repo.discard`, `context.promptBrief`, `context.deliveries.get`, `iac.operation`, `quality.assessment.cancel`, `quality.handoff.get`, `quality.handoff.environment`. Ficam por serem API do motor documentada ou testada; remover exige decidir antes se a interface os vai usar.
- `WorkspaceSessionAttachment` (`shared/schema/workspace-session.ts`): sem referência, mas fica de fora por ser área do turno do Boot, tratada em outra sessão.
- Cerca de 700 exports sem importador fora de barrels e do próprio arquivo (a busca por identificador conta; a maioria é tipo ou sub-esquema exportado por convenção): não removidos, o ganho é baixo e a leitura por nome não distingue uso por barrel. Sem knip no repositório; uma regra de lint dedicada seria o caminho para vigiar isso.

**Contagem de fichas**: `CapabilityCatalog.All` tem 55 fichas (31 diretas, 22 de encaminhamento, 2 compostas; conferido na fixture `contracts/fixtures/boot/capabilities.json`). Corrigido em `docs/universal-boot/README.md` (45), `docs/universal-intelligence/README.md` e `current-state-capability-audit.md` (~54) e no ADR-0016 (53, agora sem número). Os documentos de auditoria datados (`engineering-pipeline-audit.md`, `integration-audit`) dizem 53 e ficam como retrato da época.

## Decisões que são do dono (não alteradas)

- **Projeto padrão do MCP fora de qualquer pasta do Spock.** Com escopo de um só projeto, uma conexão sem pasta de projeto recebe esse projeto (`McpProjectResolver.Default`). É o que faz o Claude Desktop funcionar, mas o registro em escopo de usuário (`IdeSetupService`) o torna o padrão em qualquer pasta que não seja de outro projeto do Spock. Opções: registrar por projeto, ou só aplicar o padrão quando o cliente não informa pasta. Mudar quebra o uso sem pasta, por isso não foi alterado.
- **Cópia não aberta com o mesmo `project.id`.** O resolvedor escolhe a única cópia autorizada e git, revisão e entrega leem essa pasta sem dizer qual (`WorkingCopyResolver`, fixado por `TaskWorktreeToolsTests`). Opções: devolver a raiz lida e um aviso, ou recusar.

## Segunda passada (2026-12-17, base `master` 93c719dc)

Quatro leituras independentes do código (MCP, Boot e Harness, juízes e evals, Home e menus), com conferência direta de cada achado que virou mudança. Nada foi provado no app real nem com modelo real.

### O que a segunda passada confirmou

- Registro em escopo de usuário mais o projeto padrão: `McpProjectResolver.Default()` entrega o projeto único do escopo a qualquer chamada sem `project` cuja pasta não seja de outro projeto do Spock. É decisão do dono (acima); a tela agora diz que vale em qualquer pasta.
- O MCP não tem autenticação por chamada, limite de taxa nem prazo global; a validação é manual por ferramenta e só `spock_boot` recusa argumento extra apesar do `additionalProperties:false` anunciado.
- O juiz de dependências é `not_run` fixo (`ReviewJudges.cs:55`). Todo `approved` vira "revisão parcial" por causa dele. A causa real não era a falta do mapa: ele já existia e a revisão já o consultava para o modelo (`LoadCallersAsync`), mas o juiz nunca o lia, e a frase "o mapa ainda não existe" estava errada. Corrigido no item 12.
- Neo4j não existe no código. Busca semântica é stub declarado. Microsoft Agent Framework: decisão no ADR-0018 (não adotar), sem pacote `Microsoft.Agents.*` no repositório.
- Com projeto sem Harness a Home só avisa e leva a Configurar; não há preparação automática, e o turno de conversa com modelo não menciona o Harness. O Project Boot não é chamado pela Home.
- Não há teste que ligue a Home a um motor real, nem teste de processo de `conversation.turn` e `planning.*`.
- O cenário F (fim de uma entrega) existe espalhado entre Home (`CycleFollow`), `PullRequestPanel` e a tela de Execução; não há "nova análise" explícita, só "Pedir alterações".

### O que a segunda passada corrigiu na própria leitura

- `JsonFields.cs` e `ProjectNaming.cs` foram apontados como sem chamador; **estão em uso** como métodos de extensão (`item.Text(...)`, `files.Naming()`), e a busca pelo nome da classe não os acha. Não foram removidos. Regra: método de extensão se procura pelo nome do método.
- O teste de contrato da interface esperava 40 ferramentas MCP e o motor anuncia 46: o master estava vermelho nele desde as seis leituras de hoje.

### Mudado nesta passada

| Mudança | Prova |
| --- | --- |
| Duas retomadas simultâneas do mesmo Boot geravam dois Boots de recuperação (5 de 8 passavam); a checagem e a marca agora ficam sob um trava | teste novo reprova sem a correção e passa com ela; 54 testes de `BootServiceTests` |
| `spock_git_changes`, `spock_review_changes` e `spock_delivery_check` dizem qual pasta leram quando a da IDE não é do projeto nem uma worktree dele | `TaskWorktreeToolsTests` estendido; 563 testes do subconjunto MCP, git, revisão e entrega |
| Texto do registro da IDE avisa que o escopo de usuário vale em qualquer pasta | tsc, eslint, prettier |
| Lista esperada de ferramentas MCP do teste de contrato da interface | 458 testes das áreas afetadas |
| Removidos `countDone`, `trendPassRateChange`, `RoutinesHubController`, `KNOWLEDGE_KINDS` e `KNOWLEDGE_STATES` (sem referência fora da definição) | `git grep`, tsc, eslint, testes |

O trava é por instância de `BootService`; vale porque o motor tem uma só. Dois processos do motor sobre a mesma pasta de dados continuam sem proteção.

### Abertas, em ordem de valor

1. ~~Preparação automática do Harness a partir da conversa e aviso no turno com modelo.~~ **Conferido em 2026-12-17:** a preparação já existe na Home (`PrepareEnvironmentNotice`: o Spock lê o projeto, mostra quais arquivos entram, grava com a confirmação da pessoa e retoma o pedido; aparece sempre que o motor diz que o ambiente não foi preparado, com ou sem conversa), então "só aviso e link" estava desatualizado. Faltava só o turno com modelo saber: o prompt agora diz que o ambiente não foi preparado e aponta o aviso da tela, sem prepará-lo por conta própria (preparar grava arquivos e fica com a pessoa). Testado no motor; não visto no app.
2. Teste da Home com motor real e testes de processo de `conversation.turn` e `planning.*`. **Parcial (2026-12-17):** `ConversationProcessTests` (6, projeto `Mariliz.Runtime.IntegrationTests`) sobe o motor real com um repositório git de verdade e prova `conversation.turn` (anunciado no hello com prazo de 420 s, `model_unavailable` sem modelo, `boot_work` para comando do Boot) e `engineering.blockers` (evidência de arquivo e linha, negação ignorada, projeto intacto, Boot reconhece a pergunta natural, canal do agente lê). `PlanningProcessTests` (6, mesmo projeto) cobre `planning.*` pelo processo real: os cinco métodos no hello (prazo de 300 s só em analisar e ajustar), o fluxo analisar, ajustar, versões e aprovar com repositório git de verdade e plano só na pasta de dados, a aprovação abrindo uma tarefa do ciclo por item, o agente sem credencial lendo mas recusado (`ACTOR_NOT_PERMITTED`, também com `actor` forjado) em analisar, ajustar e aprovar sem gravar nada, e os códigos `INVALID_PARAMS`, `PLAN_NOT_FOUND`, `PLAN_SUPERSEDED` e `PLAN_HASH_MISMATCH` chegando ao cliente. Falta: o turno **com** modelo (o motor só aceita provedor por endereço https fixo, então não cabe num teste de processo sem enfraquecer essa guarda), `planning.*` com índice de código real e tracker real (o teste manda os itens no pedido e usa só o repositório git), e a Home de verdade contra o motor real (a interface só fala com o motor pelo host Tauri).
3. Fim de entrega único na Home. **Parcial (2026-12-17):** o resumo, os arquivos, a qualidade (testes só pelo que o ciclo registrou), os riscos, as evidências e o PR já estavam na Home (`DeliveryResult`); faltava um fim de entrega que dissesse em que pé a decisão está e uma "nova análise" explícita. Agora o cartão vira "Fim da entrega" quando a avaliação termina, com o estado da Entrega, **Nova análise** (`pipeline.decision.analyze`, só lê) e **Pedir alterações** (com a análise à vista, registra só no envio); aprovar PR e merge seguem no provedor. Só interface, sem método novo do motor; provado em Vitest, não visto no app real. Falta: acompanhamento ao vivo da execução na Home (só existe em `/execucao/:id`); aprovar a avaliação e rejeitar continuam em Detalhes de cada etapa › Entrega.
4. MCP: auditar erros que não são recusa (INVALID_ARGUMENT, TIMEOUT, INTERNAL) e busca sem resultado; `spock_task_register` grava com a ação de leitura; validar contra o esquema; prazo e limite de taxa.
5. Revisão de modelo e de requisitos devolvem `approved` quando nada foi apontado. (O juiz de dependências foi tratado no item 12; falta o critério de contratos, eventos e serviços entre repositórios, Q5, que o mapa por arquivo não tem.)
6. Lições: as camadas além de `project_memory` gravam `id@vN`, que se resolve para a própria lição e versão por `learning.lesson.get` (teste em `LessonServiceTests`), e é só isso de propósito: o alvo `decision_record` registra a adoção e não escreve nada no projeto, e aplicar é do fluxo do Harness. Nenhuma ferramenta MCP lê lições (promover é só da pessoa, pela interface); expor leitura ao agente é decisão do dono. `engineering_lesson` não tem eval; o versionamento é nominal.
7. O nó de recuperação do LangGraph não recebe decisões nem conhecimento aprovado que o lado .NET mistura; `ProjectIndexSearch` é criado à mão em quatro lugares.
8. Candidatos de código morto restantes: `ReviewScoring` (só testes) e `brain-test-data.ts` (fixture dentro da árvore de produção). `IDeliveryJudge` e `SemanticSimilarity` foram conferidos e ficam (seção acima); os tipos de `shared/schema` saíram.
9. `microsoft-agent-framework-assessment.md` existe em dois diretórios com conteúdo divergente.

