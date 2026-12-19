# Métricas da Search Intelligence (fase 2)

> Define o que cada número quer dizer antes de qualquer tela existir. Parte do que está em
> [AUDITORIA_DA_BUSCA.md](AUDITORIA_DA_BUSCA.md). Regra geral: **número sem definição, unidade, escopo e origem não vai para a
> tela**, e o que o mecanismo não calcula não é mostrado.

## 1. Quatro famílias, que não se misturam

| Família | Pergunta | De onde vem | Estado |
| --- | --- | --- | --- |
| Telemetria operacional | Quanto se buscou, quanto demorou, quanto voltou vazio | Registro de cada execução | Pede instrumentação |
| Métricas de recuperação | Como esta consulta foi resolvida: canais, candidatos, posições, notas | Rastro que o Python devolve com a resposta | Pede instrumentação |
| Métricas de avaliação | A busca acha o que deveria achar | Evals com gabarito | Existe para corpora de avaliação; para o projeto, só quando o time escreve o gabarito (§2.5) |
| Experiência de uso | A pessoa usou o resultado | Não é coletado | Fica de fora (ver §5) |

## 2. Indicadores

Cada indicador traz nome, unidade, descrição, escopo e origem. "Execução" é uma chamada de busca que passou pelo motor.

### 2.1 Telemetria operacional

| Nome | Unidade | Descrição | Escopo | Origem |
| --- | --- | --- | --- | --- |
| Consultas executadas | execuções | Quantas buscas o motor atendeu | Projeto, no período escolhido, limitado ao que a retenção guarda | Registros de execução |
| Consultas por origem | execuções | A mesma contagem, separada por quem pediu (IDE, tela, Context Engine) | Idem | Campo de origem do registro |
| Tempo de execução | ms | Do pedido do motor à resposta já conferida. Mostrado por execução; no período, mediana e percentil 95 | Execução ou período | Relógio do motor |
| Tempo por etapa | ms | Expansão, canal lexical, canal de símbolos, fusão e pesos, mapa estrutural, conferência das regras | Execução | Relógio do Python e do motor |
| Consultas sem resultado | execuções e fração | Execuções que não entregaram nenhum trecho, separadas em "nada casou" e "casou, mas tudo foi retido" | Projeto, no período | Registros de execução |
| Execuções com falha | execuções | Busca que terminou em erro (consulta inválida, índice indisponível) | Projeto, no período | Registros de execução |

A fração de consultas sem resultado é a única razão desta família, e pode aparecer como percentual: é uma contagem dividida
por outra, com as duas visíveis.

### 2.2 Métricas de recuperação

| Nome | Unidade | Descrição | Escopo | Origem |
| --- | --- | --- | --- | --- |
| Documentos indexados | documentos | Arquivos e documentos do motor que o índice guarda | Projeto, agora | Índice (`documents`) |
| Trechos indexados | trechos | Partes em que os documentos foram cortados. É a unidade que a busca devolve | Projeto, agora | Índice (`chunks`) |
| Termos da consulta | termos | Os termos que sobraram depois da normalização, e os que o glossário acrescentou | Execução | Rastro |
| Canais consultados | lista | Quais canais rodaram: lexical, símbolos, mapa estrutural, e se houve a segunda rodada só com os nomes de código | Execução | Rastro |
| Candidatos por canal | trechos | Quantos trechos cada canal trouxe (teto de 50 por canal) | Execução | Rastro |
| Candidatos após a fusão | trechos | Trechos distintos depois de juntar os canais | Execução | Rastro |
| Incluídos pelo mapa | trechos | Pares de teste e arquivo testado que entraram sem ter casado | Execução | Rastro |
| Eliminados pelo filtro de stack | trechos | Candidatos de documento marcado para outra stack | Execução | Rastro |
| Eliminados pelo teto por arquivo | trechos | Candidatos que perderam a vez porque o arquivo já tinha 2 trechos | Execução | Rastro |
| Fora do limite | trechos | Candidatos válidos que ficaram depois do último lugar pedido | Execução | Rastro |
| Resultados recuperados | trechos | O que o Python devolveu ao motor | Execução | Rastro |
| Retidos pelas regras | trechos | Recuperados que o motor não entregou: o arquivo saiu das regras de conhecimento, não existe mais ou é de fonte externa | Execução | Motor |
| Resultados apresentados | trechos | O que chegou a quem pediu | Execução | Motor |

"Documentos indexados" nunca é mostrado como "documentos pesquisados": o primeiro é o tamanho do corpus, e o que a busca
examina de verdade são os candidatos.

### 2.3 Por resultado

