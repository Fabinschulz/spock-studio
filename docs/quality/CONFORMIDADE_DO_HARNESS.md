# Conformidade do trabalho dos agentes com o Harness

> **Estado: desenho, nada implementado, adiado.** Escrito em 2026-12-06 para voltar a este assunto em outro momento. Nenhum
> código, contrato, dataset ou teste mudou. Os três caminhos abaixo são propostas, não decisões do dono; as perguntas da seção 6
> continuam abertas. O lugar no plano é a "medição de conformidade" da Q4 ([ROADMAP](../ROADMAP.md), seção 8) e, para os
> caminhos 2 e 3, as etapas 4 e 5 do Universal Boot (seção 7).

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

## 6. Perguntas para o dono

1. **Aceitar o caminho 1 como primeiro passo?** Ele só reaproveita a revisão por modelo e a Q4.
2. **Mandar o texto das regras do Harness ao fornecedor** junto com o diff, na revisão por modelo, é aceitável? Hoje vai só o diff e
   o entorno das linhas alteradas.
3. **Conformidade mede o Harness ou o agente?** Se uma regra do Harness for ruim e o agente a seguir, o resultado é "conforme". O
   desenho mede aderência, não qualidade da regra.
4. **O caminho 2 interessa?** Se sim, a primeira tarefa é verificar o que o hook de cada IDE entrega, antes de qualquer decisão.
5. **Onde a nota aparece:** no relatório da revisão (junto aos juízes), numa dimensão própria "Conformidade com o Harness", ou nas
   duas?

## 7. O que não fazer

- Não deixar o juiz por modelo bloquear: segue a regra da revisão por modelo de hoje.
- Não tratar a opinião do modelo como evidência sem citação conferida no diff.
- Não enviar conversa, prompt ou resultado do agente sem decisão e sem constar em `transparencia-de-dados.md`.
- Não prometer "julgar o agente": o que o caminho 1 julga é a alteração.
