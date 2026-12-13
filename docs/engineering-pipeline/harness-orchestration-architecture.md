# Orquestração do ciclo com o Harness — arquitetura

> Este documento tem duas partes: **Contexto por papel** (EP-4) e **Estado da tarefa e contrato dos 16 passos** (EP-7, no fim).
> Tudo aqui descreve o que o código faz hoje; o que só vale depois de provar com um agente de verdade está dito em
> [O que ainda depende de provar](#o-que-ainda-depende-de-provar-com-um-agente-de-verdade) e em
> [O que o EP-7 não prova](#o-que-o-ep-7-não-prova).

## Contexto por papel

### O problema

O pedido ao agente (a tela de Execução monta o texto que a pessoa cola na IDE) dizia ao agente para chamar `spock_context_bootstrap`,
mas não levava nada da tarefa: nem a chave do ticket como foco, nem o trecho do código que o índice acha, nem quem usa os arquivos. E o
registro do que foi entregue (`spock_context_deliveries`) só contava quantos itens ficaram de fora, sem dizer qual nem por quê.

### O que mudou

1. **Um recorte da tarefa dentro do pedido.** Um método novo do motor, `context.taskContext`, monta o recorte; a tela o embute em
   `buildAgentPrompt` ([agent-handoff.ts](../../desktop/ui/src/features/execution/domain/agent-handoff.ts)).
   - O foco é a **chave do ticket**: o pacote é o mesmo que a IDE recebe de `spock_context_bootstrap` (intenção `development`, política
     da IDE, orçamento de 3.000 tokens), só que registrado com a execução e a tarefa. Se o ticket não está sincronizado, o texto do
     pedido vira a consulta ao índice; a chave continua sendo o foco.
   - **Evidência:** até 5 trechos do índice, com `arquivo:linha`.
   - **Quem usa e testes:** para os 3 primeiros arquivos da evidência, o que `spock_impact` devolveria (até 8 dependentes e 5 testes,
     lidos do mapa estrutural do índice).
   - **Sem modelo:** o mesmo índice e o mesmo orçamento dão o mesmo recorte.
   - O pedido continua mandando chamar `spock_boot` com a tarefa e `spock_impact` por arquivo **antes de editar**. O brief do Boot
     **não** é embutido: ele muda com o estado do projeto e o agente o lê na hora. O recorte é ponto de partida, não substituto.
   - Tamanho: o bloco tem teto próprio (`MAX_SLICE_CHARS`) e, se passar, o corte é dito no texto. Todas as regras que já existiam
     (não fazer merge, política de autoria, etc.) ficam como estavam.
2. **O registro diz o motivo de cada item que ficou de fora.** `ContextDeliveryRecord` ganhou, sem tirar nada, `runId`, `taskKey`,
   `role` e `omittedItems` (seção, referência, código e motivo). `omitted` continua sendo só a contagem do orçamento. Um registro
   antigo (sem esses campos) continua legível: `role` vale `implementer` e `omittedItems` vem vazio. Está exposto em
   `spock_context_deliveries` (schema e fixtures regenerados; a mudança é só de campos novos).
3. **Papéis.** Um enum novo, `ContextRole`, em [ContextRole.cs](../../runtime/Mariliz.Application/Context/ContextRole.cs).

### Códigos de omissão

| Código | Quando |
| --- | --- |
| `budget` | não coube no orçamento de tokens (a contagem antiga) |
| `limit` | passou do teto de trechos de evidência do foco |
| `duplicate` | o mesmo trecho já estava no pacote |
| `ide_closed` | a integração não está liberada à IDE (só o vínculo aparece, nunca o conteúdo) |
| `outside_role` | a seção não vai ao papel |
| `withheld` | trechos que a busca achou, mas o arquivo saiu das regras de conhecimento, não existe mais ou vem de fonte externa (um item só, com a contagem no motivo) |

Só `budget` entra em "N itens ficaram de fora pelo orçamento" no texto do pacote; os outros ficam no registro (`omittedItems`) e
em `ContextPackage.Skipped`.

### O que cada papel recebe

`ContextRole` **não é permissão**: quem decide o que pode sair é o `ContextConsumer` (IDE ou app) e isso não mudou. O papel só decide
quais seções fazem sentido para o trabalho. Cada papel lista o que **não** recebe; uma seção nova de uma intenção chega a todos até
alguém decidir o contrário.

| Papel | Não recebe | Por quê |
| --- | --- | --- |
| `implementer` (padrão) | nada | edita o código: o pacote inteiro de sempre |
| `planner` | `history`, `releases`, `commands`, `harness` | planeja com ticket, evidência, mapa e decisões; commits, comandos e estado do harness são ruído |
| `reviewer` | `evidence`, `history`, `shared` | a evidência por busca é o ponto de partida do implementador e enviesaria a leitura do diff; o conhecimento de outros projetos não ajuda a conferir esta mudança |

O papel entra na versão do contexto e na chave do cache: um papel nunca é servido com o pacote do outro. O pacote do `implementer`
não muda por causa do papel.

### Onde cada papel é usado hoje

- `implementer`: o pedido ao agente (a tela de Execução).
- `planner`: o fluxo de planejamento (`ContextPackageFacts`, que alimenta o `workflow.start`).
- `reviewer`: **só o motor sabe montá-lo**; nenhum chamador o usa ainda. A revisão de código (`CodeReviewService`) lê apenas a
  versão do contexto, e `spock_context_bootstrap` não tem parâmetro `role`. Faltou um ponto natural para ligar sem criar camada.

### Provas

- Motor com índice e git de verdade ([TaskContextEndToEndTests](../../runtime/tests/Mariliz.Application.Tests/TaskContextEndToEndTests.cs)):
  evidência do índice, dependentes e testes do mapa, registro com execução e tarefa, revisor sem evidência.
- Motor com índice simulado ([ContextIntentsTests.TaskContext.cs](../../runtime/tests/Mariliz.Application.Tests/ContextIntentsTests.TaskContext.cs)):
  motivo por item (`limit`, `duplicate`, `ide_closed`, `budget`, `outside_role`), papel na versão e no cache, registro antigo legível.
- Texto do pedido ([agent-handoff.test.ts](../../desktop/ui/src/features/execution/domain/agent-handoff.test.ts)): foco, evidência,
  dependentes, testes, instrução de `spock_boot`/`spock_impact`, orçamento, corte dito, regras preservadas.

### O que ainda depende de provar com um agente de verdade

Nada disto foi visto com uma IDE ou um agente reais (INT-00):

- Se o recorte no pedido **melhora o trabalho do agente** (menos arquivos errados, menos idas e vindas) ou só aumenta o texto. A
  medida é comparar tarefas com e sem o recorte; não existe ainda.
- Se o agente **chama `spock_boot` e `spock_impact`** quando o pedido manda, e se o resultado dele bate com o recorte embutido.
- Se o teto de tamanho do bloco serve para tickets e projetos reais (os testes usam índices pequenos).
- Se a lista do que o planejador e o revisor **não** recebem é a certa: foi decidida por raciocínio, não medida.
- A tela de Execução com o recorte não foi vista no aplicativo; o teste usa cliente simulado.

### Limites conhecidos

- A descrição e os anexos do ticket não entram no recorte (só o que o `ContextEngine` já entrega do item; leitura de anexos e
  comentários é do EP-1).
- O juiz de qualidade, em Python, ainda recebe o recorte do planejador, sem papel próprio.
- Uma tarefa nova no mesmo projeto reaproveita o pacote em cache se nada mudou; o registro marca `reused`.

## Estado da tarefa e contrato dos 16 passos

Código em [`runtime/Mariliz.Application/Pipeline/`](../../runtime/Mariliz.Application/Pipeline/) (regras puras e serviço) e
[`FilePipelineStore`](../../runtime/Mariliz.Infrastructure/Pipeline/FilePipelineStore.cs) (arquivo). Só o motor; nenhuma tela usa isto
ainda (EP-2 e EP-8 correm à parte).

### O que é a tarefa do ciclo

`PipelineTask` é o registro de **uma** tarefa andando pelo ciclo. Tem `taskId` estável (`tsk-` + 12 hex; é também o `traceId` do ciclo),
projeto, chave(s) do item, versão opcional do plano do EP-3, branch, caminho da worktree, número e URL do PR, datas e o histórico de
transições. Fica em `projects/<id>/pipeline/<taskId>.json`.

- **Idempotência.** `pipeline.task.create` para o mesmo (projeto, chave) devolve **a mesma** tarefa (`created=false`).
- **Sem duplicata.** Branch, worktree e PR só ficam ligados a uma tarefa: o segundo pedido é recusado com `TASK_BRANCH_DUPLICATE`,
  `TASK_WORKTREE_DUPLICATE` ou `TASK_PR_DUPLICATE`. Ligar outra coisa a um passo que já tem vínculo é `TASK_BINDING_CONFLICT`.
- **O texto do pedido não é guardado.** Serve só para classificar (tipo e risco) com o mesmo leitor de sinais do Boot
  (`TaskBriefComposer`, `TaskKinds`, `TaskRisks`); a classificação explícita vale mais que a derivada, e a derivada mais que o padrão
  (`other`/`medium`). Cada classificação diz a base (`declared`, `derived`, `default`).
- **Plano do EP-3.** `planVersion` opcional liga a tarefa à versão do plano; o motor confere que a versão existe e traz a chave
  (`TASK_PLAN_MISMATCH`). Não há orquestração de várias tarefas além deste vínculo.

### Os 16 passos como dado

O contrato é versionado (`pipeline.task.v1`, catálogo `pipeline.steps.v1`) e está em
[`PipelineCatalog.cs`](../../runtime/Mariliz.Application/Pipeline/PipelineCatalog.cs). Nenhum passo tem `if` próprio: a guarda só lê estes
campos. A tarefa guarda uma **cópia** do contrato do momento em que nasceu, então mudar o catálogo depois não reescreve tarefa antiga.

| # | Passo | Dono | Entra | Sai (artefato) | Critério de aprovação |
| --- | --- | --- | --- | --- | --- |
| 1 | `intake` | motor | — | `ticket_snapshot` | item lido por inteiro, retrato com hash |
| 2 | `context` | motor | `ticket_snapshot` | `context_package` | pacote entregue, com o que ficou de fora |
| 3 | `feasibility` | agente | `context_package` | `feasibility_assessment` | viabilidade dita |
| 4 | `knowledge` | motor | `context_package` | `knowledge_refs` | conhecimento aprovado consultado |
| 5 | `impact` | motor | `context_package` | `impact_map` | mapa do que a mudança toca |
| 6 | `risk` | motor | `ticket_snapshot`, `impact_map` | `risk_assessment` | tipo e risco registrados |
| 7 | `tech_plan` | agente | `context_package`, `impact_map`, `risk_assessment` | `technical_plan` | plano com passos e arquivos, com hash |
| 8 | `plan_validation` | pessoa | `technical_plan` | `plan_approval` | `decision=approved` |
| 9 | `workspace` | motor | `technical_plan`, `plan_approval` | `task_environment` | branch e worktree só desta tarefa |
| 10 | `implementation` | agente | `task_environment` | `change_set` | mudança na worktree, commit/diff com hash |
| 11 | `tests` | agente | `change_set` | `test_report` | `result=passed` |
| 12 | `code_review` | motor | `change_set` | `review_report` | revisão da Qualidade gravada |
| 13 | `judges` | motor | `review_report` | `judge_verdict` | parecer dos juízes gravado |
| 14 | `evals` | motor | `change_set` | `eval_report` | `result=passed` |
| 15 | `evidence` | motor | `review_report`, `test_report`, `judge_verdict`, `eval_report` | `delivery_evaluation` | `gates=passed` |
| 16 | `pull_request` | agente | `delivery_evaluation` | `pull_request` | PR ligado a esta tarefa e a nenhuma outra |

Cada passo carrega: `owner`, entradas, saída, critério, as **evidências** (referência + hash + origem, **nunca o conteúdo** e nunca
segredo; o texto passa pelo `SecretScanner` e é recusado se tiver), o estado
(`pending|running|done|blocked|failed|skipped`, com motivo) e as datas.

### Aplicabilidade adaptativa

Cada passo tem regras (tipo, risco → `required|optional|dismissed`, com motivo); vale a primeira que casa, e sem regra o passo é
obrigatório. O resumo do que o código faz:

- **Investigação:** do plano técnico em diante tudo é dispensado ("investigação não altera o projeto"); viabilidade, impacto e risco
  ficam opcionais.
- **Segurança:** validação do plano, juízes e evals são obrigatórios.
- **Risco baixo:** validação do plano, juízes e evals são dispensados; risco opcional; correção pequena (`bugfix` + baixo) deixa
  viabilidade, impacto e plano opcionais.
- **Risco médio:** validação do plano, juízes e evals são opcionais.
- **Risco alto:** tudo obrigatório.
- Testes, revisão de código, consolidação das evidências e preparo do PR são obrigatórios em toda mudança.

Dispensa **sempre** tem motivo (`stateBasis=policy` para a da regra, `declared` para a de quem chamou). Passo obrigatório não pode
ser dispensado (`TASK_STEP_REQUIRED`); passo dispensado pela política não pode ser reaberto. Mudar o tipo/risco depois
(registrando o passo `risk` com `kind` e `risk`) recalcula a aplicabilidade e dispensa o que deixou de valer.

### A guarda de transição

`PipelineGuard` é pura (sem relógio, sem arquivo). Um passo só vai a `done` se:

1. todos os passos **obrigatórios anteriores** estão `done` (ordem estrita; `TASK_STEP_ORDER`);
2. cada tipo de artefato de entrada existe, **quando o passo que o produz é obrigatório** (`TASK_INPUT_MISSING`) — entrada de passo
   opcional ou dispensado não é cobrada;
3. a saída exigida foi registrada, com tipo e hash válidos (`TASK_OUTPUT_MISSING`);
4. o critério verificável foi atendido: `decision=approved`, `result=passed` ou `gates=passed` nos fatos do artefato
   (`TASK_CRITERION_NOT_MET`; `gates=needs_input` segura o passo, não o aprova);
5. o dono confere: passo de pessoa só é movido/registrado por ator `person` (`TASK_OWNER_MISMATCH`).

Transições fora da tabela (por exemplo `done` → `running`) são `TASK_TRANSITION_INVALID`. O erro é estruturado: o código diz a
categoria e a mensagem lista o que falta (`order`, `input`, `output`, `criterion`, `owner`, `state`); `pipeline.task.get` devolve o
mesmo por passo em `readiness` (`canStart`, `canComplete`, `missing`), para a tela saber o que fazer sem tentar e errar.

**Reabrir** (`pipeline.task.reopen`) volta um passo a `pending` com motivo, em cascata nos passos que dependem dele, marca os
artefatos como substituídos (o histórico fica) e solta branch/worktree/PR ligados.

O estado da tarefa é **derivado**: `open`, `blocked` (algum passo obrigatório `blocked`/`failed`) ou `done` (todos os obrigatórios
`done`); `currentStep` é o primeiro obrigatório que ainda não terminou.

### Observado × declarado

Cada artefato diz de onde veio (`source`):

- **Observado** (adaptadores sobre o que o motor já grava): `context_delivery` (registro de entrega de contexto da tarefa), `review`
  (revisão da Qualidade da chave ou da branch da tarefa), `delivery_evaluation` (avaliação do EP-6, lida de novo, não copiada),
  `task_environment` (ambiente `ready` da tarefa) e `plan` (plano do EP-3, só se for a versão mais recente, aprovado e com a chave).
  O motor lê o registro, calcula o hash e anota a versão; o chamador não escolhe o hash.
- **Declarado:** o chamador manda tipo, hash e referência; o motor só confere formato (hash hex de 16 a 64, referência sem
  segredo, sem conteúdo). É o caso de viabilidade, impacto, conhecimento, plano técnico, juízes, evals, mudança e testes: nada
  disso tem um registro do motor para ler ainda.

A tela deve mostrar a diferença; um passo `done` só com artefato declarado **não** é prova de que o trabalho aconteceu.

### Concorrência e persistência

Um arquivo por tarefa, gravado com arquivo temporário + renomeação. Toda escrita roda dentro de `Locked`: trava na memória por pasta
(o mesmo processo) mais um arquivo `.lock` (outro processo; espera de até 15 s). Arquivo corrompido ou de outra versão do contrato é
posto em quarentena (`.corrupt-*`) em vez de derrubar a lista. Tudo é recuperado depois de reiniciar o aplicativo, com o histórico.

### Protocolo

`pipeline.task.create|get|list|advance|register|skip|reopen` (contrato em `contracts/`, golden em
`contracts/fixtures/golden/pipeline-task-*.json`, schema zod em `desktop/ui/src/shared/schema/pipeline.ts`). Resposta de uma tarefa:
`{task, readiness, created?}`; da lista: `{tasks}` (resumo: status, passo atual, obrigatórios feitos/total, branch, PR). `register`
é o único método lento (lê índice/git para os adaptadores). Todos exigem projeto autorizado e recusam parâmetros hostis com erro
estruturado, nunca `INTERNAL_ERROR`.

### O que o EP-7 prova

- 39 testes do serviço e 25 do contrato (xUnit): transições válidas e inválidas, aplicabilidade por tipo e risco, idempotência,
  duplicatas de branch/worktree/PR entre tarefas, reabertura em cascata, recuperação depois de reiniciar (outra instância do store
  sobre a mesma pasta), criação em paralelo com instâncias separadas (uma só tarefa por chave) e disputa por um mesmo PR entre 6
  tarefas (uma só vence), git real nos adaptadores, parâmetros hostis em todas as rotas, texto gigante, projeto não autorizado.
- Contrato com fixtures golden estáveis em duas execuções e leitura delas pelo schema zod da UI.

### O que o EP-7 não prova

- **Nenhum agente real foi executado.** Os passos de dono `agent` são movidos por quem chama o protocolo; o motor não os dispara.
- **`actor` é declarado, não autenticado.** A regra "só pessoa valida o plano" impede o engano, não a fraude: quem fala com o motor
  pode dizer `person`. Autenticar vem com a camada de identidade.
- **O PR é declarado, não conferido no provedor.** O número e a URL ligados à tarefa não são lidos no GitHub (isso é o
  `management.pullrequest.detail` do EP-5, que não é chamado aqui).
- **Viabilidade, impacto, conhecimento, plano técnico, juízes, evals, mudança e testes são só declarados** (ver acima).
- **Ordem estrita e linear.** Passos opcionais não bloqueiam, mas também não rodam em paralelo; um ciclo que quisesse paralelizar
  pareceres precisaria afrouxar a regra 1.
- **`taskId` ainda não é carimbado como `traceId`** na auditoria nem no Execution Trace. *(Feito no EP-15, abaixo.)*
- **Os métodos não estão no servidor MCP** (`spock_*`): expor ao agente é uma decisão separada, porque dá ao agente o poder de
  mover o próprio estado. *(O EP-15 expõe só duas ferramentas de leitura e progresso, abaixo.)*
- Nenhuma tela. O vocabulário de `readiness` foi pensado para o EP-2/EP-8, mas não foi usado por eles. *(O EP-15 traz um resumo
  mínimo na tela de Execução.)*

## Ligar o ciclo (EP-15)

O EP-7 entregou a tarefa do ciclo, mas **nenhum fluxo a criava nem a alimentava**. O EP-15 liga a tarefa ao que o Spock já faz, sem
reescrever os serviços existentes.

### O que escrevia no `PipelineService` antes do EP-15 (verificado no código)

| Quem chamava | O quê |
| --- | --- |
| `IterationService` (EP-11) | `Create` (na criação da tarefa a partir de uma decisão) e `Reopen` |
| `QaHandoffService` (EP-9) | só `Get`/`List` e o `PipelineAttachments.Attach` (artefato auxiliar `qa_handoff`, **não** a saída de um passo) |
| Tela | só `pipeline.task.list` (Início) e `pipeline.task.get` (Execução, painel de decisão) |
| `RegisterAsync` | só o tratador do protocolo e os testes |
| MCP | nada |

Ou seja: numa execução normal nenhuma tarefa era criada, e a nota "QA (EP-9, já feito)" do roteiro valia para o artefato auxiliar, não
para o passo.

### Quem escreve cada passo hoje

`observed` = o Spock leu o registro e calculou o hash (`PipelineCycle.SyncAsync`, ator `engine`). `declared` = o agente afirmou
(`spock_task_register`, ator `agent`). O campo `basis` do artefato e a tela mostram a diferença.

| Passo | Quem alimenta | Como |
| --- | --- | --- |
| `intake` | Spock observa | ticket já preparado pelo EP-1 (`integration.workitem.prepare`), lido da sincronização do projeto (`ticket_snapshot`); sem preparação, fica `pending` |
| `context` | Spock observa | entrega de contexto da tarefa (EP-4), `context_delivery` |
| `feasibility`, `knowledge`, `impact`, `tech_plan` | agente declara | sem produtor no Spock |
| `risk` | **ninguém** | não há produtor; fica `pending` |
| `plan_validation` | pessoa decide | o plano aprovado (EP-3) é lido do registro e o passo avança com ator `person` e a razão registrada: a decisão foi da pessoa, na tela |
| `workspace` | Spock observa | ambiente `ready` da tarefa (EP-9), `task_environment`; precisa da branch (a tela a informa na sincronização) |
| `implementation`, `tests` | agente declara | o Spock não vê a edição nem roda testes por ele |
| `code_review` | Spock observa | revisão da Qualidade da chave ou da branch, `review` |
| `judges`, `evals` | **ninguém** | os juízes por modelo e os evals só rodam na tela; ficam `pending` |
| `evidence_consolidation` | Spock observa | avaliação da entrega (EP-6), só tentada depois de haver revisão |
| `pr_prepare` | Spock observa / agente declara | PR sincronizado da branch (`pull_request`) ou declarado pelo agente com número e URL |

### Como a tarefa nasce e é alimentada

- **Abrir:** ao iniciar um pedido "Atuar na tarefa ABC-123", a tela chama `pipeline.task.open` (idempotente por projeto e chave). Falha
  nunca bloqueia o pedido: o motor devolve `warning`, a tela segue.
- **Plano:** aprovar uma versão do plano (`planning.approve`) abre uma tarefa por item selecionado, ligada à versão; só a versão mais
  recente e aprovada vale.
- **Sincronizar:** `pipeline.task.sync` lê os adaptadores sob demanda (ao abrir a Execução, ao voltar à janela e no botão
  "Atualizar") e conclui, em ordem, os passos cuja saída já está registrada e que a guarda deixa. **Não há observação em segundo
  plano**: nada muda enquanto ninguém lê.
- **Handoff:** ao levar a tarefa ao agente, `pipeline.task.handoff` grava o artefato auxiliar `agent_handoff` (hash sobre taskId,
  branch, worktree e hash do contexto; nunca o texto do pedido).
- Passo sem produtor no Spock **continua `pending`**; nunca vira `done` sem artefato.

### Ferramentas MCP (`spock_task_status` e `spock_task_register`)

Só **leitura e progresso**. `spock_task_status` mostra os 16 passos, quem alimenta cada um, o que falta (lacunas da guarda do EP-7) e o
que o agente pode registrar agora. `spock_task_register` registra tipo e hash (nunca conteúdo) de um passo **do agente** — viabilidade,
conhecimento, impacto, plano técnico, mudança, testes e PR —, sempre `declared` e com ator `agent`. O agente **não** aprova a avaliação,
não valida o plano, não rejeita, não reabre, não dispensa passo, não troca tipo/risco, não toca em `learning.*` nem em
`pipeline.decision.*`; o registro recusa o que não está na lista com `TASK_AGENT_NOT_ALLOWED`. O teste do EP-11 (nenhum desses
métodos chega ao MCP nem ao Boot) cobre as duas ferramentas.

### `traceId`

O `taskId` é carimbado como `traceId` (campo opcional, aditivo) nas linhas de auditoria do progresso (`pipeline.progress`) e nas
leituras das ferramentas da tarefa; o agrupamento por `connectionId` continua. O Execution Trace devolve `traceId` e
`handoffRecorded` por sessão, e a pendência `handoff_not_recorded` só some quando todas as sessões devolvidas têm o handoff gravado.

### O que o EP-15 prova de verdade

- **Serviços reais, disco e git reais** (`PipelineCycleTests`, `TaskCycleToolsTests`, `ExecutionTraceCycleTests`, `PipelineHubAdaptersTests`): abertura
  idempotente, falha de abertura que vira aviso (e `PROJECT_NOT_AUTHORIZED` que continua erro), fan-out da aprovação do plano, nenhum passo
  avança sem artefato, o contexto como `observed`, o ticket e o PR lidos do arquivo de sincronização, o handoff como artefato auxiliar sem
  texto do pedido, o `traceId` na auditoria e no trace, e a releitura depois de reabrir o motor.
- **O servidor MCP de verdade** (`McpServer` com a `IntegrationHarness`): as duas ferramentas, entradas hostis, nenhum segredo na resposta e
  nenhuma delas alcança decisão, aprendizado, reabertura ou dispensa.
- **O motor como processo** (`ProtocolSweepTests` e `McpToolSweepTests`, NDJSON real): as rotas novas entram na varredura com parâmetros
  ausentes, de tipo errado e hostis, sem `INTERNAL_ERROR`.
- **Contratos**: golden das três rotas e os schemas das duas ferramentas gerados pelo motor; Vitest valida os mesmos arquivos; a paridade com
  `protocol.rs` e `HostProtocolTests` segue verde.

### O que o EP-15 não prova

- **Nenhum agente real foi executado.** As ferramentas MCP foram exercitadas por quem chama o servidor, não por Claude Code, Cursor ou
  Codex de verdade; não se sabe se um agente as usa sozinho.
- **`pull_request` e `ticket_snapshot` com Jira e GitHub reais**: os adaptadores leem o que o projeto já sincronizou; nos testes, com
  dados do disco e transporte falso.
- **`actor` continua declarado, não autenticado** (EP-7): quem fala com o motor poderia dizer `person`. A garantia do agente é que a
  ferramenta MCP **fixa** o ator e o tipo.
- **Juízes, evals e risco não têm produtor.** O ciclo não chega a `done` sem alguém registrá-los; isso é honesto, não um defeito
  escondido.
- **O Spock não vê a edição nem os testes do agente**: `implementation` e `tests` são só declarados.
- **Sem observação em segundo plano**: o estado só atualiza quando a tela sincroniza ou o agente registra.
- A Execução mostra só um cartão-resumo; a tela única do ciclo (EP-13) está em [engineering-cycle-screen.md](engineering-cycle-screen.md). Visto só em testes de componente, não no app real.