| Campo | Unidade | Descrição |
| --- | --- | --- |
| Posição | ordinal | Lugar no resultado final, a partir de 1 |
| Documento, título, linha | texto | Arquivo, título do trecho e linha onde começa |
| Nota final | nota (sem unidade) | A soma do RRF com o desempate e os pesos, com 6 casas. Maior é melhor. Não é percentual |
| Tipo de fusão | rótulo | "Entre canais" ou "entre rodadas" (pergunta inteira e só os nomes). As duas notas não estão na mesma escala |
| Canal lexical | posição e nota BM25 | Posição no canal e o BM25 **bruto do FTS5**, negativo, em que menor é melhor. Vazio se o canal não achou o trecho |
| Canal de símbolos | posição e nível | Posição no canal e o nível: nome exato, membro final ou radical. Não há nota calculada |
| Parcela de cada canal no RRF | nota | `1 / (60 + posição)` de cada canal que achou o trecho |
| Desempate por cobertura | nota e fração | Quantos termos da consulta aparecem no trecho, e a parcela de até `0,0002` que isso soma |
| Pesos aplicados | fator | `0,5` de arquivo de teste, `0,5` de nome só em comentário, ou nenhum |
| Incluído pelo mapa | texto | O arquivo que puxou este trecho, quando ele entrou como par de teste |
| Termos que casaram | lista | Os termos normalizados da consulta presentes no título ou no corpo do trecho. "Presente" é o critério do desempate: o termo aparece no texto, mesmo dentro de outra palavra |
| Estado na entrega | rótulo | Entregue, retido ou defasado |

Não existe "nota normalizada" no mecanismo, então a tela não mostra uma. Se um dia a tela precisar comparar barras, a largura
da barra é proporcional à maior nota **da mesma execução** e o número exibido continua sendo a nota bruta.

### 2.4 Métricas de avaliação

Todas pedem um gabarito: para cada pergunta, quais documentos são relevantes. Sem isso o número não existe.

| Métrica | Fórmula | Situação no Spock |
| --- | --- | --- |
| Recall@K | relevantes conhecidos recuperados até K ÷ total de relevantes conhecidos | Calculado nos Evals (`recall.py`, `references.py`, `ide_questions.py`) |
| Hit Rate@K | fração das perguntas com ao menos um relevante até K | Calculado em `ide_questions.py` |
| MRR | média de `1 / posição do primeiro relevante` | Calculado nos Evals |
| Precision@K | relevantes recuperados até K ÷ K | Não calculado nos Evals do repositório. Calculado na medição do projeto (§2.5), como piso: o gabarito lista o que precisa aparecer, não tudo o que serve |
| NDCG@K | `DCG@K ÷ IDCG@K`, com `DCG@K = Σ rel_i / log2(i + 1)` | Não calculado nos Evals do repositório. Calculado na medição do projeto (§2.5), só na versão binária: o gabarito diz relevante ou não |

O que a tela pode mostrar, e como:

- **Para o projeto da pessoa:** só com o gabarito do projeto (§2.5). Sem ele o cartão diz "sem gabarito para este projeto"
  e explica como criar. Nada de número aproximado, nada de "cobertura" no lugar de Recall.
- **Para o mecanismo:** os resultados dos Evals do repositório, com o rótulo "medido em corpora de avaliação, não no seu
  projeto", a data e o tamanho do conjunto. Só entram se forem gravados na montagem do aplicativo (os Evals não são
  distribuídos com ele); não foi feito.

### 2.5 Evals no projeto (fase 8)

Decidido pelo dono em 2026-12-08 (DD-SI-3): o gabarito é um arquivo do repositório do projeto, e a tela destaca Recall@K,
Hit Rate@K e MRR, com Precision@K e NDCG@K numa tabela à parte.

**O gabarito.** `.spock/search-evals.json` (`.mariliz/search-evals.json` no projeto configurado com o nome antigo), no
formato `rag.ide-questions.external.v1`: uma lista de perguntas, cada uma com os arquivos que precisam aparecer (`expect`)
e, se quiser, os que não podem (`reject`). Quem escreve e mantém é o time, no git do projeto. O Spock só lê: não cria, não
corrige e não completa o arquivo. O arquivo fica fora do índice, senão a própria pergunta casaria com ele.

**O que é conferido antes de medir.** As regras de `ide_questions_external.py`: campos conhecidos, ids e perguntas sem
repetição, tipo entre `structure`, `impact`, `history`, `decision` e `convention`, `expect` com ao menos um arquivo, nenhum
arquivo esperado e recusado ao mesmo tempo, caminho relativo com barra normal. Cada arquivo de `expect`, `reject` e
`focus` precisa existir e ser lido pelo índice pelas regras de agora. Duas regras são só do produto: no máximo 200
perguntas e 1 MiB, e pergunta de até 300 caracteres, que é o teto da busca. Uma diferença para o validador do
repositório: lá o arquivo precisa ser conhecido pelo git; aqui ele precisa existir no disco, porque é o disco que o
índice do produto lê. Com qualquer problema não há medição: a tela lista os problemas.

