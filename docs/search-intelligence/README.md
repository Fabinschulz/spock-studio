# Search Intelligence

Tornar visível como o Spock encontra, classifica e devolve o que acha no projeto: o que foi pesquisado, de onde veio cada
resultado, em que posição ficou e por quê. Com números que o mecanismo produz de fato, não percentuais para enfeitar.

| Documento | O que tem |
| --- | --- |
| [AUDITORIA_DA_BUSCA.md](AUDITORIA_DA_BUSCA.md) | Como a busca funciona hoje, lido do código: fluxo, algoritmos, fórmulas, o que já é medido e os riscos de interpretação |
| [METRICAS.md](METRICAS.md) | O que cada número quer dizer, o modelo de instrumentação, as visualizações, os testes e as fases |
| [ADR-0014](../architecture/adr/0014-graficos-da-search-intelligence.md) | A biblioteca de gráficos (aceita) e o que a instalação mostrou |

## Situação (2026-12-08)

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
  passam por Zod (`desktop/ui/src/shared/schema/search-executions.ts`). Na fase 4 era tudo tabela e texto, sem dependência
  nova: os gráficos vieram na fase 5.
- **Fase 6 feita:** o bloco "Entenda as métricas" da área Busca explica similaridade, BM25, RRF, Recall@K, Precision@K,
  Hit Rate@K, MRR e NDCG@K (resumo à vista; fórmula, exemplo e o que o Spock faz abrem a pedido) e traz o glossário técnico
  de 18 termos. Cada métrica diz onde o número existe: em toda busca ou só com o gabarito do projeto (até a fase 8 os
  rótulos eram "só nos Evals do produto" e "não calculado"). Os termos
  busca lexical, BM25 e RRF entraram no glossário comum do aplicativo e aparecem com explicação na inspeção de uma busca. As
  constantes que o texto cita (`k = 60`, tetos, pesos) são comparadas, em teste, com as que o índice gravou no rastro.
- **Exemplo do Recall diferente do pedido:** a especificação dava "8 relevantes entre os 5 primeiros resultados", o que não
  cabe em 5 posições. O exemplo da tela usa 4 de 10 relevantes entre os 5 primeiros (Recall@5 = 0,4).
- **Lista de buscas (2026-12-14):** a tela pede todas as buscas guardadas de uma vez (`search.executions.list` aceita `limit`
  até 300, a retenção inteira) e mostra 25 por página, com filtro por desfecho, por origem e por texto da consulta. O filtro
  vale para todas as guardadas, não só para a página à vista; cada opção diz quantas buscas daria com os outros critérios em
  vigor; a página volta à primeira quando o filtro muda; busca sem texto guardado não casa com um texto, e a tela diz quantas
  são. O resumo e os gráficos continuam sendo os de todas as guardadas, com ou sem filtro. Filtro e página rodam no cliente
  (`domain/search-execution-list.ts`): sem `offset` nem filtro no motor, porque 300 linhas sem corpo de trecho cabem num
  pedido. Coberto por testes de contas e de componente com axe; o motor ganhou um teste do pedido de 300; não visto no
  aplicativo.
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
- **Fase 5 feita (2026-12-08):** os gráficos entraram na área Busca, cada um com o resumo em texto e a tabela dos mesmos
  números logo depois. No resumo: buscas por dia e tempo por dia (mediana e percentil 95), acima da tabela "Por dia"; dia
  sem busca aparece com zero buscas e sem ponto de tempo, e com um dia só a tela diz que não desenha. Na inspeção de uma
  busca: o funil de cada rodada, os resultados por canal, a composição da nota (parcelas que somam a nota final; resultado
  cujas parcelas não fecham fica fora do desenho, e a tela diz qual) e a curva de notas dos candidatos com o corte do
  limite. A biblioteca é a `@mui/x-charts` (DD-SI-2, [ADR-0014](../architecture/adr/0014-graficos-da-search-intelligence.md));
  o funil e os resultados por canal são HTML e CSS. A área Busca passou a ser carregada sob demanda, para a biblioteca não
  pesar no pacote inicial. Como cada gráfico foi definido está em [METRICAS.md §4](METRICAS.md).
- **Fase 5 vista no aplicativo:** build de desenvolvimento, motor e índice de verdade, projeto de teste (13 arquivos, 126
  trechos), 8 buscas reais: 5 pelo Mapa do projeto e 3 por uma IDE de teste falando MCP. Conferido: os gráficos da
  inspeção em busca de uma rodada e de duas, a nota de "um dia só", o teclado nos três tipos de gráfico (setas, dica e o
  texto anunciado), a redução de movimento, a janela de 900 x 700 sem rolagem horizontal e o axe sem violações nos dois
  tamanhos. Para ver os gráficos por dia, 8 cópias dessas buscas foram gravadas com datas de dias anteriores, só na pasta
  de dados de teste: o desenho foi visto com vários dias, mas esses dias não aconteceram.
