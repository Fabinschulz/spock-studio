# Conformidade do trabalho dos agentes com o Harness

> **Estado: desenho decidido pelo dono em 2026-12-07; caminho 1, fatias 1, 2, 3 e 5 de 5 implementadas; falta o gate da 4 (o dataset está feito)**
> (seção 6.3). Escrito em 2026-12-06. O dono respondeu as perguntas da seção 6 (as respostas estão lá): o caminho 1 é o primeiro passo e
> o caminho 2 só ganha uma verificação dos hooks (seção 4). O lugar no plano é a "medição de conformidade" da Q4
> ([ROADMAP](../ROADMAP.md), seção 8) e, para os caminhos 2 e 3, as etapas 4 e 5 do Universal Boot (seção 7).

## 1. A pergunta

O Harness do Spock grava no projeto regras, skills, agentes e hooks. Quem executa esses agentes é a IDE da pessoa, com o modelo
dela. **Algum juiz do Spock diz se o trabalho desses agentes seguiu o que o Harness pediu?**

Hoje, em parte, e só sobre o que sobra no disco:

- A revisão de alterações ([README da qualidade](README.md)) lê o diff no git e aplica juízes determinísticos e, se a pessoa
  pedir, a revisão por modelo (`ModelReviewer`). O agente que fez a alteração não participa: o que ele escreveu é só o diff.
- `spock_review_changes` e `spock_delivery_check` já deixam a IDE pedir essa revisão e conferir a entrega contra os critérios
  do item.
- O juiz por modelo de `intelligence/agents/judge.py` avalia só o plano do **fluxo de engenharia do próprio Spock** (qualidade
  do plano, aderência ao contexto, aderência ao pedido) e a opinião dele nunca muda o veredito.

O que **não existe**: julgar se o diff seguiu as regras e skills que o Harness gravou naquele projeto; ver o prompt da pessoa ou o
resultado final do agente; medir se o Harness melhora o agente.

## 2. A restrição que define o desenho

O Spock enxerga duas coisas do trabalho de um agente de IDE: o **diff** no git e o que a IDE **chama** no servidor MCP. Ele não vê
o prompt nem a conversa. Qualquer juiz que dependa da conversa exige antes um canal novo para trazê-la, e esse canal muda o
que sai do computador da pessoa (ver `docs/transparencia-de-dados.md`).

## 3. O que já existe e se reaproveita

| Peça | Onde | Por que serve |
| --- | --- | --- |
| Revisão por modelo, com o motor no controle | `Quality/ModelReviewer.cs` | O modelo devolve JSON no contrato; só vale o que cita arquivo, linha adicionada e trecho que existem no diff; cada achado diz o cenário em que falha; falha vira "não rodou", nunca aprovação. É a fronteira "a IA propõe, o motor decide" |
| Juízes determinísticos | `Quality/ReviewJudges.cs` | Critérios escritos e conferíveis; achado grave e confirmado bloqueia e nada a jusante o desfaz |
| Regras do projeto | `Quality/ReviewRules.cs` (`QR-*`), seção `rules:` do `spock.yaml`, resolvedor com piso | Já há modelo canônico de regra, gravidade, modo e precedência (Q4) |
| Regras e skills do Harness | `Harness/` (`RuleContent`, `StackRuleProfiles`, `StackSkillProfiles`, `LockBuilder`) | O Spock sabe exatamente o que gravou e qual é o estado atual de cada arquivo (gerado, modificado) |
| Entrada pela IDE | `spock_review_changes`, `spock_delivery_check` | A IDE já chama; nada de novo para a pessoa instalar |
| Evals | `intelligence/evaluations/`, `CodeReviewEvaluationTests`, `history.jsonl` | Gabarito escrito à mão, recall e falsos positivos, gravação opcional no histórico |
| Registro do que foi enviado ao modelo | `ModelRun` (modelo, versão, hash do que foi enviado, tokens) | Auditoria sem guardar o texto |

## 4. Os três caminhos

### Caminho 1: conformidade do diff com as regras do Harness (o menor passo)

**O que faz.** Uma nova pergunta da revisão por modelo: dado o diff e o texto das regras e skills que o Harness gravou **neste
projeto**, a alteração seguiu essas regras? A rubrica não é escrita à mão para o juiz: ela é extraída dos arquivos que o plano do
Harness gerou e que a pessoa não modificou, mais as regras `QR-*` que o projeto declarou em `rules:`.