**Como cada pergunta é medida.** Uma busca pelo mesmo caminho de `search_project` (`ProjectIndexSearch`): limite de 10
trechos (o teto da busca), as stacks do perfil do projeto e a conferência de cada trecho contra as regras de agora. A
busca da medição não entra no histórico de buscas e não conta em "Consultas executadas". Também não entra na trilha de
leitura do conhecimento compartilhado (`knowledge.shared_read`): um documento compartilhado pode ocupar posição na lista,
mas o corpo dele não chega a ninguém. `project.stacks`, `focus`, `note` e `description` do arquivo são aceitos e não entram
na conta.

**A lista ordenada.** Os documentos distintos entregues, na ordem do primeiro trecho de cada um. Posição é a posição
nessa lista, a partir de 1. Documento do motor (decisão, commit, referência) ocupa posição, porque ocupa para quem busca;
relevante é só o que está em `expect`, que são arquivos. Trecho retido não entra na lista.

**K vale 1, 3 e 5.** Com 10 trechos e no máximo 2 por arquivo, a lista tem de 5 a 10 documentos: a posição 5 existe
sempre que a busca achou o bastante, a 10 não. Por isso não há "@10".

Por pergunta, com `E` = os arquivos de `expect` e `L` = a lista ordenada:

| Métrica | Fórmula por pergunta |
| --- | --- |
| Recall@K | arquivos de `E` nas K primeiras posições de `L` ÷ tamanho de `E` |
| Hit@K | 1 se algum arquivo de `E` está nas K primeiras posições, senão 0 |
| Recíproco da posição | `1 ÷ posição` do primeiro arquivo de `E` em `L` inteira; 0 se nenhum apareceu |
| Precision@K | arquivos de `E` nas K primeiras posições ÷ K (mesmo quando `L` tem menos de K) |
| NDCG@K | `DCG@K ÷ IDCG@K`, com `DCG@K = Σ rel_i ÷ log2(i + 1)` para `i` de 1 a K, `rel_i` 1 se o documento da posição `i` está em `E`, e `IDCG@K` o `DCG@K` de uma lista com `min(tamanho de E, K)` relevantes no topo |

No conjunto, cada métrica é a **média das perguntas** (macro), como nos Evals do repositório: Recall@K, Hit Rate@K, MRR,
Precision@K e NDCG@K. Os valores vão de 0 a 1, com 4 casas no registro, e a tela os mostra como decimal, sem símbolo de
percentual.

**Numerador e denominador nos cartões.** Hit Rate@K: perguntas com ao menos um esperado até K ÷ perguntas. MRR: soma dos
recíprocos ÷ perguntas, com a contagem de perguntas em que algum esperado apareceu. Recall@K: soma do Recall@K de cada
pergunta ÷ perguntas; a tela mostra ao lado quantos arquivos esperados apareceram até K no total de esperados, dizendo que
essa é outra conta (a soma de todos os arquivos, não a média das perguntas).

**Vazamento.** Pergunta em que algum arquivo de `reject` aparece nas 5 primeiras posições. É contagem de perguntas.

**Por que Precision e NDCG são piso.** O gabarito lista o que precisa aparecer, não tudo o que serve. Um arquivo certo que
ninguém listou conta como errado. Os dois números só sobem se o gabarito ficar mais completo, e por isso ficam na tabela
secundária, com esse aviso.

**Quando não há número.** Sem o arquivo; arquivo com problema; projeto sem índice; inteligência local indisponível; uma
busca que falha no meio (a medição para e nada é gravado: medição incompleta não vira número); o índice mudar de geração
durante a medição (as perguntas teriam sido respondidas por índices diferentes). Uma medição por projeto de cada vez: a
segunda é recusada enquanto a primeira roda.

**O que fica guardado.** Cada medição vira um arquivo em `<dados>/projects/<id>/search-evals/`, na pasta de dados do
computador: o hash e o caminho do gabarito e o nome de projeto que ele declara, a geração do índice, as stacks, o limite,
a duração, as médias com numerador e denominador e, por pergunta, o id, o tipo, a posição de cada esperado, os documentos
da lista, os vazamentos e quantos trechos foram entregues e retidos. Não guarda o
texto da pergunta (ele mora no arquivo do projeto) nem o corpo de trecho. Ficam as 20 medições mais recentes por projeto;
`search.evals.clear` apaga todas.

**O que se compara.** Duas medições só se comparam com o mesmo gabarito (mesmo hash). A tela mostra o hash curto e a
geração do índice de cada medição e avisa quando o gabarito atual não é o da medição exibida. Nesta entrega as medições
anteriores aparecem em tabela e, a partir de duas medições comparáveis, em um gráfico de evolução (§4). Comparável aqui
é mais estrito que o hash: mesmo gabarito, mesmo limite de trechos por busca e mesmo filtro de stack; o que ficou fora por
isso é contado na tela.

