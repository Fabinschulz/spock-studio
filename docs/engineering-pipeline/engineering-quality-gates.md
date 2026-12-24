# Avaliação final da entrega: indicadores e gates (EP-6)

> **Estado: implementado no motor (2026-12-12), testado com git e revisão reais e com insumos sintéticos; sem tela, nunca
> calibrado contra tarefas reais.** Os números são uma **estimativa derivada de regras escritas**, cada uma com versão. Não têm
> precisão estatística e não dizem a chance de a entrega estar certa.

A avaliação final responde, ao fim do ciclo tarefa→PR, "o que se sabe sobre esta entrega, e o que impede concluí-la sozinho?".
Ela **não tem modelo**: lê a revisão da Qualidade que já foi gravada, as decisões da pessoa sobre os achados, os critérios, o
plano e o diff, e aplica regras. Os mesmos insumos dão o mesmo resultado, qualquer que seja a ordem das listas (há teste que
embaralha as listas e compara o JSON byte a byte).

Onde está:

| O quê | Onde |
| --- | --- |
| Função pura (`DeliveryEvaluator.Evaluate`) | `runtime/Mariliz.Application/Quality/Delivery/` |
| Montagem dos insumos (git e revisão gravada, só leitura) | `DeliveryEvaluationService` na mesma pasta |
| Método do protocolo | `quality.delivery.evaluate` (fixture `contracts/fixtures/golden/quality-delivery-evaluation.json`, schema do cliente em `desktop/ui/src/shared/schema/quality-delivery.ts`) |
| Resumo para o agente da IDE | campo **opcional** `evaluation` do retorno de `spock_delivery_check` (a ferramenta continua só de leitura e o contrato antigo continua válido) |

## 1. O que o produto não é

- **Não há nota única.** Cada indicador é separado. O que o Spock não consegue medir aparece como `not_measurable`, com o
  motivo, e nunca como zero. A mesma regra do [painel da revisão](../quality/PAINEL_DA_REVISAO.md) (§3): sem Quality Score.
- **Não bloqueia PR nem merge.** `blocked` impede a **conclusão automática da tarefa** pelo Spock. Impedir o merge ou o PR no
  provedor Git é outra entrega (EP-5 e EP-12) e este resultado não faz isso. Quem lê `blocked` como "o PR não pode ser
  mergeado" está lendo mais do que o produto promete.
- **Não lê significado.** Não há embedding, índice vetorial nem modelo neste caminho. Um critério em prosa que não cita código
  fica "sem evidência", mesmo que a alteração o atenda. Isso **subestima** a cobertura de propósito: o que o Spock não prova não conta.

## 2. Os insumos

| Insumo | De onde vem |
| --- | --- |
| Critérios de aceite, com origem `informed`, `backlog` ou `inferred` | Os informados no pedido valem sobre os da **história do backlog que o pedido cita** (`backlog`: `### US-NN` com `- [ ] critério` em `.spock/arquitetura/backlog.md`, lido da pasta autorizada do projeto, nunca da cópia da tarefa), sobre os inferidos do item (texto do Jira ou do GitHub, lido pelo leitor de critérios) e sobre os que a revisão recebeu. A história só entra quando o pedido a nomeia: `spock_delivery_check` aceita `story` com um id ou até 3 separados por vírgula (o brief de `spock_boot` e o pedido ao agente já os passam), e uma história que não está no backlog não vira critério, e a resposta diz isso. Sem nenhum, não há critério: o Spock não inventa requisito |
| Plano | Só o que o pedido traz: passos, cada um com os caminhos que toca (arquivo, pasta terminada em `/` ou padrão com `*` e `**`). O motor não inventa plano; passo sem caminho é `unmappable` |
| Revisão | A gravada pela Qualidade: achados, juízes, `treeId` e `contentId`, verificações do projeto, conferência de critérios por modelo se houve, e as decisões da pessoa (descartado, risco aceito) |
| Diff | Relido do git (só comandos de leitura). **Só entra se for o que a revisão leu**: pasta de trabalho igual (mesmo `treeId`), o mesmo conteúdo já commitado (mesmo `contentId`, ver abaixo), ou a mesma ponta de ramo ou de commit |
| Resultado dos testes | As verificações do projeto que a pessoa autorizou na revisão e que concluíram (`passed` ou `failed`) |

Frescor da revisão: `fresh`, `stale`, `unknown` ou `not_applicable` (revisão de commit, ou de ramo feita por motor que não guardava o `contentId`, que não se
comparam com a pasta de agora). `stale` força confiança baixa e tira o diff dos insumos.