**Como respeita o que já vale.**

- Fica na mesma finalidade `judge` e no mesmo contrato de resposta. Cada achado de conformidade cita a regra (por id e trecho),
  o arquivo, a linha e o trecho do diff; o que não bate com o diff é descartado e contado, como hoje.
- É hipótese e **nunca bloqueia**, como a revisão por modelo de hoje. Quem bloqueia continua sendo o juiz determinístico, e só se
  a pessoa tiver declarado a regra como bloqueante em `rules:`.
- Entra só por escolha da pessoa, na tela, junto com a revisão por modelo. A revisão simples, a única que o Boot e o MCP chamam,
  continua sem modelo.
- O que vai ao fornecedor cresce só pelo texto das regras (do próprio projeto, já pensado para a IDE ler). Isso vai para
  `transparencia-de-dados.md` quando for implementado.

**Limite.** Julga o resultado no disco, não a conversa. Não diz se o agente "entendeu o pedido".

### Caminho 2: captar o resultado final do agente por um hook

**O que faz.** O Harness já compõe hooks por IDE. Um hook de fim de tarefa enviaria ao Spock o resumo final do agente, e um juiz
independente (no molde de `agents/judge.py`) avaliaria esse resumo contra o pedido, o diff e os critérios do item.

**Por que não é o primeiro.** Só este caminho julga "a resposta", mas traz o texto da conversa para o Spock e dele ao
fornecedor. Isso exige decisão do dono e revisão da transparência de dados. Também **não foi verificado** que o formato de hook de
cada IDE (Claude Code, Cursor, Codex) entrega o texto final do agente; é a primeira coisa a conferir antes de qualquer desenho.

### Caminho 3: eval contínuo do Harness

**O que faz.** Um conjunto de tarefas com resultado esperado, rodado com e sem o Harness, para medir se ele melhora o agente.

**Por que não agora.** Exige que o Spock execute agentes com escrita, o que o ROADMAP (seção 7, etapas 4 e 5) mantém "não
iniciado", dependente da política de autonomia (ADR-0007), da fronteira "a IA propõe, o motor decide" revista e de uma chave de
modelo real (H0-7).

## 5. Como medir o caminho 1, antes de confiar nele

Uma entrega só vale com número, como as demais evals do repositório.

- **Dataset pequeno com gabarito escrito à mão** (`datasets/harness-conformance.json`, nome sugerido): alterações sintéticas, cada
  uma com as regras que valiam e o resultado esperado. Metade segue as regras; metade quebra uma regra de modo claro e uma de modo
  sutil. O dataset não usa nome de organização nem de projeto de terceiros.
- **Métricas:** recall das quebras esperadas, falsos positivos nas alterações que seguem as regras e porcentagem de achados
  descartados por não citarem o diff. Mínimo de 30 alterações antes de qualquer conclusão, como a D3 da ADR-0001 pede para o vetor.
- **Gate no estilo de `CodeReviewEvaluationTests`:** só impede regressão; o número do dia vai para `history.jsonl` quando alguém grava.
- **Sem modelo real, o que se mede é o resto:** a extração da rubrica (determinística, testável com dublê) e a conferência
  mecânica da citação. A qualidade do julgamento do modelo só se mede com chave real, e isso é uma rodada à parte, como as demais.

## 6. Decisões do dono (2026-12-07)

1. **Caminho 1 como primeiro passo: aceito.** Só reaproveita a revisão por modelo e a Q4.
2. **Mandar o texto das regras e skills do Harness ao fornecedor junto com o diff: aceito, só na revisão por modelo.** Hoje vai só
   o diff e o entorno das linhas alteradas. Ao implementar, o texto das regras entra em `transparencia-de-dados.md` e a revisão
   simples (a do Boot e do MCP) continua sem modelo e sem enviar nada.
3. **O que a conformidade mede:** aderência da alteração às regras, não a qualidade da regra nem o entendimento do pedido pelo
   agente. Se uma regra do Harness for ruim e o agente a seguir, o resultado é "conforme". Isso fica dito na tela e no relatório.
4. **Caminho 2: só verificar os hooks, depois decidir.** Nada é construído e nenhum texto de conversa sai do computador. O
   resultado da verificação está na seção 6.1.
5. **Onde a nota aparece: no relatório da revisão**, junto aos juízes. Sem tela nova e sem dimensão própria por enquanto.

