# Uso de modelo por projeto e por modelo (`run.usage`)

Responde "quanto de modelo de IA cada projeto e cada modelo consumiu, num período" a partir do diário de execuções. A medida é **tokens**,
nunca dinheiro: vale a decisão D4 do [ADR 0001](adr/0001-langgraph-e-contratos-v2.md), sem tabela de preços, e `costUsd` sai `null`
no resultado para a falta ser explícita. Só o motor foi entregue; a tela vem depois.

## O que o diário passou a guardar

`RunJournal.ModelUsage` (`Execution/JournalModelUsage.cs`) mantém `Calls`, `InputTokens` e `OutputTokens`, que `run.list`, `run.detail` e a
auditoria continuam lendo. Ganhou:

- `Lines`: uma linha por (finalidade, provedor, modelo) com `Calls`, `InputTokens` e `OutputTokens`. O provedor é gravado ao lado do modelo
  (nulo se o modelo não pertencia a nenhum), para o histórico não depender da lista de provedores de hoje.
- `SharedGroup`: marca comum aos diários que repetem o mesmo uso (ver "Pergunta ao portfólio").

`JournalModelUsage.Add` é o único caminho que soma: atualiza os totais e a linha juntos, então os totais são sempre a soma das linhas.
Um diário gravado antes deste campo lê com `Lines` vazia.

Quem preenche: o fluxo de engenharia e a investigação (a partir das chamadas que o proxy de modelo registrou, `IModelAccess.Calls`),
o assistente gerencial e a etapa da ideia (a partir de `ChatCompletion.Model` e da finalidade). O juiz roda no proxy do próprio fluxo,
então já está em `Lines` com a finalidade `judge`; `RunJournal.Judgment` é só o recorte dele e **nunca é somado de novo**.

## Contrato

`run.usage`, tratado por `RunRequestHandler` e calculado por `RunUsageSummary` (`Execution/`), que só lê o diário.

| Parâmetro | Regra |
|---|---|
| `projectId?` | Omitido: todos os projetos autorizados, como `run.list`. Projeto não autorizado é recusado. |
| `from?`, `to?` | ISO 8601, os dois extremos incluídos, sobre `RunJournal.StartedAt`. Texto que não é data e hora é recusado. |
| `kinds?` | Tipos de execução, os mesmos de `run.list`. Valor desconhecido é recusado. |

Resultado (schema em `desktop/ui/src/shared/schema/usage.ts`, fixture em `contracts/fixtures/runs/run-usage.json`):

- `totals {runs, calls, inputTokens, outputTokens, runsWithoutBreakdown}`;
- `byProject [{projectId, projectName, runs, sharedRuns, calls, inputTokens, outputTokens, byModel[]}]`, do que mais gastou ao que menos;
- `byModel [{provider, model, purposes[], calls, inputTokens, outputTokens}]`, também do que mais gastou ao que menos;
- `costUsd: null`.

Só entram execuções com pelo menos uma chamada de modelo. Um diário sem `Lines` (anterior a este campo) entra num grupo explícito de
`byModel` com `provider` e `model` nulos e `purposes` vazio, e conta em `totals.runsWithoutBreakdown`: o uso é real, mas o modelo
não foi gravado, e o motor não o inventa.

## Pergunta ao portfólio

Uma pergunta ao portfólio grava o mesmo uso no diário de cada projeto que cobriu, todos com o mesmo `SharedGroup`. Cada projeto mostra a
pergunta inteira (`sharedRuns` diz quantas de suas execuções são assim), mas `totals` e o `byModel` global contam cada grupo **uma vez**:
por isso o total pode ser menor que a soma das linhas de `byProject`.

## O que não entra nesta versão

- Boot (segundo estágio por modelo), desenho de infraestrutura com IA e revisão de código por modelo: não gravam uso no diário.
- A trilha de auditoria (`audit.ndjson`) não é fonte: ela repete o que o diário já guarda.
- Dinheiro, por modelo ou no total.
- Não há poda de diários; o período filtra o que existe em disco.
