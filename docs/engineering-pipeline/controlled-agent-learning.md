# Rejeição, iteração e aprendizado governado (EP-11)

> **Estado: implementado no motor e na tela (2026-12-12). Provado com disco real, git real, a avaliação final real (EP-6) e os evals
> de validação do Harness reais; nunca com um agente, um Jira ou um GitHub reais.** O que cada parte prova e o que não prova está
> na §8.

Quando a pessoa não aceita a entrega, o ciclo não recomeça do zero: o Spock registra o que a pessoa decidiu, procura **por regra**
onde o ciclo falhou, reabre **só os passos afetados** (EP-7) e guarda tudo o que existia. O que se aprende com a rejeição vira uma
**lição proposta**; ela só passa a valer depois de um eval sem regressão, uma versão registrada e a aprovação escrita de uma pessoa.

## 1. Três decisões que não se confundem

| Decisão | Quem toma | O que o Spock faz | O que **não** faz |
| --- | --- | --- | --- |
| **Aprovar a avaliação do Spock** (`pipeline.decision.approve`) | A pessoa | Registra que concorda com o que foi medido; exige avaliação final sem bloqueio | Não aprova o pull request, não faz merge, não fecha a tarefa, não reabre nada |
| **Pedir alterações** (`pipeline.decision.requestChanges`) | A pessoa | Fecha a iteração, analisa, reabre os passos afetados | Não apaga artefato nenhum |
| **Rejeitar a implementação** (`pipeline.decision.reject`) | A pessoa | Igual ao anterior, com o padrão de recomeçar da implementação; propõe uma lição | Não muda nenhuma instrução global sozinha |

Aprovar o **pull request** e fazer o **merge** não fazem parte desta decisão: são ações do painel do pull request (EP-12), cada uma com a
própria confirmação, e aparecem aqui como "no painel do pull request, com a própria confirmação". A resposta do motor continua trazendo a
lista em `outsideSpock`, para nenhum cliente sugerir que aprovar a avaliação aprova o PR ou mescla.

`actor` precisa ser `person`. Qualquer outro valor (inclusive `agent`) volta `DECISION_PERSON_REQUIRED`. **O ator agora vem do canal, não do
pedido**: o motor deriva quem chamou pela credencial da sessão (só a interface a tem), recusa todo método da pessoa com
`ACTOR_NOT_PERMITTED` quando o canal não é o dela e ignora (recusa, se divergir) o `actor` do corpo. Veja
[actor-authentication.md](actor-authentication.md), inclusive o que isso **não** impede.

## 2. O que fica registrado

Cada decisão guarda: motivo, problema, resultado esperado, orientação para a correção, evidências de divergência (só **referências**:
arquivo, critério, achado, passo ou indicador, com uma nota; nunca o conteúdo; caminho absoluto ou `..` é recusado), a avaliação em que
se baseou (`evaluationRef`, `evaluationInputsHash`, `gates`), a versão do plano, a análise crítica, os artefatos preservados (id, passo,
tipo e hash), o resultado de cada reabertura e a mudança de escopo, se houve.

Fica em `projects/<id>/pipeline/iter-<tsk>.json`, ao lado do arquivo da tarefa. Esse histórico é próprio da iteração, **não** entra no
log de auditoria global: o log de auditoria é compartilhado por outras telas e não foi tocado. O arquivo não guarda segredo, texto do
ticket nem caminho absoluto do projeto (testado).

**Rejeitar nunca apaga evidência.** Os artefatos dos passos reabertos continuam no arquivo da tarefa, marcados como substituídos (é o
que o EP-7 já faz), e a decisão guarda o hash de cada um no momento da rejeição.

## 3. Análise crítica determinística

`pipeline.decision.analyze` só lê e calcula; nada é gravado nem reaberto. Roda sem modelo e usa: o plano original (versão do EP-3), o
pacote de contexto, a avaliação final (EP-6: critérios, plano, testes, achados, juízes, risco) e o estado da tarefa.

Cada divergência recebe **uma causa, uma regra e o dado que a sustenta**. Vale a primeira regra que casa:

