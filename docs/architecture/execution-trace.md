# Execution Trace (projeção)

O trace responde "o que aconteceu nesta tarefa, em que ordem, e o que faltou". Ele **não é um registro novo**: é uma leitura que junta o
que o Spock já grava e calcula `state` e `gaps` na hora. O código é `ExecutionTraceService` (`runtime/Mariliz.Application/Trace`), exposto
pelo método `timeline.traces` (parâmetros `projectId`, `connectionId` opcional e `limit`, de 1 a 50, padrão 20). O desenho de origem está
em [spock-target-architecture.md](../integration-audit/spock-target-architecture.md) §5.2; a decisão de escopo está em INT-10 do
[roadmap](../integration-audit/spock-integration-roadmap.md).

## A unidade é a sessão da IDE

O `traceId` que o modelo repassaria **nunca foi implementado**: o INT-01 só carimba `connectionId` (um processo `spock mcp` por sessão),
`origin` e `client` nas linhas que o servidor MCP grava. Enquanto o `traceId` não existe, um trace é "o que uma conexão fez neste projeto".
Uma conexão que tocou dois projetos dá um trace em cada. Linhas sem `connectionId` (as do aplicativo e as anteriores ao INT-01) não formam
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

## O que a projeção não vê (`notCovered`, em toda resposta)

- `trace_id_not_recorded`: ver acima.
- `handoff_not_recorded`: a entrega da tarefa ao agente ("implementando") e a retomada são, hoje, só um sinalizador no navegador
  (`run-handoff-memory.ts`); o motor não os conhece e a projeção não afirma nada sobre eles.
- `code_authorship_not_recorded`: o Spock sabe qual revisão olhou a árvore e qual cliente (autodeclarado, sem conferência) chamou a
  ferramenta, mas não quem escreveu o código.
- `tests_not_observed`: o Spock não roda nem vê os testes pelo MCP.
- `end_of_turn_only_when_reminded`: o hook de encerramento só grava `ide.stop` quando lembra algo; um fim de turno limpo não deixa linha.

## O que nunca sai

Só ids, contagens, tempos, hashes e vocabulário fechado. Nunca o texto do pedido (o `BootRecord` o guarda, a projeção não o lê), trechos de
código, achados com valor, caminhos (a auditoria guarda `paths` relativos; a projeção não os copia), foco, credenciais nem o caminho local.
Todo texto que não casa com o formato esperado (id, nome de ferramenta, código) é descartado, e o nome do cliente só passa curto e sem barra.
A retenção é a dos registros de origem: o trace não guarda nada.