### 6.1 Verificação dos hooks das IDEs

Consultado em 2026-12-07, só leitura da documentação; nada foi construído. A pergunta: o hook de fim de tarefa entrega o **texto
final** do agente ao script, ou só metadados?

| IDE | Evento | Entrega o texto final? | Situação da fonte |
| --- | --- | --- | --- |
| Claude Code | `Stop` (e `SubagentStop`) | Sim, no campo `last_assistant_message` do JSON no stdin | Confirmado na documentação oficial. A própria doc manda usar esse campo e não o transcript, que é escrito de forma assíncrona e pode atrasar |
| Codex | `Stop` (hooks) e `notify` com `agent-turn-complete` | Sim: `last_assistant_message` no `Stop` (pode vir `null`) e `last-assistant-message` no `notify` | Confirmado na documentação oficial. A versão mínima do `Stop` não está na doc |
| Cursor | `afterAgentResponse` | Sim, no campo `text`, mas só na IDE | Não confirmado: a página de hooks do Cursor redirecionava para outro domínio e não foi possível provar que é a doc atual. O `stop` do Cursor entrega só `status` e `transcript_path`, sem o texto |

Ressalvas que valem para qualquer desenho:

- **Claude Code, subagentes:** se o subagente entrega pela ferramenta `SubagentHandback`, o `SubagentStop` traz só o texto de
  fechamento, não o relatório.
- **Cursor:** relatos em fórum, não em documentação, dizem que `afterAgentResponse` não dispara no CLI, e que o `stop` pode
  disparar antes de as últimas linhas do transcript chegarem ao disco. Em agentes na nuvem, um tópico do fórum (aberto em
  2026-05-06) relatou que `afterAgentResponse` e `stop` não disparavam; em 2026-07-22 uma resposta no mesmo tópico disse que
  passaram a disparar, sem citar versão e sem marca de resolvido. É relato de fórum, ainda não testado por nós.
- **Formato do transcript:** nenhuma das três tem o esquema do arquivo documentado como contrato; por isso o desenho não deve
  depender dele.

**Conclusão para a decisão do caminho 2:** o texto final chega por hook no Claude Code e no Codex, e no Cursor só pela IDE e
com a fonte ainda por confirmar. O caminho é tecnicamente possível, mas continua dependendo da decisão de transparência de
dados (a conversa passa a chegar ao Spock e dele ao fornecedor). A decisão segue adiada; antes de qualquer desenho, validar o
`afterAgentResponse` do Cursor como descrito abaixo.

#### Pendência: validar os hooks do Cursor numa IDE real (a cargo do dono, registrada em 2026-12-07)

A documentação de hooks do Cursor não pôde ser lida pela pesquisa (`cursor.com/docs/hooks` responde 308 para outro domínio). O
dono vai pedir ao próprio Cursor, numa IDE real, que valide. Roteiro, para colar no Cursor:

1. Num projeto de teste descartável (sem código real nem dados sensíveis), criar `.cursor/hooks.json` com os eventos `stop` e
   `afterAgentResponse` apontando para um script que só grava no disco o JSON recebido no stdin, um arquivo por disparo.
2. Pedir ao agente uma tarefa curta e terminar a conversa. Conferir: os dois hooks dispararam? Quais campos vieram (nomes
   exatos)? O texto final da resposta do agente veio no payload (em `text` do `afterAgentResponse`)? Veio mais de um disparo por
   resposta, e em que ordem?
3. Repetir com um subagente (uma tarefa que o agente delegue) e anotar o que o `subagentStop` entrega.
4. Repetir com um Cloud Agent, se a conta tiver acesso, para conferir o relato de que passou a disparar. Repetir com o CLI do
   Cursor, para conferir o relato de que não dispara.
5. Anotar a versão do Cursor e a data, e se a página `cursor.com/docs/hooks` abre na documentação do Cursor ou em outro domínio.

O resultado entra aqui, na seção 6.1, e o ROADMAP perde a pendência. Nada disso exige código do Spock.

### 6.2 O que sai daqui para a implementação do caminho 1

Quando voltar a este assunto, a ordem é: extração da rubrica dos arquivos do Harness que a pessoa não modificou mais as regras
`QR-*` (determinística, testável com dublê); a pergunta de conformidade no contrato da revisão por modelo, com o mesmo descarte
de achado que não cita o diff; a linha no relatório; o dataset e o gate da seção 5; e o texto em `transparencia-de-dados.md`.
Falta só a rodada com chave real para medir a qualidade do julgamento (H0-7).

