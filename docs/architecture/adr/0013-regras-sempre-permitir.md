# ADR-0013: Regras "sempre permitir" por projeto e tipo de ação

**Status:** motor, contrato e tela implementados. A opção "Sempre permitir este tipo de ação neste projeto" fica na aprovação
da execução (desligada, só junto de uma ação marcada, e a regra nasce antes de retomar; se falhar, a execução fica pausada);
as regras são listadas e revogadas em "Aprovações automáticas", no resumo do projeto.

## Contexto

Uma execução de workflow que propõe uma ação no projeto pausa e espera a aprovação da pessoa (`approval.required`).
Para a mesma classe de ação, repetida a cada execução, o clique vira rotina. Hoje só existe uma ação: `file.write` de um
registro de decisão novo em `.spock/decisions/ex-<id>-impacto.md`, com alvo e conteúdo escolhidos pelo motor.

A regra "sempre permitir" dispensa a pessoa nessa classe, mas não pode enfraquecer a garantia que a aprovação dá: o que
executa é exatamente o que foi mostrado, ligado por hash, e nada executa sem uma decisão da pessoa.

## Decisão

1. **Regra** `PermissionRule { Id, ProjectId, Kind, Scope, PolicyVersion, CreatedAt, RevokedAt }`, por projeto e por tipo
   de ação, até ser revogada. O `Scope` é a classe do alvo e é calculado pelo motor, nunca recebido do cliente.
2. **A lista do que pode ser permitido é código** (`PermissionPolicy`). Hoje só o par `file.write` + `decision-record`.
   O enum do schema `approval.required` lista também `command.run`, `dependency.install`, `config.change`,
   `migration.run` e `external.write`: o motor não os executa e eles nunca podem ser dispensados de aprovação. Um tipo
   novo não herda permissão por entrar no enum; entra na lista do código, com o escopo que o motor sabe calcular. Qualquer
   outro tipo é recusado em `add` e ignorado no casamento, mesmo que a linha exista no arquivo. Se a natureza de um tipo
   mudar um dia, subir `PermissionPolicy.CurrentVersion` invalida as regras antigas.
3. **A regra só nasce de uma aprovação que a pessoa está vendo.** `permission.rule.add` exige o projeto autorizado, um tipo
   da lista e uma pausa real daquela execução e daquele projeto, com o `approvalId` certo, o hash das ações ainda
   conferindo e pelo menos uma ação do tipo ainda proposta. A pausa pode estar no motor ou no diário de uma queda
   anterior, desde que ninguém tenha decidido. Repetir o mesmo tipo devolve a regra que existe.
4. **A aprovação automática usa o mesmo caminho do clique.** No gate do workflow, antes de publicar qualquer evento de
   pausa, `RuleMatcher` (puro) devolve as ações só se há ao menos uma, todas estão `proposed` e todas têm regra ativa
   (tipo, escopo e `ManagedScope.IsWritable`). É tudo ou nada: uma ação sem regra deixa a pausa inteira manual, e pausa
   sem ações continua manual. Havendo casamento, o motor chama `ApprovalGate.TryRelease` com a mesma conferência de
   `ApprovalBinding.EnsureDecision` que `workflow.resume` usa. `ApprovalBinding` não foi alterado.
5. **Nenhum aviso falso.** A pausa aprovada por regra não publica `run.state = awaiting_approval`, `approval.required`
   nem `workflow.interrupted`, que são os eventos pelos quais o host avisa a pessoa. O diário continua marcado como
   aguardando aprovação (a recuperação depois de uma queda depende disso). Sai o evento novo `approval.auto_granted`
   (`approvalId`, `executionId`, `ruleIds`, `actionIds`, `at`).
6. **Origem registrada.** Cada ação do diário ganha `ApprovedBy` (`person` ou `rule`) e `RuleId`, omitidos quando nulos.
   `ApprovalBinding.HashOf` não os lê: o hash da aprovação não muda. O registro de decisão é gerado e hasheado antes de
   saber quem vai aprovar, então a frase dele é neutra: "autorizado por uma pessoa, na aprovação ou por uma regra
   'sempre permitir' criada por ela".
7. **Revogação vale até a hora de executar.** Para ações aprovadas por regra, o motor confere de novo, em
   `ActionGovernance.ExecuteApproved`, que a regra continua ativa. Se foi revogada entre a aprovação e a escrita, a ação
   vira `skipped` e isso é auditado. O resto da execução (hash do conteúdo, alvo, `Conflict` para arquivo existente)
   fica como estava.