| Regra | Causa | Condição (dado lido) | Recomeça em |
| --- | --- | --- | --- |
| R-CTX-01 | contexto | critério sem evidência e a tarefa não tem pacote de contexto | `context` |
| R-CTX-02 | contexto | critério sem evidência e os critérios foram inferidos do texto, não informados | `context` |
| R-CTX-03 | contexto | indicador de cobertura não mensurável | `context` |
| R-PLAN-01 | planejamento | critério sem evidência e o plano não é conferível contra o diff | `tech_plan` |
| R-PLAN-02 | planejamento | mudança fora do escopo e o plano não previa o arquivo | `tech_plan` |
| R-PLAN-03 | planejamento | indicador de plano não mensurável | `tech_plan` |
| R-EXE-01 | execução | critério sem evidência com plano conferível | `implementation` |
| R-EXE-02 | execução | passo do plano conferível que o diff não toca | `implementation` |
| R-EXE-03 | execução | mudança fora do escopo em plano que a previa | `implementation` |
| R-EXE-04 | execução | produção alterada sem teste alterado | `implementation` |
| R-EXE-05 | execução | teste removido ou enfraquecido | `implementation` |
| R-EXE-06 | execução | achado da revisão ainda aberto | `implementation` |
| R-EXE-07 | execução | execução de testes concluída e falha | `implementation` |
| R-VAL-01 | validação | nenhuma execução de testes observada | `tests` |
| R-VAL-02 | validação | juiz da revisão não rodou | `judges` |
| R-VAL-03 | validação | revisão não vale para o código atual | `code_review` |
| R-VAL-04 | validação | indicador de testes não mensurável | `tests` |
| R-UND-01 | indeterminada | nenhuma regra cobre, ou só a pessoa apontou | — |

`undetermined` é uma resposta válida: o Spock não adivinha. Os passos reabertos vêm da **causa classificada**; a pessoa pode escolher
de onde recomeçar (`reopenFrom`), e a base usada (`cause`, `person`, `default` ou `none`) aparece na resposta. Os passos dispensados
pela política continuam dispensados.

## 4. Reabrir só o que foi afetado

A decisão chama `pipeline.task.reopen` (EP-7) para o passo inicial; a cascata do EP-7 reabre os dependentes cujo insumo mudou, e nada
além. O resultado de cada passo (`reopened`, `already_pending`, `dismissed`) fica na decisão. O motor **não** reexecuta nada: as etapas
reabertas voltam à fila e são refeitas pelo ciclo normal.

- **Plano:** só nasce uma versão nova do EP-3 se a pessoa mudar o escopo (`scopeRemove`, `scopeAdd`), e é sempre uma versão
  (`AdjustAsync`), nunca uma troca. Sem mudança de escopo, o plano continua o mesmo.
- **Contador de iterações:** a iteração só avança quando uma decisão que fecha o ciclo é aplicada. O limite padrão é **3**,
  configurável por decisão (`maxIterations`) até o teto fixo de **10**. Passado o limite, o motor recusa
  (`ITERATION_LIMIT_REACHED`); a pessoa assume à mão ou sobe o limite de propósito.

## 5. Camadas de aprendizado

Uma lição pertence a **uma camada**, e cada camada tem o seu destino e o seu eval. As seis são dados versionados, não arquivos de
instrução soltos.

| Camada | Vale para | Eval de regressão | Promovível | Destino ao promover |
| --- | --- | --- | --- | --- |
| `task_memory` | só esta tarefa | não precisa (não muda nada fora dela) | não | — |
| `project_memory` | o projeto | busca (`SearchEvalService`) | sim | **registro de conhecimento** (`Registry/`: candidato → aprovado) |
| `engineering_lesson` | o projeto | **nenhum hoje** | sim, mas fica `no_eval_available` | registro de decisão |
| `agent_learning` | um agente | validação do Harness | sim | registro de decisão |
| `configuration_change` | a configuração | validação do Harness | sim | registro de decisão |
| `harness_policy` | **todos os agentes** | validação do Harness | sim, avisa `affectsAllAgents` | registro de decisão |

Ciclo: `proposed` → `evaluated` → `versioned` → `promoted`, ou `rejected` a qualquer momento antes de promover. Cada mudança guarda
quem fez, quando e a nota. Toda rejeição de implementação gera uma lição **proposta** na camada `task_memory`; ela não muda nada
fora da tarefa.

## 6. Promoção: o que a impede de acontecer sozinha

Promover exige as **três** coisas, nesta ordem, e o motor recusa a falta de qualquer uma:

1. **Eval de regressão com prova.** O veredito precisa ser `no_regression`: duas leituras (uma de referência, uma depois) do **mesmo**
   eval, comparáveis, sem piora. `no_eval_available`, `baseline_recorded` (só a referência), `unchanged` (mesma execução), `not_comparable`
   e `regressed` **não** promovem. Camada sem eval fica `evaluated` com `no_eval_available` e **não** é promovida automaticamente.
2. **Versão registrada** (`learning.lesson.version`), amarrada ao hash do conteúdo e à evidência.
3. **Aprovação humana explícita**: `learning.lesson.promote` exige `approval` escrito (ao menos 10 caracteres) e `actor` `person`.

O que impede o agente de alterar as próprias regras de produção:

- **Nenhum método de `pipeline.decision.*` ou `learning.lesson.*` é ferramenta do MCP** nem capacidade do Boot. Um teste confere que
  `CapabilityCatalog` e `McpToolGuide` não têm nenhum deles. O agente só chega ao motor pelas ferramentas do MCP.
- `spock_knowledge_propose` continua só propondo **candidato**; a lição de projeto reaproveita o mesmo registro, e promover chama a
  **aprovação do registro** (`KnowledgeRegistryService.Approve`), sem caminho paralelo.
- Um canal que não seja o da pessoa (antes: um `actor` que não fosse `person`) só consegue **propor** lição, e com teto: não avalia, não versiona, não promove, não rejeita.
- Promover na camada de agente, de configuração ou do Harness **registra a decisão e não escreve arquivo nenhum**: aplicar é um passo
  separado e explícito (`requiresHarnessApply`), pelo caminho do Harness que já existe.
- Rejeitar uma implementação **não** altera instrução global; só gera lição proposta.

## 7. Persistência

Gravação atômica (arquivo temporário e renomeação) sob o mesmo bloqueio por projeto do EP-7. Uma decisão é gravada como `recorded`
**antes** de reabrir qualquer passo e vira `applied` depois: se o aplicativo cair no meio, a próxima chamada com o mesmo conteúdo
**retoma** a aplicação em vez de repetir ou perder. Repetir a mesma decisão (mesma chave de conteúdo, sem artefato novo desde a
última) devolve `created: false` e não duplica nada. O id da decisão inclui a iteração, para o mesmo texto em ciclos diferentes não
colidir. Lições são gravadas em `projects/<id>/learning/`.

## 8. O que **não** está provado

- **Nenhum agente real, Jira real ou GitHub real.** Tudo foi testado com disco e git reais, a avaliação final real (EP-6) e eventos
  construídos à mão para os casos de causa.
- **O canal de quem decide é verificado, com limite.** A lacuna "o motor não autentica `actor`" foi fechada por canal e credencial por
  sessão ([actor-authentication.md](actor-authentication.md)): um agente que sobe o próprio motor sem a credencial é tratado como agente
  e recusado. **Resta:** um processo do mesmo usuário que sobe um motor próprio e apresenta a própria credencial, ou edita os arquivos
  de dados, não é barrado pelo motor; a defesa nesse caso é o sistema operacional e o isolamento do agente, além de ele não ter
  caminho até estes métodos (§6).
- **O eval prova ausência de regressão entre duas leituras do mesmo eval, não que a lição ajudou.** O eval do Harness lê o diário de
  validações já executado e **não roda** o `Validate` por conta própria; o teste com eval real executa duas validações reais pelo
  serviço do Harness e a leitura do diário comprova `no_regression`. O eval de busca foi exercitado com índice **simulado**, não
  com um índice de projeto real.
- **A camada `engineering_lesson` não tem eval** e por isso nunca passa de `evaluated`. Criar um eval para ela é trabalho futuro.
- **A causa é uma hipótese por regra**, escrita a partir da avaliação e do estado da tarefa: não lê o código nem o ticket, e não foi
  calibrada com tarefas reais. A análise por modelo é ponto de extensão, desligado, e não existe.
- **O histórico é próprio** (arquivo da iteração), não o log de auditoria global.
- **A promoção na camada de agente/configuração/Harness só registra a decisão.** Nada foi aplicado por ela.
- **A tela não foi vista no aplicativo real**; foi provada com Vitest e as fixtures do motor.
- Fora do escopo: operações Git no provedor (EP-12), várias tarefas, interpretação de anexos, escrita no Jira e aprendizado que muda
  modelo ou pesos.

## 9. Onde está

| O quê | Onde |
| --- | --- |
| Decisões, análise, regras | `runtime/Mariliz.Application/Iteration/` e `runtime/Mariliz.Infrastructure/Pipeline/FileIterationStore.cs` |
| Lições, eval, promoção | `runtime/Mariliz.Application/Learning/` e `runtime/Mariliz.Infrastructure/Learning/FileLessonStore.cs` |
| Protocolo | `IterationRequestHandler.cs`, `LearningRequestHandler.cs`; métodos em `ProtocolMethods.cs` |
| Fixtures | `contracts/fixtures/golden/pipeline-decision-*.json`, `learning-lesson-*.json` |
| Schema e tela | `desktop/ui/src/shared/schema/delivery-decision.ts`, `desktop/ui/src/features/delivery-decision/` (montada em Execução) |
| Testes | `IterationServiceTests`, `LessonServiceTests`, `IterationContractTests` (motor); `delivery-decision-panel.test.tsx` (tela) |