**O commit não torna a revisão velha por si só; o conteúdo é que decide (2026-12-18).** O `treeId` leva o commit de partida e a pasta de trabalho, então a primeira
revisão do roteiro do agente (antes do commit) sempre parecia velha depois dele. A revisão passou a guardar também o `contentId`: o hash só do conteúdo alterado
(caminho, estado e linhas de cada arquivo, sem o commit; arquivo novo ainda não rastreado e arquivo adicionado no commit contam como o mesmo estado, e o fim de linha do Windows
não pesa). O frescor então confere, nesta ordem:

1. mesma pasta de trabalho (`treeId` igual): `fresh`, como sempre;
2. o HEAD andou: relê a pasta de trabalho **contra o commit em que a revisão partiu** (o que mudou desde ele, commitado ou não) e compara o `contentId`. Igual: `fresh`
   ("o conteúdo é o mesmo que a revisão leu"). Diferente (mudança real depois da revisão, arquivo a mais, linha trocada, ou ainda algo fora de commit): `stale`, com a mensagem
   de sempre. Se o commit de partida não existe mais (história reescrita), cai em `stale`, que é o lado seguro;
3. a revisão da **branch** (a de `spock_review_changes` com a pasta limpa, abaixo) vale enquanto o diff da branch contra a mesma base tiver o mesmo `contentId` e nada
   estiver fora de commit; commit só com outra mensagem (`--amend`) não a torna velha, uma alteração fora de commit ou um commit com conteúdo novo, sim.

`spock_review_changes` com a pasta **limpa** e commits na branch revisa o diff da branch contra a base (revisão `mode=branch`, mesmo veredito e mesmo formato): a base é a
informada em `base`, ou a registrada no ambiente da tarefa (`environment.json` ao lado da worktree), ou, na falta, `origin/HEAD`, `origin/develop`, `origin/master`,
`origin/main` e as locais. Com alteração não commitada nada muda: revisa só ela e ignora a base. Antes disto, a revisão depois do commit saía sem nada para ler
(`not_run`), e o agente que seguia o roteiro nunca liberava o `DG-002`.

## 3. Os sete indicadores

Todo indicador carrega **valor, método (texto estável, começa com `id/versão:`), fontes (ids e hashes), evidência e limites**.
A versão dos métodos (`delivery-eval/2`) vai na resposta: resultados só se comparam com a mesma versão.

### 3.1 Cobertura de requisitos (`requirements-coverage/2`)

Critérios com evidência ÷ critérios identificados. Um critério tem evidência quando:

1. a conferência de modelo **gravada na revisão** o deu como `met` com arquivo e linha do diff (`model-check`); ou
2. ele é de uma história do backlog e uma linha adicionada de um arquivo de teste cita a história e a posição dele, como
   `US-8 CA2` para a segunda caixa de aceite da US-8 (`test-change`). Comentário, `it.todo`, teste pulado e arquivo que não é de
   teste não contam. A resposta do `spock_delivery_check` diz, por história, quais posições faltam; ou
3. ele cita um caminho de arquivo, ou um nome entre crases, e esse arquivo foi alterado com linhas adicionadas, ou o nome aparece
   numa linha adicionada de produção (`added-line`) ou de teste (`test-change`).

Critérios repetidos (texto normalizado) contam uma vez. **Não mensurável** quando não há critérios, ou quando não há o diff
que a revisão leu e nenhuma conferência gravada serve de evidência (revisão velha, por exemplo): "0% coberto" seria um número
inventado.

Limites: achar o nome numa linha adicionada mostra que o código foi tocado, não que o critério foi atendido; a marca no nome do
teste é declaração de quem o escreveu (diz qual teste cobre o critério, não que ele o verifica). A pessoa confere, e o resultado
do teste é do gate de testes.

### 3.2 Aderência ao plano (`plan-adherence/1`)

Passos conferíveis com ao menos um arquivo alterado que casa com os caminhos do passo ÷ passos conferíveis. **Escopo extra** =
arquivo alterado que nenhum passo cobre. Arquivo gerado ou de terceiros não entra, e um arquivo de teste fica coberto quando o de
produção que ele corresponde (pelo nome) está num passo. Sem plano, ou sem passo conferível: não mensurável.

Limite: o plano vem de quem pede; o motor não o reconstrói a partir do brief nem do fluxo de trabalho (passos do brief não
declaram caminhos e ficariam `unmappable`).

