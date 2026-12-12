# Planejamento multi-tarefa (EP-3): arquitetura

Status: motor entregue (EP-3) e tela de seleção e plano entregue (EP-2). A tela lê e ajusta o plano e aprova a versão; nenhum agente é iniciado por ele e nenhuma worktree é criada (isso é o EP-7).

## O que o planejamento faz

Recebe N tarefas do tracker (chave, tipo, prioridade, status, ligações, pai e subtarefas, texto, rótulos e componentes) e devolve um plano que responde, tarefa por tarefa e para o conjunto:

- quais dependem de quais, quais conflitam, quais estão bloqueadas e por quê;
- em quantas fases o trabalho se divide, a partir do conteúdo, nunca de fases fixas;
- o que pode andar em paralelo e o que tem de esperar, com a razão de cada decisão;
- os riscos por sinal e, só quando há histórico, uma estimativa.

Tudo é cálculo determinístico sobre o que foi informado e o que o projeto mostra. **Nenhum modelo é chamado** e o workflow LangGraph não é usado. O mesmo conjunto de entradas gera o mesmo plano, na mesma ordem, qualquer que seja a ordem em que as tarefas chegaram.

## Entrada

| Parte | De onde vem |
| --- | --- |
| Tarefas | A interface (ou, no futuro, o EP-1) manda as tarefas já lidas do tracker. O motor não consulta o Jira e não escreve nele. |
| Caminhos citados | Extraídos do texto da tarefa e conferidos no projeto: existe como arquivo ou pasta, e as regras de conhecimento permitem lê-lo (um `.env` citado não entra). Caminho que não existe vira "citado, mas ausente" e sinal de risco. |
| Arquivos prováveis | Busca no índice de conhecimento que já existe (a mesma porta de `spock_impact` e do contexto). Não há índice novo. |
| Impactados | Dependentes dos primeiros arquivos citados, pelo mapa de dependências do mesmo índice. |
| Isolamento | `git rev-parse --is-inside-work-tree` na pasta do projeto: só com git cada tarefa pode ter a própria worktree. |
| Histórico de esforço | Opcional, informado por quem chama (`options.effortHistory`). |

Sem índice (não montado, indisponível ou com falha), o plano sai assim mesmo e diz a limitação: valem só os caminhos citados que existem. Nada é inventado para preencher a falta.

## Fato, observação e palpite

Cada aresta, bloqueio e risco carrega a evidência que o sustenta, e cada evidência diz de onde veio (`basis`):

| `basis` | Significado | Exemplos |
| --- | --- | --- |
| `declared` | Está no tracker, alguém escreveu. | Ligação "bloqueia/depende", pai, subtarefa, componente em comum. |
| `observed` | O motor conferiu no projeto. | Duas tarefas citam o mesmo arquivo e ele existe; texto sem critérios; caminho citado que não existe. |
| `inferred` | Palpite; pode estar errado. | Arquivo em comum só pelo índice; módulo em comum; palavras de migração ou contrato nos dois textos; "depende de ABC-2" escrito no texto livre. |

A regra: o que é palpite nunca é apresentado como fato, e palpite sozinho nunca prova independência.

## Grafo de dependências

Nós são as tarefas da seleção. As arestas têm tipo e evidência:

- **ordenadas** (`from` termina antes de `to`): ligação de bloqueio do tracker, pai e subtarefa, menção explícita no texto a outra tarefa da seleção;
- **sem ordem**: arquivo em comum (observado, se as duas citam o arquivo que existe; palpite, se vem do índice), contrato ou migração em comum (palpite), arquivo impactado de uma que a outra toca (relacionada), módulo (as três primeiras pastas do caminho) ou componente em comum (relacionada).

Ciclos são detectados (Tarjan) e reportados com os membros e a evidência; as tarefas do ciclo ficam bloqueadas e o plano com ciclo **não pode ser aprovado**. Uma aresta de conflito entre duas tarefas que já têm ordem entre si (por alcance no grafo) não conta como conflito: a ordem já resolve.

## Classificação por tarefa

Cada tarefa recebe uma classe principal, com razão e evidência; as demais classes aplicáveis vão em `also`. A prioridade da classe principal é **bloqueada > dependente > conflitante > relacionada > independente**.