8. **Auditoria.** `permission_rule.created`, `permission_rule.revoked`, `permission_rule.used` (com `runId`, `ruleId` e as
   ações), `permission_rule.skipped` (revogada antes de executar) e `permission_rule.file_quarantined` (arquivo de regras
   ilegível). A trilha do projeto descreve as cinco e distingue "aprovadas pela regra X" de "aprovadas por uma pessoa".

## Contrato

Só `FRONTEND_METHODS` e `ENGINE_METHODS`. Nenhum entra no catálogo do Boot nem no MCP: agente, IDE e Boot não criam a
regra que os dispensa.

| Método | Parâmetros | Resposta |
| ------ | ---------- | -------- |
| `permission.rule.list` | `projectId` | `{ rules: [{ id, kind, scope, createdAt }] }`, só as ativas |
| `permission.rule.add` | `projectId`, `runId`, `approvalId`, `kind` | `{ rule }`, idempotente |
| `permission.rule.revoke` | `projectId`, `ruleId` | `{ revoked: true }`; regra inexistente ou já revogada é `INVALID_PARAMS` |

Dois campos existem para a tela decidir sem repetir a política do motor:

- `approval.required.actions[].alwaysAllowable: true`, presente só quando uma regra pode cobrir aquela ação (tipo, escopo do
  alvo e política de escrita, calculados por `RuleMatcher.EligibleScope`). A tela só oferece "sempre permitir" quando todas as
  ações da pausa trazem o campo, o mesmo "tudo ou nada" do casamento. O campo não entra no hash da aprovação.
- `run.detail.actions[].approvedBy` (`person` ou `rule`) e `ruleId`, nulos enquanto ninguém decidiu.

Schemas Zod em `desktop/ui/src/shared/schema/permission.ts`, fixtures em `contracts/fixtures/permissions/` e o schema do
evento em `contracts/schemas/ai/approval.auto_granted.data.schema.json`.

## Falha segura

- Qualquer exceção ao ler a store (IO, JSON corrompido) vale como "sem regra": a pausa fica manual.
- Um arquivo de regras ilegível vai para quarentena (`permission-rules.json.corrupt-*`), conta como vazio e é auditado.
- A retomada depois de uma queda (`ResumeFromJournal`) nunca aprova por regra: só a decisão da pessoa vale.
- Uma conferência de hash ou de identificador que falhe na aprovação automática deixa a pausa manual.
- Uma regra criada depois de a pausa abrir não aprova a pausa que já está aberta.

## O que não entra

- Outros mecanismos de aprovação: `harness.apply`, `security.fix`, `idea.save`, `iac.apply` e `modernization.decide`.
- Os tipos reservados do schema (`command.run`, `dependency.install`, `config.change`, `migration.run`, `external.write`).
- Regra por pessoa, por equipe ou global: ela vale por projeto, neste computador.
- Regra por agente ou por texto do pedido: a classe do alvo é a única chave.
- Aprovação parcial: uma ação sem regra deixa a pausa inteira para a pessoa.

## Limite honesto

A pasta de dados do Spock é gravável por qualquer processo do mesmo usuário, e o arquivo de regras não é assinado. Um agente
com acesso a shell poderia editar `permission-rules.json` e criar uma regra à mão. É o mesmo limite do arquivo de aprovações
da modernização, e não implementamos assinatura (HMAC) aqui. O que limita o dano: a regra só vale para a lista do código
(arquivo novo de registro de decisão, no alvo escolhido pelo motor, sem sobrescrever nada existente), toda aplicação passa
pelas conferências de hash, alvo e política de escrita, e o efeito é reversível por `harness.revert`. Cada uso fica na
trilha de auditoria, que também é um arquivo da pasta de dados, com o mesmo limite.

## Consequências

- A pessoa deixa de clicar em uma classe de ação repetida, e cada uso fica na trilha com a regra que o autorizou.
- O custo é mais um arquivo por projeto, três métodos de protocolo e uma verificação extra na hora de executar.
- A tela só usa `permission.rule.*`, o evento `approval.auto_granted` e os dois campos acima: quando oferecer "sempre
  permitir" é decisão do motor (`alwaysAllowable`), e a regra só nasce na própria aprovação aberta, antes de retomá-la.
  Se a criação da regra falhar, a tela não aprova calado: a execução fica pausada e o erro é mostrado.