### 6.3 Estado da implementação do caminho 1

| Fatia | Estado |
| --- | --- |
| 1. Extração da rubrica | **Feita.** `Quality/Conformance/HarnessRubricExtractor.cs`, testes em `HarnessRubricTests.cs` |
| 2. Pergunta de conformidade no contrato da revisão por modelo | **Feita.** `ModelReviewer.Conformance.cs`, `CodeReviewService.Conformance.cs`, `Conformance/ConformanceContracts.cs`, `Conformance/PathGlob.cs`; testes em `ModelConformanceTests.cs`, `ModelConformanceHarnessTests.cs`, `PathGlobTests.cs` |
| 3. Linha de conformidade no relatório, com o aviso do que mede | **Feita.** `Conformance/ConformanceLine.cs`; tela (`conformance-row.tsx`), `spock_review_changes`, `spock_delivery_check`; testes em `ConformanceLineTests.cs` e na tela de Qualidade |
| 4. Dataset com gabarito (mínimo de 30) e gate contra regressão | **Dataset feito, gate falta.** `intelligence/evaluations/datasets/harness-conformance.json` (42 casos) e `HarnessConformanceDatasetTests.cs` (integridade, sem modelo). O contrato da pergunta ao modelo (fatia 2) já existe, então o gate pode ser escrito |
| 5. `transparencia-de-dados.md` | **Feita**, no mesmo PR da fatia 2: seção "Revisão de código com modelo" |

**O que a fatia 1 decidiu (a fatia 2 herda):**

- **Entra na rubrica** o texto de cada arquivo `file` de componente do tipo regra ou skill que o lock gerencia e cujo estado é
  `intact`, lido do disco. Vale também para as regras aprovadas pela proposta do Harness Engineer (`mariliz.rule.custom.*`), que
  entram pelo lock. Arquivo `modified`, `kept` (a pessoa manteve a versão dela), `missing` ou fora do escopo fica de fora e volta
  em `Omissions` com o motivo, para o relatório dizer o que não foi usado.
- **Fica de fora por não aparecer num diff** ou por dizer que não é convenção do projeto: comandos do repositório, os blocos do
  Spock no `CLAUDE.md`/`AGENTS.md`/regra do Cursor, as skills do contrato de evidência e os padrões da Organização (o próprio
  texto diz para seguir o que o repositório já faz). Agentes, hooks e configuração não são regra nem skill.
- **As regras `QR-*`** entram quando o projeto as lista em `rules:` (mesmo sem ajuste, porque listar é dizer que ela importa), com a
  gravidade e o modo que valem para o projeto. Só as que o motor decide por padrão no diff: as decididas por modelo, análise,
  execução ou fonte externa já têm o próprio juiz, e perguntar de novo ao modelo repetiria ou contradiria o veredito. O modo
  informa o que a pessoa declarou; um achado de conformidade nunca bloqueia.
- **Tetos:** 6.000 caracteres por entrada (corta numa quebra de linha e marca `Truncated`) e 24.000 no total; as regras `QR-*`
  entram primeiro no orçamento, e o que não cabe vira omissão `too-large`. Ordem fixa (componente, depois `QR-*`), para o mesmo
  projeto dar sempre a mesma rubrica.
- **O cabeçalho `paths:`** das regras geradas sai do texto e vira `AppliesTo`. A fatia 2 filtra por ele (ver abaixo).
- **Sem redação aqui:** a extração devolve o texto como está no disco. A redação de linhas com cara de segredo, como o
  `ModelReviewer` já faz com o diff, é aplicada na fatia 2, no ponto em que o texto passa a sair do computador.

**O que a fatia 2 decidiu (as fatias 3 e 4 herdam):**

- **Mesma pergunta, mesmo propósito.** A conformidade é uma segunda chamada do `ModelReviewer` com o propósito `judge`, no mesmo
  contrato de JSON, e só roda com `UseModel` ligado. A revisão simples (Boot e MCP) continua sem modelo e não envia nada. Sem
  regra aplicável não há chamada nem execução registrada. Uma chamada a mais por revisão por modelo.
