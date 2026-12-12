# Estratégia de avaliação por juízes (EP-6)

> **Estado: documentada, não implementada.** A avaliação final da entrega ([indicadores e gates](engineering-quality-gates.md))
> não usa modelo. Este documento diz o que **conta como avaliação independente**, onde um juiz por modelo se encaixaria e o que
> falta decidir. A decisão de ligar um juiz por modelo é do dono (**DD-EP-5**) e **não foi tomada aqui**.

## 1. A regra de independência

Uma avaliação só vale como independente do agente que escreveu o código quando o que a produz **não compartilha a falha do
agente**. Por isso:

| Classe (`JudgeIndependence`) | Conta como independente? | Por quê |
| --- | --- | --- |
| `deterministic`: regra escrita que se confere (padrão no diff, contagem, caminho) | **Sim** | Dá o mesmo resultado para os mesmos insumos, não depende de quem escreveu o código e qualquer pessoa reproduz |
| `execution`: execução real (build, teste, verificação do projeto) com saída observada | **Sim** | O resultado vem do mundo, não de uma opinião; um teste que falha falha qualquer que seja o modelo |
| `model-other-provider`: modelo de outro provedor, com contexto próprio | **Não, ainda** | Diversidade ajuda, mas depende de DD-EP-5 (chave, custo, quais dados saem da máquina) e de medição; hoje não está decidido nem medido |
| `model-same-context`: **outro prompt, com o mesmo modelo e o mesmo contexto** | **Não** | Repete os mesmos pontos cegos: o modelo que errou ao escrever tende a errar do mesmo jeito ao revisar, e o contexto que o levou ao erro vai junto. Pedir "agora revise" a quem escreveu é uma segunda opinião do mesmo autor |

A função `JudgeIndependence.Counts(kind)` do motor codifica exatamente isto: só `deterministic` e `execution` contam. Nenhuma
opinião de juiz entra nos indicadores nem nos gates; ela é registrada ao lado (`opinions` na avaliação) para quem lê.

## 2. O que existe hoje

- **Regras determinísticas.** Os detectores `QR-*` da revisão, a contagem do indicador de qualidade, a conferência por caminho e
  nome da cobertura, o pareamento produção↔teste. É o que sustenta os indicadores.
- **Execução real.** As verificações do projeto que a pessoa autoriza na revisão (build, testes). É a única fonte do estado
  `passed`/`failed` dos testes; sem execução observada o estado é `tests_not_observed` e nada se infere.
- **Conferência de critérios por modelo, opcional, na tela Qualidade.** Se a pessoa a pediu, a revisão grava, por critério,
  `met`/`not_met` com arquivo e linha. A avaliação final **aproveita** isso como evidência (`model-check`), mas só com arquivo e
  linha do diff, e sem mudar a regra de que ela não roda modelo. Essa conferência é opinião de modelo: quem a lê deve saber
  disso (a evidência vem marcada com a base `model-check`).

## 3. O que **não** existe: o juiz por modelo no caminho do agente

O stub `ModelJudgeCheck` (item `EV-JUDGE-001` do catálogo de evals do Harness) **foi removido** da master por INT-18
(2026-12-12). A decisão do dono foi tirar o juiz por modelo do caminho do agente em vez de ligá-lo: ligar exigiria chave e custo
a cada revisão, e o próprio código já registrava que o juiz poderia ser o mesmo modelo do agente, sem independência. Esta
entrega **não recria esse stub**. Ligar um juiz independente (modelo diferente do que escreveu o código, com chave e custo aceitos
pelo dono) é uma **proposta nova**, não um resíduo da INT-18.

## 4. O ponto de extensão

O motor tem a interface `IDeliveryJudge` (`Id`, `Independence`, `Opine(inputs)`) e `DeliveryEvaluator.Evaluate` aceita uma lista
de juízes. Não há **nenhuma implementação** registrada no produto. Se um dia houver uma:

- a opinião volta em `evaluation.opinions` com a classe de independência declarada, o veredito e o motivo;
- **não entra** nos sete indicadores nem nos gates: um gate decidido por opinião de modelo não seria reproduzível, e a
  propriedade "mesmos insumos, mesmo resultado" é a base do resto;
- um juiz que se declara `model-same-context` aparece como opinião, mas `Counts` diz que não vale como independente, e a
  interface não deve esconder isso de quem lê;
- o teste do motor com um juiz de mentira prova que a opinião é registrada e que indicadores e gates ficam idênticos.

Ligar um juiz de verdade pede, no mínimo: o que sai da máquina (trechos do diff? critérios?), com qual consentimento; qual
chave e quem paga; como o contexto do juiz é montado para não herdar o do agente; e uma **medição** de que ele acrescenta algo
sobre as regras (a lição do PB-8: o vetor foi deixado de fora porque o ganho medido não se separou do acaso).

## 5. A decisão que fica com o dono (DD-EP-5)

Esta entrega **não decide**. O que cabe ao dono:

1. Ligar ou não um juiz por modelo no ciclo tarefa→PR.
2. Se ligar: modelo e provedor diferentes do agente (única forma de contar como mais que uma segunda opinião do mesmo autor), e
   quem arca com a chave e o custo.
3. O que pode sair da máquina para o juiz.

Até lá vale o desenho atual: regra e execução decidem; modelo, quando existir, opina ao lado.

## 6. Como isso entra nas outras entregas

O que é evidência de verdade, para os gates de quem consome a avaliação (EP-5 e EP-12 decidem o que bloqueia PR e merge):
achado determinístico em aberto, revisão velha, execução de testes que falhou. O que é opinião: tudo o que vier de modelo.
Misturar as duas num único "aprovado" é o que esta estratégia evita.