**O que estes números não dizem.** Valem para as perguntas do gabarito, não para "a busca" em geral: com poucas perguntas,
uma pergunta muda muito a média, e a tela mostra sempre quantas são. Não medem a resposta da IA, só se o arquivo esperado
chegou à lista.

Métodos: `search.evals.dataset` (lê e confere o gabarito), `search.evals.run` (mede e grava), `search.evals.runs.list`,
`search.evals.runs.get` e `search.evals.clear`.

## 3. Modelo de instrumentação

Segue o desenho que o registro de entregas de contexto já usa (`ContextDeliveryRecord`, `FileContextDeliveryStore`): um arquivo
por registro na pasta de dados, id que começa pelo instante, retenção por quantidade. Não é a mesma entidade: a entrega
registra o pacote que saiu; aqui é a busca.

### 3.1 Rastro (Python)

**Feito na fase 3a.** `knowledge.retrieval.search_traced` devolve, junto dos resultados, o que a busca já calcula, e
`knowledge.lookup` o põe em `trace` na resposta `ai.knowledge.search.ack.v1` da busca por texto de um projeto indexado.

```text
trace
  strategy         expansion, mentionRound (a segunda rodada rodou), relations, scoped (filtro de prefixo)
  parameters       limit, rrfK, candidatesPerChannel, perFile, bm25Weights { body, terms }, coverageWeight,
                   testWeight, commentWeight, neighborBoost, relationSeeds, relationFactor
  rounds[]         uma rodada (kind: whole) ou duas (whole e names)
    terms, added   termos normalizados que foram ao FTS; os que o glossário acrescentou
    symbolNames, symbolStems   o que foi ao canal de símbolos
    candidates     lexical, symbol, fused, injected
    dropped        technology, perFile, beyondLimit
    returned       quantos trechos a rodada entregou
    timingsMs      expand, lexical, symbols, fuse, relations
  merge            só com duas rodadas: candidates e dropped { perFile, beyondLimit } da fusão entre elas
  results[]        na ordem de hits: position, chunkId, filePath, heading, startLine, score, fusion (channels ou rounds)
    passes[]       uma entrada por rodada em que o trecho apareceu:
                   round, rank, rrf (só na fusão entre rodadas), score (a nota dentro da rodada),
                   lexical { rank, bm25, rrf }, symbol { rank, tier, rrf },
                   coverage { matched, total, bonus }, matchedTerms, weights { test, comment },
                   relation { injectedBy } ou { gain }
  candidateScores  a nota de cada candidato que podia entrar, na ordem final (em geral até 100 números)
  timingsMs        total
```

Como ler a nota de um resultado:

- `fusion: channels` (uma rodada): `score` é
  `(lexical.rrf + symbol.rrf + coverage.bonus) × weights.test × weights.comment`, arredondado em 6 casas.
- `fusion: rounds` (duas rodadas): `score` é a soma do `rrf` de cada entrada de `passes`. O que há dentro de cada entrada
  explica a posição do trecho naquela rodada, e não é parcela da nota final.
- Trecho que entrou pelo mapa (`relation.injectedBy`) não tem canal, cobertura nem peso: a nota é a de quem o puxou vezes
  `relationFactor`.

Regras do rastro:

- **Não muda o cálculo.** É um caminho só: `search` chama `search_traced` e descarta o rastro. Antes e depois da mudança, a
  saída de 1.044 buscas sobre os conjuntos de avaliação (recall, referências e perguntas da IDE, com as variações de
  opção) ficou idêntica byte a byte.
- Guarda o BM25 bruto, sem arredondar e sem inverter o sinal.
- Guarda os canais de verdade de cada trecho, não o rótulo `fused` (que hoje tem dois sentidos).
- Os parâmetros vêm das constantes do código, para a tela não repetir números de cabeça.
- **Não leva o texto da consulta nem o corpo dos trechos.** Leva `terms`, `symbolNames` e `matchedTerms`, que saem da
  consulta: no registro do motor eles seguem a mesma decisão do texto, a DD-SI-1 (§3.2).
- O campo é um acréscimo em `ai.knowledge.search.ack.v1`. Quem não o lê continua funcionando: a resposta da busca que o
  motor devolve a quem pediu continua saindo só de `hits`, e o rastro vai para o registro.
- Sem índice não há `trace`. Busca que não acha nada num projeto indexado tem `trace`, com os candidatos em zero.

### 3.2 Registro da execução (motor)

Gravado em `ProjectIndexSearch.SearchAsync`, o ponto único das buscas por texto que passam pelo motor
(`SearchExecutionRecorder`, feito na fase 3b). Um arquivo JSON por execução.