### 3.3 Qualidade dos testes (`test-quality/1`)

Sinais, não nota:

- **execução**: `failed` se alguma verificação de teste concluída falhou, `passed` se alguma passou e nenhuma falhou,
  **`tests_not_observed`** se nenhuma concluiu. Sem execução observada o Spock não infere nada sobre a qualidade dos testes;
- arquivos de produção alterados com arquivo de teste correspondente (pelo nome, sem os marcadores de teste) também alterado ÷
  arquivos de produção alterados;
- arquivos de teste apagados e achados `QR-REG-001`, `QR-REG-002` e `QR-REG-003` (teste apagado, casos removidos, teste desligado).

Limite: um teste com o nome certo pode não exercitar o código; o par é uma regra de nome, não de cobertura de código.

### 3.4 Qualidade do código (`code-quality/1`)

Contagem dos achados da revisão por regra, por gravidade e por confiança, separando os **em aberto** dos **resolvidos** (resolvido =
descartado como falso positivo ou risco aceito pela pessoa, a mesma regra do motor). Junto, o estado de cada juiz da revisão.
Sem nota, sem média. Zero achados é ausência do que as regras procuram, não prova de que o código é bom.

### 3.5 Risco residual (`residual-risk/2`)

Uma **lista explícita**, não um número. Uma entrada para cada: achado bloqueante em aberto, achado que pede conferência em aberto,
critério sem evidência, juiz da revisão que não rodou, arquivo em escopo extra, revisão que não vale para a pasta de agora,
testes não observados ou que falharam, indicador não mensurável e, numa só entrada, os dependentes de código fora da alteração que o
mapa não liga a nenhum teste (lido do impacto que a revisão gravou; é fato do mapa, informa e não reprova nem entra em gate). Ordem fixa (tipo, depois referência). Lista vazia não é
aprovação: o que o Spock não olha (comportamento em produção, fluxo dos dados, desempenho) não aparece e não está em risco zero.

### 3.6 Confiança da avaliação (`evaluation-confidence/1`)

Quanto **esta avaliação** merece ser levada a sério. Não é a chance de a entrega estar certa. A regra, escrita:

1. nível inicial pelo número de indicadores mensuráveis entre cobertura, plano, testes e código: 4 = `high`, 3 = `medium`, 2 ou
   menos = `low`;
2. revisão `stale` força `low`;
3. frescor `unknown` baixa um nível;
4. critérios **inferidos** do texto do item (quando a cobertura foi calculada com eles) baixam um nível.

Nunca sobe além do nível inicial. A resposta lista cada fator e seu efeito. Observação honesta: `tests_not_observed` ainda conta
como "mensurável" aqui (o indicador mediu que não houve execução), então a confiança pode ser `high` sem nenhum teste ter
rodado; quem fecha esse buraco é o gate DG-004, não a confiança.

### 3.7 Similaridade semântica (`semantic-similarity/1`)

**`not_implemented`**, com o motivo: o produto não tem índice vetorial. A decisão registrada foi não construí-lo (PB-8: o ganho
medido sobre a busca lexical não se separou do acaso, com custo grande). Sem vetor, não há similaridade entre critério e
alteração, e texto parecido não vale como similaridade. Reabre só com um índice e uma medição que o justifique.

## 4. Os gates

Um gate mede um fato (atendido, falhou ou desconhecido) e o **modo** diz o que a falha faz:

| Modo | Falhou | Desconhecido (faltou insumo) |
| --- | --- | --- |
| `blocking` | `blocked` | `needs_input` |
| `warning` | `needs_input` | `needs_input` |
| `informative` | `passed` (só registra) | `passed` (só registra) |

Faltar o insumo **nunca** é aprovação: é `needs_input`. O resultado geral é `blocked` se algum gate bloqueou, `needs_input` se
algum pede uma pessoa, `passed` se todos passaram. `blocksAutomaticCompletion` é verdadeiro só em `blocked`.

