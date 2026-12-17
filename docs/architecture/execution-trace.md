# Execution Trace (projeção)

O trace responde "o que aconteceu nesta tarefa, em que ordem, e o que faltou". Ele **não é um registro novo**: é uma leitura que junta o
que o Spock já grava e calcula `state` e `gaps` na hora. O código é `ExecutionTraceService` (`runtime/Mariliz.Application/Trace`), exposto
pelo método `timeline.traces` (parâmetros `projectId`, `connectionId` opcional e `limit`, de 1 a 50, padrão 20). O desenho de origem está
em [spock-target-architecture.md](../integration-audit/spock-target-architecture.md) §5.2; a decisão de escopo está em INT-10 do
[roadmap](../integration-audit/spock-integration-roadmap.md).

## A unidade é a sessão da IDE

A unidade do trace continua sendo a conexão: o INT-01 carimba `connectionId` (um processo `spock mcp` por sessão), `origin` e `client` nas
linhas que o servidor MCP grava. Desde o EP-15 há também um `traceId` **opcional**: o `taskId` da tarefa do ciclo, carimbado nas linhas de
progresso (`pipeline.progress`) e nas leituras das ferramentas `spock_task_status`/`spock_task_register`. Quando a sessão tocou a tarefa,
o trace devolve `traceId` e `handoffRecorded` (a tarefa tem o artefato `agent_handoff`) e, quando a tarefa nasceu do handoff de um Boot, `originBootId` (lido do registro `pipeline.progress` que a abriu, ao lado do `traceId`) `originBootRecoversId` e `originBootRecoveredById` (a ligação de recuperação do Boot de origem: qual Boot interrompido ele retomou e qual Boot o retomou), e `originBootFound` (o registro desse Boot ainda existe; falso soma `boot_record_not_found` às lacunas, sem fazer a tarefa parecer abandonada); sem isso, um trace é "o que uma conexão fez neste
projeto", como antes. Uma conexão que tocou dois projetos dá um trace em cada. Linhas sem `connectionId` (as do aplicativo e as anteriores ao INT-01) não formam
trace; só entram como passo quando ligadas por um id de revisão da sessão ou pela janela de horário, descritas abaixo.

## De onde vem cada passo

| Passo (`kind`) | Fonte | Ligação (`link`) |
| --- | --- | --- |
| `boot` | linha `ide.boot` da auditoria; duração do registro do Boot | `exact` (`connectionId`) |
| `tool` | linhas `ide.context_read` (ferramenta, desfecho, duração, itens) | `exact` |
| `review` | linha `quality.reviewed`; duração e identidade da árvore (`tree`) da revisão gravada | `exact` |
| `decision` | `quality.finding_decided` e `quality.delivery_decided` **cujo `reviewId` é de uma revisão da sessão** (a decisão vem da tela e não leva a conexão) | `exact` |
| `denied` | linha `ide.denied` | `exact` |
| `context` | entregas de contexto (`ide.mcp`, `ide.resource`, `ide.hook`): itens, tokens, versão | `window` |
| `hook` | `ide.bootstrap`, `ide.prompt`, `ide.stop` (outro processo, sem a conexão) | `window` |

`window` quer dizer só por projeto e horário: a sessão mais as margens de 2 minutos. Quando outra conexão do mesmo projeto cruza essa janela,
o trace diz `overlapping_connections` em vez de fingir certeza. A leitura da auditoria atravessa os arquivos rodados (INT-17).

## Estado e lacunas (calculados, nunca gravados)

`state`: `open` (só leitura e planejamento), `implementing` (houve leitura das alterações da pasta, ou pedido de correção, depois da última
revisão), `verifying` (há revisão e nada pendente depois dela), `delivered` (a pessoa aprovou a entrega **da última revisão da sessão**),
`abandoned` (parou há mais de 24 h com pendência) e `closed` (parou há mais de 24 h sem pendência, como uma investigação). `delivered`
não vira outra coisa com o tempo; uma revisão nova depois da aprovação volta o trace para `verifying`.