- **Bloqueada**: depende de item aberto **fora** da seleção; falta descrição (menos de 20 caracteres); não há critérios mínimos de aceite; está num ciclo; ou depende de uma tarefa bloqueada (propagação). Bloqueada nunca é tratada como pronta e não entra em fases nem no cronograma.
- **Dependente**: tem predecessora pendente na seleção.
- **Conflitante**: mexe no mesmo arquivo ou contrato de outra tarefa sem ordem entre as duas.
- **Relacionada**: ligação sem ordem e sem conflito.
- **Independente**: nenhuma ligação, arquivo, módulo nem contrato em comum com as outras.

Dependência fora da seleção: se o status da tarefa externa é aberto, bloqueia. Se está concluída, não pesa. Se o status é desconhecido, vira risco e não bloqueio (o motor não afirma o que não sabe). Dependência só mencionada no texto, fora da seleção, também é risco, não bloqueio. Tarefas já concluídas no tracker ficam em `done`, fora de fases e cronograma.

Critérios de aceite são reconhecidos por: lista informada, seção "Critérios de aceite" (ou "Acceptance criteria", "DoD"), Dado/Quando/Então (ou Given/When/Then) ou checklist com pelo menos duas linhas.

## Fases

Camadas topológicas do grafo ordenado (caminho mais longo), agrupadas pela área detectada (as três primeiras pastas dos arquivos). O número e o título das fases saem do conteúdo; não há "backend, depois frontend". Cada fase diz por que existe.

## Paralelismo

Duas tarefas só andam juntas se **todas** estas condições valem:

1. não há aresta entre elas (de nenhum tipo);
2. as duas têm pelo menos um arquivo identificado (citado ou provável), porque sem ele não há como saber que não colidem;
3. o projeto tem isolamento por worktree;
4. o limite de simultâneas não estourou (`options.maxParallel`, de 1 a 8, padrão 2).

Conflitantes são sempre postas em sequência (ordem por prioridade e depois chave). Qualquer aresta entre tarefas da mesma camada também força sequência, o que é conservador de propósito. Cada etapa do cronograma guarda a razão (por que junta, ou por que espera: sem isolamento, limite 1, sem arquivo identificado, conflito com X, relação com X, limite preenchido) e as verificações par a par que sustentam o paralelo.

O plano só **descreve** o cronograma. Quem criar as worktrees e iniciar agentes é uma etapa posterior (EP-7).

## Riscos e estimativa

Riscos por sinal, cada um com nível e evidência: migração (palavras no texto, palpite), contrato público (palpite), arquivo compartilhado (alto), sem critérios (alto), informação faltando (alto), caminho citado que não existe, nenhum arquivo identificado (baixo), dependência de status desconhecido.

A estimativa só existe com histórico: pelo menos 5 amostras do **mesmo tipo** de tarefa; o valor é a mediana e a faixa, os quartis. Sem isso, `not_estimated` com o motivo. O total do plano só é calculado se todas as tarefas pendentes têm estimativa; com parte dos dados ele diz quantas faltam.

## Versionamento e aprovação

Cada versão é um arquivo imutável de conteúdo em `projects/<projectId>/planning/<planId>/v0001.json`, gravado de forma atômica (arquivo temporário e renomeação) sob trava. Arquivo ilegível ou cujo hash não confere com o conteúdo vai para quarentena (`.corrupt-*`) e some da lista, nunca é lido como válido.