| Campo | Conteúdo |
| --- | --- |
| `id` | `srch-<instante UTC>-<8 hex>`: a ordem dos nomes é a ordem das execuções |
| `executedAt`, `projectId` | Quando e de qual projeto |
| `origin` | Quem pediu (tabela abaixo) |
| `client` | O nome que a IDE disse ter na conversa MCP, cortado em 80 caracteres. Não é conferido |
| `query` | A consulta, cortada em 300 caracteres e sem o que tem cara de segredo. Nula se o projeto desligou a guarda do texto |
| `queryRedacted` | A consulta tinha algo com cara de segredo: o trecho virou `[segredo omitido]` e os termos não foram guardados |
| `queryHash`, `queryLength`, `termCount` | Sempre: 16 hex do SHA-256 da consulta inteira, o tamanho dela e quantos termos sobraram da normalização (nulo sem rastro) |
| `limit`, `stacks` | O limite pedido e as stacks usadas como filtro |
| `indexGeneration` | A geração do índice, como no registro de entregas. Nula sem índice |
| `outcome`, `error` | O desfecho (tabela abaixo) e, na falha, o código do erro |
| `durationMs` | Tempo total no motor, em milissegundos |
| `stages.runtimeMs` | A ida e a volta ao índice (o Python) |
| `stages.verificationMs` | O resto: a conferência de cada trecho contra as regras de agora e contra o que mudou no disco, inclusive a consulta ao mapa de dependências |
| `retrieved`, `delivered`, `withheld` | Quantos trechos o índice devolveu, quantos chegaram a quem pediu e quantos foram retidos |
| `results[]` | Um por trecho devolvido: `position` (a mesma de `trace.results`), `kind`, `delivered`, `path`, `startLine`, `heading`, `stale`, `staleVia` (de quantos arquivos alterados o trecho depende) |
| `trace` | O rastro do §3.1, depois do filtro abaixo. Nulo sem índice, se não veio no formato esperado ou se passou de 64 KiB |

Origens (`SearchOrigins`):

| `origin` | Quem é |
| --- | --- |
| `ide.search` | A ferramenta `search_project` do servidor MCP |
| `ide.promptBrief` | O resumo do pedido montado para a IDE (a ferramenta MCP ou o hook por prompt) |
| `app.promptBrief` | O resumo do pedido montado para a pessoa, no aplicativo |
| `app.search` | A busca por conteúdo da tela Conhecimento |
| `context.focus` | A evidência por foco de um pacote do Context Engine |
| `unspecified` | Quem chamou não disse. Fica assim no registro, para a falta aparecer |

Desfechos (`SearchOutcomes`):

| `outcome` | Quando |
| --- | --- |
| `delivered` | Ao menos um trecho chegou a quem pediu |
| `empty` | O índice existe e nada casou |
| `withheld` | Casou, e nenhum trecho passou na conferência contra as regras de agora |
| `notIndexed` | O projeto não tem índice |
| `failed` | A busca falhou. A falha sobe igual para quem chamou |

"Sem resultado", no resumo, é `empty` mais `withheld`, sobre as execuções em que houve busca num índice (`delivered`, `empty`
e `withheld`). `notIndexed` e `failed` ficam fora do numerador e do denominador, e têm a própria contagem.

O que o filtro tira antes de gravar (`SearchTraces.Sanitize`):

- **O corpo dos trechos nunca é gravado.** O rastro já não o traz, e o registro guarda caminho, título, linha e números.
- **Trecho retido fica sem identidade.** Em `results[]` ficam só a posição e o tipo; em `trace.results`, saem `chunkId`,
  `filePath`, `heading` e `startLine`, e entra `withheld: true`. As notas e os canais ficam, porque explicam a posição.
  `relation.injectedBy` só fica se o arquivo que puxou o trecho foi entregue.
- **Com segredo na consulta, ou com a guarda do texto desligada, os termos não vão para o disco:** saem `terms`, `added`,
  `symbolNames` e `symbolStems` de cada rodada e `matchedTerms` de cada resultado.
- Só as seções conhecidas do rastro passam, e `candidateScores` fica com no máximo 200 notas.

O que **não** entra no registro:

- Os commits que tocaram um arquivo (`touching`), a busca de versões e as relações do mapa: não são busca por texto, e não
  há canal, posição nem nota para guardar.
- Busca cancelada.
- Pedido para um projeto que não foi autorizado: a recusa sobe e nenhuma pasta nasce.
- As buscas internas do Python (workflow, prévia, investigação), que não passam pelo motor.

Gravar é um favor: se a pasta de dados não aceitar o registro, a busca responde do mesmo jeito e o histórico fica sem aquela
linha.

Métodos de leitura no protocolo (`SearchExecutionReader`), todos por projeto autorizado:

| Método | Devolve |
| --- | --- |
| `search.executions.list` | As execuções, da mais nova para a mais antiga, sem `results` nem `trace`. `limit` de 1 a 300 (a retenção inteira), padrão 20 |
| `search.executions.get` | Uma execução inteira, com `results` e `trace` |
| `search.executions.summary` | Os números do que está guardado (abaixo). `utcOffsetMinutes` diz o fuso de quem lê, para o agrupamento por dia |
| `search.executions.clear` | Apaga as execuções do projeto e diz quantas saíram. A preferência fica |
| `search.preferences.get`, `search.preferences.set` | `keepQueryText`: guardar ou não o texto da consulta e os termos dela |

O resumo traz: `executions` e `retention` (o teto de 300), `since` e `until`, `outcomes`, `origins`, `noResult`
(`executions` sobre `searched`), `durationMs` (`median`, `p95`, `samples`), `chunks` (`retrieved`, `delivered`, `withheld`) e
`days[]` (por dia: `executions`, `noResult`, `failed`, `durationMs`). A mediana é o valor do meio, ou a média dos dois do
meio; o percentil 95 é o menor valor que tem ao menos 95% da amostra até ele. Os tempos são só das execuções em que houve
busca num índice, e sem amostra o campo vem nulo, não zero.

As respostas reais do motor estão em `contracts/fixtures/engineering/search-*.json`, geradas por
`SearchExecutionsContractTests` com o Python de verdade. Os tempos, os ids e a geração do índice ficam com valor fixo na
fixture, e o BM25 com seis casas; o resto é o que saiu do índice.

### 3.3 Retenção, privacidade e volume

- **Onde:** `<dados>/projects/<id>/search-executions/`, na pasta de dados do computador. Nada sai dele.
- **Quanto:** as 300 execuções mais recentes por projeto. A poda é em lote (passa de 330, volta a 300), e ao subir o motor
  cada projeto fica no limite exato. Um registro tem poucos KiB; o teto fica na casa de 1 a 2 MiB por projeto.
- **Consequência para a tela:** os números agregados são "das execuções guardadas", e o resumo diz desde quando (`since`).
  Não há série histórica longa.
- **O texto da consulta (DD-SI-1, decidida em 2026-12-07: guardar):** fica só na pasta de dados, cortado em 300 caracteres e
  sem segredo (`SecretScanner.Redact`, a mesma remoção do contexto). `search.preferences.set` com `keepQueryText: false`
  desliga por projeto: daí em diante ficam o hash, o tamanho e as contagens. O que já estava guardado não muda; para tirar,
  apaga-se o histórico.
- **Apagar:** `search.executions.clear` apaga o histórico de buscas do projeto. A tela (fase 4) terá o botão.
- **Trilha de auditoria:** apagar o histórico e trocar a preferência não geram evento na trilha de auditoria nesta entrega.
- **O que as buscas internas do Python fazem** (workflow, prévia, investigação): não passam pelo motor e ficam de fora da
  primeira entrega. A tela diz isso no escopo do indicador.

## 4. Visualizações

Cada uma responde a uma pergunta. O que não responde a nenhuma não entra.

| Visualização | Pergunta | Forma | Dados |
| --- | --- | --- | --- |
| Funil da recuperação | Onde os candidatos entraram e onde saíram | Etapas em sequência com a contagem de cada uma. HTML e CSS, sem biblioteca | Rastro e motor |
| Composição da nota | Quanto cada canal contribuiu para cada resultado | Barras horizontais empilhadas por resultado (parcela lexical, parcela de símbolos, desempate e mapa; ou uma parcela por rodada), com a nota ao lado | Rastro |
| Resultados por canal | De onde vieram os resultados desta consulta | Tabela com a barra em cada linha: só lexical, só símbolos, os dois, mapa | Rastro |
| Curva de notas | A nota cai devagar ou há um degrau depois dos primeiros | Nota final por posição entre os candidatos da fusão, com o corte do limite marcado | `candidateScores` |
| Buscas ao longo do tempo | A busca está sendo usada, e quanto volta vazia | Linha por dia: execuções e execuções sem resultado | Registros |
| Tempo ao longo do tempo | A busca está ficando lenta | Linha por dia: mediana e percentil 95 | Registros |
| Qualidade dos Evals | A busca acha o que deveria | Cartões e tabelas (§2.5): são poucos números, cada um com o denominador ao lado | Medições do gabarito |
| Evolução dos Evals | A busca melhorou ou piorou entre uma medição e outra | Linha por medição: Recall@K, Hit Rate@K (K em destaque) e MRR, as três médias de 0 a 1 no mesmo eixo, de 0 a 1 | Medições do gabarito |

Decisões da auditoria de gráficos:

- **Sem histograma de notas por consulta.** Com até 10 resultados um histograma não diz nada; a curva por posição diz mais e
  não esconde a escala.