`gaps` fala em "não visto", porque o Spock só vê o que foi gravado: `required_step_not_seen:<passo>` (passo obrigatório do brief que o
Spock não viu), `review_not_run_after_changes`, `fix_requested_not_rechecked`, `last_review_rejected`, `boot_record_not_found` (registro
já podado pela retenção) e `overlapping_connections`. Sem brief na sessão, nada é "obrigatório" e não há lacuna de passo.

## Lições e conhecimento (INT-13)

O brief (`agent.task_brief`) ganhou o passo opcional `knowledge` (`spock_knowledge_propose`, `before_done`) para correção, segurança, mudança e
refatoração; investigação não o recebe. O texto muda com o tipo (correção e segurança falam em causa raiz; mudança e refatoração em decisão
que a próxima tarefa precisa saber) e diz a fila real: com 20 candidatos de agentes esperando a pessoa, o passo manda avisar a pessoa na
resposta final em vez de insistir, porque a ferramenta recusaria. Nunca é obrigatório e nunca vira lacuna. O que muda o estado do
conhecimento continua igual: a ferramenta só cria candidato (teto de 20), e só a pessoa aprova na tela Conhecimento.

O trace mostra por sessão `lesson`: `signal` (`root_cause_fix` quando o brief é de correção ou segurança **e** houve revisão; `none` nos
demais) e `proposed` (candidatos que a sessão criou, contados em `knowledge.proposed`, que o servidor MCP carimba com a conexão). Uma chamada
recusada pela fila cheia não conta. "Decisão de projeto" não tem registro no trace, então não vira sinal (`design_decision_not_recorded`).

A resposta traz também `lessons`, do projeto (nulo, e a fonte `knowledge` indisponível, quando o registro não pôde ser lido): `proposed`,
`waiting`, `approved`, `rejected` das sugestões de agentes, `limit` (20) e `reappearedApproved`. Uma aprovada **reaparece** quando uma entrega
de contexto a IDE (`ide.mcp`, `ide.resource`, `ide.hook`) depois da aprovação traz o registro como conhecimento aprovado (seção `knowledge`;
o "não vale mais" não conta) **fora da janela da sessão que o propôs**. Sem as entregas legíveis o número é nulo, nunca zero. `entries` lista
até 20 aprovadas, só com id, tipo, estado, data e a contagem; nunca título nem texto. Limite assumido (`lesson_reuse_counts_deliveries_not_tasks`):
a unidade é a entrega de contexto, não a tarefa, e a retenção das entregas (300 por projeto) limita a janela.

## O que a projeção não vê (`notCovered`, em toda resposta)

- `trace_id_not_recorded`: ver acima.
- `handoff_not_recorded` (some só quando todo trace devolvido tem `handoffRecorded`; o handoff só é gravado quando feito pelo Spock): a entrega da tarefa ao agente ("implementando") e a retomada são, hoje, só um sinalizador no navegador
  (`run-handoff-memory.ts`); o motor não os conhece e a projeção não afirma nada sobre eles.
- `code_authorship_not_recorded`: o Spock sabe qual revisão olhou a árvore e qual cliente (autodeclarado, sem conferência) chamou a
  ferramenta, mas não quem escreveu o código.
- `tests_not_observed`: o Spock não roda nem vê os testes pelo MCP.
- `end_of_turn_only_when_reminded`: o hook de encerramento só grava `ide.stop` quando lembra algo; um fim de turno limpo não deixa linha.
- `design_decision_not_recorded`: o motor não registra a decisão de projeto tomada na tarefa; só a correção revisada vira sinal de lição.
- `lesson_reuse_counts_deliveries_not_tasks`: "voltou como evidência em outra tarefa" é "voltou numa entrega de contexto a IDE fora da sessão que propôs".

## O que nunca sai

Só ids, contagens, tempos, hashes e vocabulário fechado. Nunca o texto do pedido (o `BootRecord` o guarda, a projeção não o lê), trechos de
código, achados com valor, caminhos (a auditoria guarda `paths` relativos; a projeção não os copia), foco, credenciais nem o caminho local.
Todo texto que não casa com o formato esperado (id, nome de ferramenta, código) é descartado, e o nome do cliente só passa curto e sem barra.
A retenção é a dos registros de origem: o trace não guarda nada.