- `version`, `parentVersion`, `status` (`proposed`, `approved`, `superseded`), `contentHash` (SHA-256 do conteúdo, sem versão, estado ou data), `createdAt`, `approvedAt`, `approvedHash`, `supersededBy`, `events`.
- **Idempotência.** A mesma entrada normalizada, com os mesmos sinais de código, gera o mesmo `inputHash`: repetir `planning.analyze` devolve o plano existente (`created: false`), sem versão nova. Repetir um ajuste sobre a mesma base devolve a versão que já saiu dele. Pedidos iguais simultâneos geram um plano só.
- **Mudança de escopo.** `planning.adjust` (acrescenta e remove tarefas) exige a versão-base. Se ela já não é a mais recente, é recusada (`PLAN_VERSION_CONFLICT`). Do contrário grava a versão seguinte, **preserva a anterior** com status `superseded` e registra o motivo no evento. O que mudou no arquivo da versão antiga é só o estado e os eventos; o conteúdo e o hash continuam os mesmos.
- **Aprovação ligada ao hash.** `planning.approve` recebe versão e hash; se o hash não bate, recusa (`PLAN_HASH_MISMATCH`). Versão substituída não se aprova (`PLAN_SUPERSEDED`); plano com ciclo não se aprova (`PLAN_HAS_CYCLE`). A aprovação de uma versão antiga continua registrada, ligada ao hash que ela tinha, e não vale para a nova: o que se aprova é sempre o plano que será executado.

## Métodos

| Método | Faz |
| --- | --- |
| `planning.analyze` | Analisa a seleção e grava a versão 1 (ou devolve a existente). Lento: prazo próprio. |
| `planning.adjust` | Acrescenta ou remove tarefas partindo de `baseVersion`; grava versão nova. Lento. |
| `planning.get` | Uma versão (a mais recente por padrão). |
| `planning.versions` | Resumos de todas as versões de um plano, ou a mais recente de cada plano do projeto. |
| `planning.approve` | Aprova uma versão pelo hash. |

O contrato está nas fixtures `contracts/fixtures/golden/planning-*.json`, geradas pelo motor de verdade, e no schema `desktop/ui/src/shared/schema/planning.ts`, conferido contra elas. Os métodos estão registrados nos três lugares que os testes mantêm em paridade (`ProtocolMethods.cs`, `protocol.rs` do host e `engine-client.ts`).

## Tela: seleção e plano (EP-2)

A tela de tarefas em aberto (Boot) deixa marcar tarefas e planejar a seleção. O plano aparece num painel próprio, em cima da lista.

**Seleção.** Cada linha tem uma caixa de marcação com nome acessível ("Marcar a tarefa KEY: título para o plano"). A barra de seleção anuncia a contagem (região `status`) e oferece: marcar todas as visíveis, desmarcar todas e limpar. "Marcar todas" respeita o filtro ativo; a barra diz quantas marcadas ficaram fora do filtro. A seleção é guardada por chave, então sobrevive a abrir o detalhe, a filtrar e a ordenar. Com uma só tarefa marcada continua valendo o fluxo de "Abrir pedido com esta tarefa"; com várias, só há "Planejar", nunca execução.

**Linha e detalhe.** A linha mostra chave, título, tipo, prioridade, status, responsável e origem. O detalhe mostra também pai, componentes, rótulos, subtarefas, vínculos, descrição e a PR, quando há.

**Sinais.** "Em andamento no ciclo: passo (N de M passos)", "Ambiente de tarefa criado", "Execução em andamento" ou "Já executada no Spock" e "PR #N aberto/mesclado" vêm só de dado que o Spock já tem: a tarefa do ciclo do EP-7 (`pipeline.task.list`, casada pela chave; mostra o passo atual e o progresso que o motor guarda), workspaces `spock/<tipo>/<CHAVE>-slug` (`repo.workspaces`), execuções ligadas ao item (`run.linked`) e PR casada por chave no título ou na branch (lado do motor). Chave só casa com fronteira (`APP-12` não casa com `APP-123`). Sem dado, sem selo; falha ao ler uma fonte some com o selo daquela fonte, não inventa estado.

**Filtros e limite.** "Só minhas" só aparece quando o motor devolve `viewers` (conta da conexão por token Jira ou login do GitHub); a conta Atlassian por OAuth não é identidade e o filtro some. Status e tipo continuam. O motor devolve até 30 itens por leitura (`limit` opcional, de 1 a 100); a tela mostra o total real, avisa quando o corte aconteceu e oferece "Carregar mais" (pede 100).

**Contrato de `management.workitems` (aditivo).** `OpenWorkItem` ganhou, todos opcionais: `description`, `criteria`, `parentKey`, `labels`, `components`, `subtasks`, `blockedBy` (nulo = não lido), `links` (`type`, `direction`, `relation`, `key`, `title`, `status`) e `pullRequest`; `ProjectOpenItems` ganhou `viewers`. O parâmetro `limit` é novo. Nada foi renomeado nem removido; a fixture `contracts/fixtures/management/workitems.json` foi regenerada pelo motor.