- **Notas de execuções diferentes nunca no mesmo eixo.** As duas fusões têm escalas próprias, e o BM25 não se compara entre
  consultas.
- **BM25 e RRF nunca no mesmo eixo.** São grandezas diferentes, com sinais diferentes.
- **O pipeline desenhado é o do §2 da auditoria.** "Tokenização" e "reranking" só aparecem com o que o código faz: a
  normalização dos termos, e os pesos e o desempate depois da fusão. Não há reranking por modelo.

A escolha da biblioteca está na [ADR-0014](../architecture/adr/0014-graficos-da-search-intelligence.md).

A fase 4 entregou a forma em tabela de três delas: o funil da recuperação (uma tabela por rodada, na inspeção de uma
busca), as buscas por dia e o tempo por dia (a tabela "Por dia" do resumo). A fase 5 pôs o gráfico acima de cada tabela,
que continua na tela, e deu tabela própria à composição da nota, aos resultados por canal e à curva de notas.

### Como cada gráfico foi definido (fase 5)

As contas estão em `desktop/ui/src/features/project/domain/search/search-charts.ts`. Quando o rastro não sustenta o desenho, a
função devolve nada e a tela diz por quê, em vez de desenhar um número aproximado.

- **Funil.** Cada barra é quantos candidatos ainda estavam no caminho depois da etapa: achados por cada canal, distintos
  depois da fusão, com os incluídos pelo mapa, depois do filtro de stack, depois do teto por arquivo e devolvidos dentro
  do limite. Só é desenhado se a conta fecha (`fundidos + incluídos - stack - teto = devolvidos + fora do limite`).
- **Composição da nota.** As parcelas somam a nota final, com tolerância de 0,000001. Na fusão por canais: RRF lexical, RRF
  de símbolos e desempate por cobertura, cada um já multiplicado pelos pesos de teste e de comentário, mais o ganho de
  vizinho do mapa. Resultado incluído pelo mapa tem uma parcela só, a do mapa. Na fusão por rodadas, uma parcela por
  rodada. Resultado cujas parcelas não somam a nota fica fora do desenho e a tela diz qual; o texto dele continua lá.
- **Resultados por canal.** Contagem de resultados devolvidos por origem. São até cinco inteiros: a tabela com a barra em
  cada linha é o gráfico e a alternativa ao mesmo tempo.
- **Curva de notas.** Nota final de cada candidato, na ordem final, com o eixo a partir do zero. O motor guarda no máximo
  200. O limite é marcado depois do último candidato examinado (devolvidos mais os que saíram pelo teto por arquivo), não
  na posição do `limit` pedido: a seleção pula quem estoura o teto e segue adiante. Com menos de 2 candidatos não há curva.
- **Buscas e tempo por dia.** Calendário contínuo do primeiro ao último dia com busca: dia sem busca conta zero buscas e
  fica sem ponto de tempo (a linha quebra). Contagem e milissegundos ficam em dois gráficos, nunca no mesmo eixo. Com um
  dia só a tela não desenha e diz isso; o gráfico de tempo pede 2 dias com medida.
- **Evolução dos Evals.** Uma linha por média (Recall@K e Hit Rate@K no maior K da medição aberta, e MRR), um ponto por
  medição, da mais antiga para a mais recente, com o eixo fixo de 0 a 1. Só entram medições com a mesma impressão do
  gabarito, o mesmo limite de trechos e o mesmo filtro de stack; as do mesmo gabarito que ficaram fora por limite ou stack
  são contadas no texto sob o gráfico. A medição que não mediu aquele K fica sem ponto (a linha quebra, não vai a zero).
  Nada é suavizado nem recalculado: cada ponto é a média que a medição gravou. O texto diz quanto pesa uma pergunta
  (1 ÷ N), porque variação menor que isso é o que uma pergunta faz com a média. A tabela, num bloco expansível, traz data,
  geração do índice e as três médias. O registro guarda a geração do índice e não a versão do código da busca, então a tela
  mostra quando o índice mudou entre duas medições e não atribui a mudança a uma causa. Com menos de duas medições
  comparáveis não há gráfico, e a tela diz isso. As três linhas se distinguem por cor, traço (cheio, tracejado e pontilhado)
  e legenda. Contas em `evalSeries` (`domain/search-charts.ts`), gráfico em `EvalEvolutionChart`.
- **Cores.** A cor acompanha o canal na inspeção (lexical, símbolos, cobertura, mapa e as duas rodadas), e as séries também
  se distinguem pela legenda e pela forma do marcador. O texto usa as cores de texto, nunca a da série.

### Acessibilidade (obrigatória em todo gráfico)

