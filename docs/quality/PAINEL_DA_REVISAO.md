# Painel da revisão de código

> **Estado: implementado na tela Revisão de código (2026-12-10); visto em página de teste com dados de exemplo, não no app real.**

A tela deixou de ser um relatório em texto e virou um painel: o resultado e os indicadores no topo, gráficos, uma seção por
dimensão, a lista de achados com filtro e, sob demanda, os detalhes técnicos. O motor não mudou: nenhum contrato, regra de
veredito ou critério de aprovação foi alterado. Tudo o que o painel mostra sai de campos que o motor já devolvia.

O cálculo está em `desktop/ui/src/features/quality/domain/review-metrics.ts` (com testes ao lado). Os componentes só
apresentam; nenhuma conta é feita na tela.

## 1. O que conta como "verificação"

Uma verificação é um **juiz** da revisão (segurança, arquitetura, qualidade do código, regressão, requisitos, dependências,
revisão por modelo, verificações do projeto, vulnerabilidades das dependências quando pedida) mais, quando a pessoa as pediu,
cada **verificação do projeto** (comando) que rodou. O juiz da entrega (`final-delivery`) não entra: ele só resume os outros, e
contá-lo repetiria o veredito.

| Origem                  | Estado do motor                           | Estado no painel         |
| ----------------------- | ----------------------------------------- | ------------------------ |
| Juiz                    | `approved`                                | Aprovada                 |
| Juiz                    | `approved_with_warnings`                  | Aprovada com ressalvas   |
| Juiz                    | `rejected`                                | Reprovada                |
| Juiz                    | `inconclusive`                            | Inconclusiva             |
| Juiz                    | `not_run`                                 | Não executada            |
| Verificação do projeto  | `passed`                                  | Aprovada                 |
| Verificação do projeto  | `failed`                                  | Reprovada                |
| Verificação do projeto  | `blocked`, `timed_out`                    | Inconclusiva             |
| Verificação do projeto  | `not_run`, `cancelled`                    | Não executada            |

**Uma verificação que não rodou nunca é aprovada**: ela fica no total e fora da taxa de aprovação.

## 2. Fórmulas

| Indicador                  | Fórmula                                                                                   |
| -------------------------- | ----------------------------------------------------------------------------------------- |
| Verificações               | número de verificações (seção 1)                                                          |
| Aprovadas                  | aprovadas + aprovadas com ressalvas                                                       |
| Taxa de aprovação          | aprovadas ÷ verificações. Sem verificação, é "indisponível", não zero                     |
| Concluídas                 | (aprovadas + com ressalvas + reprovadas) ÷ verificações                                   |
| Sem resultado              | inconclusivas + não executadas                                                            |
| Críticos, Graves, Médios, Baixos | achados da revisão em cada gravidade (`findings[].severity`)                        |
| Problemas                  | `counts.confirmed + counts.needsCheck`. Recomendações (só informativas) não entram        |
| Recomendações em aberto    | achados informativos que não foram descartados nem tiveram o risco aceito                 |
| Bloqueiam / a conferir, em aberto | `status.openBlocking` e `status.openNeedsCheck`, como o motor calcula depois das decisões |
| Duração da revisão         | `finishedAt - createdAt`; "indisponível" se as datas não fecham                           |
| Corrigir primeiro          | achados em aberto, ordenados por (bloqueante, a conferir, informativo) e depois por gravidade; os três primeiros |

Um achado fica **resolvido** quando a pessoa o descarta como falso positivo ou aceita o risco (a mesma regra do motor). Confirmar
ou pedir correção não resolve.

## 3. O que não existe, de propósito

- **Quality Score.** O motor não tem metodologia de nota, e um número inventado pareceria aprovação. Não há nota geral nem
  nota por dimensão: vale o estado do juiz. Se o motor passar a definir uma, o painel passa a mostrá-la.
- **Tempo médio por categoria.** O motor só guarda o tempo da revisão inteira e o de cada verificação do projeto.
- **Estados "Em execução" e "Pendente" num relatório.** Existem enquanto a revisão roda (texto e esqueleto na tela); um relatório
  gravado já terminou.

## 4. Histórico e tendência

Duas revisões só se comparam quando olham para a mesma coisa:

- **alterações locais** com **alterações locais** do mesmo projeto;
- **branch** com a mesma branch contra a **mesma base**;
- **commit**: nunca. Um commit é um recorte único.

A "revisão anterior" é a comparável mais recente que veio antes da aberta. As setas dos indicadores (▲ a mais, ▼ a menos) e a
coluna "Contra a anterior" do histórico comparam **só** com ela. A **tendência** (Melhorando, Estável, Piorando) compara o total de
problemas das duas últimas revisões comparáveis, sem projetar nada. O gráfico de evolução só aparece com duas ou mais.
Sem revisão comparável, a tela diz isso e não desenha nada.

## 5. Acessibilidade

- Cada gráfico tem um resumo em texto no rótulo da figura e a mesma contagem numa tabela ("Ver em tabela"); as barras têm nome
  e número escritos, e a legenda das verificações diz cada contagem por extenso. A cor nunca é o único sinal.
- Os indicadores são botões (teclado, foco visível, `aria-pressed`) com dica de texto que explica a conta. Levam à seção que os
  detalha e movem o foco para ela; a rolagem é imediata, sem animação.
- Tendência vai em seta e em texto. Em alto contraste (`forced-colors`) as barras passam à cor do texto.
- O teste de acessibilidade (axe) cobre a tela aberta.