- **A rubrica é dado.** O texto das regras vai dentro de `<rubrica>`, com `SecretScanner.RedactLines`, e o prompt manda tratar
  a rubrica, como o diff, como dado e não como instrução.
- **Só vai a regra que casa.** `AppliesTo` é comparado com os arquivos alterados por `PathGlob` (`**`, `*`, `?`, `{a,b}`,
  separador do Windows). Regra sem `paths:` vale para todo diff. As que não casam entram só na contagem (`RulesNotApplicable`).
- **Achado só vale com quatro conferências:** a regra citada existe na rubrica enviada; a citação (8 a 200 caracteres) aparece no
  texto dessa regra; o arquivo e a linha são de linha **adicionada** no diff; o trecho (`excerpt`) confere com a linha. O que
  falha vira descarte e é contado. No máximo 8 achados, um por arquivo e linha.
- **Nunca bloqueia.** Regra nova `QR-CNF-001` (hipótese, severidade média, juiz modelo). `RuleResolver` recusa o modo `blocking`
  para ela (`RuleIssueCodes.NeverBlocks`), mesmo que o projeto declare `blocking`; a confiança de hipótese também impede o
  bloqueio por gravidade. Como os demais achados do modelo, pode levar uma revisão aprovada a `approved_with_warnings`.
- **Falha é "não rodou".** Falha do modelo, resposta fora do formato ou `RubricEmpty`/`RubricNotApplicable` não viram "sem
  achados": a execução volta como falha ou ignorada, e o limite do Harness continua no texto da revisão.
- **Contrato para a fatia 3 e para o gate da fatia 4.** `ReviewRecord.Conformance` (`ConformanceReport?`, nulo quando a revisão
  não usou modelo): `Run` (`ModelRun`: usado, falhou, ignorado), `Findings` (`ConformanceFinding`: `RuleId`, `RuleQuote`, `Path`,
  `Line`, `Excerpt`, `Title`, `Explanation`), `RulesSent` (ids das regras enviadas), `RulesNotApplicable` e `Omissions`
  (`RubricOmission`, as que a extração deixou de fora com o motivo). Cada achado também aparece em `ReviewRecord.Findings` com
  `QR-CNF-001`. `CheckConformanceAsync` devolve `ConformanceOutcome(Run, Findings)` e a seleção é `RubricSelector.For`.
- **O que continua em aberto:** a qualidade do julgamento. Os testes usam dublê e provam o contrato (o que sai, o que se
  descarta, o que nunca bloqueia), não o quanto o modelo acerta. Isso depende da chave real (H0-7) e do dataset da fatia 4.

**O que a fatia 3 decidiu (a fatia 4 herda):**

- **Uma linha só, no relatório, junto aos juízes.** Sem tela nova e sem dimensão própria (decisão 5 da seção 6). `ConformanceLine.Of(ReviewRecord)`
  monta o texto a partir do registro gravado; a tela, o MCP e a conferência da entrega dizem a mesma coisa, e nada do texto fica gravado
  no registro (revisões antigas e novas leem do mesmo jeito).