- Tabela com os mesmos números, alcançável pelo teclado, logo depois do gráfico.
- Resumo em texto no `aria-label` da figura, dizendo o que ela mostra e onde está a tabela.
- Séries distinguidas por rótulo, padrão ou forma, nunca só pela cor. Nada de vermelho e verde como único sinal.
- Contraste conferido nos dois temas; foco visível; dica que também abre pelo teclado.
- Sem animação quando o sistema pede redução de movimento.
- A tela não quebra em janela estreita: o gráfico encolhe e a tabela rola.

## 5. O que fica de fora, e por quê

- **Cliques, tempo na tela, reformulações de consulta.** São os indicadores de experiência de uso. O Spock declara que não
  registra cliques nem navegação ([transparência de dados](../transparencia-de-dados.md)); coletar isso é uma decisão de
  produto, não um detalhe desta tela.
- **Similaridade em percentual.** O mecanismo não produz uma.
- **"Precisão" ou "confiança" por resultado.** Sem gabarito não há como dizer se um resultado está certo.
- **Comparação entre versões do mecanismo.** O registro da medição não guarda a versão do código da busca, só a geração do
  índice. O gráfico de evolução mostra a ordem no tempo e quando o índice mudou; dizer "a versão X melhorou" pede gravar a
  versão na medição, o que não foi feito.

## 6. Testes previstos

| Camada | O que garante |
| --- | --- |
| Python | Resultado idêntico com e sem rastro nos conjuntos de avaliação; soma das parcelas igual à nota final; contagens fecham (`fundidos + incluídos - eliminados = recuperados + fora do limite`); BM25 bruto negativo e na ordem do canal; nenhum `chunkId` repetido; no máximo 2 trechos por arquivo |
| Motor | Registro gravado em sucesso, vazio, retido, não indexado e falha; sem corpo de trecho no arquivo; retenção poda os mais antigos; agregação por origem e por dia; contrato dos métodos novos |
| Interface | Unidades e casas decimais; nota sem símbolo de percentual; estado vazio, carregando e erro; tabela alternativa de cada gráfico; axe sem violação; teclado; janela estreita |

Dados sintéticos só nos testes e nos exemplos do glossário, marcados como exemplo. Na tela de verdade, sem registro não há
número: aparece o estado vazio.

## 7. Fases e entregas

| Fase | Entrega | Depende de |
| --- | --- | --- |
| 1. Auditoria | [AUDITORIA_DA_BUSCA.md](AUDITORIA_DA_BUSCA.md) | Feita |
| 2. Definição das métricas | Este documento e a ADR-0014 | Feita |
| 3a. Rastro no Python | `retrieval.search_traced`, `trace` na resposta da busca e `test_search_trace.py` | Feita |
| 3b. Registro no motor | Registro, retenção, métodos de leitura, contratos (§3.2 e §3.3) | Feita |
| 4. Tela | Área "Busca" em Conhecimento: resumo, indicadores, execuções, inspeção de uma consulta | Feita, em tabela e texto; vista no aplicativo na fase 7 |
| 5. Gráficos | As visualizações do §4 com as tabelas alternativas | Feita em 2026-12-08 (`domain/search-charts.ts`, `components/search/search-charts.tsx`); vista no aplicativo, sem leitor de tela de verdade |
| 6. Glossário | "Entenda as métricas": similaridade, BM25, Recall, Precision, MRR, NDCG, RRF e o glossário | Feita (`domain/search-glossary.ts`, `components/search/search-metrics-guide.tsx`) |
| 7. Validação | Suítes, lint, tipos, build e a tela vista no aplicativo com o motor real | Feita; o que não foi visto está no [README](README.md) |
| 8. Evals no projeto | Executor do gabarito do projeto e os cartões de qualidade (§2.5) | Feita em 2026-12-08, depois da DD-SI-3 |

## 8. Decisões do dono

| Id | Decisão | Recomendação |
| --- | --- | --- |
| DD-SI-1 | Guardar o texto da consulta no registro | **Decidida em 2026-12-07: guardar**, como recomendado: só na pasta de dados, cortado em 300 caracteres, passado pela mesma remoção de segredos do contexto (`SecretScanner.Redact`), com as 300 execuções de retenção, o apagar e uma opção para desligar. Feito na fase 3b (§3.3) |
| DD-SI-2 | Biblioteca de gráficos | **Decidida em 2026-12-08: MUI X Charts**, versão comunitária, como recomendado. Instalada na fase 5; o resultado dos critérios de aceite está na ADR-0014 |
| DD-SI-3 | Evals no projeto da pessoa (fase 8) | **Decidida em 2026-12-08**, como recomendado nos dois pontos: o gabarito é o arquivo `.spock/search-evals.json` do repositório do projeto, que o Spock só lê; a tela destaca Recall@K, Hit Rate@K e MRR, e mostra Precision@K e NDCG@K numa tabela à parte, como piso. Definição no §2.5 |
