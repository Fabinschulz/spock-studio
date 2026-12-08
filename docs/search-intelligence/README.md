# Search Intelligence

Tornar visível como o Spock encontra, classifica e devolve o que acha no projeto: o que foi pesquisado, de onde veio cada
resultado, em que posição ficou e por quê. Com números que o mecanismo produz de fato, não percentuais para enfeitar.

| Documento | O que tem |
| --- | --- |
| [AUDITORIA_DA_BUSCA.md](AUDITORIA_DA_BUSCA.md) | Como a busca funciona hoje, lido do código: fluxo, algoritmos, fórmulas, o que já é medido e os riscos de interpretação |
| [METRICAS.md](METRICAS.md) | O que cada número quer dizer, o modelo de instrumentação, as visualizações, os testes e as fases |
| [ADR-0014](../architecture/adr/0014-graficos-da-search-intelligence.md) | A biblioteca de gráficos (proposta) |

## Situação (2026-12-07)

- **Fases 1 e 2 feitas:** auditoria e definição das métricas.
- **Fase 3a feita:** a busca devolve o rastro (`retrieval.search_traced`, campo `trace` na resposta). A ordem e a nota dos
  resultados não mudaram: a saída de 1.044 buscas dos conjuntos de avaliação ficou idêntica antes e depois.
- **Fase 3b feita:** o motor grava cada busca por texto em `<dados>/projects/<id>/search-executions/` (o pedido, a origem, o
  desfecho, os tempos, o que chegou e o rastro do índice, sem o corpo de nenhum trecho), guarda as 300 mais recentes por
  projeto e as devolve por `search.executions.*` e `search.preferences.*`. Os campos e as regras estão em
  [METRICAS.md §3.2 e §3.3](METRICAS.md).
- **Fase 4 feita:** a área "Busca" da tela Conhecimento (grupo Auditoria) lê o registro. Mostra o resumo com numerador e
  denominador, as tabelas por desfecho, por origem e por dia, a lista das buscas guardadas e a inspeção de uma busca: o
  pedido, os tempos, o caminho dos candidatos em cada rodada, os parâmetros do índice, os resultados e a composição da nota
  de cada um. Tem a opção de guardar o texto das consultas e o botão de apagar o histórico, com confirmação. As respostas
  passam por Zod (`desktop/ui/src/shared/schema/search-executions.ts`). É tudo tabela e texto: os gráficos são a fase 5.
  Nenhuma dependência foi instalada.
- **Fase 6 feita:** o bloco "Entenda as métricas" da área Busca explica similaridade, BM25, RRF, Recall@K, Precision@K,
  Hit Rate@K, MRR e NDCG@K (resumo à vista; fórmula, exemplo e o que o Spock faz abrem a pedido) e traz o glossário técnico
  de 18 termos. Cada métrica diz onde o número existe: em toda busca, só nos Evals do produto, ou não calculado. Os termos
  busca lexical, BM25 e RRF entraram no glossário comum do aplicativo e aparecem com explicação na inspeção de uma busca. As
  constantes que o texto cita (`k = 60`, tetos, pesos) são comparadas, em teste, com as que o índice gravou no rastro.
- **Exemplo do Recall diferente do pedido:** a especificação dava "8 relevantes entre os 5 primeiros resultados", o que não
  cabe em 5 posições. O exemplo da tela usa 4 de 10 relevantes entre os 5 primeiros (Recall@5 = 0,4).
- **Limites da tela de hoje:** a lista traz as 100 buscas mais recentes (o registro guarda até 300), sem filtro nem
  paginação.
- **Fase 7 (validação):** feita em 2026-12-07. A área Busca foi aberta no aplicativo desktop (build de desenvolvimento),
  com o motor e o índice de verdade, num projeto de teste montado para isso (13 arquivos, 126 trechos). Foram 16 buscas
  reais, pelo Mapa do projeto (busca no conteúdo) e por uma IDE de teste falando MCP (`search_project`). Conferido na tela,
  contra os arquivos do registro: estado vazio, resumo, lista, e a inspeção de busca entregue, com trecho retido (sem
  caminho), com trecho defasado, com segredo trocado pela marca, com duas rodadas e sem resultado. Também: abrir a inspeção
  pelo teclado, explicação dos termos, janela no tamanho mínimo (900 x 700, sem rolagem horizontal da página), axe sem
  violações nos dois tamanhos, desligar a guarda do texto (as buscas seguintes ficaram sem texto e sem termos no arquivo) e
  apagar o histórico (os arquivos saíram do disco e a preferência ficou).
- **Corrigido na fase 7:** no caminho dos candidatos, quem saiu aparecia com sinal de menos (`-3`), diferente do resto da
  tela e da legenda; agora é a contagem. O rótulo oculto da coluna de inspeção alargava a tela por fora da moldura da tabela
  em janela estreita. Depois de apagar o histórico o foco do teclado caía no início da página; agora fica no título "O que
  fica guardado".
- **Não visto no aplicativo:** os desfechos sem índice, falha e tudo retido, e as origens do pedido montado e do foco, que
  seguem cobertos só pelos testes de contrato; o aplicativo instalado (só o build de desenvolvimento, no Windows); os
  gráficos, que são a fase 5. O aplicativo só tem tema escuro.
- **Achado fora desta entrega:** ao desistir de uma confirmação (`ConfirmGate`, usado em 9 telas), o foco do teclado cai no
  início da página em vez de voltar ao botão que a abriu. Está nas pendências do [ROADMAP](../ROADMAP.md).
- **Decidido pelo dono:** DD-SI-1, em 2026-12-07: guardar o texto da consulta, com corte, remoção de segredos, retenção,
  apagar e opção de desligar.
- **Aguardando o dono:** DD-SI-2 (biblioteca de gráficos; libera a fase 5) e DD-SI-3 (Evals no projeto). Estão em
  [METRICAS.md §8](METRICAS.md).

## O que a auditoria achou de mais importante

1. A nota final é a soma do RRF (`k = 60`). O BM25 só decide a posição no canal lexical e não entra na nota.
2. O BM25 bruto do FTS5 é negativo, e menor é melhor. O Spock guarda o oposto, arredondado.
3. Nota e canal de cada resultado eram calculados e descartados antes de sair do Python, e nenhuma execução era registrada.
   As fases 3a e 3b mudaram isso.
4. O rótulo `fused` tem dois sentidos, e há duas escalas de nota final.
5. Recall@k, hit@k e MRR existem só como Evals sobre corpora de avaliação. Precision@K e NDCG não são calculados.
6. O rastro mostrou dois detalhes da normalização: a primeira palavra da frase, se curta, vira termo por causa da maiúscula
   (`Se`), e o desempate por cobertura casa pedaço de palavra. Estão na auditoria (§6, itens 13 e 14) e não foram mexidos.