- **Corrigido na fase 5, visto só no aplicativo:** o fio que separa os segmentos empilhados não aparecia (o seletor de
  classe escrito à mão não casava) e os rótulos do eixo de tempo saíam cortados.
- **Não visto no aplicativo:** os desfechos sem índice, falha e tudo retido, e as origens do pedido montado e do foco, que
  seguem cobertos só pelos testes de contrato; o aplicativo instalado (só o build de desenvolvimento, no Windows); os
  gráficos num leitor de tela de verdade (conferido o texto que a biblioteca expõe para ele, não a fala); a composição
  com resultado incluído pelo mapa e a com parcelas que não fecham, cobertas só por teste. O aplicativo só tem tema escuro.
- **Achado fora desta entrega, corrigido em 2026-12-08:** ao desistir de uma confirmação (`ConfirmGate`, usado em 9 telas),
  o foco do teclado caía no início da página em vez de voltar ao botão que a abriu. Agora o `ConfirmGate` devolve o foco a
  esse botão, ou ao primeiro habilitado dos que voltam; quando a ação desliga os botões, ele não move o foco e vale o
  tratamento de cada tela. A correção tem teste de componente e não foi vista no aplicativo.
- **Fase 8 feita (2026-12-08):** o bloco "Qualidade da busca" da área Busca mede a busca contra o gabarito que o time
  mantém em `.spock/search-evals.json`, no repositório do projeto (formato `rag.ide-questions.external.v1`, o mesmo dos
  Evals do repositório). O Spock só lê o arquivo, e ele fica fora do índice. Sem arquivo, ou com arquivo que não passa na
  conferência, não há número: a tela diz como criar o arquivo ou lista os problemas. Com gabarito, "Medir agora" roda cada
  pergunta pelo mesmo caminho de `search_project` (até 10 trechos, sem entrar no histórico de buscas nem na trilha de
  leitura do conhecimento compartilhado) e mostra Recall@5, Hit Rate@5 e MRR em cartões, cada um com o numerador e o
  denominador; as mesmas contas em K = 1, 3 e 5; Precision@K e NDCG@K binário numa tabela à parte, como piso; as perguntas
  sem documento, os vazamentos e a lista de cada pergunta. As médias aparecem como decimal de 0 a 1, sem percentual, e a
  tela diz quantas perguntas são e quanto cada uma pesa. Cada medição fica em `<dados>/projects/<id>/search-evals/` (as 20
  mais recentes, sem o texto das perguntas e sem corpo de trecho), com o hash do gabarito e a geração do índice; a tela
  avisa quando o gabarito de agora não é o da medição aberta. Os métodos são `search.evals.*`. A definição está em
  [METRICAS.md §2.5](METRICAS.md).
- **Fase 8 vista no aplicativo:** build de desenvolvimento (Windows), motor e índice de verdade, projeto de teste (13
  arquivos, 126 trechos) e um gabarito de 6 perguntas escrito para ele. Conferido: projeto sem gabarito, com o exemplo
  aberto; gabarito com 4 problemas; gabarito válido; três medições reais (Recall@5 0,833, Hit Rate@5 0,833 e MRR 0,750,
  refeitos à mão a partir da lista de cada pergunta); uma pergunta sem documento; um vazamento, depois de mudar o `reject`
  no arquivo; o aviso de gabarito mudado; abrir uma medição anterior e apagar as medições. Tudo pelo teclado, mais a janela
  de 900 x 700 e o axe sem violações nos dois tamanhos. No disco: as 6 buscas de cada medição não criaram registro no
  histórico de buscas, o arquivo da medição não tem o texto das perguntas, as medições apagadas saíram da pasta e o gabarito
  ficou como estava; atualizar o índice com o gabarito no projeto não mudou o índice (nenhum arquivo atualizado).
- **Corrigido na fase 8, visto só no aplicativo:** depois de "Medir agora" e de apagar, o foco do teclado caía no início da
  página, porque o botão fica desligado enquanto a ação roda. Agora vai para o título do resultado, volta ao botão se o
  motor recusar, e vai para o título "O que fica guardado da medição" depois de apagar. As duas tabelas por K rolavam sem
  acesso pelo teclado na janela larga (o axe apontou) e viraram regiões rotuladas. Em janela estreita os caminhos quebravam
  a cada poucas letras: as listas ganharam largura mínima e a tabela rola dentro da moldura.