**Painel do plano.** `planning.analyze` recebe as tarefas marcadas (campos cortados nos limites do motor; `blockedBy` vira vínculo de entrada quando o tracker não o declara). O painel mostra, por tarefa, a classificação (dependente, relacionada, independente, em conflito, bloqueada) com motivo e evidência, cada evidência com a base declarada, observada ou palpite; as fases; a estratégia de paralelismo; os riscos; e a estimativa, que sai como "sem estimativa" quando não há histórico. "Tirar do plano" chama `planning.adjust` com a versão-base e gera a versão seguinte. "Aprovar a versão N" chama `planning.approve` com o hash. Se a seleção da tela já não é a do plano, o painel avisa e a aprovação fica desligada até replanejar. Erros do motor (`PLAN_VERSION_CONFLICT`, `PLAN_HAS_CYCLE` e os demais) aparecem em texto, com "Tentar de novo" ou "Voltar ao plano anterior"; um plano antigo continua visível enquanto o ajuste falha.

**Limites desta parte.** O sinal de PR só vale para chave no formato do Jira e só depois da sincronização. Itens de issue do GitHub (`#45`) não entram no plano nem casam PR. O sinal de execução depende de `run.linked`. O painel não foi visto contra um motor e um tracker reais, só com respostas simuladas a partir das fixtures de ouro do EP-3.

## Limites conhecidos

- **Palpite é palpite.** Módulo em comum, palavras de migração/contrato e menção em texto livre são heurísticas; podem apontar conflito que não existe ou perder um que existe. Elas só tornam o plano mais conservador, nunca o liberam para paralelo.
- **Sem arquivo, sem paralelo.** Tarefa que o texto não localiza e o índice não acha nunca vai em paralelo, mesmo que na prática não colida.
- **Módulo = três primeiras pastas.** Simplificação; em repositório muito raso ou muito fundo a área sai grossa ou fina demais.
- **Índice.** Quanto ele sabe do projeto define o quanto o plano vê. O índice é o do aplicativo; o teste do motor usa um substituto dele.
- **Trava só no processo.** O motor roda como um processo; dois motores sobre a mesma pasta de dados não são protegidos entre si.
- **Sem retenção.** Versões antigas não são apagadas.
- **Sem trilha de auditoria.** O plano guarda os próprios eventos, mas ainda não escreve no registro de auditoria do projeto (decisão de não mexer em arquivos compartilhados nesta entrega).
- **Sem acompanhamento.** O plano não se atualiza sozinho quando o tracker muda; quem chama manda a seleção de novo.
- **Estimativa** exige histórico informado; o Spock ainda não o coleta do tracker.
- **Sem execução.** Nada aqui cria ambiente, inicia agente ou escreve no Jira ou no Git. Aprovar o plano só registra a aprovação.

## Onde está o código

- `runtime/Mariliz.Application/Planning/`: contratos (`PlanningContracts.cs`), texto (`PlanningText.cs`), sinais de código (`PlanningCodeSignals.cs`), grafo (`PlanGraph.cs`), fases e cronograma (`PlanScheduler.cs`), análise (`PlanAnalyzer.cs`), entrada (`PlanInputParser.cs`), hash e porta do store (`PlanStore.cs`), serviço (`PlanningService.cs`).
- `runtime/Mariliz.Infrastructure/Planning/FilePlanStore.cs`: persistência.
- `runtime/Mariliz.Application/Protocol/PlanningRequestHandler.cs`: protocolo.
- Tela (EP-2): `desktop/ui/src/features/task-planning/` (painel, hook, entrada do plano, rótulos) e, em `features/boot/`, `task-selection-bar`, `use-task-selection`, `use-task-signals`, `task-signals` e os testes `task-selection.test.tsx`.
- Testes: `PlanningAnalyzerTests` (regras puras), `PlanningServiceTests` (git e arquivos reais, versões, aprovação, quarentena) e `PlanningContractTests` (parâmetros e fixtures).