| Gate | O que exige | Modo padrão | Piso (obrigatório) | Parâmetro |
| --- | --- | --- | --- | --- |
| `DG-001` | Há ao menos um critério de aceite | `warning` | não | |
| `DG-002` | A revisão vale para o código de agora (`fresh`) | `blocking` | **sim** | |
| `DG-003` | Nenhum achado bloqueante ou crítico em aberto | `blocking` | **sim** | |
| `DG-004` | Uma execução de testes foi observada e passou | `blocking` | **sim** | Fecha com a execução do próprio Spock: na revisão (verificação autorizada na tela) ou por `spock_run_checks`, para o código da pasta; o resultado que o agente relata não conta |
| `DG-005` | A cobertura alcança o mínimo | `warning` | não | `minCoverage` (0 a 1, padrão `1.0`) |
| `DG-006` | Nenhum arquivo fora do escopo do plano | `informative` | não | `maxExtraFiles` (padrão `0`) |
| `DG-007` | As telas foram conferidas num navegador (celular e computador, dois temas) e passaram | `blocking` | **sim** | Só vale quando a alteração mexe em tela e o projeto tem o script `check:visual`; fecha com a execução do Spock (`spock_run_checks` com `visual`, ou verificação autorizada na revisão) |

O padrão é conservador: só o que é fato (achado crítico, revisão velha, teste que falhou) bloqueia; o resto pede uma pessoa.
Todo resultado traz o **porquê** em texto: o indicador, o que foi observado, o limite e o efeito. Exemplo:

> `DG-002 (evaluation-confidence): a pasta de trabalho mudou depois da revisão; limite: revisão fresca. Fora do limite e o gate
> bloqueia: a conclusão automática não segue.`

### 4.1 Ajustando no `spock.yaml`

Seção `deliveryGates:`, no mesmo padrão de `rules:` (as regras `QR-*`), reaproveitando os mesmos modos:

```yaml
deliveryGates:
  - id: DG-005
    mode: blocking        # informative, warning ou blocking
    minCoverage: 0.8      # só DG-005, de 0 a 1
  - id: DG-006
    mode: warning
    maxExtraFiles: 3      # só DG-006
```

**O piso não cede.** O projeto pode endurecer qualquer gate, mas não afrouxar `DG-002`, `DG-003`, `DG-004` nem `DG-007`: um modo mais
fraco para eles é ignorado e a resposta traz um aviso (`mandatory-weakened`). Seção malformada nunca derruba a avaliação:
vira aviso em `policyIssues` e o valor recusado é ignorado. Códigos: `delivery-gates-section-invalid`, `missing-id`,
`unknown-gate`, `duplicate-gate`, `invalid-mode`, `mandatory-weakened`, `invalid-threshold`, `parameter-not-applicable`.
A resposta diz de onde veio a política (`engine` ou `project`).

## 5. O contrato

`quality.delivery.evaluate`, parâmetros:

```json
{
  "projectId": "…",
  "reviewId": "rev-…",                    // opcional: sem ele, vale a do item (se informado) ou a mais recente
  "item": { "integrationId": "…", "key": "APP-123" },
  "criteria": ["texto do critério"],     // opcional (informados); até 30
  "plan": { "source": "informed", "steps": [{ "id": "s1", "title": "…", "paths": ["src/"] }] }
}
```

O resultado é `{ "evaluation": … }` com `contract` (`quality.delivery.v1`), `methodVersion`, `reviewId`, `freshness`, `inputsHash`
(identifica os insumos), os sete indicadores, os gates, as opiniões de juízes extras (hoje sempre vazia, ver o
[documento de estratégia dos juízes](judge-evaluation-strategy.md)) e os limites. O método roda como lento (leitura do git).

Em `spock_delivery_check` o campo `evaluation` é um **resumo** (números, estados, o porquê de cada gate, sem o texto dos critérios
nem trechos de código); a avaliação completa fica no método do protocolo. Ali não há plano, então a aderência ao plano é
`not_measurable`, e o diff só entra se for o que a revisão leu.

## 6. O que foi provado e o que não foi

Provado (testes no repositório): cada indicador e gate com insumos sintéticos, incluindo sem critérios, sem plano, sem testes
observados, revisão velha e escopo extra; reprodutibilidade com as listas embaralhadas; o piso dos gates e a leitura do
`spock.yaml`; a montagem sobre **git de verdade e a revisão de verdade** (pasta de trabalho, ramo e commit; revisão que perde a validade
quando a pasta ou a ponta muda); o método do protocolo com fixture golden e o schema do cliente; o campo novo e opcional do
`spock_delivery_check`.

**Não provado:**

- nenhuma tarefa real de ponta a ponta (agente, Jira, GitHub): os indicadores nunca foram **calibrados** contra entregas
  reais, então não se sabe o quanto a cobertura "por regra" subestima ou o quanto o risco residual deixa passar;
- nenhuma tela consome o contrato (não há UI nesta entrega);
- o bloqueio de PR e de merge (EP-5 e EP-12).