- **Não visto no aplicativo (fase 8):** a recusa por projeto sem índice, a inteligência local indisponível, a busca que
  falha no meio e o índice que muda durante a medição, cobertos por teste do motor; a pasta `.mariliz/` do nome antigo;
  documento do motor, conhecimento compartilhado e trecho retido na lista (teste do motor e de contrato); a poda das 20
  medições; gabarito grande (o teto é de 200 perguntas, e o medido tinha 6); stacks no perfil do projeto (o projeto de teste
  não tinha, e a medição saiu "sem filtro de stack"); o aplicativo instalado e um leitor de tela de verdade.
- **Idioma do código (2026-12-08):** a busca é lexical e não traduz. Num projeto .NET real, com identificadores, nomes de
  arquivo e especificações em inglês e comentários e logs em português, as mesmas 9 perguntas do gabarito deram Recall@5 0,093
  em português e 0,648 em inglês. Ligar ou desligar o glossário pt-en e o canal de menção não mudou nada, e estender o
  glossário com palavras do projeto piorou (hit@5 de 0,222 para 0,111), porque os termos entram no fim da consulta e as
  palavras em português seguem casando com comentários e logs. O vetor já tinha sido medido sem ganho que se separe do acaso,
  e a decisão de não construí-lo continua. Esta entrega não muda ranking nem glossário: diz a quem busca em que idioma
  perguntar.
  - **A ponte do idioma (INT-12, 2026-12-11).** A busca continua sem traduzir, mas a pergunta em português ganhou um segundo caminho para o código em inglês: `query_expand.bridge` leva as palavras da pergunta a radicais em inglês (dicionário de vocabulário de software, sem termo de nenhum projeto), `index.vocabulary` confronta cada radical com o que o índice tem nos nomes (símbolos e títulos; o corpo dos trechos nunca entra, porque é onde estão os comentários e os logs em português) e o que sobra entra na segunda rodada da busca, a dos nomes de código (até 3 termos por radical, um de cada radical por vez, só a forma simples: `scheduler`, não `scheduleintervalinvalid`). A palavra que o projeto já tem em português nos nomes não passa pela ponte: sem esse corte, 13 das 42 perguntas de `ide_questions.py` mudaram de lugar e o Recall@5 foi de 0,603 para 0,550, porque o código passava à frente do documento em português que responde às perguntas de decisão, convenção e biblioteca. Medido: em projeto sintético de código em inglês e comentário e log em português, a pergunta em português acerta o primeiro lugar em 4 de 6 (0 sem a ponte) contra 5 de 6 em inglês, num conjunto escrito depois de congelar o dicionário e medido uma vez. No repositório do Spock (documentos e testes em português) a ponte quase não roda e nada mudou: o Recall@5 de `project_recall.py --heldout` ficou igual com e sem a ponte: 0,5 e 0,125 (português) contra 0,625 e 0,5 (inglês) no commit 4298f353, e 0,375 e 0,125 contra 0,75 e 0,5 no master seguinte (a base muda a cada commit). Limites: depende do dicionário (palavra sem radical, como "paciente" ou "remarcada", não tem ponte); não foi medida num projeto real; sem a intenção da pergunta (código ou documento) a busca não sabe quando a ponte ajuda, e levar essa intenção do `ContextEngine` à busca está pendente.
  - **Como o idioma é estimado** (`intelligence/knowledge/code_language.py`): contagem de palavras de dois dicionários
    pequenos (português e inglês, só palavras que existem nos dois idiomas com grafia diferente, como `pedido`/`order`) sobre
    os identificadores (a tabela de símbolos), os nomes de arquivo e os títulos dos documentos Markdown do índice. O corpo dos
    trechos não entra: comentário e texto de log em português não dizem em que idioma o código está. Testes, arquivos de
    teste e documentos virtuais (decisões, referências da Organização) ficam de fora. O vocabulário técnico que todo projeto
    usa (`service`, `controller`, `get`, `create`) e as palavras iguais nos dois idiomas (`total`, `status`) não votam, e as
    palavras de função (`the`, `de`, `para`) só valem em título de documento e na pergunta. O resultado é `en`, `pt` ou
    "não sei": com menos de 30 palavras classificadas (`insufficient`) ou sem um idioma com pelo menos 70% (`mixed`) a
    estimativa é "não sei". Não chama modelo nem rede.
  - **Onde fica guardado:** a tabela `index_meta` do próprio índice SQLite, refeita no fim de toda sincronização de arquivos
    que mudou o conjunto de documentos (e uma vez num índice que ainda não a tinha). Um índice anterior sem a estimativa a
    calcula na hora, sem gravar. A sincronização dos commits não mexe nela. O motor a lê pela pergunta `graph.op = language`
    do contrato `ai.knowledge.search.v1`; a busca por texto devolve também o campo `language` (`code`, `query`, `mismatch`).
  - **Onde aparece:** (1) `project_briefing`: a seção "Idioma do código", só quando o código está em inglês (o português é o
    idioma de quem pergunta no Spock), e o campo estruturado `codeLanguage` (`en`, `pt` ou nulo). (2) `search_project`: uma
    frase no fim da resposta e o campo `languageNote` quando a pergunta parece estar no outro idioma (nos dois sentidos), mesmo
    sem resultado, que é quando mais ajuda. A busca roda do mesmo jeito. (3) A busca no conteúdo do Mapa do projeto mostra o
    mesmo texto, vindo pronto do motor (`languageNote` em `engineering.knowledge.search`), como estado anunciado abaixo do
    contador, sem bloquear. (4) Os blocos gerados do `CLAUDE.md` e do `AGENTS.md` e a regra do Cursor ganharam uma linha
    fixa: se o resumo ou a busca disserem o idioma do código, perguntar nesse idioma, com os termos dos arquivos.
  - **A pergunta:** `code_language.detect_text` dá o idioma da pergunta por contagem das mesmas palavras mais as palavras de
    função; com menos de duas palavras de um idioma, ou com os dois quase empatados (um nome de classe, "pedido"), não há
    idioma e não há aviso.
  - **Limites:** a estimativa é de nomes, não de gosto: um projeto com nomes em inglês e documentação em português fica "en".
    Os dicionários são pequenos e de domínio comercial (pedido, cliente, fatura, estoque…): um domínio sem essas palavras
    tende a "não sei". Só português e inglês. O Harness **não** leva o idioma como dado do projeto: os blocos gerados são
    versionados no repositório e o plano deles não lê o índice, que mora fora do repositório; por isso a linha é fixa e o idioma
    chega pelas ferramentas. Mudar o texto dos blocos faz os projetos já configurados verem uma atualização do trecho do
    Spock no próximo plano. Não visto no aplicativo desktop; coberto por testes do motor (Python, e C# com o Python real) e de
    componente com axe.
- **Evolução entre medições (2026-12-14):** o bloco "Qualidade da busca" ganhou o gráfico "Evolução entre medições": Recall@K,
  Hit Rate@K e MRR, um ponto por medição do mesmo gabarito, mesmo limite e mesmo filtro de stack, com resumo em texto, o peso
  de uma pergunta e a tabela com a geração do índice. Definição em [METRICAS.md §4](METRICAS.md). Coberto por testes de
  contas e de componente com axe; não visto no aplicativo.
- **Fora desta entrega:** a medição só roda pela tela: não há comando de terminal nem ferramenta MCP para ela, e a medição
  não grava a versão do código da busca, só a geração do índice.
- **Decidido pelo dono:** DD-SI-1, em 2026-12-07: guardar o texto da consulta, com corte, remoção de segredos, retenção,
  apagar e opção de desligar. DD-SI-2, em 2026-12-08: MUI X Charts, versão comunitária. DD-SI-3, em 2026-12-08: o gabarito
  é um arquivo do repositório do projeto, que o Spock só lê; Recall@K, Hit Rate@K e MRR em destaque, Precision@K e NDCG@K
  numa tabela à parte, como piso. Não há decisão aberta.

## O que a auditoria achou de mais importante

1. A nota final é a soma do RRF (`k = 60`). O BM25 só decide a posição no canal lexical e não entra na nota.
2. O BM25 bruto do FTS5 é negativo, e menor é melhor. O Spock guarda o oposto, arredondado.
3. Nota e canal de cada resultado eram calculados e descartados antes de sair do Python, e nenhuma execução era registrada.
   As fases 3a e 3b mudaram isso.
4. O rótulo `fused` tem dois sentidos, e há duas escalas de nota final.
5. Recall@k, hit@k e MRR existiam só como Evals sobre corpora de avaliação, e Precision@K e NDCG não eram calculados. A
   fase 8 passou a medir os cinco contra o gabarito do projeto.
6. O rastro mostrou dois detalhes da normalização: a primeira palavra da frase, se curta, vira termo por causa da maiúscula
   (`Se`), e o desempate por cobertura casa pedaço de palavra. Estão na auditoria (§6, itens 13 e 14) e não foram mexidos.