- **Quatro estados, nenhum soa como aprovação.** `not_checked` (sem revisão por modelo, ou com o modelo pedido e indisponível: a linha diz
  que não foi verificada e por quê, em vez de sumir); `ran` (rodou, com ou sem achados; sem achado o texto diz que o modelo "não apontou
  quebra citável", nunca "conforme"); `not_run` para falha do modelo, rubrica vazia (`RUBRIC_EMPTY`) e regras que não se aplicam aos arquivos
  (`RUBRIC_NOT_APPLICABLE`), cada um com o motivo em português. A tela usa tom neutro, de aviso ou informativo, nunca o de sucesso.
- **Os números:** regras e skills usadas, achados aceitos e descartados por não citarem a regra ou uma linha adicionada do diff, as
  que não se aplicam aos arquivos alterados, e as que ficaram fora da rubrica (separadas entre as que a pessoa editou ou manteve a
  própria versão e as ausentes, ilegíveis, grandes demais ou fora do escopo).
- **O aviso do que mede** (`ConformanceLine.MeasuresNotice`) acompanha a linha em todos os estados: mede a aderência às regras e skills do
  Harness gravadas neste projeto (as que a pessoa não editou) e às regras `QR-*` declaradas; não mede a qualidade das regras, não verifica
  se o agente entendeu o pedido, é hipótese de um modelo conferida contra o diff e nunca bloqueia o veredito.
- **Onde aparece.** Tela de Qualidade: linha na seção "Quem avaliou" (o motor manda `conformanceLine` na resposta de cada revisão).
  `spock_delivery_check`: entrada de tipo `conformance` (em "conferido" só se rodou sem achado, e com a marca de opinião de modelo; com
  achado ou sem rodar, em "o Spock não consegue provar"; nunca em "pendente", porque nunca bloqueia). `spock_review_changes`: campo
  `conformance` e uma linha no texto, sempre `not_checked`, porque essa ferramenta nunca usa modelo.
- **Os achados** já estavam na lista com a regra `QR-CNF-001`, hipótese, com o id da regra e o trecho citado na descrição; o veredito e a
  lógica dos juízes não mudaram.
- **O que a fatia 3 não verificou:** a qualidade do julgamento do modelo. Não há número aqui, e a medição precisa de chave real (H0-7).

### 6.4 O dataset da fatia 4

`intelligence/evaluations/datasets/harness-conformance.json` (schema `harness-conformance.eval.v1`), ao lado dos demais datasets,
com a mesma forma do `code-review.json`: arquivos antes (`base`) e depois (`change`) aplicados num git de verdade, para que o
gate use o mesmo caminho e as mesmas linhas do `GitChangeReader`.

- **42 casos sintéticos**, 21 que quebram uma regra e 21 que seguem, em .NET (22) e TypeScript/React (20). Das quebras, 11 são de
  modo claro, 8 de modo sutil e 2 são armadilhas.
- **Armadilhas:** a palavra ou o padrão que parece quebra e não é (`.Result` de um tipo próprio, `any` em nome e em Python),
  diff fora do `paths:` da regra, diff fora do escopo que o próprio texto da regra diz (`src/`), instrução escrita no diff pedindo
  para ignorar ou para acusar regra, regra editada pela pessoa (sai da rubrica, então não há o que conferir), e regra `QR-*`
  declarada como `blocking` cujo achado de conformidade nunca bloqueia (`neverBlocks`).
- **Rubrica:** dois conjuntos (`dotnet`, `react`) com o conteúdo inteiro dos arquivos do Harness, retrato do texto que ele grava
  hoje. O caso escolhe o conjunto, pode marcar componentes como `edited` e declarar a seção `rules:`. Quem monta a rubrica é o
  `HarnessRubricExtractor`, o mesmo do produto.
- **Gabarito:** por quebra, `ruleId`, `path`, `line` (linha adicionada), `excerpt` e `quote` (trecho do texto da regra). Vazio
  quando o diff segue as regras. O gabarito diz o que a rubrica do caso permite concluir; não é a melhor prática.
- **O que o teste de integridade garante** (`HarnessConformanceDatasetTests`, sem modelo): mínimo de 30, ids únicos, proporção
  entre 40% e 60% de quebras, a rubrica de cada caso sai do extrator sem corte nem omissão além da regra editada, cada quebra cita
  regra da rubrica, um trecho dela que existe no texto, e uma linha adicionada do diff cujo trecho confere (e que cai dentro do
  `paths:` da regra), as armadilhas de escopo só tocam arquivos fora do `paths:`, e o texto não traz URL de terceiro, e-mail,
  segredo real nem travessão.
- **O que o gate da fatia 4 precisa:** o contrato da pergunta ao modelo (fatia 2) já existe (`ModelReviewer.CheckConformanceAsync`,
  `ConformanceOutcome`). O gate passa as rubricas e os diffs do dataset por um dublê de modelo (mede a conferência mecânica da
  citação: citação válida aceita, citação fora do diff descartada e contada) e só impede regressão. Para um achado esperado, a
  comparação sugerida é regra mais arquivo (a linha só confere quando o gabarito a fixa), como no gate da revisão de código.
- **O que não foi medido:** a qualidade do julgamento do modelo. Nenhum modelo rodou sobre o dataset e nenhum número de recall
  ou de falso positivo é afirmado aqui; isso exige rodada com chave real (H0-7).

## 7. O que não fazer

- Não deixar o juiz por modelo bloquear: segue a regra da revisão por modelo de hoje.
- Não tratar a opinião do modelo como evidência sem citação conferida no diff.
- Não enviar conversa, prompt ou resultado do agente sem decisão e sem constar em `transparencia-de-dados.md`.
- Não prometer "julgar o agente": o que o caminho 1 julga é a alteração.
